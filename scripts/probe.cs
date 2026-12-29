#!/usr/bin/env dotnet
// .NET 10 file-based app: no project file, run it directly.
//
//   dotnet run scripts/probe.cs            (100,000 random carts)
//   dotnet run scripts/probe.cs -- 1000000
//
// Throws random carts at both engines and counts how often each business rule breaks.
// The verified engine should score zero everywhere: not because these samples happened
// to be lucky, but because Dafny proved it for every input. The naive engine shows how
// far "it passed my unit tests" is from correct.
#:project ../backend/Checkout.Api/Checkout.Api.csproj

using Checkout.Api;
using Checkout.Verified;

var samples = args.Length > 0 && int.TryParse(args[0], out var n) ? n : 100_000;
var rng = new Random(2026);

string[] rules =
[
    "1 Payable is never negative",
    "2 Discount never exceeds the 50% cap",
    "3 No points burned without a discount",
    "  Tax charged after discount",
];
var verifiedBreaks = new int[rules.Length];
var naiveBreaks = new int[rules.Length];

for (var i = 0; i < samples; i++)
{
    var subtotal = rng.NextInt64(0, 50_000_00);
    var pct = rng.Next(0, 101);
    var flat = rng.Next(0, 4) == 0 ? rng.NextInt64(0, 10_000_00) : 0;
    var wallet = rng.NextInt64(0, 5_000);
    var redeem = rng.NextInt64(0, wallet + 1);

    var v = VerifiedCheckout.Quote(subtotal, pct, flat, wallet, redeem);
    var q = NaiveCheckout.Quote(subtotal, pct, flat, wallet, redeem);
    var cap = subtotal * 50 / 100;

    Tally(verifiedBreaks, v.Payable < 0, v.PromoDiscount + v.PointsDiscount > cap,
          v.PointsUsed > 0 && v.PromoDiscount >= cap, v.Gst != Math.Max(v.Net, 0) * 1800 / 10000);
    Tally(naiveBreaks, q.Payable < 0, q.PromoDiscount + q.PointsDiscount > cap,
          q.PointsUsed > 0 && q.PromoDiscount >= cap, q.Gst != Math.Max(q.Net, 0) * 1800 / 10000);
}

Console.WriteLine($"Random carts: {samples:N0}\n");
Console.WriteLine($"{"Rule",-42}{"Verified",12}{"Naive",12}");
for (var r = 0; r < rules.Length; r++)
    Console.WriteLine($"{rules[r],-42}{verifiedBreaks[r],12:N0}{naiveBreaks[r],12:N0}");

Console.WriteLine("\nRule 4 (split-line oversell) and Rule 5 (refunds): see the UI scenarios and the tests.");
return verifiedBreaks.Sum() == 0 ? 0 : 1;

static void Tally(int[] counts, params ReadOnlySpan<bool> broken)
{
    for (var i = 0; i < broken.Length; i++)
        if (broken[i]) counts[i]++;
}
