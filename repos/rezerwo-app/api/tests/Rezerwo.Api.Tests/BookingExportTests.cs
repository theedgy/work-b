using System.Net;
using System.Text;
using System.Text.Json;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using Rezerwo.Api.Infrastructure;

namespace Rezerwo.Api.Tests;

[TestFixture]
public sealed class BookingExportTests
{
    private const string Header = "Sala;Tytuł;Organizator;Początek;Koniec";
    private const string WarsawWeek = "/admin/bookings/export?officeId=1&from=2026-12-14&to=2026-12-20";

    [Test]
    public async Task Manager_gets_confirmed_office_bookings_from_the_local_days_in_start_order()
    {
        using var app = new ApiFactory();
        using var client = Client(app, "7");
        await ReplaceBookings(
            app,
            // Warsaw days 2026-12-14..2026-12-20: 2026-12-13T23:00Z .. 2026-12-20T23:00Z.
            Booking(2, 2, "Ostatni dzień", "2026-12-20T22:30:00Z", "2026-12-20T23:30:00Z"),
            Booking(1, 1, "Pierwszy dzień", "2026-12-13T23:00:00Z", "2026-12-14T00:00:00Z"),
            Booking(1, 1, "Przed zakresem", "2026-12-13T22:59:00Z", "2026-12-13T23:30:00Z"),
            Booking(1, 1, "Po zakresie", "2026-12-20T23:00:00Z", "2026-12-20T23:30:00Z"),
            Booking(3, 4, "Anulowana", "2026-12-15T09:00:00Z", "2026-12-15T10:00:00Z", "cancelled"),
            Booking(7, 3, "Lizbona", "2026-12-15T09:00:00Z", "2026-12-15T10:00:00Z")
        );

        using var response = await client.GetAsync(WarsawWeek);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(response.Content.Headers.ContentType!.MediaType, Is.EqualTo("text/csv"));
        Assert.That(
            response.Content.Headers.ContentDisposition!.FileName?.Trim('"'),
            Is.EqualTo("rezerwacje-WAW-2026-12-14-2026-12-20.csv")
        );
        var bytes = await response.Content.ReadAsByteArrayAsync();
        Assert.That(bytes.Take(3), Is.EqualTo(Encoding.UTF8.GetPreamble()));
        Assert.That(
            Lines(bytes),
            Is.EqualTo(
                new[]
                {
                    Header,
                    "Wisła;Pierwszy dzień;Anna Kowalska;2026-12-14 00:00;2026-12-14 01:00",
                    "Odra;Ostatni dzień;Piotr Nowak;2026-12-20 23:30;2026-12-21 00:30",
                }
            )
        );
    }

    [Test]
    public async Task Range_without_bookings_returns_only_the_header()
    {
        using var app = new ApiFactory();
        using var client = Client(app, "9");
        await ReplaceBookings(app, Booking(1, 1, "Warszawa", "2026-12-15T09:00:00Z", "2026-12-15T10:00:00Z"));

        using var response = await client.GetAsync(
            "/admin/bookings/export?officeId=2&from=2026-12-14&to=2026-12-20"
        );

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(
            response.Content.Headers.ContentDisposition!.FileName?.Trim('"'),
            Is.EqualTo("rezerwacje-LIS-2026-12-14-2026-12-20.csv")
        );
        Assert.That(Lines(await response.Content.ReadAsByteArrayAsync()), Is.EqualTo(new[] { Header }));
    }

    [Test]
    public async Task Fields_with_separator_or_quotes_are_quoted()
    {
        using var app = new ApiFactory();
        using var client = Client(app, "7");
        await ReplaceBookings(
            app,
            Booking(1, 1, "Plan; \"Q1\"", "2026-12-15T09:00:00Z", "2026-12-15T10:00:00Z")
        );

        using var response = await client.GetAsync(WarsawWeek);

        Assert.That(
            Lines(await response.Content.ReadAsByteArrayAsync())[1],
            Is.EqualTo("Wisła;\"Plan; \"\"Q1\"\"\";Anna Kowalska;2026-12-15 10:00;2026-12-15 11:00")
        );
    }

