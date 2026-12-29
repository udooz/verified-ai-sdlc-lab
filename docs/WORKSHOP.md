# Workshop guide: specify, generate, prove

**Feature:** Stackable Promo, Loyalty Wallet and Inventory Reservation Engine
**Format:** about 3 hours, hands-on. Laptops with .NET 10 SDK, .NET 8 runtime (for the Dafny tool), Node 20+, Z3.
**Thesis:** when code is cheap, the specification is the engineering.

| Time | Block | What people do |
| --- | --- | --- |
| 0:00 | Why | Run the app. Load each scenario. Watch the naive engine lose money. |
| 0:25 | Step 1 · Human writes the spec | Read `spec/Checkout.dfy` top to bottom: constants, policy functions, contracts. |
| 0:50 | Step 2–3 · AI implements, Dafny gates | Verify `01_ai_naive.dfy`, read the counterexample. |
| 1:15 | Step 4 · AI self-correction loop | Feed the error to an agent with `docs/prompts/fix-from-verifier.md`. |
| 1:45 | The “aha” | `02_usecase_as_given.dfy` verifies but is wrong. Strengthen the spec. |
| 2:10 | Evals | Run `scripts/spec-mutation.sh`. Write a mutant that survives `02`. |
| 2:30 | Step 5 · Ship | `scripts/build-core.sh`, run the API and UI, place and refund orders. |
| 2:45 | Where Rattle fits | Walk through `rattle/README.md`. |

---

## Step 0 — Run it (facilitator, before the session)

```bash
dotnet tool restore
./scripts/verify.sh
dotnet run --project backend/Checkout.Api        # http://localhost:5080
cd frontend && npm install && npm run dev        # http://localhost:5173
```

In the UI, click the scenario chips in order:

1. **Negative total**: naive payable goes negative; verified caps at 50%.
2. **Cap + points**: naive burns all 30 requested points; verified uses 14 and keeps 16.
3. **Refund after discount**: place with each engine, refund both lines. The naive
   order refunds more than the customer paid.
4. **Split-line oversell** (run last): Marshall headphones (stock 1) as two gift lines. Try the
   verified engine first: refused, nothing reserved. Then place with the naive engine
   and watch the catalog show “Oversold by 1”. Now every verified order is refused
   too: the shared ledger breaks the core's precondition `stock >= 0`, and the C#
   boundary will not call the proved code on a state it was never proved for.
   **One unverified writer poisons shared state.** Click “Reset demo”.

Ask: *every one of these passes a happy-path unit test. Who would have caught it?*

## Step 1 — The human writes the spec

Walk through `spec/Checkout.dfy` in this order:

* **Constants** (`PointValue`, `MaxDiscountPct`, `TaxBps`): business decisions, signed off.
* **Policy functions** (`PromoApplied`, `PointsApplied`, `Gst`, `Demand`): the business
  rules in business terms. These close the “weak spec” hole.
* **Contracts** on `Quote`, `Reserve`, `Refund`: Rules 1–5 from the use case, each
  labelled. Point out the two kinds:
  * *safety* clauses stop the business losing money (non-negative, cap, conservation),
  * *policy* clauses stop the customer being short-changed (`promo == PromoApplied(...)`).

Design by Contract reminder: a failed `requires` is the caller's bug, a failed
`ensures` is the implementer's bug. In compiled code Dafny does **not** check
`requires` at runtime, so `VerifiedCheckout.cs` enforces them at the C# boundary.

## Steps 2–3 — The AI implements, Dafny is the gatekeeper

```bash
dotnet dafny verify spec/workshop/01_ai_naive.dfy --extract-counterexample
```

Real output, trimmed:

```text
01_ai_naive.dfy(26,0): Error: a postcondition could not be proved on this return path
 assume 8098 == subtotal && 0 == percentDiscount && 8099 == flatCoupon ... && -1 == finalTotal;
01_ai_naive.dfy(21,21): Related location: this is the postcondition that could not be proved
21 |   ensures finalTotal >= 0
```

$80.98 cart, $80.99 flat coupon, total −$0.01. No one writes that unit test.

