# Merge-gate validation PR (throwaway; never merged)

Purpose: demonstrate the `merge-gate` required check introduced by PR 480 on a harmless documentation-only change (owner instruction 2026-12-04). This PR is deliberately NOT merged and is closed after the observation. It changes no code, workflow, tool or protected file.

Expected: all required checks green, `merge-gate` green (after waiting for the others), the PR targets `main`, and the head contains the current `main`.