    [TestCase(null, 1, HttpStatusCode.Unauthorized)]
    [TestCase("1", 1, HttpStatusCode.Forbidden)]
    [TestCase("7", 2, HttpStatusCode.Forbidden)]
    [TestCase("8", 1, HttpStatusCode.Forbidden)]
    [TestCase("7", 1, HttpStatusCode.OK)]
    [TestCase("8", 2, HttpStatusCode.OK)]
    [TestCase("9", 2, HttpStatusCode.OK)]
    public async Task Export_respects_office_access(string? userId, int officeId, HttpStatusCode expected)
    {
        using var app = new ApiFactory();
        using var client = Client(app, userId);

        using var response = await client.GetAsync(
            $"/admin/bookings/export?officeId={officeId}&from=2026-12-14&to=2026-12-20"
        );

        Assert.That(response.StatusCode, Is.EqualTo(expected));
    }

    [TestCase("/admin/bookings/export?officeId=99&from=2026-12-14&to=2026-12-20", HttpStatusCode.NotFound, "office_not_found")]
    [TestCase("/admin/bookings/export?officeId=1&from=2026-12-21&to=2026-12-20", HttpStatusCode.UnprocessableEntity, "invalid_range")]
    public async Task Errors_are_problem_details_with_a_domain_code(string path, HttpStatusCode status, string code)
    {
        using var app = new ApiFactory();
        using var client = Client(app, "9");

        using var response = await client.GetAsync(path);

        Assert.That(response.StatusCode, Is.EqualTo(status));
        Assert.That(response.Content.Headers.ContentType!.MediaType, Is.EqualTo("application/problem+json"));
        var problem = JsonSerializer.Deserialize<JsonElement>(await response.Content.ReadAsStringAsync());
        Assert.That(problem.GetProperty("code").GetString(), Is.EqualTo(code));
    }

    [Test]
    public async Task Single_day_range_is_valid()
    {
        using var app = new ApiFactory();
        using var client = Client(app, "7");
        await ReplaceBookings(app, Booking(1, 1, "Jeden dzień", "2026-12-15T09:00:00Z", "2026-12-15T10:00:00Z"));

        using var response = await client.GetAsync(
            "/admin/bookings/export?officeId=1&from=2026-12-15&to=2026-12-15"
        );

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(Lines(await response.Content.ReadAsByteArrayAsync()), Has.Length.EqualTo(2));
    }

    private static HttpClient Client(ApiFactory app, string? userId)
    {
        var client = app.CreateClient();
        if (userId is not null)
            client.DefaultRequestHeaders.Add("X-User-Id", userId);
        return client;
    }

    private static string[] Lines(byte[] bytes)
    {
        var text = new UTF8Encoding(false).GetString(bytes, 3, bytes.Length - 3);
        Assert.That(text, Does.EndWith("\r\n"));
        return text[..^2].Split("\r\n");
    }

    private static object Booking(
        int room,
        int organizer,
        string title,
        string startsAtUtc,
        string endsAtUtc,
        string status = "confirmed"
    ) =>
        new
        {
            room,
            organizer,
            title,
            start = DateTimeOffset.Parse(startsAtUtc).UtcDateTime,
            end = DateTimeOffset.Parse(endsAtUtc).UtcDateTime,
            status,
        };

    private static async Task ReplaceBookings(ApiFactory app, params object[] bookings)
    {
        await using var c = app.Services.GetRequiredService<Db>().Open();
        await c.ExecuteAsync("DELETE FROM bookings");
        await c.ExecuteAsync(
            "INSERT INTO bookings(room_id,organizer_id,cost_center_id,title,attendees_count,"
                + "starts_at_utc,ends_at_utc,status,cost_minor,created_at_utc) "
                + "VALUES(@room,@organizer,1,@title,1,@start,@end,@status,0,@start)",
            bookings
        );
    }
}
