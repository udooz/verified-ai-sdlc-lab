// ============================================================================
//  Stackable Promo, Loyalty Wallet & Inventory Reservation Engine
//  Verified core — the ONLY place business rules live.
//
//  Money is in cents (minor units, integers). $1 = 100 cents.
//  Compile:  dotnet dafny translate cs spec/Checkout.dfy ...
//  Verify:   dotnet dafny verify spec/Checkout.dfy
//
//  Human-owned: the `requires` / `ensures` clauses and the policy functions.
//  AI-owned:    method bodies, loop invariants, lemmas.
// ============================================================================
module CheckoutCore {

  // ---------------------------------------------------------------------------
  // Business constants (changing any of these needs a new spec sign-off)
  // ---------------------------------------------------------------------------
  const PointValue: int := 100       // 1 loyalty point = $1 = 100 cents
  const MaxDiscountPct: int := 50    // promos + points never exceed 50% of subtotal
  const TaxBps: int := 1800          // 18% tax (GST/VAT-style), charged on the amount AFTER discount

  datatype Line = Line(sku: int, qty: int, unitPrice: int)

  predicate ValidLine(l: Line) { l.sku >= 0 && l.qty >= 0 && l.unitPrice >= 0 }

  // ---------------------------------------------------------------------------
  // Policy: the business intent, stated once, in business terms.
  // These are what the product owner signs off.
  // ---------------------------------------------------------------------------
  function Min(a: int, b: int): int { if a <= b then a else b }

  function Subtotal(lines: seq<Line>): int
    requires forall i :: 0 <= i < |lines| ==> ValidLine(lines[i])
    ensures Subtotal(lines) >= 0
  {
    if |lines| == 0 then 0
    else
      var last := lines[|lines|-1];
      assert ValidLine(last);
      lemma_MulLeMono(0, last.qty, last.unitPrice);
      Subtotal(lines[..|lines|-1]) + last.qty * last.unitPrice
  }

  /// Merchant's maximum total discount (promos + points).
  function Cap(subtotal: int): int requires subtotal >= 0 { subtotal * MaxDiscountPct / 100 }

  /// Percentage coupon value, rounded down to the paisa.
  function PercentOff(subtotal: int, pct: int): int requires subtotal >= 0 && 0 <= pct <= 100
  { subtotal * pct / 100 }

  /// Promotions are applied first and capped.
  function PromoApplied(subtotal: int, pct: int, flat: int): int
    requires subtotal >= 0 && 0 <= pct <= 100 && flat >= 0
  { Min(PercentOff(subtotal, pct) + flat, Cap(subtotal)) }

  /// Points fill whatever headroom the cap leaves, in whole points only.
  /// A customer is never charged a point that bought no discount.
  function PointsApplied(subtotal: int, pct: int, flat: int, requested: int): int
    requires subtotal >= 0 && 0 <= pct <= 100 && flat >= 0 && requested >= 0
  {
    lemma_PromoWithinCap(subtotal, pct, flat);
    Min(requested, (Cap(subtotal) - PromoApplied(subtotal, pct, flat)) / PointValue)
  }

  function Gst(net: int): int requires net >= 0 { net * TaxBps / 10000 }

  // ---------------------------------------------------------------------------
  // Rules 1–3: checkout quote
  // ---------------------------------------------------------------------------
  method Quote(subtotal: int, percentDiscount: int, flatCoupon: int,
               walletPoints: int, pointsToRedeem: int)
    returns (promo: int, pointsUsed: int, net: int, tax: int, payable: int, remainingPoints: int)
    requires subtotal >= 0
    requires 0 <= percentDiscount <= 100
    requires flatCoupon >= 0
    requires walletPoints >= 0
    requires 0 <= pointsToRedeem <= walletPoints

    // Rule 1 — non-negative payable total
    ensures net >= 0 && tax >= 0 && payable >= 0
    ensures net == subtotal - promo - pointsUsed * PointValue
    ensures payable == net + tax
    // Rule 2 — discount cap (promos + points together)
    ensures 0 <= promo && 0 <= pointsUsed
    ensures promo + pointsUsed * PointValue <= Cap(subtotal)
    // Rule 3 — conservation of loyalty value
    ensures pointsUsed <= pointsToRedeem
    ensures remainingPoints == walletPoints - pointsUsed && remainingPoints >= 0
    // Policy — the customer gets everything they are owed (rejects `return no discount`)
    ensures promo == PromoApplied(subtotal, percentDiscount, flatCoupon)
    ensures pointsUsed == PointsApplied(subtotal, percentDiscount, flatCoupon, pointsToRedeem)
    // Policy — GST is charged after discount
    ensures tax == Gst(net)
  {
    lemma_PromoWithinCap(subtotal, percentDiscount, flatCoupon);
    var cap := subtotal * MaxDiscountPct / 100;
    var percentOff := subtotal * percentDiscount / 100;

    promo := if percentOff + flatCoupon > cap then cap else percentOff + flatCoupon;

    var headroomPoints := (cap - promo) / PointValue;
    pointsUsed := if pointsToRedeem > headroomPoints then headroomPoints else pointsToRedeem;

    net := subtotal - promo - pointsUsed * PointValue;
    tax := net * TaxBps / 10000;
    payable := net + tax;
    remainingPoints := walletPoints - pointsUsed;
  }

