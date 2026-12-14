# NEEDS (M-C, LW-M10 scope)

| Phase | Item | Needed | Done instead | How Cloud can unblock |
|---|---|---|---|---|
| all | Reference-hardware runs and every performance conclusion | hardware, owner OD-PERF thresholds | harness records, `verdict:null`, everything NOT VERIFIED | schedule runs per the stage 3 plan on reference hardware |
| P5 | Proposed targets (search 1000, screen 2000, save 3000, report 5000 ms) | OD-PERF owner decision | knee reported against PROPOSED targets, overridable per class | owner decision |
| P6 | O1 backup, O2 restart overlays | operator action | `marker` command records timestamps only | operator procedure |
| P6 | O3 audit verification | no API endpoint (`GET /audit` lists only; `Hasm.Admin audit-verify` is an operator action) | marker only | endpoint or operator step |
| P6 | O4 attachments | phase 3.12 activation | not implemented, listed in the marker report | after 3.12 |
| P4 | C3 recurring claim race | 3.21 wired (Local M-B API has no claim endpoint by design) | reported implemented:false | after activation |
| P2 | W3 commercial documents, W5 inbox actions | no production route (verified by search at setup); inbox read-only FR-NC-3 | reported implemented:false with reason | after commercial documents are exposed |
| P6 | 100,000 invoices | commercial documents (D-214 closed) | bulkseed reports `invoices` not seeded | same as W3 |
| P2 | party/item PUT bodies | real server response shape | stub mirrors the harness registry; `endpoints3.js` routes verified against endpoint sources | run against a real local API (scripts/perf/run-baseline.sh, not run here) |
| all | CI registration of the new tests | protected workflow edit | `CI-REQUEST.md` with the exact line | apply the line |
| P6 | Local smoke run of P1-P5 against a real local API | `scripts/perf/run-baseline.sh` needs an isolated cluster and network namespace not available to this session | not run; recorded NOT VERIFIED | owner runs it or Cloud on a suitable host |
