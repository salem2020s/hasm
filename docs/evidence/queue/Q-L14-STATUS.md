# Q-L14 STATUS (with the Q-L11 production-transport wiring and the Q-L12 cli-reference follow-up)

| Field | Value |
|---|---|
| Work item | Q-L14 lwb1 catalogue wording + its registration in messages.ts; Q-L11 production OpsTransport behind the authenticated client; Q-L12-1/2 cli-reference.md corrections |
| Implementation owner | Claude Local (CLI) |
| Responsible | Local lead |
| Working branch | local/q-l14-frontend-completion |
| Starting commit | 8778874d35058b5f9800add1edc2dea014574cee (origin/feature/batch-1-2-cloud) |
| Functional scope | correct the lwb1 catalogue texts so the shared language QA passes, then register them in `apps/web/src/messages.ts` (registration lines only); add the production `OpsTransport` over the authenticated api-client request and export the lw ops adapters; correct `docs/admin-guide/cli-reference.md` exit codes / options against source |
| Shared-file reservations | lwb1 `messages.lwb1.*.ts`, `apps/web/src/messages.ts` (registration lines only), `packages/api-client/src/index.ts`, `packages/api-client/src/lw/**`, `docs/admin-guide/cli-reference.md` |
| Start time (UTC) | 2026-12-17T09:03:12Z |
| Status | ACTIVE |
