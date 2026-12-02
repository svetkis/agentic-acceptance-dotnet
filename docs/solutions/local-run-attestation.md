# Local Run Attestation

> Let a local test run satisfy a CI gate — without weakening the gate.
>
> The idea (from field practice): the agent runs the tests its change touches, the
> result is bound to the exact code version, and CI credits that run instead of
> repeating it. The gate moves earlier; it does not become weaker.
>
> Related: [CI-### pipeline governance](../../templates/skills/acceptance-bootstrap/DECISION-GUARDS.md#ci----pipeline-governance),
> [ci-cost-audit](../../templates/skills/ci-cost-audit/SKILL.md),
> seed: [`ci/scripts/verify-before-push.sh`](../../ci/scripts/verify-before-push.sh).

## Purpose and non-goals

Purpose: remove the "wait for a full CI run" step from the agent's loop while keeping
the evidence deterministic, bound to a version, and verifiable by CI.

Non-goals:

- Replacing CI entirely. A smoke subset still runs in CI on every push.
- Trusting the agent's word. An attestation without content binding is a declaration, not a check.
- Letting the agent choose which tests are required.
- Skipping release gates. Release verification is always a full run.

## The problem

Three costs appear when the only trusted run is the CI run:

- The agent idles for the duration of the pipeline, or starts unrelated work and loses context.
- A failure that the agent could reproduce locally in 20 seconds costs a full pipeline run and a rerun.
- Infrastructure noise (network, runner) enters the loop even though the code was fine.

Running locally is cheap and fast. The only thing missing is **trust**: nothing ties
the local result to the pushed code.

## Design

Six properties. Drop any one and the attestation becomes a fail-open gate.

### 1. Content binding

The attestation records:

- the commit SHA **and** a hash of the working tree diff (uncommitted changes, generated files);
- the hash of the test project inputs (`.csproj`, `Directory.Build.props`, lock file, analyzer package versions);
- the build configuration and the run command.

CI recomputes the tree hash after checkout. Mismatch → the attestation is ignored and
the full gate runs. No hash, no credit.

### 2. CI-owned required set

The required-test set is a CI-owned artifact (a config file in the repo, reviewed like code):
path filters, level, and the fallback rule "no match → run everything".

The agent cannot shrink it. An attestation that claims fewer tests than required is
rejected, not merged. This is the rule an agent would otherwise use to make the gate cheap.

### 3. Environment pinning

A local pass is only evidence if the environment matches the gate's:

- `Release`, warnings as errors — the same flags CI uses;
- the same container image digest for integration tests;
- the SDK version from `global.json`, not "whatever is installed";
- a recorded OS/arch fingerprint.

Environment drift is a normal outcome, not fraud: report it as "attestation not credited"
and run the gate.

### 4. Signature and identity

- The attestation is signed by an identity that may produce gate evidence (a runner
  key, a per-agent key, or an OIDC token).
- Signing the gate **result** is not the same as being allowed to **merge**.
  Merge authority stays separate; an agent may attest, a reviewer or a policy merges.
- The signature covers the payload, not a pointer to it.

### 5. Single-use and expiry

- An attestation is valid for exactly one push.
- Any new commit, amend, rebase, or force-push invalidates it.
- A TTL (for example 2 hours) bounds a stale environment.
- Reusing a valid attestation for a different tree is the primary forgery attempt;
  the tree hash is what stops it.

### 6. CI canary

CI always runs a small subset itself: build, the fastest architecture/ratchet checks,
and one smoke test. The canary catches:

- a broken local environment that attests garbage;
- a required-set config that went stale;
- a signing key or CI verification step that stopped working.

Without the canary, a broken verifier reads as "all attestations valid".

## Protocol

1. Agent runs `ci/scripts/verify-before-push.sh` (or its project adaptation) on the final tree.
2. The runner writes `attestation.json`:

   ```json
   {
     "commit": "<sha>",
     "treeHash": "<sha256>",
     "sdk": "10.0.100",
     "configuration": "Release",
     "requiredSetVersion": "<hash of the required-set config>",
     "tests": [{ "id": "Tests.Payments.RefundTests.X", "result": "passed", "durationMs": 42 }],
     "startedAt": "2026-12-02T09:00:00Z",
     "finishedAt": "2026-12-02T09:04:11Z",
     "fingerprint": { "os": "linux-x64", "imageDigest": "sha256:..." }
   }
   ```

3. The runner signs it and attaches it (branch artifact, PR body, or a dedicated ref).
4. CI verifies: signature, tree hash, required set, environment fingerprint, TTL.
5. CI credits the covered tests and runs the canary plus whatever the attestation does not cover.
6. The gate result is still recorded as a CI result. The attestation changes **where**
   the evidence came from, not what the gate reports.

## Threat model

| Attack | Control |
|--------|---------|
| Attestation for a different tree | Recomputed tree hash |
| Shrinking the required set | CI-owned set; claimed coverage checked against it |
| Editing `attestation.json` by hand | Signature over the payload |
| Replaying an old attestation | Single-use + TTL + commit binding |
| Local environment not matching CI | Fingerprint + pinned image digest + SDK from `global.json` |
| Broken local runner attests garbage | CI canary subset |
| Agent merges on its own attestation | Merge authority separate from attestation authority |

## What it does not solve

- **Nondeterminism.** "Green locally, red in CI" is a real signal: record it, open a
  case, do not suppress it. A test that only fails in CI is a flake candidate with
  evidence — see [quarantine-workoff.md](quarantine-workoff.md).
- **Coverage.** Attestation credits runs, not coverage. Gaps stay `test-audit`'s job.
- **Cost of the local run.** It moves cost to the agent's machine (and quota); the
  pipeline budget is unchanged. Measure both — [ci-cost-audit](../../templates/skills/ci-cost-audit/SKILL.md).
- **Malicious code execution.** A local run executes the change; sandboxing is a
  separate concern from evidence validity.

## Where it fits

- **Level 2 (Behavior Checks)** — the run itself is unchanged; only its location and binding are new.
- **Engineering Governance** — the decision to credit local runs is a `CI-###` record
  with a window, an owner, and an exit condition.
- **CI** — remains the source of the gate result; the canary keeps the verifier honest.

The seed already exists: `ci/scripts/verify-before-push.sh` runs the CI-parity checks
locally. It lacks content binding, a signature, and a verifier — those are the three
pieces that turn a convenience script into gate evidence.
