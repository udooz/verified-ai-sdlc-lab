# Rattle counterpart: where it really shines

> **Status: illustrative and uncompiled.** Rattle is a research preview. The syntax
> below follows the examples in the Sheik Axis article and Anthropic's public
> descriptions (`requires` / `ensures`, `#[total]`, `specs.` references, separate
> `src/`, `specs/`, `proofs/`). Check it against Anthropic's repository before
> presenting it as runnable code. Everything else in this workshop compiles and runs.

## The honest split

| Layer of the checkout feature | Best tool today | Why |
| --- | --- | --- |
| Promo stacking, loyalty, tax, refunds (business rules) | **Dafny** → C# | Rules change often, run inside a .NET service, need readable specs a product owner can sign. That is this repo. |
| Flash-sale stock reservation **engine** (the hot path behind Rule 4) | **Rattle** | Fixed-width integers, in-place mutation, no GC, no allocation, native binary, and a verified path down to machine code. |
| Proration maths shared by many services | **Lean / AnTT** lemma | A reusable theorem, not application code. |

The Dafny `Reserve` in `spec/Checkout.dfy` is correct for every input, but it is
written for clarity: immutable sequences, `BigInteger` counters, a copy per call,
and it runs on the .NET garbage-collected runtime through a compiler nobody proved.
That is fine at 50 orders a second. During a holiday flash sale with a million customers,
the reservation engine becomes a systems component, and that is where Rattle's
design choices pay off.

## 1. Rattle — the reservation engine (`src/reserve.rattle`)

Same contract as Dafny's Rule 4, but over a mutable buffer of `u32` counters,
with two phases (check, then commit) so nothing is written unless everything fits.

```rust
// src/reserve — implementation. Proof machinery is stripped from the binary.
pub struct Line { sku: u32, qty: u32 }

#[total]
pub fn reserve(stock: &mut [u32], lines: &[Line]) -> bool
    requires { forall i < lines.len(). lines[i].sku < stock.len() }
    ensures  { result <==> specs.available(old(stock), lines) }
    ensures  { result  ==> forall s < stock.len().
                             stock[s] == old(stock)[s] - specs.demand(lines, s) }
    ensures  { !result ==> stock == old(stock) }          // all-or-nothing
{
    // Phase 1: check aggregated demand without touching stock.
    // `need` is a fixed scratch buffer: no heap allocation on the hot path.
    let mut need: [u64; MAX_SKUS] = [0; MAX_SKUS];
    let mut i = 0;
    while i < lines.len()
        invariant { forall s < stock.len(). need[s] == specs.demand(lines[..i], s) }
        invariant { forall s < stock.len(). need[s] <= u32::MAX as u64 * i as u64 }  // no u64 overflow
    {
        let l = &lines[i];
        need[l.sku] = need[l.sku] + l.qty as u64;
        if need[l.sku] > stock[l.sku] as u64 { return false; }   // stock untouched
        i = i + 1;
    }

    // Phase 2: commit. Subtraction cannot underflow: phase 1 proved need[s] <= stock[s].
    let mut s = 0;
    while s < stock.len()
        invariant { forall t < s. stock[t] == old(stock)[t] - specs.demand(lines, t) }
        invariant { forall t >= s, t < stock.len(). stock[t] == old(stock)[t] }
    {
        stock[s] = stock[s] - need[s] as u32;
        s = s + 1;
    }
    true
}
```

What the proof obligations cover here that the Dafny/C# path does not:

* **Machine-integer overflow.** `u32` / `u64` arithmetic is checked for every
  input. Dafny's `int` is unbounded, so overflow is "solved" by paying for
  `BigInteger` at runtime.
* **Aliasing and in-place mutation.** `&mut [u32]` with `old(stock)` in the
  contract: the proof is about the actual buffer, not a copy.
* **No allocation on the hot path.** The scratch array is on the stack.
* **The compiler.** Rattle gives formal semantics at its MIR and verified back
  ends, so an optimisation pass cannot silently break the all-or-nothing
  guarantee. Dafny's guarantee stops at the generated C#; Roslyn and the JIT are trusted.
  (Rattle's source-to-MIR step is still trusted. No tool removes all trust.)

## 2. AnTT — the specification (`specs/Reserve`)

```text
demand : List Line → ℕ → ℕ
demand []        s = 0
demand (l :: ls) s = (if l.sku = s then l.qty else 0) + demand ls s

available : List ℕ → List Line → Prop
available stock lines = ∀ s < length stock, demand lines s ≤ stock[s]
```

The specification is the part a human signs. It is identical in meaning to
`Demand` / `Available` in `spec/Checkout.dfy`, which is the point: the business
rule is written once; the engines that satisfy it can differ.

## 3. Lean — reusable maths for Rule 5

Refunds in `spec/Checkout.dfy` are capped by a running total. A stronger,
reusable statement is that prorated floors never sum above what was paid:

```lean
theorem sum_floor_prorate_le (paid S : ℕ) (a : List ℕ) (h : a.sum = S) (hS : 0 < S) :
    (a.map (fun x => paid * x / S)).sum ≤ paid := by
  -- each term ≤ paid * x / S (real division); summing gives paid * S / S = paid
  sorry -- left as a workshop exercise; Mathlib has Nat.div_add_div_le style lemmas
```

The `sorry` is deliberate: in a real pipeline it would fail the verified build,
exactly like the escape-hatch rule in `AGENTS.md`.

## When to reach for which

* **Dafny**: business rules in C#, Java, Go, Python or JS services. Mature, today.
* **Verus**: the same idea if the service is already Rust.
* **Rattle**: low-level cores (reservation engines, ledgers, parsers, codecs)
  where you need machine-level guarantees and do not want to trust the compiler.
  Watch it; do not pilot it yet.
