using Checkout.Api;
using Checkout.Verified;

namespace Checkout.Tests;

/// <summary>
/// "Tests beyond proof". Dafny already proved the five rules for every input, so
/// these tests check what the proof does NOT cover: the hand-written adapter,
/// the BigInteger/long boundary, precondition guards, and the store wiring.
/// The naive-engine tests document the bugs the workshop demonstrates.
/// </summary>
public class VerifiedCoreTests
{
    [Fact]
    public void Worked_example_from_the_workshop()
    {
        // $10,000 cart, 10% coupon, $200 flat, redeem 1,000 points ($1,000)
        var q = VerifiedCheckout.Quote(10_000_00, 10, 200_00, 1_200, 1_000);

        Assert.Equal(5_000_00, q.Cap);              // 50% cap
        Assert.Equal(1_200_00, q.PromoDiscount);    // $1,000 + $200
        Assert.Equal(1_000, q.PointsUsed);          // fits under the cap
        Assert.Equal(7_800_00, q.Net);
        Assert.Equal(1_404_00, q.Gst);              // 18% of net, after discount
        Assert.Equal(9_204_00, q.Payable);
        Assert.Equal(200, q.RemainingPoints);
    }

    [Fact]
    public void Cap_reached_points_that_buy_nothing_are_not_deducted()
    {
        // $1,000 cart, 40% + $200 flat = $600 > cap $500. Points cannot help.
        var q = VerifiedCheckout.Quote(1_000_00, 40, 200_00, 1_200, 500);

        Assert.Equal(500_00, q.PromoDiscount);
        Assert.Equal(0, q.PointsUsed);
        Assert.Equal(1_200, q.RemainingPoints);     // the "aha" fix
        Assert.True(q.CapReached);
    }

    [Fact]
    public void Duplicate_sku_lines_cannot_oversell_and_nothing_is_reserved()
    {
        long[] stock = { 5, 1 };
        var lines = new List<CartLine> { new(1, 1, 100), new(1, 1, 100), new(0, 2, 100) };

        var (ok, newStock) = VerifiedCheckout.Reserve(stock, lines);

        Assert.False(ok);
        Assert.Equal(stock, newStock);              // all-or-nothing
    }

    [Fact]
    public void Refund_is_prorated_not_list_price()
    {
        // Paid $600 for a $1,000 subtotal; refund a $250 line → $150
        Assert.Equal(150_00, VerifiedCheckout.Refund(600_00, 1_000_00, 250_00, 0));
    }

    [Fact]
    public void Preconditions_are_enforced_at_the_boundary()
    {
        // Dafny `requires` are not checked in compiled code; the adapter must do it.
        Assert.Throws<ArgumentException>(() => VerifiedCheckout.Quote(100, 101, 0, 0, 0));
        Assert.Throws<ArgumentException>(() => VerifiedCheckout.Quote(100, 10, 0, 5, 6));
        Assert.Throws<ArgumentException>(() => VerifiedCheckout.Refund(100, 0, 0, 0));
    }

    [Fact]
    public void Random_inputs_round_trip_through_the_adapter_without_breaking_invariants()
    {
        // A cheap property check of the C# boundary (conversion, wiring), not of the
        // logic: the logic is already proved for all inputs.
        var rng = new Random(42);
        for (var i = 0; i < 20_000; i++)
        {
            long sub = rng.NextInt64(0, 10_000_000_00);
            int pct = rng.Next(0, 101);
            long flat = rng.NextInt64(0, 20_000_00);
            long wallet = rng.NextInt64(0, 50_000);
            long redeem = rng.NextInt64(0, wallet + 1);

            var q = VerifiedCheckout.Quote(sub, pct, flat, wallet, redeem);

            Assert.True(q.Payable >= 0);
            Assert.True(q.PromoDiscount + q.PointsDiscount <= q.Cap);
            Assert.Equal(wallet - q.PointsUsed, q.RemainingPoints);
            Assert.True(q.PointsUsed <= redeem);
        }
    }
}

public class NaiveEngineDocumentsTheBugs
{
    [Fact]
    public void Flat_coupon_after_percentage_goes_negative()
    {
        var q = NaiveCheckout.Quote(1_000_00, 40, 5_000_00, 0, 0);
        Assert.True(q.Net < 0);
    }

    [Fact]
    public void Points_are_burned_even_when_capped_out()
    {
        var q = NaiveCheckout.Quote(1_000_00, 40, 200_00, 1_200, 500);
        Assert.Equal(700, q.RemainingPoints);
    }

    [Fact]
    public void Duplicate_sku_lines_oversell()
    {
        var (ok, newStock) = NaiveCheckout.Reserve(new long[] { 5, 1 }, new[] { (1, 1), (1, 1) });
        Assert.True(ok);
        Assert.Equal(-1, newStock[1]);
    }
}

public class StoreTests
{
    [Fact]
    public void Verified_order_reserves_charges_and_refunds_consistently()
    {
        var store = new Store();
        var lines = Store.Price(new[] { new LineRequest(1, 2), new LineRequest(3, 1) });

        var placed = store.Place(Engine.Verified, lines, 10, 200_00, 300);
        Assert.True(placed.Ok);
        var order = placed.Order!;
        Assert.Equal(new long[] { 1, 2, 10, 11, 6, 3 }, store.Stock);

        var r1 = store.RefundLine(order.Id, 0).Order!;
        var r2 = store.RefundLine(order.Id, 1).Order!;
        Assert.True(r2.RefundedCents <= order.Payable);
        Assert.False(store.RefundLine(order.Id, 0).Ok);     // no double refund
        Assert.Equal(new long[] { 1, 4, 10, 12, 6, 3 }, store.Stock);
    }

    [Fact]
    public void Verified_engine_rejects_split_line_oversell_naive_accepts_it()
    {
        var store = new Store();
        var split = Store.Price(new[] { new LineRequest(0, 1), new LineRequest(0, 1) }); // headphones stock = 1

        Assert.False(store.Place(Engine.Verified, split, 0, 0, 0).Ok);
        Assert.Equal(1, store.Stock[0]);

        Assert.True(store.Place(Engine.Naive, split, 0, 0, 0).Ok);
        Assert.Equal(-1, store.Stock[0]);

        // The corrupted ledger now breaks the verified core's precondition: it refuses to run.
        Assert.True(store.LedgerCorrupt);
        var other = Store.Price(new[] { new LineRequest(3, 1) });
        var refused = store.Place(Engine.Verified, other, 0, 0, 0);
        Assert.False(refused.Ok);
        Assert.Contains("corrupt", refused.Error);
    }
}
