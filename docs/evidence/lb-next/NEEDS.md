# LB-NEXT NEEDS (genuine external blockers only)

| id | blocker | evidence | owner | next action |
|---|---|---|---|---|
| N-1 | FXQ-6 / OA-21 is unanswered: the permission codes for FX classification approval and for spot/estimated rate confirmation are not registered, so those actions are refused by design (fail closed). The spot/estimated code names are not stated anywhere, so none is invented. | docs/evidence/lb-next/n4/PROGRESS.md; src/backend/Hasm.Infrastructure/Ledger/FxRates/FxQ6RefusalSeam.cs; tests FxQ6RefusalTests | Owner | Owner answers FXQ-6 (code names, privileged, in no preset); Cloud registers the codes and supplies an IFxQ6CodeRegistry; the seam then lets a caller who holds the code through. |
