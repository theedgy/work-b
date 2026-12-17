using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Rezerwo.Api.Tests;

[TestFixture]
public sealed class RoomBlocksTests
{
    [Test]
    public async Task Admin_creates_block_and_office_lists_it()
    {
        using var app = new ApiFactory();
        using var admin = Client(app, "9");

        using var created = await Block(admin, 2, "2026-12-02T13:00:00Z", "2026-12-02T17:00:00Z", "Przegląd projektora");
        Assert.That(created.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var body = await created.Content.ReadFromJsonAsync<JsonElement>();
        Assert.That(body.GetProperty("roomId").GetInt32(), Is.EqualTo(2));
        Assert.That(body.GetProperty("reason").GetString(), Is.EqualTo("Przegląd projektora"));
        Assert.That(Instant(body, "startsAtUtc"), Is.EqualTo(Utc("2026-12-02T13:00:00Z")));
        Assert.That(Instant(body, "endsAtUtc"), Is.EqualTo(Utc("2026-12-02T17:00:00Z")));

        var listed = await admin.GetFromJsonAsync<JsonElement[]>("/admin/blocks?officeId=1");
        Assert.That(listed!.Select(b => b.GetProperty("id").GetInt32()), Is.EqualTo(new[] { body.GetProperty("id").GetInt32() }));
        Assert.That(await admin.GetFromJsonAsync<JsonElement[]>("/admin/blocks?officeId=2"), Is.Empty);
    }

    [Test]
    public async Task Office_list_is_ordered_by_start_and_hides_ended_blocks()
    {
        using var app = new ApiFactory();
        using var admin = Client(app, "9");
        (await Block(admin, 7, "2026-12-02T14:00:00Z", "2026-12-02T15:00:00Z")).EnsureSuccessStatusCode();
        (await Block(admin, 8, "2026-12-01T08:00:00Z", "2026-12-01T10:00:00Z")).EnsureSuccessStatusCode();
        (await Block(admin, 9, "2026-12-02T10:00:00Z", "2026-12-02T12:00:00Z")).EnsureSuccessStatusCode();

        var listed = await admin.GetFromJsonAsync<JsonElement[]>("/admin/blocks?officeId=2");
        Assert.That(listed!.Select(b => b.GetProperty("roomId").GetInt32()), Is.EqualTo(new[] { 8, 9, 7 }));

        app.Clock.AdjustTime(DateTimeOffset.Parse("2026-12-02T12:00:00Z"));
        listed = await admin.GetFromJsonAsync<JsonElement[]>("/admin/blocks?officeId=2");
        Assert.That(listed!.Select(b => b.GetProperty("roomId").GetInt32()), Is.EqualTo(new[] { 7 }));
    }

    [Test]
    public async Task Block_can_last_several_days()
    {
        using var app = new ApiFactory();
        using var admin = Client(app, "9");
        using var created = await Block(admin, 3, "2026-12-20T10:00:00Z", "2026-12-22T10:00:00Z");
        Assert.That(created.StatusCode, Is.EqualTo(HttpStatusCode.Created));
    }

    [TestCase("2026-12-02T10:00:00Z", "2026-12-02T11:30:00Z", "booking_conflict")]
    [TestCase("2026-12-02T15:00:00Z", "2026-12-02T15:00:00Z", "invalid_time")]
    [TestCase("2026-12-02T16:00:00Z", "2026-12-02T15:00:00Z", "invalid_time")]
    [TestCase("2026-12-01T07:00:00Z", "2026-12-01T09:00:00Z", "invalid_time")]
    public async Task Block_is_rejected_with_reason(string start, string end, string code)
    {
        using var app = new ApiFactory();
        using var admin = Client(app, "9");
        using var response = await Block(admin, 2, start, end);
        Assert.That(await ErrorCode(response), Is.EqualTo(code));
        Assert.That(
            (int)response.StatusCode,
            Is.EqualTo(code == "booking_conflict" ? 409 : 422)
        );
    }

    [Test]
    public async Task Block_may_start_in_the_past_when_it_ends_later()
    {
        using var app = new ApiFactory();
        using var admin = Client(app, "9");
        using var response = await Block(admin, 5, "2026-12-01T07:00:00Z", "2026-12-01T09:00:01Z");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
    }

    [Test]
    public async Task Cancelled_booking_does_not_prevent_block()
    {
        using var app = new ApiFactory();
        using var employee = Client(app, "1");
        using var booking = await Book(employee, 1, "2026-12-10T10:00:00Z", "2026-12-10T11:00:00Z");
        var id = (await booking.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
        using var admin = Client(app, "9");

        using var conflict = await Block(admin, 1, "2026-12-10T09:00:00Z", "2026-12-10T12:00:00Z");
        Assert.That(await ErrorCode(conflict), Is.EqualTo("booking_conflict"));

        (await employee.DeleteAsync($"/bookings/{id}")).EnsureSuccessStatusCode();
        using var created = await Block(admin, 1, "2026-12-10T09:00:00Z", "2026-12-10T12:00:00Z");
        Assert.That(created.StatusCode, Is.EqualTo(HttpStatusCode.Created));
    }

    [Test]
    public async Task Overlapping_blocks_conflict_but_adjacent_ones_do_not()
    {
        using var app = new ApiFactory();
        using var admin = Client(app, "9");
        (await Block(admin, 3, "2026-12-10T08:00:00Z", "2026-12-10T10:00:00Z")).EnsureSuccessStatusCode();

        using var overlap = await Block(admin, 3, "2026-12-10T09:59:00Z", "2026-12-10T11:00:00Z");
        Assert.That(overlap.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(await ErrorCode(overlap), Is.EqualTo("block_conflict"));

        using var adjacent = await Block(admin, 3, "2026-12-10T10:00:00Z", "2026-12-10T11:00:00Z");
        Assert.That(adjacent.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        using var otherRoom = await Block(admin, 4, "2026-12-10T08:00:00Z", "2026-12-10T10:00:00Z");
        Assert.That(otherRoom.StatusCode, Is.EqualTo(HttpStatusCode.Created));
    }

    [Test]
    public async Task Missing_room_is_not_found()
    {
        using var app = new ApiFactory();
        using var admin = Client(app, "9");
        using var response = await Block(admin, 999, "2026-12-10T08:00:00Z", "2026-12-10T10:00:00Z");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(await ErrorCode(response), Is.EqualTo("room_not_found"));
    }

    [TestCase(null, HttpStatusCode.Unauthorized)]
    [TestCase("1", HttpStatusCode.Forbidden)]
    [TestCase("7", HttpStatusCode.Forbidden)]
    public async Task Only_admin_creates_blocks(string? userId, HttpStatusCode expected)
    {
        using var app = new ApiFactory();
        using var client = Client(app, userId);
        using var response = await Block(client, 2, "2026-12-10T08:00:00Z", "2026-12-10T10:00:00Z");
        Assert.That(response.StatusCode, Is.EqualTo(expected));
    }

    [TestCase(null, 1, HttpStatusCode.Unauthorized)]
    [TestCase("1", 1, HttpStatusCode.Forbidden)]
    [TestCase("7", 1, HttpStatusCode.OK)]
    [TestCase("7", 2, HttpStatusCode.Forbidden)]
    [TestCase("8", 2, HttpStatusCode.OK)]
    [TestCase("9", 2, HttpStatusCode.OK)]
    public async Task Office_list_respects_office_boundaries(string? userId, int officeId, HttpStatusCode expected)
    {
        using var app = new ApiFactory();
        using var client = Client(app, userId);
        using var response = await client.GetAsync($"/admin/blocks?officeId={officeId}");
        Assert.That(response.StatusCode, Is.EqualTo(expected));
    }

    [Test]
    public async Task Admin_removes_block_and_room_can_be_booked_again()
    {
        using var app = new ApiFactory();
        using var admin = Client(app, "9");
        using var created = await Block(admin, 2, "2026-12-02T13:00:00Z", "2026-12-02T17:00:00Z");
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
        using var manager = Client(app, "7");
        Assert.That((await manager.DeleteAsync($"/admin/blocks/{id}")).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));

        Assert.That((await admin.DeleteAsync($"/admin/blocks/{id}")).StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        using var missing = await admin.DeleteAsync($"/admin/blocks/{id}");
        Assert.That(missing.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(await ErrorCode(missing), Is.EqualTo("not_found"));

        using var employee = Client(app, "1");
        using var booking = await Book(employee, 2, "2026-12-02T14:00:00Z", "2026-12-02T15:00:00Z");
        Assert.That(booking.StatusCode, Is.EqualTo(HttpStatusCode.Created));
    }

    [TestCase("2026-12-02T14:00:00Z", "2026-12-02T15:00:00Z", HttpStatusCode.Conflict)]
    [TestCase("2026-12-02T12:00:00Z", "2026-12-02T13:00:00Z", HttpStatusCode.Created)]
    [TestCase("2026-12-02T17:00:00Z", "2026-12-02T18:00:00Z", HttpStatusCode.Created)]
    public async Task New_booking_respects_block(string start, string end, HttpStatusCode expected)
    {
        using var app = new ApiFactory();
        using var admin = Client(app, "9");
        (await Block(admin, 2, "2026-12-02T13:00:00Z", "2026-12-02T17:00:00Z")).EnsureSuccessStatusCode();
        using var employee = Client(app, "1");

        using var response = await Book(employee, 2, start, end);
        Assert.That(response.StatusCode, Is.EqualTo(expected));
        if (expected == HttpStatusCode.Conflict)
            Assert.That(await ErrorCode(response), Is.EqualTo("room_blocked"));
    }

    [Test]
    public async Task Moving_booking_into_block_is_rejected()
    {
        using var app = new ApiFactory();
        using var employee = Client(app, "1");
        using var booking = await Book(employee, 2, "2026-12-02T08:00:00Z", "2026-12-02T09:00:00Z");
        var id = (await booking.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
        using var admin = Client(app, "9");
        (await Block(admin, 2, "2026-12-02T13:00:00Z", "2026-12-02T17:00:00Z")).EnsureSuccessStatusCode();

        using var moved = await employee.PutAsJsonAsync($"/bookings/{id}", new
        {
            startsAtUtc = "2026-12-02T16:30:00Z",
            endsAtUtc = "2026-12-02T17:30:00Z",
        });
        Assert.That(moved.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(await ErrorCode(moved), Is.EqualTo("room_blocked"));
    }

    [Test]
    public async Task Availability_shows_block_time_without_reason()
    {
        using var app = new ApiFactory();
        using var admin = Client(app, "9");
        (await Block(admin, 2, "2026-12-02T13:00:00Z", "2026-12-02T17:00:00Z", "Tajny powód")).EnsureSuccessStatusCode();
        using var employee = Client(app, "1");

        var raw = await employee.GetStringAsync("/rooms/2/availability?date=2026-12-02");
        Assert.That(raw, Does.Not.Contain("Tajny powód"));
        var slots = JsonSerializer.Deserialize<JsonElement[]>(raw)!;
        Assert.That(
            slots.Select(s => (Instant(s, "startsAtUtc"), Instant(s, "endsAtUtc"))),
            Is.EqualTo(new[]
            {
                (Utc("2026-12-02T11:00:00Z"), Utc("2026-12-02T12:00:00Z")),
                (Utc("2026-12-02T13:00:00Z"), Utc("2026-12-02T17:00:00Z")),
            })
        );
    }

    [Test]
    public async Task Availability_clips_multi_day_block_to_office_day()
    {
        using var app = new ApiFactory();
        using var admin = Client(app, "9");
        (await Block(admin, 3, "2026-12-20T10:00:00Z", "2026-12-22T10:00:00Z")).EnsureSuccessStatusCode();

        var slots = await admin.GetFromJsonAsync<JsonElement[]>("/rooms/3/availability?date=2026-12-21");
        Assert.That(
            slots!.Select(s => (Instant(s, "startsAtUtc"), Instant(s, "endsAtUtc"))),
            Is.EqualTo(new[] { (Utc("2026-12-20T23:00:00Z"), Utc("2026-12-21T23:00:00Z")) })
        );
    }

    private static HttpClient Client(ApiFactory app, string? userId)
    {
        var client = app.CreateClient();
        if (userId is not null)
            client.DefaultRequestHeaders.Add("X-User-Id", userId);
        return client;
    }

    private static Task<HttpResponseMessage> Block(
        HttpClient client,
        int roomId,
        string start,
        string end,
        string reason = "Serwis"
    ) =>
        client.PostAsJsonAsync(
            $"/admin/rooms/{roomId}/blocks",
            new { startsAtUtc = start, endsAtUtc = end, reason }
        );

    private static Task<HttpResponseMessage> Book(HttpClient client, int roomId, string start, string end) =>
        client.PostAsJsonAsync("/bookings", new
        {
            roomId,
            title = "Spotkanie",
            attendeesCount = 1,
            startsAtUtc = start,
            endsAtUtc = end,
        });

    private static DateTime Utc(string value) =>
        DateTime.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal);

    private static DateTime Instant(JsonElement element, string property) =>
        DateTime.Parse(
            element.GetProperty(property).GetString()!,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal
        );

    private static async Task<string?> ErrorCode(HttpResponseMessage response)
    {
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return body.TryGetProperty("code", out var code) ? code.GetString() : null;
    }
}
