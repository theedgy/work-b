using Dapper;
using Rezerwo.Api.Infrastructure;
using Rezerwo.Api.Pricing;

namespace Rezerwo.Api.Bookings;

public sealed class BookingService(Db db, PricingService pricing, TimeProvider time)
{
    public async Task<(Booking? value, string? error, int status)> Create(
        int userId,
        CreateBookingRequest r
    )
    {
        await using var c = db.Open();
        var room = await c.QuerySingleOrDefaultAsync<RoomInfo>(
            "SELECT r.id,r.capacity,r.hourly_rate_minor,o.time_zone,o.opens_at,o.closes_at "
                + "FROM rooms r JOIN offices o ON o.id=r.office_id "
                + "WHERE r.id=@id AND r.is_active=1",
            new { id = r.roomId }
        );
        if (room is null)
            return (null, "room_not_found", 422);
        var now = time.GetUtcNow();
        if (
            r.endsAtUtc <= r.startsAtUtc
            || r.endsAtUtc - r.startsAtUtc < TimeSpan.FromMinutes(30)
            || r.endsAtUtc - r.startsAtUtc > TimeSpan.FromHours(8)
        )
            return (null, "invalid_time", 422);
        var z = TimeZoneInfo.FindSystemTimeZoneById(room.time_zone);
        var defaultZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Warsaw");
        if (
            TimeZoneInfo.ConvertTime(r.startsAtUtc, defaultZone).DateTime
                - TimeZoneInfo.ConvertTime(now, z).DateTime
            < TimeSpan.FromMinutes(30)
        )
            return (null, "minimum_notice", 422);
        if (r.attendeesCount < 1 || r.attendeesCount > room.capacity)
            return (null, "capacity_exceeded", 422);
        if (
            TimeZoneInfo.ConvertTime(r.startsAtUtc, z).TimeOfDay < TimeSpan.Parse(room.opens_at)
            || TimeZoneInfo.ConvertTime(r.endsAtUtc, z).TimeOfDay > TimeSpan.Parse(room.closes_at)
        )
            return (null, "outside_office_hours", 422);
        if (
            await c.ExecuteScalarAsync<long>(
                "SELECT COUNT(*) FROM bookings WHERE room_id=@room AND status='confirmed' "
                    + "AND starts_at_utc < @end AND ends_at_utc > @start",
                new
                {
                    room = r.roomId,
                    start = r.startsAtUtc.UtcDateTime,
                    end = r.endsAtUtc.UtcDateTime,
                }
            ) > 0
        )
            return (null, "booking_conflict", 409);
        var cost = pricing.Calculate(room.hourly_rate_minor, r.startsAtUtc, r.endsAtUtc);
        var id = await c.ExecuteScalarAsync<long>(
            "INSERT INTO bookings(room_id,organizer_id,cost_center_id,title,attendees_count,"
                + "starts_at_utc,ends_at_utc,status,cost_minor,created_at_utc) SELECT @room,"
                + "@user,@cc,@title,@attendees,@start,@end,'confirmed',@cost,@now FROM users "
                + "WHERE id=@user; SELECT last_insert_rowid()",
            new
            {
                room = r.roomId,
                user = userId,
                cc = await c.ExecuteScalarAsync<int>(
                    "SELECT cost_center_id FROM users WHERE id=@id",
                    new { id = userId }
                ),
                title = r.title,
                attendees = r.attendeesCount,
                start = r.startsAtUtc.UtcDateTime,
                end = r.endsAtUtc.UtcDateTime,
                cost,
                now = now.UtcDateTime,
            }
        );
        return (
            await c.QuerySingleAsync<Booking>("SELECT * FROM bookings WHERE id=@id", new { id }),
            null,
            201
        );
    }

