using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using NUnit.Framework;

namespace Rezerwo.Api.Tests;

[TestFixture]
public sealed class CancellationTests
{
    private const int Odra = 2;
    private const int Warta = 3;

    [Test]
    public async Task Quote_returns_half_refund_and_changes_nothing()
    {
        using var app = new ApiFactory();
        using var client = Client(app, "1");
        var id = await CreateBooking(client, Odra, "2026-12-02T10:00:00Z");

        var response = await client.GetAsync($"/bookings/{id}/cancellation");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(
            await response.Content.ReadFromJsonAsync<QuoteResponse>(),
            Is.EqualTo(new QuoteResponse(50, 4000, 4000))
        );
        var booking = await client.GetFromJsonAsync<BookingResponse>($"/bookings/{id}");
        Assert.That(booking!.status, Is.EqualTo("confirmed"));
        Assert.That(booking.cancellation_fee_minor, Is.Zero);
    }

    [Test]
    public async Task Cancel_with_full_refund_frees_the_slot()
    {
        using var app = new ApiFactory();
        using var client = Client(app, "1");
        var id = await CreateBooking(client, Warta, "2026-12-05T08:00:00Z");

        var response = await client.PostAsync($"/bookings/{id}/cancel", null);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(
            await response.Content.ReadFromJsonAsync<QuoteResponse>(),
            Is.EqualTo(new QuoteResponse(100, 6000, 0))
        );
        var booking = await client.GetFromJsonAsync<BookingResponse>($"/bookings/{id}");
        Assert.That(booking!.status, Is.EqualTo("cancelled"));
        Assert.That(booking.cancellation_fee_minor, Is.Zero);
        Assert.That(booking.cancelled_at_utc, Is.EqualTo(app.Clock.GetUtcNow()));
        var rebook = await client.PostAsJsonAsync("/bookings", NewBooking(Warta, "2026-12-05T08:00:00Z"));
        Assert.That(rebook.StatusCode, Is.EqualTo(HttpStatusCode.Created));
    }

    [Test]
    public async Task Cancel_less_than_a_day_ahead_keeps_the_full_fee()
    {
        using var app = new ApiFactory();
        using var client = Client(app, "1");
        var id = await CreateBooking(client, Odra, "2026-12-01T12:00:00Z");

        var response = await client.PostAsync($"/bookings/{id}/cancel", null);

        Assert.That(
            await response.Content.ReadFromJsonAsync<QuoteResponse>(),
            Is.EqualTo(new QuoteResponse(0, 0, 8000))
        );
        var booking = await client.GetFromJsonAsync<BookingResponse>($"/bookings/{id}");
        Assert.That(booking!.cancellation_fee_minor, Is.EqualTo(8000));
    }

    [Test]
    public async Task Quote_follows_the_clock()
    {
        using var app = new ApiFactory();
        using var client = Client(app, "1");
        var id = await CreateBooking(client, Odra, "2026-12-03T09:00:00Z");

        var full = await client.GetFromJsonAsync<QuoteResponse>($"/bookings/{id}/cancellation");
        app.Clock.Advance(TimeSpan.FromSeconds(1));
        var half = await client.GetFromJsonAsync<QuoteResponse>($"/bookings/{id}/cancellation");

        Assert.That(full!.refundPercent, Is.EqualTo(100));
        Assert.That(half!.refundPercent, Is.EqualTo(50));
    }

    [TestCase("get")]
    [TestCase("post")]
    public async Task Already_cancelled_booking_returns_conflict(string method)
    {
        using var app = new ApiFactory();
        using var client = Client(app, "1");
        var id = await CreateBooking(client, Odra, "2026-12-02T10:00:00Z");
        (await client.PostAsync($"/bookings/{id}/cancel", null)).EnsureSuccessStatusCode();

        var response = await Send(client, method, id);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(await Code(response), Is.EqualTo("already_cancelled"));
    }