  // ---------------------------------------------------------------------------
  // Rule 4 — atomic, all-or-nothing stock reservation
  // ---------------------------------------------------------------------------

  /// Total quantity of `sku` requested across ALL cart lines.
  /// (Two lines for the same SKU are the classic oversell bug.)
  function Demand(lines: seq<Line>, sku: int): int
    requires forall i :: 0 <= i < |lines| ==> ValidLine(lines[i])
    ensures Demand(lines, sku) >= 0
  {
    if |lines| == 0 then 0
    else
      var last := lines[|lines|-1];
      assert ValidLine(last);
      Demand(lines[..|lines|-1], sku) + (if last.sku == sku then last.qty else 0)
  }

  predicate Available(stock: seq<int>, lines: seq<Line>)
    requires forall i :: 0 <= i < |lines| ==> ValidLine(lines[i])
  {
    forall s :: 0 <= s < |stock| ==> Demand(lines, s) <= stock[s]
  }

  method Reserve(stock: seq<int>, lines: seq<Line>) returns (ok: bool, newStock: seq<int>)
    requires forall s :: 0 <= s < |stock| ==> stock[s] >= 0
    requires forall i :: 0 <= i < |lines| ==> ValidLine(lines[i]) && lines[i].sku < |stock|
    ensures |newStock| == |stock|
    ensures forall s :: 0 <= s < |newStock| ==> newStock[s] >= 0         // never oversell
    ensures ok <==> Available(stock, lines)                                // succeeds exactly when possible
    ensures ok ==> forall s :: 0 <= s < |stock| ==> newStock[s] == stock[s] - Demand(lines, s)
    ensures !ok ==> newStock == stock                                      // all-or-nothing
  {
    var cur := stock;
    var i := 0;
    while i < |lines|
      invariant 0 <= i <= |lines|
      invariant |cur| == |stock|
      invariant forall s :: 0 <= s < |stock| ==>
                  Demand(lines[..i], s) <= stock[s] && cur[s] == stock[s] - Demand(lines[..i], s)
    {
      var l := lines[i];
      assert lines[..i+1][..i] == lines[..i];
      if cur[l.sku] < l.qty {
        lemma_DemandPrefix(lines, i + 1, l.sku);
        return false, stock;
      }
      cur := cur[l.sku := cur[l.sku] - l.qty];
      i := i + 1;
    }
    assert lines[..|lines|] == lines;
    return true, cur;
  }

  // ---------------------------------------------------------------------------
  // Rule 5 — partial refund safety (prorated, cumulative cap)
  // ---------------------------------------------------------------------------
  method Refund(paid: int, subtotal: int, lineAmount: int, alreadyRefunded: int) returns (refund: int)
    requires subtotal > 0
    requires 0 <= lineAmount <= subtotal
    requires paid >= 0
    requires 0 <= alreadyRefunded <= paid
    ensures refund >= 0
    ensures alreadyRefunded + refund <= paid               // never refund more than was paid
    ensures refund * subtotal <= paid * lineAmount         // prorated share, never the list price
    ensures refund == Min(paid * lineAmount / subtotal, paid - alreadyRefunded)
  {
    var prorated := paid * lineAmount / subtotal;
    lemma_DivMulLe(paid * lineAmount, subtotal);
    refund := if prorated > paid - alreadyRefunded then paid - alreadyRefunded else prorated;
    if refund < prorated {
      lemma_MulLeMono(refund, prorated, subtotal);
    }
  }

  // ---------------------------------------------------------------------------
  // Lemmas (AI-written proof helpers; the checker is their only reviewer)
  // ---------------------------------------------------------------------------
  lemma lemma_MulDivLe(a: int, p: int, d: int)
    requires a >= 0 && 0 <= p <= d && d > 0
    ensures 0 <= a * p / d <= a
  {
    assert a * p <= a * d by { lemma_MulLeMono(p, d, a); }
    assert a * d / d == a;
  }

  lemma lemma_MulLeMono(x: int, y: int, k: int)
    requires 0 <= x <= y && k >= 0
    ensures x * k <= y * k
  {}

  lemma lemma_DivMulLe(n: int, d: int)
    requires n >= 0 && d > 0
    ensures (n / d) * d <= n
  {}

  lemma lemma_PromoWithinCap(subtotal: int, pct: int, flat: int)
    requires subtotal >= 0 && 0 <= pct <= 100 && flat >= 0
    ensures 0 <= Cap(subtotal) <= subtotal
    ensures 0 <= PercentOff(subtotal, pct) <= subtotal
    ensures 0 <= PromoApplied(subtotal, pct, flat) <= Cap(subtotal)
  {
    lemma_MulDivLe(subtotal, MaxDiscountPct, 100);
    lemma_MulDivLe(subtotal, pct, 100);
  }

  lemma lemma_DemandPrefix(ls: seq<Line>, j: int, s: int)
    requires forall i :: 0 <= i < |ls| ==> ValidLine(ls[i])
    requires 0 <= j <= |ls|
    ensures Demand(ls[..j], s) <= Demand(ls, s)
    decreases |ls|
  {
    if j == |ls| {
      assert ls[..j] == ls;
    } else {
      var init := ls[..|ls|-1];
      assert init[..j] == ls[..j];
      lemma_DemandPrefix(init, j, s);
    }
  }
}
