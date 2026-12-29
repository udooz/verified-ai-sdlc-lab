# Verified checkout: an AI-SDLC + Dafny workshop sample

[![GitHub stars](https://img.shields.io/github/stars/udooz/verified-ai-sdlc-lab?style=social)](https://github.com/udooz/verified-ai-sdlc-lab/stargazers)
[![Read the article](https://img.shields.io/badge/Sheik%20Axis-read%20the%20article-c69a49)](https://notes.sheikaxis.com/p/anthropics-rattle-explained-in-9)
[![Open the workshop](https://img.shields.io/badge/workshop-open%20the%20guide-0B707A)](https://ai-verified-sdlc-lab.saxis.workers.dev)

**Hosted workshop:** https://ai-verified-sdlc-lab.saxis.workers.dev, the guide and workshop slides in your browser, nothing to install.

**Repository:** https://github.com/udooz/verified-ai-sdlc-lab · if this workshop helps you, please [★ star it on GitHub](https://github.com/udooz/verified-ai-sdlc-lab).

End-to-end sample for the **Stackable Promo, Loyalty Wallet and Inventory Reservation
Engine**: business rules specified and proved in **Microsoft Dafny**, compiled to
**C#**, served by **ASP.NET Core**, used by a **React** checkout. A deliberately
"AI-naive" engine runs beside it so every bug is visible in the UI. A **Rattle**
counterpart shows where Anthropic's language would earn its place.

Companion to the Sheik Axis article [*Anthropic's Rattle Explained in 9 Questions*](https://notes.sheikaxis.com/p/anthropics-rattle-explained-in-9).
The facilitator guide is [docs/WORKSHOP.md](docs/WORKSHOP.md).

```text
spec/Checkout.dfy ──dafny verify──▶ 23 proof obligations, 0 errors
        │
        └─dafny translate cs──▶ backend/Checkout.Verified  (generated C# + thin adapter)
                                        │
                                backend/Checkout.Api  (ASP.NET Core 10, :5080)
                                        │  /api  (+ /api/events SSE, /openapi/v1.json)
                                frontend  (React 19 + Liquid Glass UI, :5173)
```

## The five rules, proved
Example Use Case: A US shop selling headphones, e-readers, books, food and dresses lets customers stack coupons, pay with loyalty points, reserve stock and get refunds. Every step is a place where plausible AI-written code loses money.

| Rule | Where | Guarantee |
| --- | --- | --- |
| 1 Non-negative payable | `Quote` | `net >= 0 && payable >= 0` |
| 2 Discount cap | `Quote` | `promo + pointsUsed * PointValue <= Cap(subtotal)` (50%) |
| 3 Conservation of loyalty value | `Quote` | `remainingPoints == walletPoints - pointsUsed`, and points that buy nothing are not deducted |
| 4 Atomic stock reservation | `Reserve` | succeeds exactly when aggregated demand fits; otherwise stock unchanged; never negative |
| 5 Partial refund safety | `Refund` | prorated (`refund * subtotal <= paid * lineAmount`) and cumulative refunds `<= paid` |

Plus policy clauses that pin the customer's entitlement (so "give no discount" fails
verification) and an 18% tax (GST/VAT-style) charged after discount. Demo prices are in US dollars.

## Prerequisites

* .NET 10 SDK (pinned in `global.json`), plus the .NET 8 runtime (the Dafny 4.11 tool runs on it)
* Node.js 20+
* Z3 on your `PATH` (`brew install z3` on macOS)

## .NET 10 features used

| Feature | Where | Why it fits this workshop |
| --- | --- | --- |
| C# 14 extension members (`extension(...)` blocks, extension properties) | `VerifiedCheckout.cs` → `DafnyInterop` | BigInteger and Dafny-sequence plumbing reads as `promo.AsLong`, `lines.ToDafny()`; the adapter stays a list of preconditions |
| Built-in minimal-API validation (`AddValidation()` + DataAnnotations) | `Contracts.cs`, `Program.cs` | Request shape is checked before a handler runs: Design by Contract at the HTTP boundary |
| `JsonSerializerOptions.AllowDuplicateProperties = false` | `Program.cs` | `{"pointsToRedeem":0,"pointsToRedeem":900}` is refused instead of silently picking one |
| Server-Sent Events (`TypedResults.ServerSentEvents`) | `/api/events`, `Store.WatchAsync` | Every open browser sees stock, wallet and the ledger-corrupt flag change live |
| OpenAPI 3.1 document with XML doc comments | `/openapi/v1.json` | The API contract is published from the code |
| File-based apps (`dotnet run file.cs`, `#:project`) | `scripts/probe.cs` | One-file random probe: rule violations per engine, no project to set up |
| `TypedResults` unions, `TimeProvider`, `System.Threading.Lock`, collection expressions | API and store | Precise OpenAPI responses, testable time, the .NET 9+ lock type |

## Liquid Glass UI

The React app uses [Liquid Glass UI](https://liquidglass.onemorethink.dev/docs/installation)
(React 19, Tailwind CSS v4, `@/` alias). Its files are in
`frontend/src/components/liquid-glass/`, copied verbatim from the project's shadcn
registry (MIT): customise through props and classes only, never by editing them. To update:

```bash
cd frontend && npx shadcn@4.24.1 add https://liquidglass.onemorethink.dev/r/liquid-glass.json
```

Which component does what here: `GlassActionButton` places the verified order (the one
main action), `GlassSlideToConfirm` ships a naive order (a deliberate gesture),
`GlassSelect` picks coupons, `RangeSlider` redeems points, `GlassTabs` switches
Checkout/Orders, `GlassCard` holds products, `GlassButtonGroup` adds lines and steps
quantities, `GlassBadge` marks Proved/Naive, `GlassToaster` reports results.

## Run

```bash
git clone https://github.com/udooz/verified-ai-sdlc-lab.git
cd verified-ai-sdlc-lab
dotnet tool restore
./scripts/verify.sh
```

```bash
dotnet run --project backend/Checkout.Api
```

For npm - use `--registry=https://registry.npmjs.org/` - if you don't want to touch existing local npm registry.
```bash
cd frontend && npm install && npm run dev
```

Open http://localhost:5173 and click the scenario chips.

## Everyday commands

| Command | What it does |
| --- | --- |
| `./scripts/verify.sh` | Escape-hatch check + `dafny verify` |
| `./scripts/spec-mutation.sh` | Spec-strength eval: 6 realistic wrong implementations must all be rejected |
| `./scripts/build-core.sh` | Verify → regenerate C# → build the solution |
| `dotnet test backend` | Tests beyond proof: adapter, store, and the HTTP boundary (validation, duplicate JSON, OpenAPI, SSE) |
| `dotnet run scripts/probe.cs` | Random carts through both engines: rule violations per engine |

## Layout

```text
spec/Checkout.dfy                 verified core (human-owned contracts, AI-owned bodies)
spec/workshop/01_ai_naive.dfy     what an assistant writes first: fails verification
spec/workshop/02_usecase_as_given.dfy   verifies, but the spec is too weak (the "aha")
backend/Checkout.Verified/        generated C# + VerifiedCheckout.cs adapter (trusted boundary)
backend/Checkout.Api/             minimal API, in-memory store, NaiveCheckout.cs for contrast
backend/Checkout.Tests/           xUnit
frontend/                         React 19 checkout on Liquid Glass UI, Sheik Axis styling
rattle/README.md                  where Rattle shines (illustrative, uncompiled)
AGENTS.md                         rules for coding agents
docs/WORKSHOP.md                  facilitator guide, timings, exercises
docs/prompts/                     prompt for the verifier-driven fix loop
```

## What is and is not proved

Proved: the logic of `Quote`, `Reserve` and `Refund` for every input that meets
their preconditions. Not proved: the C# adapter, the request lock, pricing and
coupon lookup, the UI, the Dafny-to-C# compiler and the .NET runtime. Those are
tested. That split is the lesson.
