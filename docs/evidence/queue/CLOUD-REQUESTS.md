# Queue Cloud requests (Local, branch local/q-l3-linux-validation)

| # | Item | What | Exact file / line | Why |
|---|---|---|---|---|
| Q-L3-1 | T-LNX-006 | Run the real-API part of the Linux validation where a sanctioned throwaway PostgreSQL exists (Cloud VM wrapper or the owner's real Linux host): install the built package as root, `check-postgres.sh` against the throwaway server, start `hasm-api.service`, run `scripts/linux/V3-health-smoke.sh` and `curl /api/v1/health/ready`, `nginx -t` on the filled template | `docs/runbooks/linux/INSTALL.md` steps 2-7 | Local has no sanctioned entry that starts the API against a throwaway cluster (local-pg-test.sh runs test classes only; root and hand-started clusters are forbidden), and nginx is absent |
