using Dapper;
using Microsoft.Data.Sqlite;
using Rezerwo.Api.Infrastructure;

namespace Rezerwo.Api.Waitlist;

internal static class WaitlistOffers
{
    static readonly TimeSpan OfferValidity = TimeSpan.FromMinutes(30);
    static readonly TimeSpan MinimumNotice = TimeSpan.FromMinutes(30);

    public static async Task Refresh(Db db, DateTimeOffset now)
    {
        await using var c = db.Open();
        await using var tx = c.BeginTransaction();
        await Refresh(c, tx, now);
        tx.Commit();
    }

    // Offers are recalculated on demand; callers hold an IMMEDIATE transaction so two
    // concurrent refreshes cannot hand out overlapping offers.
    public static async Task Refresh(SqliteConnection c, SqliteTransaction tx, DateTimeOffset now)
    {
        var entries = (await Current(c, tx)).ToList();
        var offered = new List<WaitlistEntry>();
        var waiting = new List<WaitlistEntry>();
        foreach (var e in entries)
        {
            if (e.status == "offered" && e.offer_expires_at_utc <= now)
                await SetStatus(c, tx, e.id, "expired");
            else if (e.starts_at_utc - now < MinimumNotice)
                await SetStatus(c, tx, e.id, "stale");
            else if (e.status == "offered")
                offered.Add(e);
            else
                waiting.Add(e);
        }
        foreach (var e in waiting)
        {
            if (offered.Any(o => o.room_id == e.room_id && Overlaps(o, e)) || await HasBooking(c, tx, e))
                continue;
            var expires = Min(now + OfferValidity, e.starts_at_utc - MinimumNotice);
            await c.ExecuteAsync(
                "UPDATE waitlist_entries SET status='offered',offer_expires_at_utc=@expires WHERE id=@id",
                new { e.id, expires = expires.UtcDateTime },
                tx
            );
            offered.Add(e);
        }
    }

    public static Task<IEnumerable<WaitlistEntry>> Current(SqliteConnection c, SqliteTransaction tx) =>
        c.QueryAsync<WaitlistEntry>(
            "SELECT * FROM waitlist_entries WHERE status IN ('waiting','offered') "
                + "ORDER BY created_at_utc,id",
            transaction: tx
        );

    public static bool Overlaps(WaitlistEntry a, WaitlistEntry b) =>
        a.starts_at_utc < b.ends_at_utc && a.ends_at_utc > b.starts_at_utc;

    public static Task SetStatus(SqliteConnection c, SqliteTransaction tx, int id, string status) =>
        c.ExecuteAsync(
            "UPDATE waitlist_entries SET status=@status WHERE id=@id",
            new { id, status },
            tx
        );

    static async Task<bool> HasBooking(SqliteConnection c, SqliteTransaction tx, WaitlistEntry e) =>
        await c.ExecuteScalarAsync<long>(
            "SELECT COUNT(*) FROM bookings WHERE room_id=@room AND status='confirmed' "
                + "AND starts_at_utc < @end AND ends_at_utc > @start",
            new
            {
                room = e.room_id,
                start = e.starts_at_utc.UtcDateTime,
                end = e.ends_at_utc.UtcDateTime,
            },
            tx
        ) > 0;

    static DateTimeOffset Min(DateTimeOffset a, DateTimeOffset b) => a < b ? a : b;
}
