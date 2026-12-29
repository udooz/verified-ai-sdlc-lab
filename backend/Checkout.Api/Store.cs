using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Checkout.Verified;

namespace Checkout.Api;

/// <summary>A catalog item. <c>Sku</c> is the index into the stock ledger the verified core reasons about; <c>Code</c> is the merchant SKU shown to shoppers.</summary>
public sealed record Product(int Sku, string Code, string Name, string Category, string Origin, long PriceCents);
public sealed record Coupon(string Code, string Label, int Percent, long FlatCents);

public enum Engine { Verified, Naive }

public sealed record OrderLine(int Sku, string Name, int Qty, long UnitPriceCents, long RefundedCents, bool Refunded);

public sealed record Order(
    int Id, Engine Engine, DateTimeOffset PlacedAt, IReadOnlyList<OrderLine> Lines,
    long Subtotal, long Payable, long PointsUsed, long RefundedCents);

/// <summary>What every open browser needs to redraw: pushed over Server-Sent Events on each change.</summary>
public sealed record StoreSnapshot(long Version, long[] Stock, long Wallet, bool LedgerCorrupt, int Orders);

/// <summary>
/// In-memory demo state. Concurrency is the shell's job, not the verified core's:
/// Dafny proves Reserve is all-or-nothing for one call; this lock makes each call
/// atomic with respect to other requests. (A distributed version needs TLA+/P at
/// the design level, see docs/WORKSHOP.md.)
/// </summary>
public sealed class Store
{
    private readonly TimeProvider _clock;
    private readonly Lock _gate = new();
    private readonly List<Order> _orders = [];
    private readonly List<Channel<StoreSnapshot>> _watchers = [];
    private long[] _stock = [];
    private long _wallet;
    private int _nextOrderId;
    private long _version;

    public static readonly IReadOnlyList<Product> Catalog =
    [
        new(0, "EL-US-01", "Marshall Major V Wireless On-Ear Headphones", "Electronics", "US", 159_99),
        new(1, "EL-US-02", "Kindle Paperwhite Signature Edition (32GB)", "Electronics", "US", 199_99),
        new(2, "BK-US-01", "The Silk Roads: A New History of the World (Peter Frankopan)", "Books", "US", 24_29),
        new(3, "FD-US-01", "Gourmet's Dubai Kunafa Chocolate Standard", "Food", "US", 24_99),
        new(4, "FD-US-02", "Vermont Pure Maple Syrup (Grade A, 16 oz)", "Food", "US", 19_99),
        new(5, "DR-US-01", "Azad Knitting Cotton Polo Dress", "Dresses", "US", 148_00),
    ];

    // Headphones: one left, so the split-line oversell scenario has something to oversell.
    private static readonly long[] InitialStock = [1, 4, 10, 12, 6, 3];
    private const long InitialWallet = 120;

    public static readonly IReadOnlyList<Coupon> Coupons =
    [
        new("FESTIVE10", "10% off", 10, 0),
        new("MEGA40", "40% off", 40, 0),
        new("FLAT10", "$10 off", 0, 10_00),
        new("FLAT50", "$50 off", 0, 50_00),
    ];

    public Store(TimeProvider clock)
    {
        _clock = clock;
        Reset();
    }

    public Store() : this(TimeProvider.System) { }

    public void Reset()
    {
        lock (_gate)
        {
            _stock = [.. InitialStock];
            _wallet = InitialWallet;
            _orders.Clear();
            _nextOrderId = 1001;
            PublishLocked();
        }
    }

    public long[] Stock { get { lock (_gate) return [.. _stock]; } }
    public long Wallet { get { lock (_gate) return _wallet; } }
    public IReadOnlyList<Order> Orders { get { lock (_gate) return [.. Enumerable.Reverse(_orders)]; } }

    /// <summary>True once an unverified writer has broken the stock invariant.</summary>
    public bool LedgerCorrupt { get { lock (_gate) return IsCorruptLocked(); } }

    public static Coupon? FindCoupon(string? code) =>
        string.IsNullOrWhiteSpace(code) ? null
        : Coupons.FirstOrDefault(c => c.Code.Equals(code.Trim(), StringComparison.OrdinalIgnoreCase));

    public static List<CartLine> Price(IEnumerable<LineRequest> lines) =>
        [.. lines.Select(l =>
        {
            if (l.Sku < 0 || l.Sku >= Catalog.Count) throw new ArgumentException($"Unknown SKU {l.Sku}");
            return new CartLine(l.Sku, l.Qty, Catalog[l.Sku].PriceCents);
        })];