> Note: Dafny always reports *which* clause fails. Concrete values need
> `--extract-counterexample`, which Dafny marks experimental: treat values as a hint.

## Step 4 — The AI self-correction loop

Give a coding agent `docs/prompts/fix-from-verifier.md`, the failing file and the
verifier output. Let it iterate until `0 errors`. Observe:

* It will be tempted to weaken an `ensures`. `AGENTS.md` forbids it and
  `scripts/verify.sh` blocks escape hatches (`assume`, `{:axiom}`, `{:verify false}`).
* The proof checker, not another model, decides when it is done.

## The “aha” — verified is not the same as right

```bash
dotnet dafny verify spec/workshop/02_usecase_as_given.dfy     # 2 verified, 0 errors
```

It verifies. Now ask the room to find what is still wrong (answers in the file header):

1. When the cap kicks in, `pointsToRedeem` are deducted in full.
2. `finalTotal := subtotal` (no discount at all) also satisfies the spec. Try it live.
3. No tax rule; points are worth one cent.

Then show how `spec/Checkout.dfy` fixes each: `PointsApplied` fills only cap headroom,
`promo == PromoApplied(...)` pins the customer's entitlement, `tax == Gst(net)`
pins tax after discount.

## Evals — is the spec strong enough?

```bash
./scripts/spec-mutation.sh
```

```text
  killed    No discount at all (weak-spec hole)
  killed    Promos not capped
  killed    Points deducted in full after cap (the aha bug)
  killed    GST charged before discount
  killed    Per-line stock check (duplicate SKU oversell)
  killed    Refund at list price
Mutants killed: 6, survived: 0
```

Each mutant is a realistic wrong implementation. A surviving mutant means the spec
has a hole.

Then show the other side of the same coin with a .NET 10 file-based app, no project needed:

```bash
dotnet run scripts/probe.cs
```

```text
Rule                                          Verified       Naive
1 Payable is never negative                          0       9,371
2 Discount never exceeds the 50% cap                 0      63,471
3 No points burned without a discount                0      56,104
  Tax charged after discount                         0      99,998
```

Sampling finds the naive engine's bugs quickly; it can never show the verified engine
has none. That is the proof's job.

**Exercise:** point the script at `02_usecase_as_given.dfy` mentally:
which of these mutants would survive there? (Most of them.)

## Harness engineering — make the rules enforceable

`AGENTS.md` is guidance. Show what turns it into enforcement:

* `scripts/verify.sh` fails on escape hatches before running the verifier.
* In CI, hash the human-owned part of the spec and fail if it changed without a new
  sign-off. A simple version: keep `spec/Checkout.dfy` under CODEOWNERS for the
  product owner and a principal engineer.
* Give the coding agent write access to method bodies only (a pre-edit hook that
  rejects diffs touching `requires` / `ensures` lines is a good live exercise).

## Step 5 — Compile to production

```bash
./scripts/build-core.sh       # verify → translate to C# → dotnet build
dotnet test backend           # tests beyond proof: adapter, boundary, store
```

Point out the trust boundary:

| Proved by Dafny | Tested, not proved |
| --- | --- |
| Quote, Reserve, Refund logic for every input | `VerifiedCheckout.cs` adapter (long ↔ BigInteger, precondition guards) |
| | The `lock` that makes each request atomic |
| | Prices, coupons, API wiring, React UI |
| | Distributed behaviour (needs TLA+ or P at the design level) |

## Where Rattle fits

Read `rattle/README.md`. The short version: Dafny is the right tool for these
business rules. The reservation **engine** behind Rule 4, rewritten as a no-GC,
fixed-width, in-place systems component with a verified compiler path, is where
Rattle earns its place. The Rattle code there is illustrative and uncompiled.

## Take-home exercises

1. Add Rule 6: “a refunded line returns the loyalty points it used, prorated”. Write
   the `ensures` first, then let an agent implement it.
2. Change `PointValue` to 50 cents. Which proofs still pass unchanged? Why?
3. Write a mutant that survives `spec/Checkout.dfy`. If you find one, you have found
   a spec gap: fix the spec and add the mutant to `scripts/spec-mutation.sh`.
