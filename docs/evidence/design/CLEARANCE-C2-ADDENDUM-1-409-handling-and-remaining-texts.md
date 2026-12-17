# CLEARANCE C2, addendum 1: 409 handling with the new server fields, remaining-amount headings, shell texts

Status: design addendum by the Cloud design authority, 2026-12-17. Answers Local requests Q-L35-3 (`docs/evidence/queue/CLOUD-REQUESTS.md`, branch `local/q-l35-package-reconciliation`) and Q-L37-2 / Q-L37-3 (`local/q-l37-c2-wp6`). Supplements `CLEARANCE-C2-bank-reconciliation-statement-import-and-workbench.md` (rev as merged); where they differ THIS addendum governs. Source-level verification only (backend source read at `origin/local/q-l34-c1-shell`, which contains the Q-L23 server work). Independent review: NOT YET (a short delta review of the Arabic wording and of section 2 is requested before WP-C2-7 mounts; the author of this addendum does not approve it).
Ownership: Local implements (keys in `messages.lwb1.recon.ts`, host logic). No new permission code, route, error code or response field is introduced; every field named below is verified in source.

## 1. Server facts this addendum relies on (verified)
| Fact | Source |
|---|---|
| `409 session_already_open` body: `{ error, existingSessionId }`; `existingSessionId` is the open session of THIS bank account, or null | `Hasm.Api/Company/BankReconciliationEndpoints.cs` `OpenSession` (C2 R-1) |
| `409 statement_file_already_imported` body: `{ error, importId, importedAtUtc }` from the original import of the same file hash and account; both null if the original cannot be found | same file, `ImportStatement` (C2 R-4) |
| Report `statementLines[].amount` and `.remainingAmount` are BOTH the unmatched remainder (`amount - sign(amount) * sum(matched)`, rows with remainder 0 omitted); `ledgerLines[].remainingAmount` is the ledger remainder | `BankReconciliationReportEndpoints.cs` line 59-60; `BankReconciliationService.UnmatchedStatementLinesAsync` (line 512-522) |

## 2. Remaining-amount headings (answers Q-L37-2; supersedes finding M-5 of the C2 review and the Matching-tab paragraph on `col.statementAmountFull`)
The premise of M-5 (statement `amount` is the full line amount) is superseded by the server (Q-L23, verified above). Decision:
* The statement table column that shows `statementLines[].amount` is headed with the NEW key `lwb1.recon.col.statementRemaining`: EN "Statement remaining", AR «المتبقي في الكشف». It is the exact parallel of the existing `lwb1.recon.col.ledgerRemaining` (EN "Ledger remaining", AR «المتبقي في الدفتر», unchanged).
* `lwb1.recon.col.statementAmountFull` is RETIRED (not rendered). `lwb1.recon.statementLines.partialNotice` (the limitation text under the table) is RETIRED because the figure shown is now the true remainder. Local removes both keys and their tests together.
* The "partly matched" marker stays, because it is still true and still useful: a statement row whose id appears in `matches[].statementLineId` of the same snapshot shows `lwb1.recon.col.partlyMatched` (set membership only; the client computes nothing). No `originalAmount` field is wanted: the original amount is not needed to match, and showing it would need either a new server field or client subtraction. Not requested.
* Signs: unchanged (statement amounts keep their sign, negative = money out; Match uses the unsigned magnitude per C2 OQ-13).
* The staging row and the amount field use the remainder text as served; hints on over-match (`statement_line_over_matched`) stay as in C2 section 12.

