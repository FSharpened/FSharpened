---
name: sign-model-checkpoint
description: Sigstore-sign weights, judge configuration and training-data hash.
---

# sign-model-checkpoint

Sigstore-sign weights, judge configuration and training-data hash.

## Steps

1. Compute hashes of weights, judge config and training data.
2. Sign with keyless Sigstore; attach the bundle.
3. Update the registry manifest; the runtime refuses mismatches in production mode.

## Done when

CI is green (win-x64 and linux-x64 tested, the other four RIDs cross-published build-only), docs-drift passes, and the Reviewer persona has signed off.
