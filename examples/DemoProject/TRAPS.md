# DemoProject.Traps — Failing Demo for Agentic Acceptance

> **Intentionally broken code.** Every test here fails, demonstrating a guardrail in action.
>
> **Canonical source of truth for the trap count.** Other documents must not duplicate the number — link here instead.

## Run

```bash
cd examples/DemoProject
dotnet run --project tests/DemoProject.Traps.Tests
```

## Traps

| File | Violation | Guardrail |
|------|-----------|-----------|
| `MutableState.cs` | `public int Counter;` in Domain | `BeImmutableExternally` |
| `DomainLeakingToInfra.cs` | `using System.Net.Http` in Domain | `NotHaveDependencyOnAny` |
| `PaymentService.cs` | `using Orders` from `Payments` | `NotHaveDependenciesBetweenSlices` |
| `Modules/` (Orders→Payments→Shipping→Orders) | Cyclic dependencies between modules | `ArchUnitNET.BeFreeOfCycles` |
| `RawGuidEntity.cs` | `Guid Id` instead of strongly typed ID | `NotHaveDependencyOnAny("System.Guid")` |
| `AllocationBudgetHotspot.cs` | `new List<int>` in a method with `[HotPath]` | `AllocationBudgetTests` (baseline + 10%) |
| `DemoProject.Analyzers` sources (complexity > 3) | Methods over the cyclomatic complexity threshold | `ComplexityRatchetTests` |
| `DemoProject.Traps.PublicApi/` | Public helper never declared in the contract; shipped method renamed; another deleted | PublicApiAnalyzers — RS0016/RS0017 build errors |
| `DemoProject.Traps.TestHygiene/` | `Thread.Sleep` in test code | BannedApiAnalyzers — RS0030 build error, ban list scoped to the test project |

## Usage

1. Run the tests — you will see 7 failures (4 architecture with `IType.Explanation`, 1 with ArchUnitNET, 1 allocation budget, 1 complexity ratchet).
2. "Fix" a trap (remove the violation) — the test turns green.
3. Use it for team onboarding: "this is what a guardrail catches when an agent breaks the architecture".

## Build-Time Traps

Build-time guardrails demos are failing *builds*, not failing tests. Both projects
live outside `DemoProject.sln` on purpose — the solution must stay green.

### PublicApi

```bash
dotnet build traps-src/DemoProject.Traps.PublicApi
```

Expected: build failure with `error RS0016` (public symbols that leaked out undeclared) and
`error RS0017` (declared symbols that were renamed or deleted). The green counterpart is
`src/DemoProject.Domain/` — the same wiring with a fully declared surface (`PublicAPI.Shipped.txt`).

### TestHygiene

```bash
dotnet build traps-src/DemoProject.Traps.TestHygiene
```

Expected: build failure with `error RS0030` (a banned symbol: `Thread.Sleep`). The ban list
is scoped to this project, so production code that legitimately blocks is unaffected.
The fix is a condition wait with a timeout, not a longer sleep — the green counterpart is
any test that polls an observable or awaits a signal.

The `traps-guardrails` CI job verifies all three directions: trap tests fail, both trap
builds fail, and each fails with its expected diagnostic.