    public PlaceResult Place(Engine engine, List<CartLine> lines, int percent, long flat, long pointsToRedeem)
    {
        lock (_gate)
        {
            if (lines.Count == 0 || lines.All(l => l.Qty == 0))
                return PlaceResult.Fail("Cart is empty.");

            long subtotal, payable, pointsUsed, remaining;
            bool ok; long[] newStock;

            if (engine == Engine.Verified)
            {
                if (IsCorruptLocked())
                    return PlaceResult.Fail(
                        "Stock ledger is corrupt: the naive engine wrote negative stock. The verified core " +
                        "refuses to run on a state that breaks its precondition (stock >= 0). Reset the demo.");
                (ok, newStock) = VerifiedCheckout.Reserve(_stock, lines);
                if (!ok) return PlaceResult.Fail("Not enough stock for the whole cart. Nothing was reserved.");
                subtotal = VerifiedCheckout.Subtotal(lines);
                var q = VerifiedCheckout.Quote(subtotal, percent, flat, _wallet, Math.Min(pointsToRedeem, _wallet));
                (payable, pointsUsed, remaining) = (q.Payable, q.PointsUsed, q.RemainingPoints);
            }
            else
            {
                (ok, newStock) = NaiveCheckout.Reserve(_stock, [.. lines.Select(l => (l.Sku, l.Qty))]);
                if (!ok) return PlaceResult.Fail("Out of stock.");
                subtotal = lines.Sum(l => l.Qty * l.UnitPriceCents);
                var q = NaiveCheckout.Quote(subtotal, percent, flat, _wallet, pointsToRedeem);
                (payable, pointsUsed, remaining) = (q.Payable, q.PointsUsed, q.RemainingPoints);
            }

            _stock = newStock;
            _wallet = remaining;
            var order = new Order(
                _nextOrderId++, engine, _clock.GetUtcNow(),
                [.. lines.Where(l => l.Qty > 0)
                         .Select(l => new OrderLine(l.Sku, Catalog[l.Sku].Name, l.Qty, l.UnitPriceCents, 0, false))],
                subtotal, payable, pointsUsed, 0);
            _orders.Add(order);
            PublishLocked();
            return PlaceResult.Success(order);
        }
    }

    public PlaceResult RefundLine(int orderId, int lineIndex)
    {
        lock (_gate)
        {
            var idx = _orders.FindIndex(o => o.Id == orderId);
            if (idx < 0) return PlaceResult.Fail("Order not found.");
            var order = _orders[idx];
            if (lineIndex < 0 || lineIndex >= order.Lines.Count) return PlaceResult.Fail("Line not found.");
            var line = order.Lines[lineIndex];
            if (line.Refunded) return PlaceResult.Fail("Line already refunded.");

            var lineAmount = line.Qty * line.UnitPriceCents;
            var refund = order.Engine == Engine.Verified
                ? VerifiedCheckout.Refund(Math.Max(order.Payable, 0), order.Subtotal, lineAmount, order.RefundedCents)
                : NaiveCheckout.Refund(line.UnitPriceCents, line.Qty);

            List<OrderLine> lines = [.. order.Lines];
            lines[lineIndex] = line with { RefundedCents = refund, Refunded = true };
            _orders[idx] = order with { Lines = lines, RefundedCents = order.RefundedCents + refund };
            _stock[line.Sku] += line.Qty;
            PublishLocked();
            return PlaceResult.Success(_orders[idx]);
        }
    }

    /// <summary>
    /// Live feed for Server-Sent Events: the current snapshot first, then one per change.
    /// A slow client only ever misses intermediate snapshots, never the latest.
    /// </summary>
    public async IAsyncEnumerable<StoreSnapshot> WatchAsync([EnumeratorCancellation] CancellationToken ct = default)
    {
        var channel = Channel.CreateBounded<StoreSnapshot>(
            new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropOldest });
        StoreSnapshot first;
        lock (_gate)
        {
            _watchers.Add(channel);
            first = SnapshotLocked();
        }
        try
        {
            yield return first;
            await foreach (var snapshot in channel.Reader.ReadAllAsync(ct))
                yield return snapshot;
        }
        finally
        {
            lock (_gate) _watchers.Remove(channel);
        }
    }

    private bool IsCorruptLocked() => _stock.Any(s => s < 0) || _wallet < 0;

    private StoreSnapshot SnapshotLocked() =>
        new(_version, [.. _stock], _wallet, IsCorruptLocked(), _orders.Count);

    private void PublishLocked()
    {
        _version++;
        var snapshot = SnapshotLocked();
        foreach (var w in _watchers) w.Writer.TryWrite(snapshot);
    }
}

public sealed record PlaceResult(bool Ok, string? Error, Order? Order)
{
    public static PlaceResult Success(Order o) => new(true, null, o);
    public static PlaceResult Fail(string e) => new(false, e, null);
}
