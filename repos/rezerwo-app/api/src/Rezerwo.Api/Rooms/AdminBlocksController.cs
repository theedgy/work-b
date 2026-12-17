using Dapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Rezerwo.Api.Infrastructure;

namespace Rezerwo.Api.Rooms;

[ApiController, Authorize(Roles = "office_manager,admin"), Route("admin")]
public sealed class AdminBlocksController(Db db, TimeProvider time) : ControllerBase
{
    const string SelectBlock =
        "SELECT id,room_id roomId,starts_at_utc startsAtUtc,ends_at_utc endsAtUtc,reason FROM room_blocks ";

    [HttpPost("rooms/{id:int}/blocks")]
    public async Task<IActionResult> Create(int id, RoomBlockRequest request)
    {
        if (!User.IsInRole("admin"))
            return Error("forbidden", 403);
        await using var c = db.Open();
        if (await c.ExecuteScalarAsync<long>("SELECT COUNT(*) FROM rooms WHERE id=@id", new { id }) == 0)
            return Error("room_not_found", 404);
        if (
            request.endsAtUtc <= request.startsAtUtc
            || request.endsAtUtc <= time.GetUtcNow()
        )
            return Error("invalid_time", 422);
        var range = new
        {
            room = id,
            start = request.startsAtUtc.UtcDateTime,
            end = request.endsAtUtc.UtcDateTime,
        };
        if (
            await c.ExecuteScalarAsync<long>(
                "SELECT COUNT(*) FROM bookings WHERE room_id=@room AND status='confirmed' "
                    + "AND starts_at_utc < @end AND ends_at_utc > @start",
                range
            ) > 0
        )
            return Error("booking_conflict", 409);
        if (
            await c.ExecuteScalarAsync<long>(
                "SELECT COUNT(*) FROM room_blocks WHERE room_id=@room "
                    + "AND starts_at_utc < @end AND ends_at_utc > @start",
                range
            ) > 0
        )
            return Error("block_conflict", 409);
        var blockId = await c.ExecuteScalarAsync<long>(
            "INSERT INTO room_blocks(room_id,starts_at_utc,ends_at_utc,reason) "
                + "VALUES(@room,@start,@end,@reason); SELECT last_insert_rowid()",
            new
            {
                range.room,
                range.start,
                range.end,
                request.reason,
            }
        );
        return StatusCode(
            201,
            await c.QuerySingleAsync<RoomBlock>(SelectBlock + "WHERE id=@blockId", new { blockId })
        );
    }

    [HttpGet("blocks")]
    public async Task<IActionResult> List([FromQuery] int officeId)
    {
        if (
            !User.IsInRole("admin")
            && User.FindFirst("office_id")?.Value != officeId.ToString()
        )
            return Error("forbidden", 403);
        await using var c = db.Open();
        return Ok(
            await c.QueryAsync<RoomBlock>(
                SelectBlock
                    + "WHERE room_id IN (SELECT id FROM rooms WHERE office_id=@officeId) "
                    + "AND ends_at_utc > @now ORDER BY starts_at_utc",
                new { officeId, now = time.GetUtcNow().UtcDateTime }
            )
        );
    }

    [HttpDelete("blocks/{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        if (!User.IsInRole("admin"))
            return Error("forbidden", 403);
        await using var c = db.Open();
        return await c.ExecuteAsync("DELETE FROM room_blocks WHERE id=@id", new { id }) == 0
            ? Error("not_found", 404)
            : NoContent();
    }

    IActionResult Error(string code, int status) =>
        Problem(
            statusCode: status,
            extensions: new Dictionary<string, object?> { { "code", code } }
        );
}
