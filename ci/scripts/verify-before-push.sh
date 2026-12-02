#!/usr/bin/env bash
# verify-before-push.sh — run the same verification the CI will run, locally.
# Born from a real incident: a Debug-only local check missed a CS0162 that
# Release + TreatWarningsAsErrors escalated to a build error on CI.
set -euo pipefail

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
cd "$REPO_ROOT"

echo "== 1/5 Repo quality scripts =="
bash ci/scripts/check-skills.sh
bash ci/scripts/check-knowledge-map.sh
bash ci/scripts/check-links.sh
bash ci/scripts/check-guardrail-lifecycle.sh

echo "== 2/5 Release build with warnings as errors (CI parity) =="
# EnableHotPathDeepAnalysis mirrors the CI Build step: SAE014 (implicit locks in
# [HotPath] call chains) is call-graph analysis and runs only where enabled.
dotnet build examples/DemoProject/DemoProject.sln \
    --configuration Release -p:TreatWarningsAsErrors=true -p:EnableHotPathDeepAnalysis=true --nologo -v q

echo "== 3/5 Demo suites (green + expected-red) =="
bash ci/scripts/run-and-verify-tests.sh \
    examples/DemoProject/tests/DemoProject.Tests/DemoProject.Tests.csproj
bash ci/scripts/run-and-verify-tests.sh \
    examples/DemoProject.MinimalApi/tests/DemoProject.MinimalApi.Tests/DemoProject.MinimalApi.Tests.csproj
bash ci/scripts/run-and-verify-tests.sh \
    examples/DemoProject/tests/DemoProject.Traps.Tests/DemoProject.Traps.Tests.csproj --expect-failure

echo "== 4/5 Build-time traps (must fail with the expected diagnostic) =="
# Both projects live outside DemoProject.sln on purpose. A green build here means
# the guardrail stopped firing — the same failure mode as a trap test that passes.
assert_build_fails_with() {
    local project="$1" diagnostic="$2" output status
    set +e
    output=$(dotnet build "$project" --configuration Release --nologo 2>&1)
    status=$?
    set -e
    if [ "$status" -eq 0 ]; then
        echo "FAIL: $project built — the guardrail did not fire"
        exit 1
    fi
    if ! echo "$output" | grep -q "error $diagnostic"; then
        echo "FAIL: $project failed, but not with $diagnostic"
        echo "$output" | tail -20
        exit 1
    fi
    echo "OK: $project failed with $diagnostic"
}

assert_build_fails_with \
    examples/DemoProject/traps-src/DemoProject.Traps.PublicApi/DemoProject.Traps.PublicApi.csproj RS0016
assert_build_fails_with \
    examples/DemoProject/traps-src/DemoProject.Traps.TestHygiene/DemoProject.Traps.TestHygiene.csproj RS0030

echo "== 5/5 Done — safe to push =="
