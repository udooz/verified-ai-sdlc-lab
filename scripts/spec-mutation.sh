#!/usr/bin/env bash
# Spec-strength eval: every mutant is a realistic wrong implementation.
# A strong spec must make Dafny REJECT every one of them.
set -uo pipefail
cd "$(dirname "$0")/.."

SPEC=spec/Checkout.dfy
TMP=$(mktemp -d)
trap 'rm -rf "$TMP"' EXIT

# name | exact text in the spec | replacement
MUTANTS=(
  "No discount at all (weak-spec hole)|promo := if percentOff + flatCoupon > cap then cap else percentOff + flatCoupon;|promo := 0;"
  "Promos not capped|promo := if percentOff + flatCoupon > cap then cap else percentOff + flatCoupon;|promo := percentOff + flatCoupon;"
  "Points deducted in full after cap (the aha bug)|remainingPoints := walletPoints - pointsUsed;|remainingPoints := walletPoints - pointsToRedeem;"
  "GST charged before discount|tax := net * TaxBps / 10000;|tax := subtotal * TaxBps / 10000;"
  "Per-line stock check (duplicate SKU oversell)|if cur[l.sku] < l.qty {|if stock[l.sku] < l.qty {"
  "Refund at list price|var prorated := paid * lineAmount / subtotal;|var prorated := lineAmount;"
)

killed=0; survived=0
for m in "${MUTANTS[@]}"; do
  IFS='|' read -r name from to <<<"$m"
  out="$TMP/mutant.dfy"
  FROM="$from" TO="$to" perl -0pe 's/\Q$ENV{FROM}\E/$ENV{TO}/' "$SPEC" > "$out"
  if cmp -s "$SPEC" "$out"; then echo "  ??  $name (pattern not found)"; continue; fi
  if dotnet dafny verify "$out" >/dev/null 2>&1; then
    echo "  SURVIVED  $name   <- spec too weak"; survived=$((survived+1))
  else
    echo "  killed    $name"; killed=$((killed+1))
  fi
done
echo "Mutants killed: $killed, survived: $survived"
[ "$survived" -eq 0 ]
