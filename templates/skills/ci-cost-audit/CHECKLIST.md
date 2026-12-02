# CI Cost Audit — Checklist

## Inputs
- [ ] CI history for ≥ 20 runs available
- [ ] Per-test durations available (or a plan to enable them)
- [ ] Budgets recorded: wall time per gate, per-test timeout, growth allowance
- [ ] Quarantine registry and its git history available
- [ ] Two or three real agent failure sessions reviewed

## Baseline
- [ ] p50 / p95 wall time per gate measured
- [ ] Runner minutes per change measured
- [ ] Failure rate and reruns per red run measured
- [ ] Budget stated; gaps between baseline and budget named

## Timeouts
- [ ] Every test has a timeout, or the runner enforces one
- [ ] Global timeout is far below the runner limit
- [ ] Timeouts calibrated per class (unit / integration / E2E)
- [ ] No `Thread.Sleep` / fixed `Task.Delay` synchronization in tests

## Offenders
- [ ] Tests ranked by cumulative time, not single-run duration
- [ ] Gates ranked by share of pipeline time
- [ ] Top-10 classified: right level? deterministic? real infrastructure needed?
- [ ] Slow-but-rare separated from moderate-but-every-run

## Growth Control
- [ ] Cost ratchet exists (baseline + allowed growth)
- [ ] Raised cost requires a recorded justification
- [ ] Test-count growth compared with time growth

## Signal Quality
- [ ] Failure output contains test name, `file:line`, assertion diff
- [ ] Failure block fits in the runner log limit
- [ ] No progress bars or per-test noise in the failure output
- [ ] Failure block is reachable by the agent (annotation / artifact / MCP)
- [ ] Exit codes distinguish pass / fail / infrastructure failure

## Selection and Batching
- [ ] Dependency map for affected-test selection has a refresh date and owner
- [ ] Periodic full run exists
- [ ] At least one selection miss checked
- [ ] Batched verification has a bounded window and a notification path

## Retries and Quarantine
- [ ] Retry policy known and recorded
- [ ] A test that needed a retry counts as a failure for quarantine
- [ ] Retry rate visible per test
- [ ] Quarantine count, age, and throughput measured
- [ ] Quarantined tests still run in the non-blocking job

## Options
- [ ] At least two options per finding, with cost
- [ ] Mild option listed before the extreme one
- [ ] Effect on detection power stated for every removal

## Report
- [ ] Budget table with p50 / p95 / status
- [ ] Offender table sorted by cumulative time
- [ ] Every finding carries measured evidence and sample size
- [ ] Handoff: backlog items, deterministic fixes, quota policy
