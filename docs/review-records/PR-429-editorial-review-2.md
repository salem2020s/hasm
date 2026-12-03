# Independent review record: PR #429 bilingual editorial review 2 (re-review)

* **Pull request:** #429 (feature/ui-slice-7b-journal-pilot, journal pilot of the interactive assistant)
* **Head SHA reviewed (full 40 characters):** 2939523c210aae33aec511b4d01d6acf135b209f
* **Reviewer context:** separate subagent (Claude Opus 5.5, Anthropic model family), not the author's context; same reviewer as editorial review 1 (head 666ea5606772e46bb0056743be3a34a272c0ce3a), re-review prompt from the lead session: "Re-review the content and its presentation again over the FULL diff ... report only remaining High/Medium (Lows recorded)". THIS IS A MODEL-BASED EDITORIAL REVIEW. NO HUMAN ACCOUNTING SIGN-OFF AND NO HUMAN (NATIVE-LANGUAGE) EDITORIAL SIGN-OFF IS CLAIMED; the content metadata reviewer fields must stay empty on the strength of this record. It covers content strings and their presentation only, not code or security.
* **Scope read:** the full content part of `git diff origin/main...2939523c210aae33aec511b4d01d6acf135b209f` (guideContent.ts, fieldHelp.ts, pages/journal.ts, messages.guided.ts, messages.learningprefs.ts, messages.ts, GuidedHost.tsx presentation, app.css `.guide-actions`), with the delta `git diff 666ea560..2939523c` compared pair by pair, plus a regression sweep of the unchanged strings listed in editorial review 1. References as in review 1 (owner package standards read as data; docs/QA/GLOSSARY.md; `jrn.*` catalog).
* **Checks run (commands and results):** key parity of messages.guided.ts: 22 AR = 22 EN keys, same order; `node tools/verify/check-qa.js` (copy from origin/main) on the head tree: "check-qa OK"; `QA_CHROMIUM_PATH=/usr/bin/google-chrome npx playwright test -c playwright.qa.config.ts e2e-qa/journalGuide.spec.ts` in a separate worktree at the head (port 4173 checked free first): 12 passed, 30 screenshots; opened and inspected ar and en 960x600 explanation, ar 1366x768 paused (new balance text), en 1366x768 step-account. Example amounts in the lesson table are rendered by `group()` in LearningPanel.tsx (comma grouping, dot decimal, LTR) in both locales, the same convention as the story text and the journal form ("125.500"), so the M2 wording does not conflict with the product's number display.
* **Findings:** severity scale Critical, High, Medium, Low. All six Mediums of review 1 are resolved:
  * M1 resolved: the example account is «الصندوق» / "Cash" in the lesson lines, guide step and field help; «النقدية» / "cash" remains only for the balance concept.
  * M2 resolved: «500.000 دينار أردني (خمسمئة دينار؛ المنازل الثلاث بعد الفاصلة عشرية)» / "500.000 JOD (five hundred dinars; the three digits after the point are decimals)" states the amount in words once, unambiguously.
  * M3 resolved: «لحفظ المسودة قبل توازنها، تخطَّ هذه الخطوة.» / "To save the draft before it balances, skip this step." has an explicit referent; the currency exception is a separate sentence.
  * M4 resolved: «بدء الإجراء الموجّه»، «تخطّي الخطوة»، «تحديد موضع الحقل» now match «إيقاف مؤقت»، «متابعة»، «إعادة البدء»، «إغلاق الإرشاد».
  * M5 resolved: the intro says «الإرشاد». Term mapping is consistent across all pilot strings: «الإرشاد» = "the guide", «الإجراء الموجّه» = "guided procedure", section heading «المساعدة التفاعلية الموجّهة» = "Interactive guided assistance", panel title «وضع التعلّم» = "Learning Mode".
  * M6 resolved: EN Description help now carries the package's Arabic meaning (reason identified and reviewed later; filling it in recommended).
  * Review 1 Lows L1 to L9 and L12 are fixed or improved ("exactly one side", «صحيح» / "valid", «بصورة واضحة», «تعذّر فهم المبلغ», «وحُمّلت», "The field for this step", read_only names the permission, "Journal entry draft", "In Lines," / "Under Lines,").

  **Remaining Low (recorded, not blocking)**
  * L11 (open, as in review 1): «حساباً يقبل الترحيل» paraphrases the approved glossary term «حساب فرعي قابل للترحيل»; not a forbidden variant.
  * L13 (open, pre-existing): the form's own error shows the raw path "lines[0].accountId: ..." in both locales.
  * L14 (EN, pages/journal.ts details[4]): "cash on hand would fall" while AR says «رصيد الصندوق» and the account is now "Cash"; "the Cash balance would fall" would match.
  * L15 (AR style, example.story): «المنازل الثلاث بعد الفاصلة عشرية» is correct but slightly tautological; «والأرقام الثلاثة بعد الفاصلة أجزاء عشرية» reads more naturally.
  * L16 (AR, steps.balance): «فإن كانت بعملة أخرى فتخطَّها» can read as "if all lines are in another currency"; EN "for another currency" has the same looseness; «فإن استخدم أحد السطور عملة أخرى فتخطَّها» / "if any line uses another currency, skip it" would be exact.
  * L17 (visual, 960x600 explanation state): the sticky action group (three button rows in Arabic, two in English) overlays the lower part of the scrolling explanation; the text stays reachable by scrolling the panel, no form control or primary action of the journal form is covered (the group lives inside the assistance panel), and at 1366x768 nothing is covered.

  **Re-compared pairs (changed at this head)**

  | Key | AR | EN | Verdict |
  |---|---|---|---|
  | guide.title | مسودة قيد يومية | Journal entry draft | OK |
  | guide.intro | ...فلا يُدخل الإرشاد قيمة ولا يحفظ نيابةً عنك. | ...the guide never enters a value or saves for you. | OK |
  | steps.account | في «سطور القيد» اختر حساباً يقبل الترحيل... حساب الصندوق... | In Lines, choose a postable account... credited to Cash... | OK (L11) |
  | steps.amount | ...بمبلغ صحيح وموجب. | ...with a valid, positive amount. | OK |
  | steps.balance | ...لحفظ المسودة قبل توازنها، تخطَّ هذه الخطوة. لا يُتحقق من هذه الخطوة إلا إذا كانت كل السطور بالعملة الأساسية للشركة؛ فإن كانت بعملة أخرى فتخطَّها. | ...To save the draft before it balances, skip this step. This step is verified only when all lines use the company's base currency; for another currency, skip it. | OK (L16) |
  | line_side_invalid | يحمل السطر مبلغاً في طرف واحد فقط: مدين أو دائن، ولا يخلو منهما. | A line carries an amount on exactly one side: debit or credit. | OK |
  | amount_grouping | فواصل الآلاف في المبلغ غير مرتبة بصورة واضحة. | The thousands separators in the amount are not clear. | OK |
  | amount_invalid | تعذّر فهم المبلغ. | The amount could not be understood. | OK |
  | lines.required (fix) | أضف سطرين في «سطور القيد». | Add two lines under Lines. | OK |
  | end.revision_conflict | ...وحُمّلت أحدث نسخة؛ يمكنك إعادة بدء الإرشاد. | ...The latest version was loaded; you can restart the guide. | OK |
  | end.target_missing | العنصر المطلوب غير ظاهر الآن، فانتهى الإرشاد. | The field for this step is not visible, so the guide ended. | OK |
  | fieldHelp journal.description | ...حقل البيان اختياري، ويُستحسن تعبئته لتسهيل المراجعة المحاسبية. | ...optional, but filling it in is recommended because it makes the accounting review easier. | OK |
  | lesson how[1] | في «سطور القيد» أضف سطرين على الأقل... | Under Lines, add at least two lines... | OK |
  | lesson example.story | ...500.000 دينار أردني (خمسمئة دينار؛ المنازل الثلاث بعد الفاصلة عشرية)... 2,000.000... | ...500.000 JOD (five hundred dinars; the three digits after the point are decimals)... 2,000.000 JOD... | OK (L15) |
  | lesson example.lines[1] | الصندوق 500.000 دائن | Cash credit 500.000 | OK, balanced |
  | guide.start, skip, locate | بدء الإجراء الموجّه / تخطّي الخطوة / تحديد موضع الحقل | Start guided procedure / Skip step / Locate field | OK |
  | guide.read_only | لا تملك صلاحية تعديل هذا القيد... | You do not have permission to edit this entry... | OK |
  | guide.start_failed, guide.blocked | تعذّر البدء لأن عنصر الخطوة الأولى غير ظاهر الآن. / العنصر المطلوب غير ظاهر الآن... | ...the field of the first step is not visible right now. / The field for this step is not visible right now... | OK |

  Regression sweep: every pair marked OK in editorial review 1 (date, description and save steps; the remaining validation explanations; other end texts; field help for date, branch, line account, line description, debit, credit, save draft; guide status strings; assist.field_idle / assist.field_none; lesson effect and details[4] arithmetic) is unchanged at this head and still OK; accounting wording (debit/credit direction, balanced, draft vs submit/approve/post, reversal not deletion) unchanged and correct.

* **Blocker or High findings open:** none
* **NOT VERIFIED:** field-help rendering (no QA capture of that state); Tauri desktop rendering; screen-reader announcements; 1920x1080 captures not opened; any human accounting or native-language editorial judgement (model-based review only, no human sign-off claimed).
* **Verdict:** approve
