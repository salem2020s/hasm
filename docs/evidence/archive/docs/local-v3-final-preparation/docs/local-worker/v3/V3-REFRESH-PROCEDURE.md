# Safe V3 refresh — owner-operated only

Status: PREPARATION / NOT RELEASED / no authorization. Prepared by ChatGPT technical management, 2026-12-15. Cloud evidence pinned to 38cd835d0866105c527a7edb7addad3bced6aae0. Local evidence is owner-relayed Result 17, not a verified remote tree. These documents do not change production code, permissions, gates, migrations, console or the V2 workspace.

Reuse the existing [LW-BATCH1-REFRESH](../LW-BATCH1-REFRESH.md) procedure after independently checking its commands against the final V2 and target base. Do not execute from this planning branch. The previous V2 rebase is precedent, not proof V3 will work.
1. Finish current Local turn safely, commit all approved changes, record exact base/head and clean status, preserve backup branch + verified bundle and kit/base/allowlist copies. No force push or discard.
2. Decide intake strategy explicitly: if Local commits already incorporated into target, do NOT rebase them again; prove ancestry/content equivalence and use reviewed clean continuation. Otherwise rebase only the verified Local-only linear range on a pinned target, with conflict audit before proceeding. No double intake.
3. Compute collisions between target and final Local delta and existing 76-glob boundary; check protected and binary policy. Any collision/allowlist violation: stop, resolve by Cloud-reviewed ownership adjustment (owner approval where required), no workaround.
4. Scratch rehearsal with final hashes, compare tree/diff and commit provenance; on conflict abort and retain original workspace. After success synchronize clone and kit base markers and verify unchanged allowlist (or explicitly approved exact amendment).
5. Run finish/export checks, restore/build/test as required, verify installed console hash and actual auto-continue. Preserve evidence outside repo where appropriate; no secrets.
6. Only after owner acceptance launch with existing supervised console, reviewed kit, exact final prompt and unlimited continuation. Provide actual one-line commands with filled hashes at release, not placeholders today. Future dependency changes use the same bounded procedure; never self-update while agent is writing.
