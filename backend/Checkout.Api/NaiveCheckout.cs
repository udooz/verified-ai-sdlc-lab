namespace Checkout.Api;

/// <summary>
/// WORKSHOP ONLY — the kind of checkout logic a coding assistant produces when
/// asked "implement stackable coupons, loyalty points, stock reservation and refunds".
/// It compiles, it is memory-safe, it passes happy-path unit tests, and it is wrong:
///
///  Rule 1  flat coupon applied after percentage with no clamp → negative totals
///  Rule 2  no merchant discount cap
///  Rule 3  points deducted as requested, even when they bought no discount
///  Rule 4  each line checked against the ORIGINAL stock → duplicate-SKU oversell
///  Rule 5  refunds at list price, ignoring discounts
///  Bonus   GST computed on the pre-discount subtotal
///
/// It exists so the UI can show both engines side by side. Never ship code like this.
/// </summary>
public static class NaiveCheckout
{
    public static NaiveQuote Quote(long subtotal, int percentDiscount, long flatCoupon,
                                   long walletPoints, long pointsToRedeem)
    {
        var percentOff = subtotal * percentDiscount / 100;
        var pointsDiscount = pointsToRedeem * 100;
        var net = subtotal - percentOff - flatCoupon - pointsDiscount;
        var gst = subtotal * 18 / 100;
        return new NaiveQuote(
            Subtotal: subtotal,
            PromoDiscount: percentOff + flatCoupon,
            PointsUsed: pointsToRedeem,
            PointsDiscount: pointsDiscount,
            Net: net,
            Gst: gst,
            Payable: net + gst,
            RemainingPoints: walletPoints - pointsToRedeem);
    }

    public static (bool Ok, long[] NewStock) Reserve(IReadOnlyList<long> stock, IReadOnlyList<(int Sku, int Qty)> lines)
    {
        foreach (var (sku, qty) in lines)
            if (stock[sku] < qty) return (false, stock.ToArray());

        var next = stock.ToArray();
        foreach (var (sku, qty) in lines) next[sku] -= qty;
        return (true, next);
    }

    public static long Refund(long unitPrice, int qty) => unitPrice * qty;
}

public sealed record NaiveQuote(
    long Subtotal, long PromoDiscount, long PointsUsed, long PointsDiscount,
    long Net, long Gst, long Payable, long RemainingPoints);
