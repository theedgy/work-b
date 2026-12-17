namespace Rezerwo.Api.Pricing;

public sealed record CancellationQuote(int refundPercent, int refundMinor, int feeMinor);

public sealed class PricingService
{
    public int Calculate(int hourlyRateMinor, DateTimeOffset start, DateTimeOffset end) =>
        (int)((end - start).TotalMinutes / 30d) * hourlyRateMinor / 2;

    public int CancellationFee(int cost, DateTimeOffset start, DateTimeOffset now) =>
        QuoteCancellation(cost, start, now).feeMinor;

    public CancellationQuote QuoteCancellation(int cost, DateTimeOffset start, DateTimeOffset now)
    {
        var left = start - now;
        var percent =
            left >= TimeSpan.FromHours(48) ? 100
            : left >= TimeSpan.FromHours(24) ? 50
            : 0;
        var refund = cost * percent / 100;
        return new CancellationQuote(percent, refund, cost - refund);
    }
}
