using System.Numerics;
using Dafny;
using Core = CheckoutCore.__default;

namespace Checkout.Verified;

/// <summary>A cart line. Money is in cents ($1 = 100 cents).</summary>
public sealed record CartLine(int Sku, int Qty, long UnitPriceCents);

public sealed record QuoteResult(
    long Subtotal,
    long Cap,
    long PromoDiscount,
    long PointsRequested,
    long PointsUsed,
    long PointsDiscount,
    long Net,
    long Gst,
    long Payable,
    long RemainingPoints)
{
    public bool CapReached => PromoDiscount + PointsDiscount >= Cap && Cap > 0;
}

/// <summary>
/// Thin, hand-written adapter over the Dafny-generated core.
///
/// This file is part of the TRUSTED boundary, not the verified core:
///  * Dafny `requires` clauses are NOT checked at runtime in compiled code,
///    so every precondition is enforced here before calling in (Design by Contract
///    at the boundary: a violation is the caller's bug, reported as ArgumentException).
///  * It converts between long and the BigInteger the core uses (see <see cref="DafnyInterop"/>).
/// Keep it boring. No business rule may live here.
/// </summary>
public static class VerifiedCheckout
{
    public static readonly long PointValue = Core.PointValue.AsLong;
    public static readonly long MaxDiscountPct = Core.MaxDiscountPct.AsLong;
    public static readonly long GstBps = Core.TaxBps.AsLong;

    public static long Subtotal(IReadOnlyList<CartLine> lines)
    {
        foreach (var l in lines) RequireValid(l);
        return Core.Subtotal(lines.ToDafny()).AsLong;
    }

    public static QuoteResult Quote(long subtotal, int percentDiscount, long flatCoupon,
                                    long walletPoints, long pointsToRedeem)
    {
        Require(subtotal >= 0, nameof(subtotal), "must be >= 0");
        Require(percentDiscount is >= 0 and <= 100, nameof(percentDiscount), "must be 0..100");
        Require(flatCoupon >= 0, nameof(flatCoupon), "must be >= 0");
        Require(walletPoints >= 0, nameof(walletPoints), "must be >= 0");
        Require(pointsToRedeem >= 0 && pointsToRedeem <= walletPoints, nameof(pointsToRedeem),
                "must be between 0 and the wallet balance");

        Core.Quote(subtotal, percentDiscount, flatCoupon, walletPoints, pointsToRedeem,
            out var promo, out var pointsUsed, out var net, out var tax, out var payable, out var remaining);

        return new QuoteResult(
            Subtotal: subtotal,
            Cap: Core.Cap(subtotal).AsLong,
            PromoDiscount: promo.AsLong,
            PointsRequested: pointsToRedeem,
            PointsUsed: pointsUsed.AsLong,
            PointsDiscount: (pointsUsed * Core.PointValue).AsLong,
            Net: net.AsLong,
            Gst: tax.AsLong,
            Payable: payable.AsLong,
            RemainingPoints: remaining.AsLong);
    }

    /// <summary>All-or-nothing reservation. On failure the returned stock is the input stock.</summary>
    public static (bool Ok, long[] NewStock) Reserve(IReadOnlyList<long> stock, IReadOnlyList<CartLine> lines)
    {
        Require(stock.All(s => s >= 0), nameof(stock), "stock must be >= 0");
        foreach (var l in lines)
        {
            RequireValid(l);
            Require(l.Sku < stock.Count, nameof(lines), $"unknown SKU {l.Sku}");
        }

        Core.Reserve(stock.ToDafny(), lines.ToDafny(), out var ok, out var newStock);
        return (ok, newStock.ToLongArray());
    }

    public static long Refund(long paid, long subtotal, long lineAmount, long alreadyRefunded)
    {
        Require(subtotal > 0, nameof(subtotal), "must be > 0");
        Require(lineAmount >= 0 && lineAmount <= subtotal, nameof(lineAmount), "must be 0..subtotal");
        Require(paid >= 0, nameof(paid), "must be >= 0");
        Require(alreadyRefunded >= 0 && alreadyRefunded <= paid, nameof(alreadyRefunded), "must be 0..paid");
        return Core.Refund(paid, subtotal, lineAmount, alreadyRefunded).AsLong;
    }

    private static void RequireValid(CartLine l)
    {
        Require(l.Sku >= 0, nameof(l.Sku), "must be >= 0");
        Require(l.Qty >= 0, nameof(l.Qty), "must be >= 0");
        Require(l.UnitPriceCents >= 0, nameof(l.UnitPriceCents), "must be >= 0");
    }

    private static void Require(bool condition, string param, string message)
    {
        if (!condition) throw new ArgumentException($"Precondition violated: {param} {message}", param);
    }
}

/// <summary>
/// C# 14 extension members: the BigInteger / Dafny-sequence plumbing reads like
/// properties and methods of the types themselves, so the adapter above stays a
/// list of preconditions and calls.
/// </summary>
internal static class DafnyInterop
{
    extension(BigInteger value)
    {
        /// <summary>Narrow to long, throwing on overflow instead of wrapping silently.</summary>
        public long AsLong => checked((long)value);
    }

    extension(IReadOnlyList<CartLine> lines)
    {
        public ISequence<CheckoutCore._ILine> ToDafny() =>
            Sequence<CheckoutCore._ILine>.FromArray(
                [.. lines.Select(l => CheckoutCore.Line.create(l.Sku, l.Qty, l.UnitPriceCents))]);
    }

    extension(IReadOnlyList<long> stock)
    {
        public ISequence<BigInteger> ToDafny() =>
            Sequence<BigInteger>.FromArray([.. stock.Select(s => new BigInteger(s))]);
    }

    extension(ISequence<BigInteger> seq)
    {
        public long[] ToLongArray() => [.. seq.CloneAsArray().Select(b => b.AsLong)];
    }
}
