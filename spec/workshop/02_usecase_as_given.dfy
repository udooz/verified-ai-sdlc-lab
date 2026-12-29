// Workshop step 4: the corrected implementation from the use-case document.
//
//   dotnet dafny verify spec/workshop/02_usecase_as_given.dfy
//
// Expect: it VERIFIES. Then ask the room what is still wrong:
//
//  1. The "aha": when the cap kicks in, pointsToRedeem are still deducted in full.
//     The customer loses points that bought no discount. The spec allows it.
//  2. The spec is weak: `finalTotal := subtotal` (no discount at all) also
//     satisfies every ensures clause below. Try it.
//  3. Points are treated as 1 paisa each and there is no GST rule at all.
//
// Lesson: verification proves the code matches the spec, so the spec is the
// engineering. The fixed, stronger spec is spec/Checkout.dfy.
method CalculateCheckout(
  subtotal: int,
  percentDiscount: int, // 0 to 100
  flatCoupon: int,
  walletPoints: int,
  pointsToRedeem: int
) returns (finalTotal: int, remainingPoints: int)
  requires subtotal >= 0
  requires 0 <= percentDiscount <= 100
  requires flatCoupon >= 0
  requires walletPoints >= 0
  requires 0 <= pointsToRedeem <= walletPoints

  ensures finalTotal >= 0
  ensures finalTotal <= subtotal
  ensures subtotal - finalTotal <= subtotal / 2 // Max 50% total discount cap
  ensures remainingPoints == walletPoints - pointsToRedeem
  ensures remainingPoints >= 0
{
  var maxAllowedDiscount := subtotal / 2;
  var percentOff := (subtotal * percentDiscount) / 100;
  var rawDiscount := percentOff + flatCoupon + pointsToRedeem;

  var actualDiscount := if rawDiscount > maxAllowedDiscount then maxAllowedDiscount else rawDiscount;

  finalTotal := subtotal - actualDiscount;
  remainingPoints := walletPoints - pointsToRedeem;
}
