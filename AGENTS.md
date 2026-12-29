# Rules for coding agents in this repository

This file is guidance. The harness (CI scripts, file permissions, hooks) is what
enforces it; see `docs/WORKSHOP.md`, "Harness engineering".

## You may change
* Method bodies in `spec/Checkout.dfy`
* Loop invariants, `assert`s and lemmas in `spec/Checkout.dfy`
* The C# API, the React UI and tests, provided all existing tests still pass

## You must never
* Edit any `requires` or `ensures` clause, or the policy functions
  (`Cap`, `PercentOff`, `PromoApplied`, `PointsApplied`, `Gst`, `Demand`, `Available`)
  or the business constants. These are human-owned and signed off.
* Add `assume`, `{:axiom}`, `{:verify false}`, `expect` used as a proof, or an
  `ensures` weakened to make verification pass.
* Edit `backend/Checkout.Verified/Generated/`. Regenerate it with `scripts/build-core.sh`.
* Put business rules in `VerifiedCheckout.cs`, the API or the UI.
* Delete, skip or weaken a test to make the build green.

## When verification fails
Read Dafny's error and the failing clause. Fix the body or add proof hints.
If you believe the specification itself is wrong, stop and say so. Do not change it.

## Done means
`scripts/verify.sh` passes, `scripts/spec-mutation.sh` kills every mutant,
`dotnet test backend` passes.