    [TestCase("get")]
    [TestCase("post")]
    public async Task Missing_booking_returns_not_found(string method)
    {
        using var app = new ApiFactory();
        using var client = Client(app, "1");

        var response = await Send(client, method, 999999);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(await Code(response), Is.EqualTo("not_found"));
    }

    [TestCase("get")]
    [TestCase("post")]
    public async Task Missing_user_returns_unauthorized(string method)
    {
        using var app = new ApiFactory();
        using var owner = Client(app, "1");
        var id = await CreateBooking(owner, Odra, "2026-12-02T10:00:00Z");
        using var anonymous = app.CreateClient();

        var response = await Send(anonymous, method, id);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [TestCase("get", "1", HttpStatusCode.OK)]
    [TestCase("get", "2", HttpStatusCode.Forbidden)]
    [TestCase("get", "7", HttpStatusCode.OK)]
    [TestCase("get", "8", HttpStatusCode.Forbidden)]
    [TestCase("get", "9", HttpStatusCode.OK)]
    [TestCase("post", "2", HttpStatusCode.Forbidden)]
    [TestCase("post", "8", HttpStatusCode.Forbidden)]
    [TestCase("post", "7", HttpStatusCode.OK)]
    [TestCase("post", "9", HttpStatusCode.OK)]
    public async Task Only_users_who_can_cancel_see_the_refund(
        string method,
        string userId,
        HttpStatusCode expected
    )
    {
        using var app = new ApiFactory();
        using var owner = Client(app, "1");
        var id = await CreateBooking(owner, Odra, "2026-12-02T10:00:00Z");
        using var client = Client(app, userId);

        var response = await Send(client, method, id);

        Assert.That(response.StatusCode, Is.EqualTo(expected));
        if (expected == HttpStatusCode.Forbidden)
        {
            Assert.That(await Code(response), Is.EqualTo("forbidden"));
            var booking = await owner.GetFromJsonAsync<BookingResponse>($"/bookings/{id}");
            Assert.That(booking!.status, Is.EqualTo("confirmed"));
        }
    }

    [Test]
    public async Task Delete_applies_the_same_refund_rules()
    {
        using var app = new ApiFactory();
        using var client = Client(app, "1");
        var id = await CreateBooking(client, Odra, "2026-12-02T10:00:00Z");

        var response = await client.DeleteAsync($"/bookings/{id}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        var booking = await client.GetFromJsonAsync<BookingResponse>($"/bookings/{id}");
        Assert.That(booking!.cancellation_fee_minor, Is.EqualTo(4000));
    }

    private static HttpClient Client(ApiFactory app, string userId)
    {
        var client = app.CreateClient();
        client.DefaultRequestHeaders.Add("X-User-Id", userId);
        return client;
    }

    private static object NewBooking(int roomId, string startsAtUtc)
    {
        var start = DateTimeOffset.Parse(startsAtUtc);
        return new
        {
            roomId,
            title = "Rezerwacja do anulowania",
            attendeesCount = 1,
            startsAtUtc = start,
            endsAtUtc = start.AddHours(1),
        };
    }

    private static async Task<int> CreateBooking(HttpClient client, int roomId, string startsAtUtc)
    {
        var response = await client.PostAsJsonAsync("/bookings", NewBooking(roomId, startsAtUtc));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<BookingResponse>())!.id;
    }

    private static Task<HttpResponseMessage> Send(HttpClient client, string method, int id) =>
        method == "get"
            ? client.GetAsync($"/bookings/{id}/cancellation")
            : client.PostAsync($"/bookings/{id}/cancel", null);

    private static async Task<string?> Code(HttpResponseMessage response)
    {
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("code").GetString();
    }

    private sealed record QuoteResponse(int refundPercent, int refundMinor, int feeMinor);

    private sealed record BookingResponse(
        int id,
        string status,
        int cancellation_fee_minor,
        DateTimeOffset? cancelled_at_utc
    );
}