## 3. 409 session_already_open (R-1)
Behaviour on `409 session_already_open` from "Open session":
1. If `existingSessionId` is a valid GUID (lowercase or uppercase hex, hyphenated; same guard as the other ids), show an inline `Banner` (warning, `role="status"`) with `lwb1.recon.session.alreadyOpenLink` and an action link `lwb1.recon.session.openExisting` that navigates to the same page with `?session=<existingSessionId>` (the page's existing resume mechanism, C2 OQ-3). The link is a real link (keyboard focusable, opens in place); after navigation focus moves to the session identity strip heading. No automatic redirect: the user chose "Open session" and is told what exists.
2. If `existingSessionId` is null, absent or not a GUID, show the same banner with the text `lwb1.recon.session.alreadyOpenNoLink` and no link. The old key `lwb1.recon.session.alreadyOpen` ("Open it from its link") is RETIRED because it promises a link that this case does not have; any other use of it is replaced by the NoLink text.
3. The chosen account stays selected; no other state is cleared.

| Key | EN | AR |
|---|---|---|
| `lwb1.recon.session.alreadyOpenLink` | A reconciliation session is already open for this account. | توجد جلسة مطابقة مفتوحة لهذا الحساب. |
| `lwb1.recon.session.openExisting` | Open the existing session | فتح الجلسة المفتوحة |
| `lwb1.recon.session.alreadyOpenNoLink` | A reconciliation session is already open for this account, but its reference could not be determined. | توجد جلسة مطابقة مفتوحة لهذا الحساب، وتعذّر تحديد مرجعها. |

## 4. 409 statement_file_already_imported (R-4)
Statement import page (Screen A), on `409 statement_file_already_imported`:
1. If `importId` is a valid GUID AND `importedAtUtc` is a valid UTC timestamp, the existing banner (`error.statement_file_already_imported`, unchanged) is followed by ONE detail line with `lwb1.recon.import.originalRef`, substituting `{when}` with the timestamp and `{id}` with the GUID. `{when}` is formatted by the shell's existing date-time display helper in UTC with the "UTC" suffix already contained in the text (display only; no `toLocaleString`, no `Intl.NumberFormat`, which `numberPolicy.test.ts` forbids in shared model files; Local chooses the helper). `{id}` is rendered in `bdi dir="ltr"` as the full GUID, selectable, no truncation. It is a reference, not a link: no import-detail screen exists and none is invented.
2. If either field is null, absent or invalid, show only the existing banner (no detail line). Both fields come from the same lookup, so a single missing field is treated as both missing.
3. The chosen account and file stay selected (already so); the import button stays enabled.

| Key | EN | AR |
|---|---|---|
| `lwb1.recon.import.originalRef` | This exact file was already imported on {when} (UTC). Import reference: {id}. | استُورد هذا الملف نفسه من قبل بتاريخ {when} (UTC). مرجع الاستيراد: {id}. |

## 5. Shell texts the clearance did not give (answers Q-L37-3)
| Need | Decision |
|---|---|
| Disabled Close button label | New key `lwb1.recon.session.close`: EN "Close session", AR «إغلاق الجلسة». The existing "Closing is not available yet" hint stays as the explanation (tooltip and `aria-describedby`); the hint is never the label. |
| Session not found page | Reuse `error.session_not_found` as the heading text; no new key; the account selector stays usable. |
| Generic load error | Reuse `error.generic` as the message with the Retry action. A raw error code is shown only as secondary muted text in `bdi` when no `error.<code>` text exists for it; it is never the primary message. |

## 6. Arabic and glossary check (author's own; independent confirmation requested)
Words used: «جلسة المطابقة» (already in `lwb1.recon.session.*`), «مرجع», «استُورد» (already in `error.statement_file_already_imported`), «المتبقي» (already in `col.ledgerRemaining`), «الكشف»/«الدفتر» (already in the C2 catalogue). No term from the forbidden list of `docs/QA/GLOSSARY.md` is used; no new Arabic term is introduced. NOT VERIFIED: `tools/verify/check-qa.js` and `languageQa`/`glossary` tests were not run by Cloud on these strings; Local runs them when adding the keys.

## 7. Acceptance criteria (added to C2 section 12)
1. A test with `409 session_already_open` and a valid `existingSessionId` shows `alreadyOpenLink` and a link whose href carries exactly that id; with null, absent and a non-GUID value (three tests) shows `alreadyOpenNoLink` and no link.
2. A test with `409 statement_file_already_imported` and both fields shows the detail line with the full GUID and the UTC time; with one field missing shows no detail line.
3. The statement table header is `statementRemaining`; `statementAmountFull` and `partialNotice` are not rendered and not present in either catalogue (no-gap test updated, not weakened).
4. No client arithmetic on any amount (existing C2 rule).
5. Screenshots (both locales, three sizes) of both banners and of the Matching tab headers; opened and inspected in the Cloud audit.
Layer reporting: browser (mock) and source only until the real-backend and native checks exist; G1 for C2 stays OPEN.
