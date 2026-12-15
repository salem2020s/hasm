# LW-M26 requests for Cloud

Delivered: allocation panel, read only (`src/frontend/apps/web/src/pages/Lw26/allocation-panel/`; `GET /receivables/documents/{documentId}/allocations`). 4 vitest tests passed (71 in the targeted run), typecheck clean. Texts `messages.lwb1.alloc.ts` (same Cloud merge as lw-m16 C-7; same transport C-6).

Not built (recorded, N-20): bank reconciliation workbench (needs write/match routes, report screen exists in LW-M16), recurring runs screen, print-template designer/library/preview, report designer gated state. Reasons: the workbench and designers use shared UI shell and routes outside Local's paths, and their contracts are unverified here; the reconciliation close/reopen is D-646 (Cloud designs it, nothing built). Playwright, geometry and screenshots NOT RUN; no human Arabic sign-off.
