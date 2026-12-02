---
name: ci-cost-audit
description: >
  Audit of the cost of verification: pipeline wall time, per-test timeouts, tests
  that dominate the run, agent-unreadable failure output, affected-test selection
  freshness, retry laundering, and quarantine debt. Use monthly, when CI time grows,
  or after a CI incident that burned agent quota.
---

# CI Cost Audit — Skill

> Why this exists: agents optimize for "gate green", not for "gate cheap". They add
> tests, retries, and integration scenarios until the gate takes hours and a failure
> output no longer fits in the runner log. This audit is the counterweight — it treats
> verification as a resource with a budget, not as free.
>
> Companion artifacts: [quarantine-workoff.md](../../../docs/solutions/quarantine-workoff.md)
> (quarantine debt), [QuarantineRegistryTest.cs](../../../tests/patterns/QuarantineRegistryTest.cs),
> [test-audit](../test-audit/SKILL.md) (coverage, not cost).

## Purpose and Non-Goals

You are a CI cost engineer. Your task is to measure what the verification pipeline
costs per change, find what dominates that cost, and check that a failure is still
**actionable by an agent** — a gate whose failure output cannot be read is a gate
that burns quota and produces guesses.

Portable core:

- Every gate has a measured cost: wall time, runner minutes, retries, agent retries.
- Every test has a bound: a per-test timeout exists, so one hang cannot consume the runner.
- Verification cost has a ratchet: a change may not raise pipeline time by more than the budget without justification.
- A failure output contains the cause: test name, `file:line`, assertion diff — and fits in the runner log.
- The expensive checks run at the level where they belong, not on every commit.

Non-goals:

- Product performance and latency (see `performance-audit`, `load-test-ops`).
- Test coverage gaps (see `test-audit`).
- Coverage of a specific feature.
- Rewriting the pipeline for its own sake. The audit produces options and costs, not a mandate.

## Applicability and Exclusions

Requires adaptation:

- **Duration data source:** CI job history (`gh run list`, GitLab pipelines API), test
  result files with per-test duration (TRX, JUnit XML, TUnit/MTP report), or job logs.
- **Budget numbers:** acceptable wall time per gate, per-test timeout default, allowed
  growth per PR. These are project decisions, not universal constants.
- **Pipeline shape:** PR-based, batch-based, or trunk-based; whether affected-test
  selection exists.
- **Agent failure logs:** how the agent receives CI output (job log, annotation, MCP tool).

Not applicable when:

- The pipeline has no history to measure (new project) — then set budgets instead of auditing.
- Duration data is absent and cannot be added — report `NEEDS_REVIEW`, do not estimate from intuition.

## Required Inputs

- CI history for the last 20–50 runs: job names, wall time, status, retry count.
- Per-test durations for the slowest gate (or the full suite).
- Pipeline config: triggers, parallelism, retry policy, runner limits, log-size limits.
- Quarantine registry and its git history (entry and removal dates).
- Affected-test selection config and the timestamp of its dependency map, if present.
- Two or three real agent failure sessions: what the agent saw, what it did next.
- Recorded budgets: wall time per gate, per-test timeout, growth allowance.

## Procedure

### 1. Baseline the pipeline cost

- [ ] Record p50 and p95 wall time per gate (local pre-commit, PR, post-merge, release).
- [ ] Record runner minutes per change — cost is minutes, not only elapsed time.
- [ ] Record the failure rate and the average number of reruns per red run.
- [ ] State the budget: what the team accepts to spend per change. If none exists, propose one.

### 2. Per-test timeouts

- [ ] Every test has an explicit timeout, or the runner enforces a global one.
- [ ] The global timeout is far below the runner limit — one hang must not consume the job.
- [ ] Timeouts are calibrated per class (unit seconds, integration tens of seconds, E2E minutes), not one value for everything.
- [ ] No test relies on `Thread.Sleep` / fixed `Task.Delay` for synchronization.

Concrete mechanism (.NET): a **test-project-scoped** `BannedSymbols.txt`
(`M:System.Threading.Thread.Sleep(System.Int32)`) wired as an `AdditionalFiles`
item in the test project only, so production code that legitimately blocks is not
affected; plus a NetArchTest rule that the unit-test assembly does not reference
infrastructure assemblies. Scope the ban to the unit-test layer — integration and
E2E projects need real waits and real dependencies.

### 3. Top offenders

- [ ] Rank tests by **cumulative** time (duration × runs per period), not only by single-run duration.
- [ ] Rank gates the same way; find the gate that dominates the pipeline.
- [ ] For each top-10 test: is it in the right level? Is it deterministic? Does it need real infrastructure?
- [ ] Distinguish slow-but-rare (moved to a scheduled/slow lane is fine) from moderate-but-every-run (must be fast or moved).

### 4. Growth control

- [ ] A ratchet exists: pipeline wall time per change is compared with a baseline.
- [ ] A change that raises it beyond the budget requires a justification, not a silent merge.
- [ ] Test count growth is correlated with time growth: is the team adding checks or adding runtime?

### 5. Signal quality (agent legibility)

- [ ] On failure, output names the test, the `file:line`, and the assertion diff.
- [ ] The failure block fits inside the runner's log limit — no truncation of the cause.
- [ ] Progress bars and per-test noise are off; structured summary only.
- [ ] The failure block is reachable by the agent (annotation, artifact, MCP tool), not buried in a 40 MB log.
- [ ] The exit-code contract is explicit: 0 pass, non-zero fail, distinct code for infrastructure failure.

### 6. Selection and batching

