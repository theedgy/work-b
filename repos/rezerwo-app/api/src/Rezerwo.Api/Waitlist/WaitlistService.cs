using Dapper;
using Microsoft.Data.Sqlite;
using Rezerwo.Api.Bookings;
using Rezerwo.Api.Infrastructure;

namespace Rezerwo.Api.Waitlist;

public sealed class WaitlistService(Db db, BookingService bookings, TimeProvider time)
{
    public async Task<(WaitlistEntryResponse? value, string? error, int status)> Join(
        int userId,
        CreateBookingRequest r
    )
    {
        await using var c = db.Open();
        await using var tx = c.BeginTransaction();
        var now = time.GetUtcNow();
        await WaitlistOffers.Refresh(c, tx, now);
        var error = await bookings.ValidationError(c, tx, r);
        if (error is not null)
            return (null, error, 422);
        if (
            await c.ExecuteScalarAsync<long>(
                "SELECT COUNT(*) FROM waitlist_entries WHERE user_id=@user AND room_id=@room "
                    + "AND starts_at_utc=@start AND ends_at_utc=@end AND status IN ('waiting','offered')",
                new
                {
                    user = userId,
                    room = r.roomId,
                    start = r.startsAtUtc.UtcDateTime,
                    end = r.endsAtUtc.UtcDateTime,
                },
                tx
            ) > 0
        )
            return (null, "already_waiting", 409);
        if (!await BookingService.IsTaken(c, tx, userId, r.roomId, r.startsAtUtc, r.endsAtUtc))
            return (null, "slot_available", 409);
        var id = await c.ExecuteScalarAsync<int>(
            "INSERT INTO waitlist_entries(room_id,user_id,title,attendees_count,starts_at_utc,"
                + "ends_at_utc,status,created_at_utc) VALUES(@room,@user,@title,@attendees,@start,"
                + "@end,'waiting',@now); SELECT last_insert_rowid()",
            new
            {
                room = r.roomId,
                user = userId,
                title = r.title,
                attendees = r.attendeesCount,
                start = r.startsAtUtc.UtcDateTime,
                end = r.endsAtUtc.UtcDateTime,
                now = now.UtcDateTime,
            },
            tx
        );
        var current = (await WaitlistOffers.Current(c, tx)).ToList();
        tx.Commit();
        return (ToResponse(current.Single(e => e.id == id), current), null, 201);
    }

    public async Task<IEnumerable<WaitlistEntryResponse>> List(int userId)
    {
        await using var c = db.Open();
        await using var tx = c.BeginTransaction();
        await WaitlistOffers.Refresh(c, tx, time.GetUtcNow());
        var current = (await WaitlistOffers.Current(c, tx)).ToList();
        tx.Commit();
        return current
            .Where(e => e.user_id == userId)
            .OrderBy(e => e.starts_at_utc)
            .Select(e => ToResponse(e, current))
            .ToList();
    }

    public async Task<(Booking? value, string? error, int status)> Accept(int id, int userId)
    {
        await using var c = db.Open();
        await using var tx = c.BeginTransaction();
        await WaitlistOffers.Refresh(c, tx, time.GetUtcNow());
        var e = await Find(c, tx, id);
        if (e is null)
            return (null, "not_found", 404);
        if (e.user_id != userId)
            return (null, "forbidden", 403);
        if (e.status == "expired")
            return (null, "offer_expired", 409);
        if (e.status != "offered")
            return (null, "no_offer", 409);
        var result = await bookings.Create(
            c,
            tx,
            userId,
            new CreateBookingRequest(
                e.room_id,
                e.title,
                e.attendees_count,
                e.starts_at_utc,
                e.ends_at_utc
            )
        );
        if (result.value is null)
            return result;
        await c.ExecuteAsync(
            "UPDATE waitlist_entries SET status='accepted',booking_id=@booking WHERE id=@id",
            new { id, booking = result.value.id },
            tx
        );
        tx.Commit();
        return result;
    }

    public async Task<(int status, string? error)> Leave(int id, int userId)
    {
        await using var c = db.Open();
        await using var tx = c.BeginTransaction();
        var now = time.GetUtcNow();
        await WaitlistOffers.Refresh(c, tx, now);
        var e = await Find(c, tx, id);
        if (e is null)
            return (404, "not_found");
        if (e.user_id != userId)
            return (403, "forbidden");
        if (e.status is not ("waiting" or "offered"))
            return (404, "not_found");
        await WaitlistOffers.SetStatus(c, tx, id, e.status == "offered" ? "declined" : "cancelled");
        await WaitlistOffers.Refresh(c, tx, now);
        tx.Commit();
        return (204, null);
    }

    static Task<WaitlistEntry?> Find(SqliteConnection c, SqliteTransaction tx, int id) =>
        c.QuerySingleOrDefaultAsync<WaitlistEntry>(
            "SELECT * FROM waitlist_entries WHERE id=@id",
            new { id },
            tx
        );

    static WaitlistEntryResponse ToResponse(WaitlistEntry e, IEnumerable<WaitlistEntry> current) =>
        new(
            e.id,
            e.room_id,
            e.title,
            e.attendees_count,
            e.starts_at_utc,
            e.ends_at_utc,
            e.status,
            1
                + current.Count(o =>
                    o.room_id == e.room_id
                    && o.id != e.id
                    && WaitlistOffers.Overlaps(o, e)
                    && (
                        o.created_at_utc < e.created_at_utc
                        || (o.created_at_utc == e.created_at_utc && o.id < e.id)
                    )
                ),
            e.offer_expires_at_utc
        );
}
