# Quarantine Work-Off

> A test quarantine is debt with an owner and a deadline — not a state.
> Entry is cheap. Work-off is mandatory, scheduled, and measured.
>
> Trap: [Quarantine Without Exit](../traps/testing.md#quarantine-without-exit).
> Pattern: [QuarantineRegistryTest.cs](../../tests/patterns/QuarantineRegistryTest.cs).
> Constitution rules: [AGENTS_TEMPLATE.md §Quarantine](../../rules/AGENTS_TEMPLATE.md#tests).

## Purpose and non-goals

Define a quarantine that survives contact with agents:

- a failing test stops blocking the pipeline within minutes;
- the failure is diagnosed, not forgotten;
- coverage loss is bounded, visible, and reversible;
- the bucket cannot grow without a matching drain.

Non-goals: replacing flaky-test prevention (deterministic tests, condition waits,
pinned clocks), and replacing normal bug triage. A real defect never enters this
process — it becomes a bug.

## What quarantine is, and what it is not

| It is | It is not |
|-------|-----------|
| A recorded, bounded exclusion from the **blocking** gate | A skip, `[Ignore]`, or a deleted test |
| An entry in a machine-readable registry | A comment, a wiki page, a chat message |
| A task with an owner, ticket, and review date | A decision the failing agent makes for itself |
| Still executed, in a non-blocking job | Not executed at all |
| A temporary state with a forced exit | A place where tests go to live |

A quarantined test stays in the build and in a separate `continue-on-error` job.
Running it costs little and produces the evidence needed for restoration: pass rate
over N executions. A test that is not executed cannot be restored — only forgotten.

## State machine

```
SUSPECT ──evidence──▶ QUARANTINED ──assigned──▶ IN_REPAIR ──verified──▶ RESTORED
                          │                         │
                          │                         └──no value──▶ RETIRED
                          └──review date passed──▶ EXPIRED (gate fails)
```

`EXPIRED` is a **failure state of the gate**, not a place to sit. It is reachable
only by neglecting the entry, and it blocks the pipeline exactly like a red test.

## Entry: the evidence gate

An entry is accepted only with all of the following. Missing any one — the test
stays red and the task does not close.

1. **Same commit** failed ≥ 3 times, with both outcomes observed.
   Record the run IDs (CI job links), not a claim.
2. **Failure signature**: test name, exception type, message, `file:line`,
   and the first divergent frame. One signature, not "sometimes fails".
3. **Root-cause class** assigned (table below). "Unknown" is a valid class,
   but it has the shortest path to escalation, not to extension.
4. **Owner** — a named role or person. Not "the team".
5. **Ticket** — a real backlog item, created **in the same commit**.
6. **Review date** — set from the class TTL, not chosen freely.

A test that was never green is not flaky. It returns to its author.
A test that fails on the same commit with the same signature every time is a defect,
not a flake.

### Root-cause classes

| Class | Typical signature | TTL | Default exit |
|-------|-------------------|-----|--------------|
| `timing` | fixed `Sleep`/`Delay`, wall-clock assumptions | 7 d | condition wait or injected clock |
| `ordering` | passes alone, fails in the suite; shared static state | 7 d | isolate state, remove parallelism dependency |
| `external` | network/third-party call, DNS, TLS, rate limit | 14 d | stub at the boundary; move to a separate level |
| `infra` | image pull, port bind, container start timeout | 3 d | pin image, fix health check, isolate port |
| `unknown` | no reproducible signature yet | 7 d | timeboxed diagnosis; two unknowns in a row → human |
| `product` | assertion fails on business logic; race in product code | — | **not quarantinable** — file a bug, escalate |

`product` is the important row. A suspected race in application code is a defect
signaling through noise. Quarantining it hides a real problem and converts a red
gate into a silent one. The agent escalates; a human decides whether to accept
the risk.

## Registry

The registry is a committed file, one entry per test:

```json
{
  "baselineCount": 3,
  "entries": [
    {
      "test": "Tests.Payments.RefundTests.SettlesWithinWindow",
      "owner": "qa-agent",
      "ticket": "QA-412",
      "class": "timing",
      "signature": "TimeoutException: condition not met in 5000 ms at RefundTests.cs:88",
      "entered": "2026-11-28",
      "review": "2026-12-05",
      "runs": ["CI-8812", "CI-8819", "CI-8824"],
      "coverageAtEntry": "refund settlement window"
    }
  ]
}
```

`baselineCount` is the ratchet value, updated only downward.
`coverageAtEntry` is the behavior at risk — the one field that makes coverage loss
visible in review.

The gate reads this file. Nothing else can be the source of truth.

## Work-off loop

Entry is the start of the loop, not the end of the incident.

### 1. Diagnose (timeboxed, within the TTL)

- Reproduce locally with the recorded signature.
- Classify: is the test wrong, the environment wrong, or the product wrong?
- Write the diagnosis into the ticket. A ticket with no diagnosis at TTL is a signal
  that the entry was a dump, and the count ratchet will show it.

### 2. Choose a disposition — in this order

1. **Make deterministic.** Condition waits instead of `Sleep`, injected clock,
   isolated state, fixed seed, pinned culture. Preferred: keeps the coverage.
2. **Move to the right level.** A heavy integration test failing in the fast gate
   belongs in Level 3, not in the per-commit run.
3. **Replace with a more specific check.** Usually the flaky test was trying to
   assert several things. Split it: the deterministic part stays, the noisy part
   becomes an explicit environment test.
4. **Delete, with evidence that it cannot fail.** Mutation or fault injection shows
   the test stays green with the behavior broken. Deletion without replacement is
   accepted risk and needs a Decision Guard record (`AUD-###`), not a quiet commit.

### 3. Verify the exit

- Fix path: N consecutive green runs in the non-blocking job (recommendation: 20)
  **without** the retry policy. One green run proves nothing — that is how the test
  entered.
- Coverage path: compare `coverageAtEntry` against what is now asserted.
- Removal from the registry happens in the **same commit** as the fix.

### 4. Close

- Ticket closed with the evidence attached.
- Registry entry removed, `baselineCount` lowered to the new count.

## Anti-abuse rules

These exist because the entry mechanism is a fail-open gate and the agent
holds the pen.

- **Separation of actors.** The agent whose change hit the red gate may diagnose,
  but may not approve its own quarantine. Approval is a different actor — another
  agent role or a human.
- **Rate limit.** More than one entry per change, or more than 1% of the suite
  in a period, is a stop signal. The pipeline should reject the batch, not accept it.
- **No quarantine of new tests.** A test added in the current change that fails
  goes back to the author. It has no history to be flaky about.
- **No silent extension.** Changing the review date is a Decision Guard record
  with a reason. Editing a date is not maintenance.
- **Retries do not replace entries.** Retry policies hide flakes from the gate
  and from the registry. If retries are on, a test that needed a retry still counts
  as a failure for entry purposes.
- **No quarantine during release freeze.** Release gates stay hard.

## Metrics

The quarantine is itself a control, so it needs the same treatment as any gate:
a signal that it is working, and one that it is decaying.

| Metric | Target | Where enforced |
|--------|--------|----------------|
| Entries past review date | 0 | `QuarantineRegistryTest` (gate fails) |
| Entry schema completeness | 100% | `QuarantineRegistryTest` |
| Quarantined test deleted while still listed | 0 | `QuarantineRegistryTest` (silent deletion) |
| Count | ≤ `baselineCount` | ratchet in `QuarantineRegistryTest` |
| Closed per period vs added | closed ≥ added | review metric; two negative periods → freeze intake |
| Median time-to-repair, by class | ≤ TTL | review metric |

The freeze rule matters more than the rest. A ratchet limits growth but allows a
stable graveyard. Throughput forces the drain: if the team cannot close entries as
fast as it creates them, it loses the right to create new ones until it can.

## Failure modes of the mechanism itself

| Failure | Symptom | Detector |
|---------|---------|----------|
| Graveyard | Count stable, entries years old | Review date + throughput metric |
| Fail-open drift | Gate green, behavior uncovered | `coverageAtEntry` diff at restore |
| Silent deletion | Entry points at a test that no longer exists | Registry test reflection check |
| Retry laundering | Flake rate looks fine, quarantine empty | Count retries as failures for entry |
| Real defect parked | `product` class used to unblock | `product` is not a valid entry class |
| Registry rot | Entries reference renamed tests/tickets | Registry test + ticket link check |

## Where it fits

- **Level 2 / 3 (gates):** the registry test and the TTL check run with the suite.
- **Level 4 (Drift Checks):** quarantine debt — count, age, throughput — reviewed
  on schedule, like any other drift baseline.
- **Control Maintenance:** the registry is a baseline artifact; it is groomed with
  the backlog, not left to accumulate.

The pattern is deliberately boring. The value is not in the mechanism — it is in the
fact that the exit is enforced by a check rather than by discipline.