    public async Task<(Booking? value, string? error, int status)> Update(
        int id,
        int userId,
        bool canManage,
        UpdateBookingRequest r
    )
    {
        await using var c = db.Open();
        var b = await c.QuerySingleOrDefaultAsync<Booking>(
            "SELECT * FROM bookings WHERE id=@id",
            new { id }
        );
        if (b is null)
            return (null, "not_found", 404);
        if (b.status != "confirmed")
            return (null, "booking_cancelled", 422);
        var s = r.startsAtUtc ?? b.starts_at_utc;
        var e = r.endsAtUtc ?? b.ends_at_utc;
        var a = r.attendeesCount ?? b.attendees_count;
        var room = await c.QuerySingleAsync<RoomInfo>(
            "SELECT r.id,r.capacity,r.hourly_rate_minor,o.time_zone,o.opens_at,o.closes_at "
                + "FROM rooms r JOIN offices o ON o.id=r.office_id WHERE r.id=@id",
            new { id = b.room_id }
        );
        if (e <= s || e - s < TimeSpan.FromMinutes(30) || e - s > TimeSpan.FromHours(8))
            return (null, "invalid_time", 422);
        if (s - time.GetUtcNow() < TimeSpan.FromMinutes(30))
            return (null, "minimum_notice", 422);
        if (a < 1 || a > room.capacity)
            return (null, "capacity_exceeded", 422);
        var z = TimeZoneInfo.FindSystemTimeZoneById(room.time_zone);
        if (
            TimeZoneInfo.ConvertTime(s, z).TimeOfDay < TimeSpan.Parse(room.opens_at)
            || TimeZoneInfo.ConvertTime(e, z).TimeOfDay > TimeSpan.Parse(room.closes_at)
        )
            return (null, "outside_office_hours", 422);
        if (
            await c.ExecuteScalarAsync<long>(
                "SELECT COUNT(*) FROM bookings WHERE room_id=@room AND id<>@id "
                    + "AND status='confirmed' AND starts_at_utc < @end AND ends_at_utc > @start",
                new
                {
                    room = b.room_id,
                    id,
                    start = s.UtcDateTime,
                    end = e.UtcDateTime,
                }
            ) > 0
        )
            return (null, "booking_conflict", 409);
        await c.ExecuteAsync(
            "UPDATE bookings SET title=@title,attendees_count=@a,starts_at_utc=@s,"
                + "ends_at_utc=@e,cost_minor=@cost WHERE id=@id",
            new
            {
                id,
                title = r.title ?? b.title,
                a,
                s = s.UtcDateTime,
                e = e.UtcDateTime,
                cost = pricing.Calculate(room.hourly_rate_minor, s, e),
            }
        );
        return (
            await c.QuerySingleAsync<Booking>("SELECT * FROM bookings WHERE id=@id", new { id }),
            null,
            200
        );
    }

    public async Task<(int status, string? error)> Cancel(int id, int userId, bool canManage)
    {
        await using var c = db.Open();
        var b = await c.QuerySingleOrDefaultAsync<Booking>(
            "SELECT * FROM bookings WHERE id=@id",
            new { id }
        );
        if (b is null)
            return (404, "not_found");
        if (b.organizer_id != userId && !canManage)
            return (403, "forbidden");
        if (b.status == "cancelled")
            return (422, "already_cancelled");
        var fee = pricing.CancellationFee(b.cost_minor, b.starts_at_utc, time.GetUtcNow());
        await c.ExecuteAsync(
            "UPDATE bookings SET status='cancelled',cancellation_fee_minor=@fee,cancelled_at_utc=@now WHERE id=@id",
            new
            {
                id,
                fee,
                now = time.GetUtcNow().UtcDateTime,
            }
        );
        return (204, null);
    }

    public async Task<(CancellationQuote? value, string? error, int status)> Cancellation(
        int id,
        bool canManage,
        bool confirm
    )
    {
        await using var c = db.Open();
        var b = await c.QuerySingleOrDefaultAsync<Booking>(
            "SELECT * FROM bookings WHERE id=@id",
            new { id }
        );
        if (b is null)
            return (null, "not_found", 404);
        if (!canManage)
            return (null, "forbidden", 403);
        if (b.status == "cancelled")
            return (null, "already_cancelled", 409);
        var now = time.GetUtcNow();
        var quote = pricing.QuoteCancellation(b.cost_minor, b.starts_at_utc, now);
        if (confirm)
            await c.ExecuteAsync(
                "UPDATE bookings SET status='cancelled',cancellation_fee_minor=@fee,cancelled_at_utc=@now WHERE id=@id",
                new
                {
                    id,
                    fee = quote.feeMinor,
                    now = now.UtcDateTime,
                }
            );
        return (quote, null, 200);
    }

    private sealed record RoomInfo(
        int id,
        int capacity,
        int hourly_rate_minor,
        string time_zone,
        string opens_at,
        string closes_at
    );

    public async Task<(Booking? value, string? error, int status)> Update(
        int id,
        int userId,
        bool canManage,
        int? managerOfficeId,
        UpdateBookingRequest request
    )
    {
        if (managerOfficeId.HasValue)
        {
            await using var c = db.Open();
            if (
                await c.ExecuteScalarAsync<long>(
                    "SELECT COUNT(*) FROM bookings b JOIN rooms r ON r.id=b.room_id "
                        + "WHERE b.id=@id AND r.office_id=@office",
                    new { id, office = managerOfficeId }
                ) == 0
            )
                return (null, "forbidden", 403);
        }
        return await Update(id, userId, canManage, request);
    }

    public async Task<(int status, string? error)> Cancel(
        int id,
        int userId,
        bool canManage,
        int? managerOfficeId
    )
    {
        if (managerOfficeId.HasValue)
        {
            await using var c = db.Open();
            if (
                await c.ExecuteScalarAsync<long>(
                    "SELECT COUNT(*) FROM bookings b JOIN rooms r ON r.id=b.room_id "
                        + "WHERE b.id=@id AND r.office_id=@office",
                    new { id, office = managerOfficeId }
                ) == 0
            )
                return (403, "forbidden");
        }
        return await Cancel(id, userId, canManage);
    }
}
