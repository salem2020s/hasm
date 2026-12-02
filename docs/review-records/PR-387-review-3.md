# PR 387 review 3
- Head reviewed: 6892a32ad1629acbdc78e647082af6e55994b5a0. Same independent reviewer session (Opus family); 26 author tests + 13 temporary probes.
- M-3 (cumulative T comparison), M-4 (Check invariant AttributedCost == round(cost*KConsumed/executed)), L-5 verified FIXED; H-1/H-2 still hold; no regression (shape 1, issue_on_company_k, rounded non-final states, fractional returns accepted at tolerance 0.01).
- Verdict: APPROVE. No Critical/High/Medium open.
- Follow-ups (Low): L-6 tolerance applies per return, so total T over n returns may exceed cost by n*tolerance — limit belongs to S4d3-6 (records stock-in credits); tolerance value still undefined and must be sourced, not invented. L-7 kDrift is dead code (remove or keep as defensive no-op).
- Not verified by reviewer: hosted CI, full backend suite, exact-head gate (lead).
