using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Rezerwo.Api.Bookings;

namespace Rezerwo.Api.Waitlist;

[ApiController, Authorize, Route("waitlist")]
public class WaitlistController(WaitlistService service) : ControllerBase
{
    int UserId() =>
        int.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value);

    IActionResult Error(string? code, int status) =>
        Problem(
            statusCode: status,
            extensions: new Dictionary<string, object?> { { "code", code } }
        );

    [HttpPost]
    public async Task<IActionResult> Join(CreateBookingRequest request)
    {
        var x = await service.Join(UserId(), request);
        return x.value is not null ? StatusCode(201, x.value) : Error(x.error, x.status);
    }

    [HttpGet]
    public Task<IEnumerable<WaitlistEntryResponse>> List() => service.List(UserId());

    [HttpPost("{id:int}/accept")]
    public async Task<IActionResult> Accept(int id)
    {
        var x = await service.Accept(id, UserId());
        return x.value is not null ? StatusCode(201, x.value) : Error(x.error, x.status);
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Leave(int id)
    {
        var x = await service.Leave(id, UserId());
        return x.status == 204 ? NoContent() : Error(x.error, x.status);
    }
}
