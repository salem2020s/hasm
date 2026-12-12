# Privileged-access approval review follow-up

Validation uses main `9c9b876dea0bdb1d5526d0c8fbc41c7511b5bb6b` and runtime/test source `c4d894ba835561c8bca04e8d858a4264433dc9bd`. [Claude’s three Low findings](https://github.com/salem2020s/hasm/issues/741#issuecomment-7659113321)

| Finding | Result |
|---|---|
| Approval ID input | The confirmation dialog shows the optional reference as text with autocomplete and spellcheck disabled. The reference keeps LTR direction in both locales. The existing API validates and consumes the independent approval. The full-stack test avoids traces, screenshots and fill-error messages containing the approval ID. |
| MFA teardown | E2E-016 obtains a fresh independent approval before restoring a raised policy. In a disposable HTTPS/PostgreSQL run, the exact spec passed. A local two-step probe using the same cleanup hook left the policy at `all` and verified that the following test saw `off`. |
| Unmerged read contract | The bilingual design keeps its pinned Batch 8 contract snapshot and records when the link on main resolves. [Cheque register, open items and ageing design](../cheques-receivables-design/README.md) |

Local typecheck, production build, QA and documentation checks passed. Chromium passed all 343 default Playwright cases, including 73 mobile-header cases and four bilingual MFA-dialog accessibility cases. The geometry executed-run check verified all 24 cases without skips, flakes or retries. The last source change affects only the full-stack spec. The default browser and production build inputs match the ones used for those runs.

The native Tauri build is **NOT RUN** on this Linux executor. Cargo is unavailable and the executor lacks root provisioning for GTK 3 and WebKitGTK 4.1 development libraries. The hosted `desktop-build` on the exact candidate remains mandatory before merge.
