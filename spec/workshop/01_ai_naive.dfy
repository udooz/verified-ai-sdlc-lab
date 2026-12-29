// Workshop step 2–3: what a coding assistant typically writes first.
// Contract = the use-case's starter contract. Body = a "plausible" AI answer.
//
//   dotnet dafny verify spec/workshop/01_ai_naive.dfy
//
// Expect: Dafny rejects it. The flat coupon is applied after the percentage
// with no clamp, so the total can go negative, and there is no 50% cap.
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
  var percentOff := (subtotal * percentDiscount) / 100;
  var afterPercent := subtotal - percentOff;
  finalTotal := afterPercent - flatCoupon - pointsToRedeem;   // can go negative
  remainingPoints := walletPoints - pointsToRedeem;
}
