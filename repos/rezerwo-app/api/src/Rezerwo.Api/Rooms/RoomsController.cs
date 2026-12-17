using System.Text.Json;
using Dapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Rezerwo.Api.Infrastructure;
using Rezerwo.Api.Waitlist;
using Rezerwo.Finance.Weeks;

namespace Rezerwo.Api.Rooms;

[ApiController, Route("rooms")]
public class RoomsController(Db db, TimeProvider time) : ControllerBase
{
    [HttpGet]
    public async Task<IEnumerable<Room>> List(
        [FromQuery] int? officeId,
        [FromQuery] string? equipment
    )
    {
        await using var c = db.Open();
        var rows = await c.QueryAsync<RoomRow>(
            "SELECT id,office_id,name,capacity,hourly_rate_minor,equipment,is_active "
                + "FROM rooms WHERE (@officeId IS NULL OR office_id=@officeId) AND is_active=1",
            new { officeId }
        );
        var weeklyCounts = await WeeklyBookingCounts(c, officeId);
        return rows.Select(r => new
            {
                r,
                Equipment = JsonSerializer.Deserialize<string[]>(r.equipment ?? "[]")
                    ?? Array.Empty<string>(),
            })
            .Where(r =>
                equipment is null
                || r.Equipment.Contains(equipment, StringComparer.OrdinalIgnoreCase)
            )
            .Select(r => new Room(
                r.r.id,
                r.r.office_id,
                r.r.name,
                r.r.capacity,
                r.r.hourly_rate_minor,
                r.Equipment.Length > 0 ? r.Equipment : null,
                r.r.is_active != 0,
                weeklyCounts.GetValueOrDefault(r.r.id)
            ));
    }

    private async Task<Dictionary<int, int>> WeeklyBookingCounts(
        Microsoft.Data.Sqlite.SqliteConnection c,
        int? officeId
    )
    {
        var now = time.GetUtcNow();
        var offices = await c.QueryAsync<(long id, string time_zone)>(
            "SELECT id,time_zone FROM offices WHERE (@officeId IS NULL OR id=@officeId)",
            new { officeId }
        );
        var counts = new Dictionary<int, int>();
        foreach (var office in offices)
        {
            var zone = TimeZoneInfo.FindSystemTimeZoneById(office.time_zone);
            var (start, end) = BookingWeek.Current(now, zone);
            // Stored timestamps can use different ISO formats. The week bounds are whole seconds.
            var rows = await c.QueryAsync<(long room_id, long count)>(
                "SELECT b.room_id,COUNT(*) FROM bookings b JOIN rooms r ON r.id=b.room_id "
                    + "WHERE r.office_id=@office AND b.status='confirmed' "
                    + "AND unixepoch(b.starts_at_utc) >= @start AND unixepoch(b.starts_at_utc) < @end "
                    + "GROUP BY b.room_id",
                new
                {
                    office = office.id,
                    start = new DateTimeOffset(start).ToUnixTimeSeconds(),
                    end = new DateTimeOffset(end).ToUnixTimeSeconds(),
                }
            );
            foreach (var row in rows)
                counts[(int)row.room_id] = (int)row.count;
        }
        return counts;
    }

    [HttpGet("{id:int}/availability")]
    public async Task<IActionResult> Availability(int id, [FromQuery] DateOnly date)
    {
        await WaitlistOffers.Refresh(db, time.GetUtcNow());
        await using var c = db.Open();
        var zoneId = await c.ExecuteScalarAsync<string>(
            "SELECT o.time_zone FROM rooms r JOIN offices o ON o.id=r.office_id WHERE r.id=@id",
            new { id }
        );
        if (zoneId is null)
            return new NotFoundResult();
        var zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId);
        var localStart = new DateTimeOffset(
            date.ToDateTime(TimeOnly.MinValue),
            zone.GetUtcOffset(date.ToDateTime(TimeOnly.MinValue))
        ).ToUniversalTime();
        var day = FinanceWeek.LocalDay(localStart, zone);
        var localEnd = FinanceWeek.FollowingMidnightUtc(day, zone);
        var rows = await c.QueryAsync<object>(
            "SELECT starts_at_utc startsAtUtc,ends_at_utc endsAtUtc FROM bookings "
                + "WHERE room_id=@id AND status='confirmed' AND starts_at_utc < @end "
                + "AND ends_at_utc > @start UNION ALL SELECT starts_at_utc,ends_at_utc "
                + "FROM waitlist_entries WHERE room_id=@id AND status='offered' "
                + "AND starts_at_utc < @end AND ends_at_utc > @start ORDER BY startsAtUtc",
            new
            {
                id,
                start = localStart.UtcDateTime,
                end = localEnd.UtcDateTime,
            }
        );
        return Ok(rows);
    }
}

file sealed record RoomRow(
    int id,
    int office_id,
    string name,
    int capacity,
    int hourly_rate_minor,
    string? equipment,
    int is_active
);
