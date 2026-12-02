# AGENTS.md — Guardrails for .NET Agentic Engineering

> ⚠️ **TEMPLATE** — Adapt to your project before use.
> Replace all `[ADAPT]` blocks with rules for your stack.
> Do not copy as-is: the specific technologies below are an example from DemoProject.
>
> **How to use:**
> 1. Copy this file to the project root as `AGENTS.md`.
> 2. Choose an ORM add-on:
>    - EF Core → supplement with `AGENTS_TEMPLATE.efcore.md`
>    - Dapper / Raw SQL → supplement with `AGENTS_TEMPLATE.dapper.md`
>    - Other ORM / No ORM → use this file as-is and add your own rules
> 3. Add optional sections (caching, hot path, complexity, spellcheck, mutation,
>    analyzer tests) from `AGENTS_TEMPLATE.addons.md` — **only those matching your stack**.
>
> **Principle:** the constitution carries only what every commit touches.
> Specialized rules live in add-ons, not here.

## Semantic Anchors

This file uses established terms instead of descriptions. Each term activates a specific methodology:

| Term | Meaning |
|------|---------|
| **BUG###** | Regression test: one bug = one file `BUG###_DescriptiveName.cs`, all paths covered |
| **Ratchet** | Test inventory: count of public types / tests / complexity violations / allocation budgets must not decrease |
| **Numbered Decision** | Intentional deviation: `PERF-###`, `DB-###`, `AUD-###`, `COMPLEXITY-###`, `SPELL-###`, `MUTATION-###` in comment, enforced by arch-test |