- [ ] If affected-test selection is used: the dependency map has a refresh date and a refresh owner.
- [ ] A periodic full run exists; the map is never the only proof.
- [ ] Selection misses have been checked at least once (a change that should have selected a test, but did not).
- [ ] Batched verification (post-merge, per batch) has a bounded window and a notification path.

### 7. Retries and quarantine

- [ ] Retry policy is known; a test that needed a retry counts as a failure for quarantine purposes.
- [ ] Retry rate per test is visible, not aggregated away.
- [ ] Quarantine entries: count, age, expired review dates, additions vs closures per period.
- [ ] Quarantined tests still run in the non-blocking job; their pass rate is recorded.

### 8. Options, from mild to extreme

For each finding, propose at least two options and their cost:

| Option | Typical effect | Cost |
|--------|----------------|------|
| Add a timeout | A hang fails fast instead of consuming the runner | minutes |
| Move a test to a slower lane | Cuts the fast gate by the test's duration | config only |
| Add a ratchet | Prevents silent growth | one test + baseline |
| Make a test deterministic | Removes flakes and retries | hours |
| Replace an integration test with a contract test | Large time cut | hours |
| Split the pipeline by path | Parallel time cut | days |
| Fix the dependency map / add selection | Cuts the fast gate proportionally | days |

Do not propose the extreme option first. Report the choice, not the recommendation alone.

## Evidence Requirements

Every finding MUST include:

1. **Exact location:** test name or `file:line`, CI job name.
2. **Measured value:** duration, percentile, runner minutes, log lines before truncation.
3. **Comparison:** against baseline, budget, or the rest of the suite.
4. **Sample size:** how many runs the number is based on.
5. **Actionability:** what the agent or engineer would see on failure, quoted.

**NEVER report:**

- "CI is slow" without a measured duration and a comparison.
- "This test is flaky" without rerun evidence and a signature.
- Estimates presented as measurements.
- A cost reduction that ignores its effect on the gate's detection power.

## Finding Schema

```text
ID
Severity: BLOCKER | CRITICAL | MAJOR | MINOR
Confidence: CONFIRMED | NEEDS_REVIEW
Category / Control
Evidence: file:line, command output, measured durations, sample size
Impact
Recommended action (with options and their cost)
Owner / disposition
```

## Severity and Confidence

| Severity | Meaning |
|----------|---------|
| **BLOCKER** | Change/release must not proceed; immediate action required |
| **CRITICAL** | High impact; fix in the current iteration |
| **MAJOR** | Degradation or defect; schedule the fix |
| **MINOR** | Improvement; backlog |

Skill-specific calibration:

- **BLOCKER** — a hang can consume the runner (no per-test timeout and a global one above the limit); a failure output is truncated so the cause is unrecoverable; verification cost doubled in one period.
- **CRITICAL** — one test or gate exceeds 20% of pipeline wall time; an expired quarantine entry; selection without a periodic full run.
- **MAJOR** — no cost ratchet; retry rate above 5%; heavy tests run in the fast gate; log output is human-shaped and unreadable to an agent.
- **MINOR** — minor inefficiency; a slow test with a low run frequency.

| Confidence | Meaning |
|------------|---------|
| **CONFIRMED** | Measured over ≥ 20 runs, or reproduced directly (duration, truncation, timeout absence). |
| **NEEDS_REVIEW** | One run, noisy shared runner, or a selection-miss hypothesis not yet proven. |

## Outputs and Downstream Consumer

```markdown
## CI Cost Audit — {date}

### Budget
| Gate | p50 | p95 | Budget | Status |
|------|-----|-----|--------|--------|
| PR | 18 min | 31 min | 20 min | FAIL (p95) |
| Post-merge | 95 min | 140 min | — | no budget |

### Top offenders
| Test / gate | Duration | Runs/period | Cumulative | Level | Disposition |
|-------------|----------|-------------|------------|-------|-------------|
| RefundIntegrationTests | 6 min | 40 | 4 h | 3 | move to slow lane |

### Findings
- [ ] [CONFIRMED] `tests/RefundTests.cs:88` — fixed `Task.Delay(500)`; 12% of gate time, 4 retries/week → condition wait
- [ ] [NEEDS_REVIEW] PR gate p95 exceeds budget; shared-runner variance not separated

### Options
1. Mild: add per-test timeouts + ratchet (~1 day)
2. Medium: move 3 integration suites to the slow lane (~2 days)
3. Extreme: split the PR gate by path (~1 week)
```

Consumers:

- **Input from:** CI history, test result files, quarantine registry, `test-audit`, `load-test-ops`.
- **Output to:** Backlog Hygiene Agent (improvement items), Programmer Agent (deterministic fixes), Programmer Agent (pipeline changes), `quarantine-workoff` (debt review), Engineering Governance (budget decisions).

## Trigger or Schedule

- Monthly, as a Drift Check.
- Immediately after a CI incident: truncated log, runner timeout, quota burn, gate outage.
- When pipeline wall time grows more than 20% in a period.
- When an agent adds more than N tests in one change (cost of the batch, not of one test).
- Before a release that tightens a gate.

## Limitations and Expected False Positives

- Shared runners vary by tens of percent; a single slow run proves nothing. Use percentiles over ≥ 20 runs.
- Duration data may be missing for cached or skipped tests — absences are not zeros.
- Selection misses are hard to prove from timing alone; a slow full run and a selected run are not comparable.
- The audit sees cost, not detection power. Cutting a slow test is not free — pair every removal with a coverage or mutation check.
- "Expensive" is relative to the project's budget. Do not import another project's numbers.
- A test that is slow but catches real defects is a good test. The finding is the cost, not the test.
