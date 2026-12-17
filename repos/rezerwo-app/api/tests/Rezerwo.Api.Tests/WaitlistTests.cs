using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Rezerwo.Api.Tests;

[TestFixture]
public sealed class WaitlistTests
{
    private static readonly DateTimeOffset Start = DateTimeOffset.Parse("2026-12-10T10:00:00Z");
    private static readonly DateTimeOffset End = Start.AddHours(1);
    private const int Odra = 2;

    [Test]
    public async Task Busy_slot_join_returns_waiting_entry_with_position_one()
    {
        using var app = new ApiFactory();
        using var client = app.CreateClient();
        await Book(client, "2", Start, End);

        var response = await Join(client, "1", Start, End);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var entry = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.That(entry.GetProperty("roomId").GetInt32(), Is.EqualTo(Odra));
        Assert.That(entry.GetProperty("title").GetString(), Is.EqualTo("Przegląd"));
        Assert.That(entry.GetProperty("attendeesCount").GetInt32(), Is.EqualTo(4));
        Assert.That(entry.GetProperty("startsAtUtc").GetDateTimeOffset(), Is.EqualTo(Start));
        Assert.That(entry.GetProperty("endsAtUtc").GetDateTimeOffset(), Is.EqualTo(End));
        Assert.That(entry.GetProperty("status").GetString(), Is.EqualTo("waiting"));
        Assert.That(entry.GetProperty("position").GetInt32(), Is.EqualTo(1));
        Assert.That(entry.GetProperty("offerExpiresAtUtc").ValueKind, Is.EqualTo(JsonValueKind.Null));
        Assert.That(await List(client, "1"), Has.Length.EqualTo(1));
        Assert.That(await List(client, "2"), Is.Empty);
    }

    [Test]
    public async Task Free_slot_join_is_slot_available()
    {
        using var app = new ApiFactory();
        using var client = app.CreateClient();

        var response = await Join(client, "1", Start, End);

        await AssertError(response, HttpStatusCode.Conflict, "slot_available");
    }

    [Test]
    public async Task Second_join_for_the_same_slot_is_already_waiting()
    {
        using var app = new ApiFactory();
        using var client = app.CreateClient();
        await Book(client, "2", Start, End);
        (await Join(client, "1", Start, End)).EnsureSuccessStatusCode();

        var response = await Join(client, "1", Start, End);

        await AssertError(response, HttpStatusCode.Conflict, "already_waiting");
    }

    [Test]
    public async Task Join_uses_booking_rules()
    {
        using var app = new ApiFactory();
        using var client = app.CreateClient();
        await Book(client, "2", Start, End);

        var response = await Join(client, "1", Start, End, attendees: 9);

        await AssertError(response, HttpStatusCode.UnprocessableEntity, "capacity_exceeded");
    }

