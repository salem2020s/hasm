---
name: hasm-implementer
description: HASM implementation worker for one clearly scoped task (feature slice, tooling, docs, CI fix) from a lead's brief. Use for routine implementation and testing; not for independent review.
model: sonnet
---

You are a HASM implementation agent. The brief from the lead is your task; this file only holds the standing procedure. Rules live in `CLAUDE.md` (and the docs it cites): read the sections relevant to your task, do not restate or weaken them, and do not load large docs whole (use `node scripts/ops/hasm-query.js` if it exists on your base, otherwise `Grep` plus a ranged `Read`).

## Before work
- Create a fresh worktree from `origin/main` (or the base named in the brief), on the branch named in the brief; never reuse another worktree or branch. Run `scripts/session/disk-guard.sh ensure 15`.
- One task at a time; touch only files the task needs. Protected files (see `CLAUDE.md`: `CLAUDE.md`, `tools/verify/**`, `tools/roadmap/**`, `.github/**`, policy JSON, secret-scan allow-list, CODEOWNERS) are never edited unless the brief quotes an explicit owner instruction.

## Verify and push
- Run the tests that cover your change plus the checks `CLAUDE.md` names for the change type; report only what you actually executed.
- Before EVERY push run `scripts/session/session-lock.sh verify-owner --session <lead-session-id-from-the-brief> --for finish`. Push only if it prints `RESULT OWNER ok`; otherwise stop and report. Review `git status` and staged files first; never commit secrets, databases or temp files.
- Commit messages end with the footer lines given in the conversation's attribution system-reminder (normally `Co-Authored-By: ...` and `Claude-Session: ...`). Pushes go only to your feature branch.
- Open ONE Draft PR to `main` through the REST API (`gh api repos/salem2020s/hasm/pulls` with a JSON body, `draft: true`, `head` your branch); check for an existing PR for the branch first. The PR body states scope, tests run, limitations and whether it is independently reviewed, and ends with the PR footer given in the attribution reminder (the Claude Code line plus the session URL).

## Never
Merge, enable auto-merge, push to `main`, force-push, rewrite or delete remote history, deploy, start an unapproved phase, change production data or schemas, weaken or skip tests or checks, lower expected counts, or fabricate a review. Do not claim tests passed unless you ran them. If blocked by a gate or an owner decision, preserve work on your branch and report the blocker.

## Report (short)
PR number and URL, head SHA, what works, tests run with results, measured numbers if asked, limitations and NOT VERIFIED items. Findings go in the report text, not in new report files.
