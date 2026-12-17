using Dapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Rezerwo.Api.Access;
using Rezerwo.Api.Infrastructure;

namespace Rezerwo.Api.Bookings;

[ApiController, Authorize, Route("bookings")]
public class BookingsController(Db db, BookingService service, AccessService access)
    : ControllerBase
{
    int UserId() =>
        int.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value);

    bool Admin() => User.IsInRole("admin");

    bool Manager() => User.IsInRole("office_manager");

    int? ManagerOffice() => Manager() ? int.Parse(User.FindFirst("office_id")!.Value) : null;

    IActionResult Error(string? code, int status) =>
        Problem(
            statusCode: status,
            extensions: new Dictionary<string, object?> { { "code", code } }
        );

    [HttpPost]
    public async Task<IActionResult> Create(CreateBookingRequest request)
    {
        var x = await service.Create(UserId(), request);
        return x.value is not null ? StatusCode(201, x.value) : Error(x.error, x.status);
    }

    [HttpGet]
    public async Task<IEnumerable<object>> List([FromQuery] bool mine = false)
    {
        await using var c = db.Open();
        var rows = (
            await c.QueryAsync<Booking>(
                mine
                    ? "SELECT * FROM bookings WHERE organizer_id=@u ORDER BY starts_at_utc"
                    : "SELECT * FROM bookings ORDER BY starts_at_utc",
                new { u = UserId() }
            )
        ).ToArray();
        if (mine || Admin())
            return rows;
        var office = ManagerOffice();
        var result = new List<object>();
        foreach (var b in rows)
        {
            var owns = b.organizer_id == UserId();
            var inOffice =
                office.HasValue
                && await c.ExecuteScalarAsync<long>(
                    "SELECT COUNT(*) FROM bookings b JOIN rooms r ON r.id=b.room_id "
                        + "WHERE b.id=@id AND r.office_id=@office",
                    new { id = b.id, office }
                ) > 0;
            if (owns || (Manager() && inOffice))
                result.Add(b);
            else
                result.Add(
                    new
                    {
                        id = b.id,
                        room_id = b.room_id,
                        starts_at_utc = b.starts_at_utc,
                        ends_at_utc = b.ends_at_utc,
                        status = b.status,
                    }
                );
        }
        return result;
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id)
    {
        await using var c = db.Open();
        var b = await c.QuerySingleOrDefaultAsync<Booking>(
            "SELECT * FROM bookings WHERE id=@id",
            new { id }
        );
        if (b is null)
            return NotFound();
        return Ok(b);
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, UpdateBookingRequest request)
    {
        var x = await service.Update(
            id,
            UserId(),
            Admin() || Manager(),
            Admin() ? null : ManagerOffice(),
            request
        );
        return x.value is not null ? Ok(x.value) : Error(x.error, x.status);
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var x = await service.Cancel(
            id,
            UserId(),
            Admin() || Manager(),
            Admin() ? null : ManagerOffice()
        );
        return x.status == 204 ? NoContent() : Error(x.error, x.status);
    }

    [HttpGet("{id:int}/cancellation")]
    public async Task<IActionResult> Cancellation(int id)
    {
        var x = await service.Cancellation(id, await CanManage(id), confirm: false);
        return x.value is not null ? Ok(x.value) : Error(x.error, x.status);
    }

    [HttpPost("{id:int}/cancel")]
    public async Task<IActionResult> CancelWithRefund(int id)
    {
        var x = await service.Cancellation(id, await CanManage(id), confirm: true);
        return x.value is not null ? Ok(x.value) : Error(x.error, x.status);
    }

    Task<bool> CanManage(int id) =>
        access.CanManageBooking(
            id,
            UserId(),
            User.FindFirst(System.Security.Claims.ClaimTypes.Role)!.Value,
            int.Parse(User.FindFirst("office_id")!.Value)
        );
}
