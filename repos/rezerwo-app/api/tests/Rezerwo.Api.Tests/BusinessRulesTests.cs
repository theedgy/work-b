using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;
using Rezerwo.Api.Pricing;

namespace Rezerwo.Api.Tests;

[TestFixture]
public sealed class BusinessRulesTests
{
    [Test]
    public void Cost_is_charged_for_complete_half_hour_buckets() =>
        Assert.That(
            new PricingService().Calculate(
                12000,
                DateTimeOffset.Parse("2030-01-01T10:00:00Z"),
                DateTimeOffset.Parse("2030-01-01T11:00:00Z")
            ),
            Is.EqualTo(12000)
        );

    [TestCase(72 * 60, 100, 1000, 0)]
    [TestCase(48 * 60, 100, 1000, 0)]
    [TestCase(48 * 60 - 1, 50, 500, 500)]
    [TestCase(24 * 60, 50, 500, 500)]
    [TestCase(24 * 60 - 1, 0, 0, 1000)]
    [TestCase(2 * 60, 0, 0, 1000)]
    [TestCase(-30, 0, 0, 1000)]
    public void Cancellation_refund_depends_on_time_left_to_start(
        int minutesLeft,
        int refundPercent,
        int refundMinor,
        int feeMinor
    )
    {
        var clock = new FakeTimeProvider(DateTimeOffset.Parse("2030-01-01T10:00:00Z"));
        var start = clock.GetUtcNow().AddMinutes(minutesLeft);
        var pricing = new PricingService();
        Assert.That(
            pricing.QuoteCancellation(1000, start, clock.GetUtcNow()),
            Is.EqualTo(new CancellationQuote(refundPercent, refundMinor, feeMinor))
        );
        Assert.That(pricing.CancellationFee(1000, start, clock.GetUtcNow()), Is.EqualTo(feeMinor));
    }

    [Test]
    public void Cancellation_refund_is_rounded_down_to_full_grosz()
    {
        var now = DateTimeOffset.Parse("2030-01-01T10:00:00Z");
        Assert.That(
            new PricingService().QuoteCancellation(4999, now.AddHours(30), now),
            Is.EqualTo(new CancellationQuote(50, 2499, 2500))
        );
    }
}
