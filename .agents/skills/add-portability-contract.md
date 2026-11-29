---
name: add-portability-contract
description: Procedure for changing the Capability contracts for fragile ML frameworks pillar (FSharpened.ML.Portability).
---

# add-portability-contract

Procedure for changing the Capability contracts for fragile ML frameworks pillar (FSharpened.ML.Portability).

## Steps

1. Read `docs/packages/ML.Portability.md` and `docs/architecture/pillars/ML.Portability.md`; read the ADR index for related decisions.
2. Write or update the ADR first if the change is structural, adds a dependency edge, or touches a trust boundary (run `review-threat-model` if so).
3. Update the canonical doc second; add or change the contract tests third.
4. Implement in `src/FSharpened.ML.Portability/`. Use `FSharpened.Semantic` tools for symbol resolution, never text search.
5. Declare the failure behaviour (no-op, fail closed, fallback layer, or escalate) and add a test that forces it.
6. Confirm the change routes through `ML.Hardware.Resolver`, `ML.Portability`, `Statepoints`, `Telemetry` and `Security` (Invariants 5, 7, 8, 10).
7. Run `run-platform-matrix`; no `#if` on a platform may appear in product code.
8. Run `run-benchmarks` if the change is on a hot path; stay inside `docs/performance/budgets.md`.
9. Run `update-docs-map` and `python tools/scripts/check_docs.py`.
10. Open the PR; request the Reviewer persona. Do not merge your own work.

## Done when

CI is green (win-x64 and linux-x64 tested, the other four RIDs cross-published build-only), docs-drift passes, and the Reviewer persona has signed off.
