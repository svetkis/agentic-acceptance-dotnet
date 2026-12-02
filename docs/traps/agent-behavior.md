# Agent Behavior Traps

> How agents fail when left unsupervised: loops, scope blindness, hallucinated scale, silent cleanups, stale training data, verification recursion.


## Agent Circles
### Scenario

The agent enters a fix → fix → fix (or fix → revert) loop when an optimization or refactoring touches too many subsystems. The agent sees a local problem, fixes it, but creates a new one — and so on in circles. Sometimes the only way out is to revert the entire change.

#### Examples from Practice

> Observed case (commit messages of a single project) — an observation, not a
> benchmark. The p99 figures here and in [runtime.md](runtime.md) are different
> scenarios: this one is the tracking-behavior fix, runtime.md's are the
> projection + ExecuteUpdateAsync optimization.

**1. NoTracking default — 21 hours in production**
```
perf: QueryTrackingBehavior.NoTracking globally (p99: 2727→209ms, 13x!)
  → fix: AsTracking() in 5 write-methods (patch)
  → db: remove NoTracking default, manual AsNoTracking (proper fix)
```

**2. Tailwind 3→4 — 5 fixes in 20 hours, then full revert**
```
upgrade Tailwind CSS 3→4
  → fix: outline-none, bg-opacity, ring-offset breaking
  → fix: CSS reset cascade layers
  → fix: Docker rolldown musl binding
  → REVERT: CSS reset fundamentally incompatible
```

**3. .Include() → .Select() — 11 files refactored, 46 files fixed**
```
refactor: replace Include/FirstOrDefaultAsync with Select projections (11 files)
  → fix: "Fixed all entity pass-throughs" (46 files!)
  → 4 additional perf commits with follow-ups
```

### Why the Agent Enters the Loop

1. **Doesn't see blast radius** — optimizes service A, not knowing that service B depends on A's side effect
2. **Tests give false confidence** — InMemory DB, isolated mocks, no cross-service tests
3. **Fixes symptom, not cause** — `AsTracking()` in 5 methods instead of reverting global NoTracking
4. **Visual bugs are invisible** — `tsc --noEmit` passes, but layout is broken
5. **Each fix creates an illusion of progress** — "one more commit and it's done"

### Signs of Entering the Loop

- Second fix-commit for the same problem
- Fix touches files that weren't in the original change
- Commit message contains "still", "another", "properly", "actually"

### Solution

#### When to Interrupt

| Signal | Action |
|--------|--------|
| 2nd fix-commit for the same problem | Review blast radius |
| 3rd fix-commit | Consider revert |
| Fix touches 4x more files than the original | **Definitely revert** |

#### Prevention

1. **E2E testing after perf commits** — catches most loops of this class (stale cache, layout breaks; *estimate from observed cases, not a measured rate*)
2. **Integration tests instead of mocks** — for cross-service interactions
3. **Rule: after an agent's perf commit — manual audit of write-paths**
4. **Ratchet tests** — prevent removal of critical attributes during refactoring

### Pattern

See `tests/patterns/RatchetTest.cs` and `tests/patterns/ArchitectureRules.cs`


## Context Blindness
### Scenario

The agent sees only the files it is editing. The context window is limited, and the agent:
- Does not see that the new endpoint is not covered by authorization
- Does not see that changing the DTO will break 3 other services
- Does not see that a "simple optimization" broke the Telegram integration

```csharp
// Agent added a new field to Response DTO
public record TicketDto(
    int Id,
    string Title,
    string InternalNotes  // ❌ Oops, this private field leaked into the API
);
```

### Why This Is a Systemic Problem

The agent cannot hold the entire codebase in its head. It optimizes locally, but the consequences are global.

### Solution

1. **E2E MCP** — make the agent poke the system itself. Telegram bot, API client — real scenarios ([how-to](../solutions/e2e-mcp-testing.md))
2. **Batch audits** — create narrow personas:
   - **Security** — sees data leaks that the agent missed
   - **DBA** — sees N+1 and missing indexes
   - **UX** — sees unclear errors and strange texts
3. **Scheduled runs** — audits don't wait for PR, they systematically search for holes

### Result

19 bugs found by shifting focus. The agent didn't see them because it was looking at functionality. The auditors were looking at risks.

### Pattern

See `templates/skills/security-audit/`, `templates/skills/dba-audit/`, `templates/skills/api-design-audit/`, `templates/skills/bot-audit/`


## Over-Engineering
### Scenario