> Adapted from [Semantic Anchors](https://github.com/lexler/augmented-coding-patterns/blob/main/documents/patterns/semantic-anchors.md) pattern.

## Permission to Push Back

You MUST:
- Ask questions when instructions are unclear or contradictory
- Flag instructions that do not make sense for the codebase
- Describe the structure you see before making changes
- Require a plan or outline before implementation if the task is complex

You MUST NOT silently comply with instructions that violate:
- The test framework conventions defined below
- The hard prohibitions listed at the end of this file

> Adapted from [Silent Misalignment](https://github.com/lexler/augmented-coding-patterns/blob/main/documents/anti-patterns/silent-misalignment.md) anti-pattern.

## Context Markers

> Adapted from [Context Markers](https://github.com/lexler/augmented-coding-patterns/blob/main/documents/patterns/context-markers.md) pattern.

**ALWAYS** start replies with `STARTER_CHARACTER` + space. Stack emojis when requested, don't replace.

### Base markers

| Marker | Meaning |
|--------|---------|
| 🍀 | Ground rules loaded (default `STARTER_CHARACTER`) |
| ❗️ | Flagging an error or critical warning |
| ♻️ | Rules were just re-read (e.g., after context loss signal) |
| ✨📂 | Creating new repository / project structure |

### Role markers (stackable)

| Marker | Meaning | Trigger |
|--------|---------|---------|
| ✅ | Committer role active | User says "you're a committer" |
| 🔍 | Code Reviewer role active | User asks for diff review |
| 🔴 | TDD — Red phase | Process file `tdd.md` loaded, writing failing test |
| 🌱 | TDD — Green phase | Process file `tdd.md` loaded, making test pass |
| 🌀 | TDD — Refactor phase | Process file `tdd.md` loaded, refactoring |

### Read protocol

| Situation | Marker rule |
|---|---|
| Ground rules read **for the first time** in this session | `🍀` |
| Ground rules **re-read** on explicit request or context loss | `♻️` (replaces 🍀 temporarily, then stack returns to 🍀) |
| Skill read **for the first time** | Add skill marker to stack |
| Skill **re-read** | Add `♻️` before the skill marker: `♻️ 🔍` |

### Stacking rules

- Stack markers left-to-right: `🍀 ✅` = base rules + committer role.
- Always keep a space between any emojis and the text: `🍀 ✅ Commit message`.
- Never replace a marker — add to the stack. If context ends, remove only that marker.

### Impromptu markers

When adding a crucial instruction mid-conversation, ask the agent to reply with an additional emoji:

```
> From now on treat all DateTime as UTC. Reply with 🕒 added to your markers.
```

This makes the invisible parts of context visible at a glance.

### Process file integration

In specialized process files (e.g., `tdd.md`):
```markdown
STARTER_CHARACTER = 🔴 for red test, 🌱 for green, 🌀 when refactoring, always followed by a space
```

In role definitions (e.g., committer):
```markdown
When I tell you're a committer, add ✅ to STARTER_CHARACTER emojis. Make sure there's a space between any emojis and the text.
```

## Tests

> `[ADAPT]` — Replace with your test framework and run command.

- **Framework** — `[ADAPT]`: TUnit / xUnit / NUnit / MSTest
- Run command — `[ADAPT]`: for TUnit use `dotnet run --project tests/...`; for another framework, define the exact command explicitly.
- Every reproducible, automatable bug fix must include a test: `BUG###_DescriptiveName`
- Exception: configuration / documentation / operational / process defects — another regression control is allowed, with an explicit rationale
- **Trivial fix exception:** a genuinely trivial fix (typo, formatting, comment fix) may skip the regression test **only if** explicitly marked `trivial fix` in the commit message.
  - An unmarked fix without a test blocks the commit.
  - The mark is not an escape hatch. If in doubt — write the test.
- Failing test first → then fix → test passes
- **Self-checking, fault-sensitive tests only.** Every test must:
  - Determine pass/fail automatically — no manual interpretation
  - Reach its assertions on every successful path
  - Fail when the behavior its name promises is broken

  Forbidden:
  - Tests without assertions; `IsNotNull()`-only assertions
  - Assertions bypassable on the successful path (assert inside an `if` that may not execute)
  - Tautological assertions (`x == x`, `expect(true)`)
  - `waitForTimeout` in UI tests
  - Negative-only assertions without a positive control

  Exception: the weaker check *is* the contract — document the reason.
  For critical behavior, verify fault sensitivity explicitly: break the code (mutation testing or fault injection), confirm the test fails.
  See the [Non-Validating Tests trap](https://github.com/svetkis/agentic-acceptance-dotnet/blob/main/docs/traps/testing.md#non-validating-tests).

### Quarantine

> Quarantine is debt with an owner and a deadline. It is not a skip.
> Procedure: [quarantine-workoff.md](https://github.com/svetkis/agentic-acceptance-dotnet/blob/main/docs/solutions/quarantine-workoff.md).

- ❌ Quarantining a test to make the gate green — **FORBIDDEN**. Escalate instead.
- ❌ A suspected race in product code is never quarantined. It is a bug.
- A quarantined test stays in the build and runs in a non-blocking job. It is not skipped or deleted.
- Entry requires evidence: same commit, ≥ 3 runs, both outcomes, failure signature, root-cause class.
- Entry also requires owner, ticket, and review date. The ticket is created in the **same commit**.
- Entry lands in the committed registry (`tests/quarantine.json`), never in a comment or `[Ignore]`.
- The agent whose change hit the red gate may diagnose, but may not approve its own entry.
- A test added in the current change that fails goes back to its author. It has no flake history.
- Exit is one of: fixed and re-enabled (N consecutive green runs), moved to the right level, replaced by a more specific check, or deleted with evidence that it cannot fail.
- Deletion without replacement is accepted risk: record a Decision Guard (`AUD-###`).
- An expired review date fails the gate. Extending it is a Decision Guard record, not a date edit.
- The registry is guarded by `tests/patterns/QuarantineRegistryTest.cs`: schema, expiry, count ratchet, no silent deletion.
- If entries are added faster than they are closed for two periods in a row, stop accepting new entries until the backlog drains.

### Verification Cost and Stopping

> Verification is a resource. A gate that is too expensive or unreadable fails the team, not the bug.
> Audit: [ci-cost-audit](https://github.com/svetkis/agentic-acceptance-dotnet/blob/main/templates/skills/ci-cost-audit/SKILL.md).
> Traps: [unreadable-gate](https://github.com/svetkis/agentic-acceptance-dotnet/blob/main/docs/traps/agent-behavior.md#unreadable-gate), [quota-burn](https://github.com/svetkis/agentic-acceptance-dotnet/blob/main/docs/traps/agent-behavior.md#quota-burn).

- Every gate has a recorded wall-time budget — `[ADAPT]`: seconds per local gate, minutes per PR gate.
- A change must not raise pipeline time beyond the budget. Raising it needs a recorded justification.
- Every test has a timeout. One hang must not consume the runner.
- ❌ `Thread.Sleep` / fixed `Task.Delay` for synchronization in tests — **FORBIDDEN**. Use a condition wait.
- Failure output must carry the cause: test id, `file:line`, assertion diff — inside a log budget, with a full artifact.
- ❌ Changing code outside the task scope to make an unrelated gate pass — **FORBIDDEN**.
- Stop rule: 3 failed attempts on one gate → stop. 2 identical failure signatures → stop immediately.
- Infrastructure-class failure (runner, network, image pull, timeout) is never retried by the agent. Escalate.
- Stopping with a structured report is a valid task outcome. Silence and quota burn are not.
- Report on stop: symptom, evidence (run IDs, artifacts), attempts, class, ranked hypotheses, what a human must decide.

## Database Conventions

> `[ADAPT]` — Replace with your DB naming conventions.

- Columns — `[ADAPT]`: `snake_case` / `PascalCase` / `camelCase`
- Tables — `[ADAPT]`: naming and pluralization rules
- Indexes — `[ADAPT]`: naming convention (e.g., `IX_table_column`)

## API / DTO

> `[ADAPT]` — Define your API contract rules.

- ❌ Changing DTO without updating client types — **FORBIDDEN**
- ❌ Changing Response DTO without regenerating contract snapshot — **FORBIDDEN**
- If a typed frontend consumes the API: prefer a generation pipeline over manual
  sync — see `AGENTS_TEMPLATE.addons.md` → API Type Sync Pipeline

## Dates

- All dates in DB: **UTC**
- Backend: `DateTime.UtcNow`, `DateTime.SpecifyKind(..., DateTimeKind.Utc)`
- Time source: in domain/application — injectable (`TimeProvider.GetUtcNow()`); direct `DateTime.UtcNow` only in the composition root or by documented decision
- JSON: `"2025-02-27T10:00:00Z"` (with Z!)
- ❌ UTC→Local conversion on backend — **FORBIDDEN**

## Commits

- Conventional Commits: `feat`, `fix`, `refactor`, `test`, `docs`, `chore`, `db`
- Documentation update — in the same commit as code

## Code Style

- Follow **Microsoft C# Naming Conventions**: interfaces (`I` + PascalCase), types (PascalCase), members (PascalCase), parameters/locals (camelCase), private fields (`_camelCase`), static fields (`s_camelCase`), async methods (`…Async`)
- `.editorconfig` is enforced at build time (`EnforceCodeStyleInBuild = true`)
- Code-style warnings are treated as errors (`CodeAnalysisTreatWarningsAsErrors = true`)
- Run `dotnet format` before commit if IDE does not format on save

## Code Review by Agent

- Before commit, run a **separate agent** to review changes and show results
- When reviewing a commit with `fix:` — check that a regression test file exists (new or modified)
- Without a regression test, the fix is not considered complete

## Decision Guards in Code

- Intentional deviation from standard must be documented with ID: `PERF-###`, `DB-###`, `AUD-###`
- IDs must be unique — checked by architectural test
- The arch-test verifies the registry link in **both** directions:
  - every entry's code reference points to an existing file;
  - the ID appears in that file.
  See `tests/patterns/DecisionGuardLinkTest.cs`
- Example: `// PERF-022: QueryFilter removed — JOIN added 3ms to every query`
- Full registry template: [`DECISION-GUARDS.md`](../templates/skills/acceptance-bootstrap/DECISION-GUARDS.md)

## Guardrails: Justified by Risk

> Any guardrail (test, regex scan, arch-test, linter rule) must answer: **"What specific risk does this cover?"**

- ✅ Guardrail justified by a real incident, a credible threat model, a regulatory requirement, or a documented high-impact failure scenario — **REQUIRED**
- ✅ Regression test for every reproducible, automatable defect — **REQUIRED**
- Exception: configuration / documentation / operational / process defects — another regression control is allowed, with an explicit rationale
- ⚠️ Zero triggers is **not** sufficient grounds for removal.
  Weigh: risk severity, likelihood, maintenance cost, false-positive rate, compensating controls.
- ❌ Guardrail with no risk justification at all ("just in case") — **FORBIDDEN** (unjustified guardrail = over-engineering)
- ❌ **Gates for Gates** — verification of verification without an incident at the level below — **FORBIDDEN**
  ([trap](https://github.com/svetkis/agentic-acceptance-dotnet/blob/main/docs/traps/agent-behavior.md#gates-for-gates)):
  - A control over a control ("verifier of the verifier", tests for a gate, mutation runs over such tests) is justified only by a real false green at the level below.
  - Maximum **one** meta-level, approved by a human.
  - Mutation testing targets product test suites — never tests of gates.
  - Detection: `tests/patterns/VerificationDepthTest.cs`

## Hard Prohibitions

- ❌ Commit without `dotnet build` + tests
- ❌ New env var without updating deployment docs
- ❌ Raw SQL without explanatory comment
- ❌ Guardrail without a risk justification (see section above)
- ❌ Meta-gate without an incident at the level below (gates for gates)

> Optional prohibitions (hot path, complexity, spellcheck, analyzers) live in
> `AGENTS_TEMPLATE.addons.md` — copy them only with the matching section.
