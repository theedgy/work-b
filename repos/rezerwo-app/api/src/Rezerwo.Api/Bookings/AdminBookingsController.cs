using System.Globalization;
using System.Text;
using Dapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Rezerwo.Api.Infrastructure;

namespace Rezerwo.Api.Bookings;

[ApiController, Authorize(Roles = "office_manager,admin"), Route("admin/bookings")]
public sealed class AdminBookingsController(Db db) : ControllerBase
{
    [HttpGet("export")]
    public async Task<IActionResult> Export(
        [FromQuery] int officeId,
        [FromQuery] DateOnly from,
        [FromQuery] DateOnly to
    )
    {
        if (
            !User.IsInRole("admin")
            && !(
                int.TryParse(User.FindFirst("office_id")?.Value, out var ownOffice)
                && ownOffice == officeId
            )
        )
            return Forbid();
        await using var c = db.Open();
        var office = await c.QuerySingleOrDefaultAsync<OfficeRow>(
            "SELECT code,time_zone FROM offices WHERE id=@officeId",
            new { officeId }
        );
        if (office is null)
            return Error("office_not_found", 404);
        if (from > to)
            return Error("invalid_range", 422);

        var zone = TimeZoneInfo.FindSystemTimeZoneById(office.time_zone);
        var rows = await c.QueryAsync<ExportRow>(
            "SELECT r.name room,b.title,u.display_name organizer,b.starts_at_utc,b.ends_at_utc "
                + "FROM bookings b JOIN rooms r ON r.id=b.room_id JOIN users u ON u.id=b.organizer_id "
                + "WHERE r.office_id=@officeId AND b.status='confirmed' "
                + "AND unixepoch(b.starts_at_utc) >= @start AND unixepoch(b.starts_at_utc) < @end "
                + "ORDER BY unixepoch(b.starts_at_utc),b.id",
            new
            {
                officeId,
                start = LocalMidnightUtc(from, zone).ToUnixTimeSeconds(),
                end = LocalMidnightUtc(to.AddDays(1), zone).ToUnixTimeSeconds(),
            }
        );

        var csv = new StringBuilder("Sala;Tytuł;Organizator;Początek;Koniec\r\n");
        foreach (var row in rows)
            csv.Append(
                string.Join(
                    ';',
                    Field(row.room),
                    Field(row.title),
                    Field(row.organizer),
                    Local(row.starts_at_utc, zone),
                    Local(row.ends_at_utc, zone)
                )
            ).Append("\r\n");
        // The BOM makes Excel read the file as UTF-8 instead of the system code page.
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray();
        return File(
            bytes,
            "text/csv; charset=utf-8",
            $"rezerwacje-{office.code}-{from:yyyy-MM-dd}-{to:yyyy-MM-dd}.csv"
        );
    }

    private IActionResult Error(string code, int status) =>
        Problem(
            statusCode: status,
            extensions: new Dictionary<string, object?> { { "code", code } }
        );

    private static DateTimeOffset LocalMidnightUtc(DateOnly day, TimeZoneInfo zone) =>
        new(TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(TimeOnly.MinValue), zone), TimeSpan.Zero);

    private static string Local(DateTimeOffset value, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTime(value, zone).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

    private static string Field(string value) =>
        value.IndexOfAny([';', '"', '\r', '\n']) >= 0 ? $"\"{value.Replace("\"", "\"\"")}\"" : value;

    private sealed record OfficeRow(string code, string time_zone);

    private sealed record ExportRow(
        string room,
        string title,
        string organizer,
        DateTimeOffset starts_at_utc,
        DateTimeOffset ends_at_utc
    );
}