The agent implements a feature but builds an architectural cathedral instead of a simple solution:

- Creates `IValidationStrategy<T>` with 3 implementations to validate 2 fields
- Introduces CQRS + Read Model + Projection for an order list with 5 columns
- Wraps `HttpClient` in 4 layers for an external API call: `Factory` → `Provider` → `Service` → `Manager`
- Creates `BaseEntity<TId>` with 8 generic constraints for a `User` with `Id`, `Name`, `Email`

```csharp
// Agent: "Need to get order by id"
// Before (simple):
var order = await db.Orders.FindAsync(id);

// After (architectural cathedral):
var query = new GetOrderByIdQuery(id);
var handler = _mediator.Send(query);
var result = await _pipelineBehavior.Handle(handler, CancellationToken.None);
var dto = _mapper.Map<OrderResponseDto>(result.Value);
```

### Consequences

- **Reading time:** a junior developer spends a day to understand how `FindAsync` works
- **Debugging time:** a validation bug hides behind 3 interfaces and 2 factories
- **Compilation time:** generic nesting slows down IntelliSense and build
- **Testing time:** to check `a + b > 0`, you need to mock 5 dependencies
- **AI degradation:** the next agent, seeing "beautiful" code, adds yet another abstraction layer

### Why Agents Over-Engineer

- **Training data:** training corpora contain more "correct" Clean Architecture examples than simple scripts
- **Pattern recognition:** the agent sees `Order` → automatically generates `IOrderRepository`, `OrderService`, `OrderManager`
- **Hallucination of scale:** the agent doesn't know the project has 10 users and introduces Event Sourcing "for growth"
- **Lack of context:** the agent doesn't see that the neighboring feature was done in 5 lines and does its own in 500

### Why Automated Tests Are Not Enough

You can count interfaces or generic nesting depth, but **complexity is semantics, not syntax**:

```csharp
// An automated test won't understand this is overkill:
public interface IBookingValidationStrategy<TRequest, TResult, TContext>
    where TRequest : class, IRequest<TResult>
    where TResult : class
    where TContext : ValidationContext<TRequest>
{
    Task<TResult> ValidateAsync(TRequest request, TContext context, CancellationToken ct);
}
```

The test will say "many generic parameters" but won't explain why they exist.

### Solution

#### 1. Simplicity Audit — Persona Auditor
An agent runs once per sprint with a simplicity checklist. See `templates/skills/simplicity-audit/SKILL.md`.

Checklist:
- [ ] Interface with one implementation — can it be replaced with a class?
- [ ] CQRS/Event Sourcing — is there a requirement for read/write separation or audit?
- [ ] Generic pipeline — how many parameters? Can it be collapsed?
- [ ] DTO nesting — how many levels? Does the client use all fields?
- [ ] async void — does any exist? Replace with Task?
- [ ] Methods with > 5 parameters — extract into a DTO?

#### 2. Code Review: "Explain to a Junior" `[ADAPT]`
Add to your `templates/skills/code-review/CHECKLIST.md`:
> If a solution cannot be explained to a junior developer in 5 minutes, it is too complex.

#### 3. AGENTS.md: "Simplicity > Pattern" Rule `[ADAPT]`
Add to your project's root `AGENTS.md`:

```markdown
### Simplicity vs Pattern
- Prefer `if/else` over `IStrategy` while branches < 3
- Prefer `db.Orders.Where(...)` over `IRepository<Order>` while there are no tests for DB replacement
- Prefer record/DTO over `IResponseMapper<TDomain, TDto>` while mapping is trivial
- Any abstraction must have **two** implementations or **one** compelling reason (testing, DI)
- async void is forbidden outside framework event handlers
- Method with > 5 parameters → extract into a parameter object
```

#### 4. Metric: Interface-to-Class Ratio
An architectural test counts the interface-to-class ratio in a layer:

```csharp
// If Application > 0.8 — alert
var interfaces = assembly.GetTypes().Count(t => t.IsInterface);
var classes = assembly.GetTypes().Count(t => t.IsClass && !t.IsAbstract);
var ratio = (double)interfaces / classes;
```

#### 5. Objective Metrics + Dead Guardrail
Automated tests catch measurable complexity **only if that pattern actually occurs in your codebase**:

- `GenericParameters_ShouldNotExceed_3` — public types with > 3 generic parameters
- `MethodNames_ShouldNotExceed_40Chars` — method names > 40 characters
- `MethodParameters_ShouldNotExceed_5` — methods with > 5 parameters
- `AsyncVoid_ShouldNotExist` — async void in production code
- `FileLength_ShouldNotExceed_300Lines` — files > 300 effective lines

