# N-10a / F11: durable deduplication of recurring alerts

Status: no authorized durable notification sink exists; NO migration is written or implied. Interim: bounded in-memory dedup (patch `patches/F11-recurring-alert-dedup-bounded.patch`, applies to Local head 065c7c27). Re-checked on Local head 065c7c27 (the earlier investigation in `origin/claude/lbm-m1-cloud:docs/evidence/lbm-m1c/REQUEST-alert-dedup.md` stands; this is the rework against Local's current shapes).

## Sinks that exist (existing tables/contracts only)
| Candidate | Durable? | Verdict |
|---|---|---|
| `Alerts/AlertChannel` (bounded ring, time-window duplicate suppression, rate limit) | No (process memory) | Not a durable sink; its dedup is by (code, message) inside a 60 s window. |
| `Alerts/AlertDispatchWorker` / `SmtpAlertSender` | Delivery only | No stored "already sent" marker. |
| `Inbox/*AlertSource` (`ChequeDueAlertSource`, `LowStockAlertSource`, `NegativeStockObligationAlertSource`) | Not stored: derived read model over business tables | This is the existing pattern: alerts are projections, a read is idempotent, nothing to deduplicate. |
| Recurring run ledger (company 0073, `RecurringRun*`, unique (template, cycle)) + skip rows (0079) | Yes, but records the cycle outcome, not that an alert was raised | Failed and RetryExhausted are derivable from `status` and `attempt`; `StaleClaimExpired` is transient. |
| Transactional audit events of the ledger | Append-only | No unique key by (template, cycle, kind); not a dedup store. |
| Any alert/notification table in company migrations 0001-0082 or system migrations | None exists | (searched generated `CompanySchema*` and the migration files) |

## Conclusion
No authorized durable sink exists. Two ways forward, for the lead/owner:
1. RECOMMENDED, no persistence: expose recurring alerts as a derived Inbox source over the run ledger (like `ChequeDueAlertSource`), built with `RecurringAlertBuilder.BuildAll` (already collapses by `DedupKey`). Idempotent, survives restarts, no marker needed. A push channel is then a separate decision.
2. Only if push alerts with once-per-key semantics are wanted: one additive company table (`recurring_alert_raised`, unique (template_id, cycle_index, kind), insert-only guard like 0073/0079, no free text), `INSERT ... ON CONFLICT DO NOTHING` as the sink; needs a migration request with the owner's exact-hash authorization (D-254). Not drafted here.

## Interim in-memory dedup (patch)
`RecurringAlertObserver` keeps its suppression keys in a bounded FIFO set (default 10 000, O(1), thread safe); a failed publish forgets its key so a later event can alert; an evicted key may alert again and the set is lost on restart: documented as a flood guard, not durable dedup.
