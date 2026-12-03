# Independent review record: PR #429 bilingual editorial review 1

* **Pull request:** #429 (feature/ui-slice-7b-journal-pilot, journal pilot of the interactive assistant)
* **Head SHA reviewed (full 40 characters):** 666ea5606772e46bb0056743be3a34a272c0ce3a
* **Reviewer context:** separate subagent (Claude Opus 5.5, Anthropic model family), not the author's context, launched by the lead session 078ff54c with an editorial-only prompt: "Independent BILINGUAL EDITORIAL review (Arabic and English, accounting terminology) of the user-facing educational content added by PR 429 ... classify High / Medium / Low; may not edit code, push or merge". THIS IS A MODEL-BASED EDITORIAL REVIEW. NO HUMAN ACCOUNTING SIGN-OFF AND NO HUMAN (NATIVE-LANGUAGE) EDITORIAL SIGN-OFF IS CLAIMED; the content metadata fields `accountingReviewer` / `editorialReviewer` must stay empty on the strength of this record. It is not the code/security review of the PR; it covers only content strings and their rendering.
* **Scope read:** `git diff origin/main...666ea5606772e46bb0056743be3a34a272c0ce3a` restricted to the content: `learning/assistant/guideContent.ts` (guide title, intro, six step texts, 39 validation explanations, 6 end texts), `learning/fieldHelp.ts` (8 journal field-help entries), `learning/pages/journal.ts` (lesson v3 changes), `messages.guided.ts` (22 keys per locale), `messages.learningprefs.ts` (assist.field_idle, new assist.field_none, removed assist.guided_on), `messages.ts` (catalog wiring), and how `GuidedHost.tsx` / `AssistancePanel.tsx` present them. References: owner package files INTERACTIVE-EDITORIAL-STANDARD.txt, GUIDE-STANDARD.txt, EDITORIAL.txt, LESSON-AUDIT.txt (journal rows), ASSISTANCE-FINDINGS.csv (journal rows) (read as data, no package script run); `docs/QA/GLOSSARY.md`; existing journal catalog (`jrn.*` in messages.ledger.ts, `jrn.error.*`); owner terminology «البيان» and «سطور القيد» for journal entries.
* **Checks run (commands and results):** `git diff --stat origin/main...<head>` (35 files); key parity script over messages.guided.ts: 22 AR keys = 22 EN keys, same order; grep for TODO/UNREVIEWED/placeholder text in content files: only the deliberate user notice `guide.unreviewed` and metadata `status: "UNREVIEWED"` (rendered only as a `data-content-status` attribute, not as visible text); `node tools/verify/check-qa.js` (copy taken from origin/main) on the head tree: "Check-qa OK"; `QA_CHROMIUM_PATH=/usr/bin/google-chrome npx playwright test -c playwright.qa.config.ts e2e-qa/journalGuide.spec.ts` in a separate worktree at the head (port 4173 verified free first; an isolated network namespace was tried but has no loopback tooling): 12 passed, 30 screenshots; opened and inspected ar/en 960x600 step-account, explanation, completed; ar 1366x768 offer; en 1366x768 paused (longest step text, "balance") and en 960x600 explanation.
* **Findings:** severity scale Critical, High, Medium, Low. No Critical or High finding: debit/credit direction (rent expense debited because the expense increases; cash credited because cash decreases), "balanced" (total debits equal total credits, difference zero), draft vs submission vs approval vs posting, and correction by reversal rather than deletion are stated correctly in both languages, and the example arithmetic (2,000.000 - 500.000 = 1,500.000; 2,000.000 - 0.125 = 1,999.875 JOD) is exact. «البيان» and «سطور القيد» are used consistently; «البنود» does not appear; «الوصف» does not appear as a field name (the common noun «وصفاً» inside a sentence matches the owner package wording).

  **Medium**
  * M1 (terminology consistency, guideContent.ts `steps.account`, fieldHelp.ts `journal.line-credit`, pages/journal.ts `example`): the cash account of the same rent example is named three ways inside one pilot: lesson line «النقدية في الصندوق» / "Cash on hand"; guide and field help «حساب الصندوق» / "Cash" (the fixture and QA chart name the account «الصندوق» / "Cash"); lesson effect «النقدية» / "cash". Use one account name for the example account in every surface (recommended: «الصندوق» / "Cash", matching the chart the user sees), keeping «النقدية» / "cash" only for the concept of the balance.
  * M2 (numerals, pages/journal.ts `example.story`, `example.effect`, `details[4]`): Arabic text now reads «500.000 دينار أردني». The previous version of the same lesson (and other lessons) wrote «500,000 ل.س» for half a million, and many Arabic-speaking readers use the dot as a thousands separator; a bookkeeper can read «500.000» as five hundred thousand. The surrounding «2,000.000» disambiguates only for a careful reader. Make the three-decimal convention explicit once (e.g. «500.000 دينار أردني (خمسمئة دينار بثلاث منازل عشرية)») or render the example amounts through the per-user number formatter, and apply the same convention in EN.
  * M3 (clarity, guideContent.ts `steps.balance` AR and EN): «... لكن لا يُقدَّم القيد قبل أن يتوازن؛ تخطَّ هذه الخطوة إن أردت ذلك» / "... cannot be submitted until it balances; skip this step if you want to do that." The referent of «ذلك» / "that" is grammatically the nearest clause (submitting), so the sentence can be read as "skip to submit an unbalanced entry". Rewrite: «لحفظ المسودة قبل توازنها، تخطَّ هذه الخطوة.» / "To save the draft before it balances, skip this step."
  * M4 (UI label convention, messages.guided.ts `guide.start`, `guide.skip`, `guide.locate`): the Arabic button group mixes imperatives («ابدأ الإجراء الموجّه»، «تخطَّ الخطوة»، «حدّد موضع الحقل») with verbal nouns («إيقاف مؤقت»، «متابعة»، «إعادة البدء»، «إغلاق الإرشاد»). The product's button convention is the verbal noun («حفظ المسودة»، «إضافة سطر»، «تخطّي الصف»). Recommended: «بدء الإجراء الموجّه»، «تخطّي الخطوة»، «تحديد موضع الحقل».
  * M5 (translation equivalence, guideContent.ts `intro`): AR «فلا يُدخل المساعد قيمة ولا يحفظ نيابةً عنك» names "the assistant" while EN says "the guide", and every other AR string calls it «الإرشاد». Use «فلا يُدخل الإرشاد قيمة ولا يحفظ نيابةً عنك».
  * M6 (translation equivalence, fieldHelp.ts `journal.description`): AR adds «ويُستحسن تعبئته لتسهيل المراجعة المحاسبية» (filling it is recommended) and «ومراجعته لاحقاً», which EN lacks; EN "helps reviewers identify the transaction" has no exact AR counterpart. The text is taken verbatim from the owner package (ASSISTANCE-FINDINGS.csv, fieldHelp memo), so alignment needs the owner's agreement; recommended EN addition: "Filling it in is recommended because it makes the accounting review easier."

  **Low**
  * L1 (EN, fieldHelp.ts `journal.line-debit`, journal.ts `example.effect`): "rent expense" (concept, lowercase singular) beside the account name "Rent expenses" (plural, used in guide `steps.account`, lesson lines, fixtures, other lessons). Acceptable as concept vs name; when the account is meant, write "Rent expenses". AR «مصروف الإيجار» is consistent.
  * L2 (EN, `line_side_invalid`): "and never neither" is awkward; "and never on neither" or "A line carries an amount on exactly one side: debit or credit."
  * L3 (AR calque, `steps.amount`): «بمبلغ مقروء وموجب» / "a readable, positive amount": «مقروء» means legible, not valid; recommended «بمبلغ صحيح وموجب» / "a valid, positive amount".
  * L4 (AR calque, `amount_grouping`, `amount_invalid`): «بيقين» (with certainty) reads as a literal translation; recommended «بوضوح» or «تعذّر فهم المبلغ».
  * L5 (tone, END_TEXT `revision_conflict`): AR first person «أعدنا تحميل أحدث نسخة» vs EN passive "The latest version was loaded"; use «وحُمّلت أحدث نسخة».
  * L6 (EN jargon, END_TEXT `target_missing`, `guide.blocked`): "The control to point at" is developer wording; "The field for this step is not visible right now."
  * L7 (parity of nuance, `guide.read_only`): AR names the permission («لا تملك صلاحية تعديل هذا القيد»), EN does not ("You cannot edit this entry"); "You do not have permission to edit this entry, ...".
  * L8 (EN heading, `JOURNAL_GUIDE.title`): "A journal entry draft" as a heading; "Journal entry draft".
  * L9 (EN caption binding, `steps.account`, `lines.required`): EN refers to "the entry lines" while the visible EN caption is "Lines" (`jrn.lines`); "Add two lines in the entry lines" is redundant. Use "In Lines, ..." / "Add two lines under Lines."
  * L10 (length, `steps.balance`): about 300 characters AR and EN, 10 wrapped lines at 1366x768, carrying the action plus two exceptions (unbalanced save, foreign currency) against GUIDE-STANDARD "one action per step"; consider moving the currency exception to the lesson.
  * L11 (glossary, `steps.account`, field help account): «حساباً يقبل الترحيل» is a paraphrase of the approved term «حساب فرعي قابل للترحيل»; not a forbidden variant and already present in the catalog, so acceptable; record for the terminology slice.
  * L12 (visual, 960x600 explanation state, both locales): the Restart and Dismiss buttons fall below the visible part of the assistance panel and need panel scrolling; text itself does not truncate or overflow horizontally in either locale at 960x600 or 1366x768.
  * L13 (pre-existing, not introduced by this PR): the form's own operational error shows a raw field path ("lines[0].accountId: ...") beside the new explanation in both locales; follow-up for the journal form, outside this content scope.

  **Reviewed strings** (long texts abbreviated with an ellipsis; full text in the files named above)

  | Key | AR | EN | Verdict |
  |---|---|---|---|
  | guide.title | مسودة قيد يومية | A journal entry draft | OK (L8) |
  | guide.intro | سجّل دفع إيجار المكتب نقداً كمسودة قيد... فلا يُدخل المساعد قيمة... | Record an office rent payment in cash as a draft entry... the guide never enters a value... | M5 |
  | steps.date | حدّد تاريخ القيد / حدّد في حقل «التاريخ» تاريخ العملية نفسها... | Set the entry date / Set Date to the date of the transaction itself... | OK |
  | steps.description | اكتب البيان / اكتب في حقل «البيان» وصفاً مختصراً... الحقل اختياري... | Write the description / In Description write a short explanation... optional... | OK |
  | steps.account | اختر حساباً في سطور القيد / ...مديناً في حساب مصروف الإيجار... ودائناً في حساب الصندوق... | Choose an account on an entry line / ...debited to Rent expenses... credited to Cash... | OK accounting; M1, L9, L11 |
  | steps.amount | أدخل مبلغاً موجباً في طرف واحد / ...بمبلغ مقروء وموجب | Enter a positive amount on one side / ...readable, positive amount | L3 |
  | steps.balance | قارن الفرق بين المدين والدائن / ...تخطَّ هذه الخطوة إن أردت ذلك... | Compare debits with credits / ...skip this step if you want to do that... | M3, L10 |
  | steps.save | احفظ المسودة / ...حفظ المسودة ليس تقديماً ولا اعتماداً ولا ترحيلاً. | Save the draft / ...not submission, approval or posting. | OK |
  | date_missing, entryDate.required | لا يمكن حفظ قيد بلا تاريخ... | An entry cannot be saved without a date... | OK |
  | entryDate.out_of_range | تاريخ القيد خارج المدى المقبول (من سنة 2000 إلى 2100). | ...outside the accepted range (the years 2000 to 2100). | OK |
  | branch_missing, branchId.required | يُسجَّل كل قيد على فرع. | Every entry is recorded on a branch. | OK |
  | lines_min_two, lines.required | يسجّل القيد طرفي العملية... | An entry records both sides of a transaction... | OK (L9) |
  | lines.too_many | عدد السطور في القيد تجاوز الحد المسموح. | The entry has more lines than are allowed. | OK |
  | line_account_missing, lines.accountId.required | لكل سطر في سطور القيد حساب يُسجَّل عليه المبلغ. | Every entry line records its amount on an account. | OK |
  | line_side_invalid | يحمل السطر مبلغاً في طرف واحد فقط... ولا يخلو منهما. | ...and never neither. | L2 |
  | amount_not_positive | المبلغ في القيد موجب دائماً؛ اتجاهه تحدده خانة المدين أو الدائن. | ...always positive; its direction comes from the debit or credit column. | OK |
  | amount_negative, must_not_be_negative | لا تُكتب إشارة سالبة... | A negative sign is not entered... | OK |
  | amount_grouping | فواصل الآلاف... بصورة يمكن قراءتها بيقين. | ...cannot be read with certainty. | L4 |
  | amount_too_precise, lines.*.too_many_decimals | ...ولا يُقرَّب تلقائياً. | ...never rounded for you. | OK |
  | amount_too_large, lines.*.out_of_range | المبلغ أكبر من الحد الأقصى المقبول. | The amount is larger than the maximum accepted. | OK |
  | amount_invalid | تعذّرت قراءة المبلغ بيقين. | The amount could not be read with certainty. | L4 |
  | account_not_found | ...غير موجود في دليل حسابات الشركة. | ...not in the company's chart of accounts. | OK |
  | account_not_postable | ...حسابات نشطة وقابلة للترحيل؛ أما الحساب الرئيسي فيجمع أرصدة الحسابات التابعة له. | ...active, postable accounts; a group account only summarizes its child accounts. | OK |
  | currency_not_enabled, currency_policy_violation | ...عملة غير مفعّلة... / ...سياسة العملة في حسابه. | ...not enabled... / ...currency policy of its account. | OK |
  | branch_not_found, branch_inactive | الفرع المختار غير موجود. / أحد الفروع... موقوف. | ...does not exist. / ...is inactive. | OK (matches jrn.error.branch_inactive) |
  | debit_and_credit, amount_required | يحمل السطر مبلغاً في طرف واحد فقط... / لكل سطر مبلغ في المدين أو في الدائن. | ...one side only... / Every line has an amount in Debit or in Credit. | OK |
  | cost_center_not_allocatable, cost_center_not_found, duplicate_cost_center, allocation_sum_mismatch | مراكز التكلفة الفرعية النشطة... / ...لا يساوي مبلغ السطر. | active, lowest-level cost centers... / ...does not add up to the line amount. | OK |
  | rate_override_forbidden | تجاوز سعر الصرف يتطلب صلاحية خاصة. | Overriding an exchange rate requires a special permission. | OK (matches jrn.error) |
  | entry_not_draft | لا يُعدَّل إلا القيد في حالة مسودة؛ وقد تغيّرت حالة هذا القيد. | Only a draft can be edited, and the status of this entry has changed. | OK |
  | end.revision_conflict | ...أعدنا تحميل أحدث نسخة... | ...The latest version was loaded... | L5 |
  | end.status_not_applicable, document_closed, assistance_disabled, scope_changed | ...فانتهى الإرشاد. | ..., so the guide ended. | OK |
  | end.target_missing, guide.blocked | العنصر المطلوب غير ظاهر الآن... | The control to point at is not visible... | L6 |
  | fieldHelp journal.date | يحدّد تاريخ القيد الفترة المالية... لا تاريخ إدخالها. | ...not the day you enter it. | OK |
  | fieldHelp journal.branch | اختر الفرع الذي تنتمي إليه العملية... | Choose the branch the transaction belongs to... | OK |
  | fieldHelp journal.description | اكتب وصفاً مختصراً... ويُستحسن تعبئته لتسهيل المراجعة المحاسبية. | Write a short description... helps reviewers identify the transaction. | M6 |
  | fieldHelp journal.line-account | اختر حساباً يقبل الترحيل؛ فالحساب الرئيسي... | Choose a postable account; a group account... | OK (L11) |
  | fieldHelp journal.line-description | ملاحظة اختيارية على هذا السطر وحده؛ أما «البيان»... | An optional note on this line only; the entry's Description... | OK |
  | fieldHelp journal.line-debit | ...يزيد المبلغ المدين رصيد مصروف الإيجار... | ...the debit increases rent expense... | OK accounting; L1 |
  | fieldHelp journal.line-credit | ...في سطر حساب الصندوق لإثبات انخفاض النقدية... | ...on the Cash line to record the decrease in cash... | OK accounting; M1 |
  | fieldHelp journal.save-draft | ...يمكن حفظ مسودة غير متوازنة... ليس تقديماً ولا اعتماداً ولا ترحيلاً. | ...An unbalanced draft can be saved... not submission, approval or posting. | OK |
  | lesson how[0], how[1] | ...واكتب «البيان» إن أردت... / في «سطور القيد» أضف سطرين... | ...write a Description if you want... / In the entry lines add at least two lines... | OK (L9) |
  | lesson example.story, effect | ...500.000 دينار أردني... 2,000.000... 1,500.000 | ...500.000 JOD... 2,000.000... 1,500.000 JOD | arithmetic OK; M1, M2 |
  | lesson example.lines | مصروف الإيجار 500.000 مدين / النقدية في الصندوق 500.000 دائن | Rent expenses debit / Cash on hand credit | OK balanced; M1 |
  | lesson details[4] | الدقة مهمة: لو كان المبلغ المدفوع 0.125... 1,999.875... | Exact amounts matter: ... 0.125... 1,999.875 JOD... | OK arithmetic; M2 |
  | guide.none_page, open_doc, not_draft | ...لا يوجد إجراء موجّه لهذه الشاشة بعد. / افتح قيداً... / ...في حالة مسودة. | ...no guided procedure for this page yet. / Open an entry... / ...entries that are drafts. | OK |
  | guide.read_only | لا تملك صلاحية تعديل هذا القيد... | You cannot edit this entry... | L7 |
  | guide.start, skip, locate | ابدأ الإجراء الموجّه / تخطَّ الخطوة / حدّد موضع الحقل | Start guided procedure / Skip step / Locate field | M4 |
  | guide.pause, resume, restart, dismiss, controls | إيقاف مؤقت / متابعة / إعادة البدء / إغلاق الإرشاد / أزرار الإرشاد | Pause / Resume / Restart / Dismiss guide / Guide controls | OK |
  | guide.start_failed | تعذّر البدء لأن عنصر الخطوة الأولى غير ظاهر الآن. | It could not start because the control of the first step is not visible right now. | OK (L6 wording) |
  | guide.step_of | الخطوة {n} من {total} | Step {n} of {total} | OK |
  | guide.paused, completed, completed_skips, dismissed | متوقف مؤقتاً... / تم التحقق من جميع الخطوات... / ...المتخطاة لم يُتحقق منها. / أُغلق الإرشاد لهذا القيد. | Paused... / All steps were verified... / ...skipped steps were not verified. / The guide was dismissed for this entry. | OK |
  | guide.explain, fix | لماذا رُفض ذلك / كيف تصحّحه: | Why this was refused / How to correct it: | OK |
  | guide.unreviewed | هذا المحتوى لم يراجعه بعد محاسب مستقل ولا محرر لغوي. | This content has not yet been reviewed by an independent accountant or editor. | OK (plain-language notice; no raw UNREVIEWED token visible) |
  | assist.field_idle, assist.field_none | اختر حقلاً يدعم التعليمات لعرض شرحه هنا. (+ لا تتوفر تعليمات للحقول في هذه الشاشة بعد.) | Select a field that has help to see it here. (+ No field on this page has help yet.) | OK |

* **Blocker or High findings open:** none
* **NOT VERIFIED:** field-help text rendering (the QA spec captures no field-help state; lengths were judged from the source only); the Tauri desktop rendering; screen-reader announcements; 1920x1080 captures were produced but not opened; any human accounting or native-language editorial judgement (this is a model-based review only, no human sign-off claimed); behavioural truth of claims such as a line-level branch differing from the header branch (engineering scope, not editorial).
* **Verdict:** request changes