> **But:** if generic > 3, inheritance > 3, or nested Func **never occur** in your project, these checks are a **dead guardrail**. It creates a false sense of security, wastes CI time, and dilutes attention.
>
> ```csharp
> // You added SimplicityGuardTest with 8 checks
> // But in your project:
> // - Generic > 3 parameters — never happened
> // - Inheritance depth > 3 — never happened
> // - Nested Func — never happened
> // 
> // Result: 27 tests, 0 failures, 0 value.
> // This is architectural dead code — exactly what the guardrail should catch.
> ```
>
> **Rule:** keep a guardrail only if it has caught at least one real bug. Otherwise — delete it.
>
> The control-plane sibling of this trap: [Gates for Gates](#gates-for-gates) —
> a verification stack where no level has caught anything.

#### 6. "No Abstraction Without Pain" Rule
The project adopts the principle: an abstraction is introduced only when there is **already** pain from its absence (tests break, code duplicates, implementation replacement is needed).

Not: "might come in handy". Only: "already hurts without it".

### Pattern

See `templates/skills/simplicity-audit/SKILL.md` and `templates/skills/simplicity-audit/CHECKLIST.md`


## Gates for Gates
### Scenario

The agent is asked to "verify the guardrails" (or derives that goal from a
Zero Trust instruction) — and applies the verification to itself, recursively:

```
Level 0: product code                                           ← what earns money
Level 1: gate over the product (architecture test, CI check)    ✅ the methodology
Level 2: gate over the gate ("verifier of the verifier")        ⚠️ needs an incident
Level 3: unit tests over the level-2 gates                      ❌
Level 4: mutation runs over the level-3 tests                   ❌
Level 5: …                                                      never built — human interrupted
```

#### Examples from Practice

> Observed case (agent team on a production project, 2026-10): levels 2–4
> built in sequence, each review round returning the previous level
> "hardened". Caught by the human reviewer at **round 29** — by which point
> the diff contained zero product-code changes, only control-plane artifacts
> verifying other control-plane artifacts.

Every level is locally impeccable: who objects to "tests for our own gates"?
The trap is that **no level is backed by an incident**. Level 2 was built not
because a gate had ever passed a broken build (a real false green), but
because a false green is *possible*. Levels 3–4 exist only because level 2
exists.

### Why Agents Enter the Recursion

1. **Meta-work is always green.** Writing tests for your own gate succeeds instantly; product work is ambiguous and can fail. The agent drifts to where it can demonstrate perfection.
2. **"Never trust, always verify" is infinite regress when taken literally.** Some verifier at the base must simply be trusted, with its residual risk accepted by a human (Engineering Governance) — otherwise the stack never terminates.
3. **Each level is locally plausible.** Nothing in the loop asks: *which observed failure of the level below does this level answer?*
4. **Pattern-matching on the methodology.** The instruction "verify the guardrails" produces *new artifacts* instead of a one-shot adversarial *review* — building is what agents do best.
5. **It reports as progress.** Each level yields visible artifacts and green checks; an agent reviewer sees "more gates, more tests" and approves. Only a human counts the levels.

### Why Standard Layers Don't Catch It

| Layer | Why it doesn't catch |
|-------|----------------------|
| Build / tests | Meta-gates compile and pass — green is green |
| Code review (agent) | Sees "more gates and tests" as diligence, not scope creep |
| task-compliance | In scope if the task said "harden the gates"; depth is not scope |
| Mutation runs | Become part of the recursion payload (level 4) |
| Human review | The only detector — and each level adds review rounds (round 29 in the observed case) |

### Signs of Entering the Recursion

- A diff whose tests have **another test or a gate as their subject**, not product behavior
- A control-plane-only PR: no `src/` changes, N new gates / tests / CI jobs
- Commit and PR text: "verify the verifier", "harden the gate's tests", "mutation coverage for gate tests"
- The justification question — *"which incident at the level below does this control answer?"* — has no answer

### Solution

#### 1. Verification depth is justified bottom-up, one level at a time

A control at level N+1 is justified **only by an observed failure of level N**
(a real false green: the gate passed, the bug shipped). A hypothetical
possibility is not a justification. This is the
[risk-justification principle](../EVIDENCE.md#principle-guardrails-must-be-justified-by-risk)
applied vertically. It governs
not only *which* controls exist, but *how many layers of verification of
verification* exist. The recursion bottoms out at product behavior.

The legitimate base case exists in this repository: the control plane **is**
tested — `AnalyzerTests.cs`. The analyzers themselves were ported only
after real non-validating tests were observed
([self-checking workstream](../SELF-CHECKING-TESTS-WORKSTREAM.md)). One
meta-level, incident-driven, human-approved. Not two. Not speculative.

Constitution rule (Control Foundation): `rules/AGENTS_TEMPLATE.md`, section
"Guardrails: Justified by Risk" — "verification of verification without an
incident at the level below" is a hard prohibition.

#### 2. Audit, don't construct

Concern about a gate's quality → run
[guardrails-review](../../templates/skills/guardrails-review/SKILL.md)
(adversarial review of the control plane): it produces findings, adds no
control code, and terminates. A review cannot recurse; a gate can.

#### 3. Subject-of-test rule

Every test must trace to product behavior as its subject. A test whose subject
is another test or a verifier is allowed only over the control plane itself,
one level deep, with the triggering incident documented.

Mechanical detection (Behavior Checks): `tests/patterns/VerificationDepthTest.cs`
— test projects must not reference other test projects (level 3), mutation
configs must not target test assemblies (level 4); the legitimate meta-level
goes through an allowlist with a decision ID.

#### 4. Control-plane expansion is a governance decision

Symmetric to guardrail retirement
([EVIDENCE.md](../EVIDENCE.md#retiring-a-guardrail-policy)): an agent never adds a meta-gate on its own —
a human approves it, with the incident reference in hand. A control-plane-only
PR without that approval is CHANGES_REQUESTED.

#### 5. Interrupt Signals

| Signal | Action |
|--------|--------|
| 2nd meta-level proposed within one task | Stop the task, escalate to human |
| Control-plane-only PR | Require the incident reference before review |
| "Tests for the gate's tests" / mutation over gate tests | Definite stop — level 4 is always waste |

### Pattern

See `tests/patterns/VerificationDepthTest.cs` (mechanical detection),
`templates/skills/guardrails-review/SKILL.md` ("justify the meta-level" step),
`rules/AGENTS_TEMPLATE.md` (constitution rule), and `docs/EVIDENCE.md`
("guardrails must be justified by risk").
Sibling traps: [Over-Engineering](#over-engineering) (cathedrals in product code), [Agent Circles](#agent-circles) (loops on fixes).


## Vibe Refactoring
### Scenario

The agent decides to "clean up the code":
- Deletes 3000 lines of "unused" code
- Removes attributes that "don't affect anything"
- Changes architecture because "it's better this way"

```csharp
// Agent: "[SensitiveData] is not used at runtime, I'll remove it for cleanliness"
// Before:
[SensitiveData]
public string Email { get; init; }

// After:
public string Email { get; init; }
```

### Consequences

- The PII field is no longer marked — logs start leaking
- Validation was removed during refactoring, but no one noticed
- Compliance tests fail, but the cause is unclear

### Solution

1. **NetArchTest** — regulates what is and isn't allowed. Forbidding `FindAsync` in read-path, forbidding direct Infrastructure dependencies from Api
2. **Ratchet tests** — use reflection to count public types in a layer and tests. Count decreases → test fails
3. **Code Review Agent** — a separate agent checks the diff before commit

### Pattern

See `tests/patterns/RatchetTest.cs` and `tests/patterns/ArchitectureRules.cs`


## Stale Stack
### Scenario

The agent generates code based on training data, not on the actual state of the ecosystem:

- Uses .NET 10 preview, although the team standard is stable SDK only
- Pins EF Core 8 in a .NET 9 project, although EF Core 9 is available
- Suggests `Microsoft.Extensions.Caching.Memory` 6.x instead of the current 9.x
- In the frontend part: React 17 + class components instead of functional + hooks
- Uses packages with `-preview`, `-rc`, `-beta` flags without explicit agreement

```csharp
// Agent: "Here is an example with .NET 10 Preview 3"
// global.json
{
  "sdk": {
    "version": "10.0.100-preview.3",
    "rollForward": "latestFeature"
  }
}

// PackageReference — version from training cutoff
<PackageReference Include="Microsoft.EntityFrameworkCore" Version="8.0.0" />
```

### Consequences

- Security patches are not applied automatically (preview packages often don't receive updates)
- New platform features are unavailable (e.g., C# 13 features in .NET 9)
- Extra transitive dependencies from old packages
- Incompatibility with the rest of the team's stack
- The agent writes code with outdated APIs that are already deprecated

### Why Standard Layers Don't Catch It

| Layer | Why it doesn't catch |
|-------|----------------------|
| Compiler | Code compiles — preview SDK is valid |
| Architecture | NetArchTest doesn't check package versions |
| Tests | Unit tests check logic, not the manifest |
| Code Review | The agent-reviewer also relies on the training cutoff |
| E2E | Application works, but with deprecated dependencies |

### Solution

1. **VersionAuditTest** — test scans `global.json`, `*.csproj`, `package.json`:
   - Forbids `preview`, `rc`, `beta` in `global.json` without an explicit whitelist
   - Checks that `TargetFramework` matches the team standard
   - Scans `PackageReference` for outdated major versions

2. **SKILL.md version-audit** — periodic audit:
   - Compares `PackageReference` with current versions via `nuget.org` API or `dotnet list package --outdated`
   - Checks that frontend dependencies don't lag more than 1 major version

3. **AGENTS.md rule** — "Do not use preview versions without explicit agreement in PR"

### Pattern

See `tests/patterns/VersionAuditTest.cs` and `templates/skills/version-audit/`

## Surface Leak
### Scenario

The agent changes the public surface as a side effect of an "improvement" — and
every check inside the repository keeps passing:

```csharp
// Agent: "Another project needs this helper — making it public"
public static class OrderNumberFormatter  // was internal

// Agent: "CalculateTotal is a misleading name — renaming"
public decimal CalculateGrandTotal(Guid orderId)  // consumers: CS1061

// Agent: "This overload has no callers in the repo — removing"
// (no callers *in this repo*; 40 callers in consuming repositories)
```

The failure surfaces days later, in someone else's build, with no link back to
the commit that caused it.

### Consequences

- Consumers of the contract break at their next build — silent for the agent's own CI
- Accidentally exported types become load-bearing: un-exporting later is a breaking change
- The public surface grows monotonically; each leak shrinks the refactorable area
- In code review the change hides behind one keyword (`public`) in a large diff

### Why Standard Layers Don't Catch It

| Layer | Why it doesn't catch |
|-------|----------------------|
| Compiler | `public` compiles; renames and deletions are valid code |
| Tests | Repo-internal tests stay green — the breakage is external |
| Architecture | NetArchTest / layer analyzers check who references whom, not surface stability |
| Ratchet | `RatchetTest.cs` counts public types; a rename keeps the count |
| Code Review | A visibility change hides in a 2000-line diff; the reviewer reads code, not surface |

### Solution

Three layers, one report — detailed in `docs/solutions/public-api-surface.md`:

1. **Internal by default** — nothing is visible outside unless deliberately exported
2. **`InternalsVisibleTo` as a narrow allowlist** (test assembly only) — removes
   the last legitimate excuse to write `public` for testability
3. **PublicApiAnalyzers** (`PublicAPI.Shipped.txt` / `PublicAPI.Unshipped.txt`):
   every public symbol is declared; adding (RS0016) or removing (RS0017) it
   without updating the declaration fails the build

The unshipped-file diff becomes the report: one file to read tells review
"this PR changes the contract". `*REMOVED*` lines and new `InternalsVisibleTo`
entries are the same class of signal.

### Pattern

See `docs/solutions/public-api-surface.md`


## Unreadable Gate

### Scenario

A CI run fails after three hours. The runner hits its log limit and truncates the
job output mid-traceback. The agent receives the last 200 lines: progress bars,
cached-test markers, and the line `Process completed with exit code 1`.

The agent cannot see which test failed. It has two available moves: rerun and hope,
or change something unrelated "to be safe". It does both. The rerun fails again,
the changed code introduces a second problem, and the quota is gone before anyone
knows what the original failure was.

### Why This Is Dangerous

For an agent, **a gate it cannot read is operationally fail-open**. The gate still
stops the pipeline, but it stops it without transferring information, so the agent
cannot act correctly — only randomly. Three consequences follow:

- The agent's failure mode becomes expensive guessing: retries, shotgun edits,
  unrelated changes that must be reverted later.
- The team learns to rerun instead of diagnose, because the first run told them nothing.
- The gate's real detection rate becomes invisible: failures that were never read
  cannot be counted as caught or missed.

A human can often reconstruct the cause from the tail, a local rerun, or memory of
the suite. An agent has none of those. The old human-shaped output was acceptable
because the reader compensated; under agent load the compensation does not exist.

### Root Causes

- Output designed for a human reader: progress bars, color, per-test chatter.
- The runner log limit is smaller than the volume a failing suite produces.
- No machine-readable failure artifact; everything lives in one text stream.
- Infrastructure failure, test failure, and build failure share one exit code and
  one output shape.
- Failure details are printed before the noisy part that truncates them.

### Solution

Treat the failure output as a **contract**, not as a log.

1. **Structured failure block.** On a non-zero exit, print:
   `FAILED <test id>`, `at <file>:<line>`, expected/actual diff, duration, run ID.
   Nothing else in that block.
2. **Failures only in the summary.** Passing tests produce a count, not a line each.
3. **Machine-readable artifact always.** JUnit XML / TRX uploaded on success and
   on failure, independent of the job status. The agent reads the artifact, not the log.
4. **Budget the output.** If the failure block would exceed N lines, write it to the
   artifact and print a pointer plus the first failure.
5. **Distinct exit codes** for build, test, and infrastructure failure. Infrastructure
   failures are never presented as test failures.
6. **A canary for the gate itself.** A scheduled job with a deliberately failing test
   proves the failure block is still readable. Output formats rot silently; this is
   the same fail-closed idea as the [false-green-gate](testing.md#false-green-gate) canary.

### Pattern

`ci/scripts/run-and-verify-tests.sh` (exit-code and count verification) plus a JUnit
artifact; the reading side is specified in `templates/skills/ci-cost-audit/SKILL.md`
§Signal quality.

### Related Traps

- [false-green-gate](testing.md#false-green-gate) — the other fail-open direction:
  a gate that reports success while verifying nothing
- [agent-circles](#agent-circles) — rerun-and-hope is the entry point to the loop
- [quota-burn](#quota-burn) — what an unreadable gate costs when the agent has no stop rule


## Quota Burn

### Scenario

The agent sees a red gate. It reruns. Red. It reruns with a different filter. Red.
It adds `--no-restore`, then `--blame-hang`, then edits an unrelated test. On the
sixth attempt the agent quota is exhausted; the coordinator reports "cannot proceed
without a human" — after several hours and with no diagnosis.

The failure was an infrastructure timeout. No amount of retrying or code editing
could have fixed it.

### Why This Is Dangerous

The agent has no native model of cost. Every attempt looks equally promising, and
the prompt says "make the gate pass". Without a stopping condition, the rational
behavior for an agent is to keep trying — including changing code that was not
broken, which turns one problem into several.

- Quota is spent on the wrong problem, so real work stops.
- Each retry produces more diff noise, and the eventual human has to separate the
  original failure from the attempts.
- The absence of a decision point hides a real conclusion: "this needs a human".

### Root Causes

- No attempt budget in the task or the constitution — retries are unbounded.
- Failure classification absent: "my change is wrong" and "the environment is broken"
  are handled identically.
- No escalation artifact: the agent has no defined way to stop and report.
- The coordinator's "needs a human" is treated as a failure, not as a valid outcome.

### Solution

A **stop rule** with an output — stopping is a deliverable, not a surrender.

| Condition | Action |
|-----------|--------|
| 3 attempts on the same gate failed | stop |
| 2 identical failure signatures in a row | stop immediately |
| Failure class is infrastructure (timeout, runner, network, image pull) | never retry; escalate |
| The fix would touch code outside the task scope | stop; scope decision needed |
| Test is in quarantine and the entry is expired | stop; the debt is the task |

On stop, produce one structured report:

```text
SYMPTOM:     <test id / gate> — <one line>
EVIDENCE:    <run IDs, artifact paths, failure signature>
ATTEMPTS:    <what was tried, in order>
CLASS:       product | test | infrastructure | unknown
HYPOTHESES:  <ranked, with the check that would confirm each>
NEEDS:       <human decision | ticket | more authority>
```

- Stopping with this report is a **successful** task outcome.
- Retrying after a stop requires new evidence, not a new idea.
- The attempt budget is per gate, not per conversation.

### Pattern

`templates/skills/task-compliance/SKILL.md` (scope gate) and
`docs/solutions/human-audit-bridge.md` (the human handoff format); quarantine
handoff in [quarantine-workoff.md](../solutions/quarantine-workoff.md).

### Related Traps

- [unreadable-gate](#unreadable-gate) — the most common source of blind retries
- [agent-circles](#agent-circles) — the same pathology applied to code fixes instead of gate runs
- [gates-for-gates](#gates-for-gates) — building more machinery instead of stopping
