# Independent review record

* **Pull request:** #320 (feature/w3-s4-learning-content -> main), W3-S4 learning content. This is the delta accounting-content re-review after the fixes for review 1, which reviewed 6fabaea7.
* **Head SHA reviewed (full 40 characters):** c323b75d4f833cb2d40282880832c4d2c51c4f53 (confirmed with `git rev-parse origin/feature/w3-s4-learning-content` after `git fetch`; origin/main = 7175375b7e4c5b8a99c84a363d767de81db5779f, which is merged into the head)
* **Reviewer context:** a separate agent acting as the independent adversarial accounting-content reviewer. It is not the author's context. Model family: Claude Opus. Prompt (summary): "Independent delta ACCOUNTING-CONTENT re-review of PR 320 at c323b75d; verify the fixes for M-1..M-3 and L-1..L-6 against the code; re-read all changed AR/EN text for correctness, parity, terminology and any NEW inaccurate statement (any wrong statement is at least Medium); confirm D-290..D-293 are unique and ordered after the main merge, run roadmap --check, confirm no test was weakened; review the delta 6fabaea7..head and sanity-check the full diff vs origin/main; run the learning vitest, learningPanel and typecheck."
* **Scope read:** the delta `git diff 6fabaea7 c323b75d`. Apart from the merge of main (PR #319, W1-S3), the delta touches learning/glossary.ts, pages/costCenters.ts, statementMapping.ts, stockDocuments.ts and trialBalance.ts, plus docs/DECISIONS.md, ROADMAP.md and workspace.md. I also sanity-checked the full diff `origin/main...head`: 22 files, all learning content, docs and the review-1 record, with no file from W1-S3. Code checked: StockDocumentService.CancelAsync (status 1..3, document_executed); StockDocumentModel (StockDocStatus); StockPosting.cs:264-330 and 370-380 (EnsureConfiguredAsync per document kind, the value>0 conditions, and transfers never journalled); InventoryAccounting.cs; CashVoucherService.cs:193-245 (counter_account_is_cash_account covers both cash and bank bindings, plus the control-account rule); messages.inventory (imp.issue.service_cannot_be_tracked, inv.item.tracking); messages.statements (sm.origin.*, sm.source.template, sm.error.section_not_allowed); LedgerReports.tsx GL_COLUMNS/GL_OPTIONAL (the currency column is always shown, while description and rate are optional).
* **Checks run (commands and results):**
  - `npm ci` in src/frontend of the temporary worktree at c323b75d: exit 0.
  - `npx vitest run src/learning src/learningPanel.test.tsx` (apps/web): 2 files, 28 tests passed.
  - `npx tsc -p .` (apps/web, the typecheck script): exit 0.
  - `node tools/roadmap/generate.js --check`: CHECK OK.
  - DECISIONS.md: D-290, D-291, D-292 and D-293 each occur exactly once. The order is D-291, D-290, D-292, D-293, which matches main's merged rows plus D-293 appended last.
  - A script confirmed that every «...» or \"...\" label quoted in trialBalance, statementMapping, stockDocuments and costCenters exists in messages*.ts. The only exceptions are example names and the inflected Arabic forms of the origin labels.
  - Tests: compared with origin/main, the only test change is the route `/company/currencies` -> `/company/branches` in learningPanel.test.tsx and e2e/learning-panel.spec.ts. This was accepted in review 1, and nothing was weakened.

## Fixes verified
* M-1 fixed. AR now reads "يقع على المراكز الفرعية فقط", which matches EN "leaf centers".
* M-2 fixed. AR and EN now say: "an account not classified directly takes the section of its nearest classified parent, and stays Unclassified if none has one". This matches the Statements.cs nearest-mapped-ancestor resolution. «غير مصنّف» matches sm.origin.unclassified.
* M-3 fixed. The text now says "in the line's currency (Currency column)" / "بعملة السطر", and the GL currency column is a required column (GL_OPTIONAL holds only description and rate).
* L-1 fixed. The text now quotes "This section does not fit the account type" and "From template", both verbatim UI text.
* L-2 fixed. The text now reads "تُدخل تكلفة السطر", with no storekeeper role.
* L-3 fixed. The cancel text now covers draft, awaiting-approval or approved documents that are not posted, which matches `Status is not (1 or 2 or 3)` and document_executed.
* L-4 partially fixed. The text now names the counter account of the document type, which is correct (EnsureConfiguredAsync with receipt or issue counter). See M-4 for what remains.
* L-5 fixed. The glossary counter-account entry now excludes cashboxes, bank accounts and customer/supplier control accounts.
* L-6 fixed. The glossary says tracking settings apply to stock items only, which matches imp.issue.service_cannot_be_tracked.

## Findings
* **M-4 Medium** `pages/stockDocuments.ts:93 (ar), 101 (en)`. This is the tip rewritten for L-4: "Posting needs the inventory accounts and the counter account of the document type (receipt or issue) to be configured under "Inventory accounts"; otherwise posting is refused". It still presents the configuration as needed for every posting, and that is wrong in two cases (StockPosting.cs:264, 281, 295, 322):
  - A transfer never needs it. Transfers are never journalled; their accounting state is "no journal entry required".
  - A receipt or issue with zero value needs none. This includes the zero-amount free-goods receipt that the same page allows.
  A user who has not configured the accounts would wrongly believe a transfer or a free-goods receipt cannot be posted. Suggested text: "Posting a receipt or issue that has a value needs the inventory accounts and the counter account of that document type configured under «حسابات المخزون» / "Inventory accounts"; otherwise posting is refused with a message saying so. A transfer and a zero-value document need no configuration." Use matching AR wording.
* **L-7 Low** `pages/trialBalance.ts:94 (ar)`. EN adds "(Currency column)" but AR "بعملة السطر" has no matching "(عمود «العملة»)". This is a minor parity gap and is optional to fix.
* No other new inaccuracy was found in the changed AR or EN text, and the terminology is consistent with the existing pages and the glossary.

* **Blocker or High findings open:** none (no Critical or High). Medium open: M-4. Low: L-7.
* **NOT VERIFIED:** live rendering in the panel (Web/Tauri) and visual RTL; the e2e spec was not run; the GitHub Actions status of PR #320 at c323b75d was not checked by this reviewer; the PR #319 merge content (W1-S3) was not re-reviewed here, since it was reviewed under PR #319.
* **Verdict:** request changes. M-1..M-3 and L-1..L-6 are resolved; fix M-4 per the Per-task rule, then a delta confirmation suffices. No Critical or High.
