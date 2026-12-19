# CLEARANCE C3, addendum 1: the six `lwb1.entity.*` texts (answers Q-L35-5)

Status: design addendum by the Cloud design authority, 2026-12-17. Supplements `CLEARANCE-C3-entity-pickers-for-the-lw16-report-kit.md` (rev 3, branch `claude/design-clearance-4b` @ 813992b0222f) section 7, which names only `lwb1.entity.limit` and `lwb1.entity.labels_failed` and says the other six are "kept as written" on `local/LW-V3` b71e91af5. That commit is reachable (`origin/feature/local-v3-continuous` contains it); the texts below were read there (`messages.lwb1.common.ts` lines 8-13 AR, 56-61 EN). Source-level only; independent review of the one changed text and of the Arabic wording is requested before the catalogue merge; the author does not approve it.

Local may add these six keys to `messages.lwb1.common.ts` now (new text only; no screen uses them before WP-C3-2).

| Key | EN | AR | Decision |
|---|---|---|---|
| `lwb1.entity.unavailable` | Search is not available right now; this field cannot be chosen. | البحث غير متاح حالياً؛ لا يمكن اختيار هذا الحقل. | accepted as written (also used for `409 company_not_selected`, C3 section 6) |
| `lwb1.entity.denied` | You do not have permission to search this list. | ليست لديك صلاحية للبحث في هذه القائمة. | accepted as written (does not say whether the kind exists, C3 rule) |
| `lwb1.entity.unresolved` | Selected item (name not available) | عنصر محدد (الاسم غير متاح) | accepted as written (never shows the id, C3 5.4) |
| `lwb1.entity.remove` | Remove {label} | إزالة {label} | accepted as written (accessible name of the Remove button) |
| `lwb1.entity.selected` | Selected | المحدد | accepted as written (list caption) |
| `lwb1.entity.scope_changed` | The company changed; earlier selections were reset. | تغيّرت الشركة؛ أُعيد تعيين الاختيارات السابقة. | CHANGED: the original says "scope" ("The scope changed"), which is internal wording. C3 R-6 defines the lookup scope as the company only (`c:<companyId>`, no branch part), and the reset happens only on a company switch, so the user-facing word is "company" |

Arabic words are existing glossary terms («الشركة»); no forbidden term used; `check-qa.js` and the language tests were NOT run by Cloud on these strings (Local runs them when adding the keys).