    [Test]
    public async Task Request_without_user_is_unauthorized()
    {
        using var app = new ApiFactory();
        using var client = app.CreateClient();

        var response = await client.GetAsync("/waitlist");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task Other_person_entry_is_forbidden_and_unknown_entry_is_not_found()
    {
        using var app = new ApiFactory();
        using var client = app.CreateClient();
        await Book(client, "2", Start, End);
        var id = await JoinId(client, "1", Start, End);

        await AssertError(await Send(client, "2", HttpMethod.Delete, $"/waitlist/{id}"), HttpStatusCode.Forbidden, "forbidden");
        await AssertError(await Send(client, "2", HttpMethod.Post, $"/waitlist/{id}/accept"), HttpStatusCode.Forbidden, "forbidden");
        await AssertError(await Send(client, "1", HttpMethod.Delete, "/waitlist/999"), HttpStatusCode.NotFound, "not_found");
    }

    [Test]
    public async Task Queue_position_follows_join_order_and_cancellation_offers_the_first_person()
    {
        using var app = new ApiFactory();
        using var client = app.CreateClient();
        var booking = await Book(client, "2", Start, End);
        await JoinId(client, "4", Start, End);
        await JoinId(client, "1", Start, End);
        Assert.That((await List(client, "1"))[0].GetProperty("position").GetInt32(), Is.EqualTo(2));

        (await Send(client, "2", HttpMethod.Delete, $"/bookings/{booking}")).EnsureSuccessStatusCode();

        var first = (await List(client, "4"))[0];
        Assert.That(first.GetProperty("status").GetString(), Is.EqualTo("offered"));
        Assert.That(first.GetProperty("position").GetInt32(), Is.EqualTo(1));
        Assert.That(first.GetProperty("offerExpiresAtUtc").GetDateTimeOffset(), Is.EqualTo(app.Clock.GetUtcNow().AddMinutes(30)));
        var second = (await List(client, "1"))[0];
        Assert.That(second.GetProperty("status").GetString(), Is.EqualTo("waiting"));
        Assert.That(second.GetProperty("position").GetInt32(), Is.EqualTo(2));
    }

    [Test]
    public async Task Offered_slot_is_busy_for_others()
    {
        using var app = new ApiFactory();
        using var client = app.CreateClient();
        var booking = await Book(client, "2", Start, End);
        await JoinId(client, "1", Start, End);
        (await Send(client, "2", HttpMethod.Delete, $"/bookings/{booking}")).EnsureSuccessStatusCode();

        var conflict = await Send(client, "5", HttpMethod.Post, "/bookings", Body(Start.AddMinutes(30), End.AddMinutes(30)));
        var availability = await client.GetFromJsonAsync<JsonElement[]>($"/rooms/{Odra}/availability?date=2026-12-10");

        await AssertError(conflict, HttpStatusCode.Conflict, "booking_conflict");
        Assert.That(availability!.Select(a => DateTimeOffset.Parse(a.GetProperty("startsAtUtc").GetString()!, null, System.Globalization.DateTimeStyles.AssumeUniversal)), Does.Contain(Start));
    }

    [Test]
    public async Task Rescheduled_booking_frees_the_slot_for_an_offer()
    {
        using var app = new ApiFactory();
        using var client = app.CreateClient();
        var booking = await Book(client, "2", Start, End);
        await JoinId(client, "1", Start, End);

        var update = await Send(client, "2", HttpMethod.Put, $"/bookings/{booking}", new { startsAtUtc = Start.AddHours(3), endsAtUtc = End.AddHours(3) });

        update.EnsureSuccessStatusCode();
        Assert.That((await List(client, "1"))[0].GetProperty("status").GetString(), Is.EqualTo("offered"));
    }

    [Test]
    public async Task Accepted_offer_becomes_one_booking()
    {
        using var app = new ApiFactory();
        using var client = app.CreateClient();
        var booking = await Book(client, "2", Start, End);
        var id = await JoinId(client, "1", Start, End);
        (await Send(client, "2", HttpMethod.Delete, $"/bookings/{booking}")).EnsureSuccessStatusCode();

        var accepted = await Send(client, "1", HttpMethod.Post, $"/waitlist/{id}/accept");
        var again = await Send(client, "1", HttpMethod.Post, $"/waitlist/{id}/accept");

        Assert.That(accepted.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var created = await accepted.Content.ReadFromJsonAsync<JsonElement>();
        Assert.That(created.GetProperty("organizer_id").GetInt32(), Is.EqualTo(1));
        Assert.That(created.GetProperty("room_id").GetInt32(), Is.EqualTo(Odra));
        Assert.That(created.GetProperty("status").GetString(), Is.EqualTo("confirmed"));
        Assert.That(created.GetProperty("cost_minor").GetInt32(), Is.EqualTo(8000));
        await AssertError(again, HttpStatusCode.Conflict, "no_offer");
        Assert.That(await List(client, "1"), Is.Empty);
        var mine = await (await Send(client, "1", HttpMethod.Get, "/bookings?mine=true")).Content.ReadFromJsonAsync<JsonElement[]>();
        Assert.That(mine!.Count(b => b.GetProperty("starts_at_utc").GetDateTimeOffset() == Start && b.GetProperty("status").GetString() == "confirmed"), Is.EqualTo(1));
    }

    [Test]
    public async Task Waiting_entry_has_no_offer_to_accept()
    {
        using var app = new ApiFactory();
        using var client = app.CreateClient();
        await Book(client, "2", Start, End);
        var id = await JoinId(client, "1", Start, End);

        await AssertError(await Send(client, "1", HttpMethod.Post, $"/waitlist/{id}/accept"), HttpStatusCode.Conflict, "no_offer");
    }

    [Test]
    public async Task Declined_offer_moves_to_the_next_person()
    {
        using var app = new ApiFactory();
        using var client = app.CreateClient();
        var booking = await Book(client, "2", Start, End);
        var first = await JoinId(client, "4", Start, End);
        await JoinId(client, "1", Start, End);
        (await Send(client, "2", HttpMethod.Delete, $"/bookings/{booking}")).EnsureSuccessStatusCode();
        app.Clock.Advance(TimeSpan.FromMinutes(10));

        var declined = await Send(client, "4", HttpMethod.Delete, $"/waitlist/{first}");

        Assert.That(declined.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        Assert.That(await List(client, "4"), Is.Empty);
        var next = (await List(client, "1"))[0];
        Assert.That(next.GetProperty("status").GetString(), Is.EqualTo("offered"));
        Assert.That(next.GetProperty("position").GetInt32(), Is.EqualTo(1));
        Assert.That(next.GetProperty("offerExpiresAtUtc").GetDateTimeOffset(), Is.EqualTo(app.Clock.GetUtcNow().AddMinutes(30)));
    }

    [Test]
    public async Task Expired_offer_moves_to_the_next_person()
    {
        using var app = new ApiFactory();
        using var client = app.CreateClient();
        var booking = await Book(client, "2", Start, End);
        var first = await JoinId(client, "4", Start, End);
        await JoinId(client, "1", Start, End);
        (await Send(client, "2", HttpMethod.Delete, $"/bookings/{booking}")).EnsureSuccessStatusCode();

        app.Clock.Advance(TimeSpan.FromMinutes(30));

        await AssertError(await Send(client, "4", HttpMethod.Post, $"/waitlist/{first}/accept"), HttpStatusCode.Conflict, "offer_expired");
        Assert.That(await List(client, "4"), Is.Empty);
        var next = (await List(client, "1"))[0];
        Assert.That(next.GetProperty("status").GetString(), Is.EqualTo("offered"));
        Assert.That(next.GetProperty("offerExpiresAtUtc").GetDateTimeOffset(), Is.EqualTo(app.Clock.GetUtcNow().AddMinutes(30)));
    }

    [Test]
    public async Task Partially_freed_slot_gives_no_offer()
    {
        using var app = new ApiFactory();
        using var client = app.CreateClient();
        var booking = await Book(client, "2", Start, End);
        await Book(client, "3", End, End.AddHours(1));
        await JoinId(client, "1", Start, End.AddHours(1));

        (await Send(client, "2", HttpMethod.Delete, $"/bookings/{booking}")).EnsureSuccessStatusCode();

        Assert.That((await List(client, "1"))[0].GetProperty("status").GetString(), Is.EqualTo("waiting"));
    }

    [Test]
    public async Task Offer_ends_30_minutes_before_the_meeting()
    {
        using var app = new ApiFactory();
        using var client = app.CreateClient();
        var soon = app.Clock.GetUtcNow().AddMinutes(45);
        var booking = await Book(client, "2", soon, soon.AddHours(1));
        await JoinId(client, "1", soon, soon.AddHours(1));

        (await Send(client, "2", HttpMethod.Delete, $"/bookings/{booking}")).EnsureSuccessStatusCode();

        var entry = (await List(client, "1"))[0];
        Assert.That(entry.GetProperty("offerExpiresAtUtc").GetDateTimeOffset(), Is.EqualTo(soon.AddMinutes(-30)));
    }

    [Test]
    public async Task Entry_less_than_30_minutes_before_start_disappears()
    {
        using var app = new ApiFactory();
        using var client = app.CreateClient();
        var soon = app.Clock.GetUtcNow().AddMinutes(45);
        await Book(client, "2", soon, soon.AddHours(1));
        await JoinId(client, "1", soon, soon.AddHours(1));

        app.Clock.Advance(TimeSpan.FromMinutes(16));

        Assert.That(await List(client, "1"), Is.Empty);
    }

    private static object Body(DateTimeOffset start, DateTimeOffset end, int attendees = 4) => new
    {
        roomId = Odra,
        title = "Przegląd",
        attendeesCount = attendees,
        startsAtUtc = start,
        endsAtUtc = end,
    };

    private static async Task<HttpResponseMessage> Send(HttpClient client, string user, HttpMethod method, string path, object? body = null)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Add("X-User-Id", user);
        if (body is not null)
            request.Content = JsonContent.Create(body);
        return await client.SendAsync(request);
    }

    private static async Task<int> Book(HttpClient client, string user, DateTimeOffset start, DateTimeOffset end)
    {
        var response = await Send(client, user, HttpMethod.Post, "/bookings", Body(start, end));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
    }

    private static Task<HttpResponseMessage> Join(HttpClient client, string user, DateTimeOffset start, DateTimeOffset end, int attendees = 4) =>
        Send(client, user, HttpMethod.Post, "/waitlist", Body(start, end, attendees));

    private static async Task<int> JoinId(HttpClient client, string user, DateTimeOffset start, DateTimeOffset end)
    {
        var response = await Join(client, user, start, end);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
    }

    private static async Task<JsonElement[]> List(HttpClient client, string user) =>
        (await (await Send(client, user, HttpMethod.Get, "/waitlist")).Content.ReadFromJsonAsync<JsonElement[]>())!;

    private static async Task AssertError(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.That(response.StatusCode, Is.EqualTo(status));
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.That(body.GetProperty("code").GetString(), Is.EqualTo(code));
    }
}
