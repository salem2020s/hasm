# HASM attachments: customer-managed malware protection model and residual risks

Status: owner decision option A of 2026-12-13 (D-627), implemented in application code only. Migration 0072 is byte-identical (sha256 `0c14d6908ae5ef3211a63479cdcc421f58d4a1cda0f903cbe0c0e0a563c3d94c`); no new migration and no schema change. Related: `docs/PHASE-3.12-QUOTA-SCAN.md`, `docs/PHASE-3.12-REMAINDER-MIGRATION-AUTHORIZATION-PACKAGE.md` section 3 (Q3=B), D-223, D-412.

This document is engineering documentation. It is not a legal opinion, a security certification or a professional sign-off; no human, legal or security review of it is claimed.

## 1. English

### 1.1 The model

* HASM is an accounting and inventory application, not an antivirus product. Each customer deploys and maintains its own endpoint and server malware protection (on the HASM server, on the file storage and on every workstation that opens attachments).
* HASM keeps its existing ClamAV integration (`Hasm:Attachments:Scanner:Mode=Clamd`, a customer-installed local clamd over loopback TCP) as an OPTIONAL, customer-managed feature. It is DISABLED by default (`Mode=Off`). HASM does not bundle, install, update or maintain ClamAV or its signatures, and no other antivirus provider is developed.
* Customer responsibility does NOT remove HASM's own security obligations (section 1.4): HASM still restricts file types and sizes, verifies integrity, encrypts sensitive files, enforces authorization and company isolation, writes the audit trail, never executes stored files and serves them only as downloads.

### 1.2 Behaviour by scanner mode

| Situation | Upload | Download |
|---|---|---|
| Scanning switched OFF (default) | Accepted after the type, size, quota and known-infected-digest checks; the upload audit event records `scan=off`. | Served normally to authorized users, explicitly as NOT scanned: nothing is written to the scan state, the file is never labelled clean, the HTTP response carries `X-Hasm-Malware-Scan: not-scanned`. |
| Scanning ON, scanner answers clean | Accepted, audit `scan=clean`. | A file without scan evidence is scanned at the download, the clean result is recorded and the file is served (`X-Hasm-Malware-Scan: scanned`). A file released by an administrator after an unavailable result and a successful re-scan is served with `X-Hasm-Malware-Scan: released`. |
| Scanning ON, infected | Refused (`malware_detected`), never stored as an attachment, bytes held in the owner-only quarantine directory (sensitive ones encrypted), audit 1609. | Recorded as infected (final) and refused (`attachment_quarantined`). |
| Scanning ON, scanner unavailable, failing or timing out | Refused (`scan_unavailable`, policy `Reject`, default) or held in quarantine (`scan_unavailable_quarantined`, policy `Quarantine`); never treated as clean. | Refused (`scan_unavailable`), nothing recorded, never treated as clean. |
| Known infected, quarantined (unavailable), release requested or pending | n/a | ALWAYS refused (`attachment_quarantined`), also after scanning is switched off. In addition, in EVERY scanner mode and whatever its own scan state (none, clean or released included), an attachment whose exact content digest (SHA-256) is confirmed infected for another attachment of the same company is refused before any scan, and nothing is written for it. This is an exact-bytes match, not detection. |
| Legacy file (stored before the scan policy existed: its upload audit event has no `scan=` field) | n/a | Refused until a scan succeeds (owner decision Q3=B), scanner on or off. |

Switching scanning back ON never cleans anything silently: a file without scan evidence is scanned before it is served, an unavailable scanner refuses it, and only a real clean result writes clean evidence.

### 1.3 How the download distinguishes the cases without a schema change

The attachment row has no scan column, and the scan table (0072) can only hold pending or clean rows at insertion, so neither can mark "stored while scanning was off" honestly. The evidence used is the upload audit event (business audit 1600), written in the SAME transaction as the attachment row into the append-only company audit stream. The gate reads the event text only; it does NOT verify the audit chain or its MAC when it decides, so this evidence is exactly as trustworthy as the company database (the same trust domain as the scan table; code holding the runtime database credentials could append such an event). Its text ends with `scan=off` or `scan=clean` for every upload made under the scan policy; the code before the scan policy wrote no `scan=` field. Exactly one upload event per attachment is required; the match is pinned by unit tests (`AttachmentScanPolicyEvidenceTests`). Limits: (a) the audit table has no index on the subject, so every lookup that is not memoised reads the whole company audit stream; the answer, positive AND negative (a legacy file can never gain an upload event, because event 1600 is written only together with a new row), is memoised per company and attachment in a bounded in-process memo, so each file costs at most one such read per server process until the memo is full (then it is emptied and answers are re-read); an indexed evidence source needs a migration and therefore an owner decision (V-58); (b) if the audit trail of a company were ever lost or replaced, its files fall back to the legacy (refused) treatment, which fails closed; (c) after a restore of an older backup set, the planned restore cutover enrols every file without scan evidence as pending (`ReenrolAfterRestoreAsync`), so with scanning off those files are refused until scanned (fail closed; the decision of whether to keep this for scanner-off installations belongs to the restore-cutover slice, which is not built).

### 1.4 HASM's own controls (verified in code on this branch; anything else is NOT VERIFIED)

| Control | Status |
|---|---|
| File-type allow-list (PDF, PNG, JPEG, plain text, CSV, XLSX, DOCX) with a content-signature check (magic bytes; text must be NUL-free UTF-8) | VERIFIED in `AttachmentService.UploadAsync` |
| Size limits: per file (default 25 MB, hard cap 100 MB), per-company quota, concurrent-upload and per-user slots, upload deadline and minimum data rate | VERIFIED (`AttachmentOptions`, upload route) |
| Integrity: SHA-256 of the plaintext stored and verified on EVERY read; a mismatch is audited and nothing is returned | VERIFIED (`OpenAsync`) |
| Encryption at rest: SENSITIVE files only (AES-256-GCM envelope, context bound to company and attachment). NORMAL files are stored unencrypted by HASM; disk or volume encryption is the customer's | VERIFIED (sensitive); normal files NOT encrypted by HASM |
| Authorization: authenticated session, selected company, RBAC permissions (view, upload, remove, separate sensitive permission), company-isolated storage folders | VERIFIED (`AttachmentManagementService`, endpoints) |
| Audit: upload (with the scan tag), removal, sensitive download, integrity failure, quarantine, scan results, quota levels | VERIFIED; NORMAL (non-sensitive) downloads and refused downloads are NOT audited (V-55) |
| Download hardening: `Content-Disposition: attachment` (never inline), `X-Content-Type-Options: nosniff`, `Content-Security-Policy: sandbox; default-src 'none'`, `Cache-Control: no-store`, no range requests | VERIFIED (`AttachmentEndpoints.Download`) |
| No server-side execution: the attachment code only hashes, checks the leading signature, encrypts, stores and reads bytes; it never opens, renders, decompresses or executes them | VERIFIED for the attachment code paths; a whole-application proof is NOT VERIFIED |
| Storage paths: generated names only, owner-only directories, symbolic links and junctions refused | VERIFIED (`AttachmentFileStore`) |
| UI indication that a file is not scanned | NOT BUILT (the API header exists; the Attachments screen does not show it yet, V-56) |

### 1.5 Residual cybersecurity risks (with scanning off, or when the customer's protection fails)

| Threat | Residual risk and mitigation |
|---|---|
| Malware uploaded, then downloaded by other users | HIGH without customer endpoint protection: HASM accepts an allowed type with a valid signature without inspecting its content. Mitigations: type allow-list, attachment-only download, nosniff and sandbox CSP, RBAC, audit of the upload; the customer's endpoint protection must scan files when they are opened. |
| Lateral spread through downloaded files | Same as above; a downloaded file leaves HASM's control. The not-scanned marker is only in the API response until the UI shows it (V-56). |
| Scanner outage (scanning ON) | Fail-closed: uploads refused or quarantined, downloads of files without evidence refused (availability impact, not a security bypass). |
| Legacy files | Refused until scanned (Q3=B): availability impact on installations that never enable a scanner. |
| Ransomware through attachments | HASM does not execute files; a client that opens an infected document is protected only by the customer's endpoint controls. Ransomware that encrypts the attachment storage is detected on read (hash mismatch, audited) but not prevented; recovery depends on the customer's backups (HASM backup sets include attachment files). |
| MIME spoofing and polyglots | Only the leading signature is checked: a file can be a valid PDF or ZIP and still carry active content (PDF JavaScript, embedded objects). The display name's extension is not bound to the declared type (for example a `.docm` name with the DOCX type): Office may then offer to run macros. Recommended follow-up: bind the extension to the type. CSV and text files can carry spreadsheet formulas (CSV injection) that run when opened in a spreadsheet program. |
| Size and decompression ("zip") bombs | The server never decompresses files and bounds the stored size; XLSX and DOCX are ZIP containers, so a small file can still expand hugely on the CLIENT that opens it. |
| Storage tampering | A changed or swapped file is detected on every read (plaintext hash; for sensitive files also the authenticated encryption bound to the attachment). An attacker who can write BOTH the database and the storage can defeat this; normal files are readable by anyone with storage access. |
| Audit or scan-state tampering by a database-level attacker | The runtime role cannot delete or truncate the audit or scan tables; a superuser-level attacker can, and the evidence used for option A is no stronger than the database it lives in. |

## 2. العربية

### 2.1 النموذج

* حسم تطبيق محاسبة ومخزون، وليس منتجًا لمكافحة الفيروسات. يتولى كل عميل نشر حماية أجهزته وخوادمه من البرمجيات الخبيثة وصيانتها (على خادم حسم، وعلى وحدة تخزين الملفات، وعلى كل جهاز يفتح المرفقات).
* يحتفظ حسم بتكامله الحالي مع ClamAV (الإعداد `Hasm:Attachments:Scanner:Mode=Clamd`، خدمة clamd محلية يثبتها العميل وتعمل عبر عنوان الاسترجاع المحلي) ميزةً اختيارية يديرها العميل، وهي معطّلة افتراضيًا (`Mode=Off`). لا يضمّن حسم برنامج ClamAV أو تواقيعه، ولا يثبتها ولا يحدّثها ولا يصونها، ولا يطوّر مزوّدًا آخر لمكافحة الفيروسات.
* مسؤولية العميل لا تُسقط التزامات حسم الأمنية الخاصة به (البند 2.4): يظل حسم يقيّد أنواع الملفات وأحجامها، ويتحقق من سلامتها، ويشفّر الملفات الحساسة، ويطبّق الصلاحيات وعزل الشركات، ويسجّل سجل التدقيق، ولا ينفّذ الملفات المخزنة أبدًا، ويقدّمها للتنزيل فقط.

### 2.2 السلوك بحسب وضع الفحص

| الحالة | الرفع | التنزيل |
|---|---|---|
| الفحص معطّل (الافتراضي) | يُقبل بعد فحوص النوع والحجم والحصة وبصمة المحتوى المعروف إصابته؛ ويسجّل حدث التدقيق `scan=off`. | يُقدَّم للمستخدمين المخوّلين بشكل طبيعي على أنه غير مفحوص صراحةً: لا يُكتب شيء في حالة الفحص، ولا يوصف الملف أبدًا بأنه سليم، وتحمل الاستجابة الترويسة `X-Hasm-Malware-Scan: not-scanned`. |
| الفحص مفعّل والنتيجة سليمة | يُقبل، والتدقيق `scan=clean`. | الملف الذي لا يملك دليل فحص يُفحص عند التنزيل، وتُسجَّل النتيجة السليمة ثم يُقدَّم (`X-Hasm-Malware-Scan: scanned`). والملف الذي أفرج عنه مسؤول بعد تعذّر الفحص ونجاح إعادة الفحص يُقدَّم بالترويسة `X-Hasm-Malware-Scan: released`. |
| الفحص مفعّل والملف مصاب | يُرفض (`malware_detected`)، ولا يُخزَّن مرفقًا أبدًا، وتُحتجز بياناته في مجلد العزل الخاص بالمالك (والحساس منها مشفّر)، مع حدث التدقيق 1609. | يُسجَّل مصابًا (نهائيًا) ويُرفض (`attachment_quarantined`). |
| الفحص مفعّل والماسح غير متاح أو متعطّل أو انتهت مهلته | يُرفض (`scan_unavailable`، السياسة `Reject` الافتراضية) أو يُحتجز في العزل (`scan_unavailable_quarantined`، السياسة `Quarantine`)؛ ولا يُعامل أبدًا على أنه سليم. | يُرفض (`scan_unavailable`) دون تسجيل أي شيء، ولا يُعامل أبدًا على أنه سليم. |
| مصاب معروف، أو معزول لتعذّر الفحص، أو طُلب الإفراج عنه، أو قيد الانتظار | لا ينطبق | يُرفض دائمًا (`attachment_quarantined`)، حتى بعد تعطيل الفحص. وفضلًا عن ذلك، وفي كل أوضاع الماسح وأيًّا كانت حالة فحصه هو (بما في ذلك عدم وجود فحص أو السليم أو المُفرَج عنه)، يُرفض المرفق الذي تطابق بصمة محتواه (SHA-256) بصمة مرفق آخر ثبتت إصابته في الشركة نفسها، وذلك قبل أي فحص ودون كتابة أي شيء له. وهذه مطابقة للبايتات نفسها، وليست كشفًا. |
| ملف قديم (خُزّن قبل وجود سياسة الفحص: حدث رفعه لا يحتوي الحقل `scan=`) | لا ينطبق | يُرفض إلى أن ينجح فحصه (قرار المالك Q3=B)، سواء كان الفحص مفعّلًا أم معطّلًا. |

إعادة تفعيل الفحص لا تجعل أي ملف سليمًا خلسةً: الملف الذي لا يملك دليل فحص يُفحص قبل تقديمه، والماسح غير المتاح يرفضه، ولا يُكتب دليل السلامة إلا بنتيجة فحص سليمة حقيقية.

### 2.3 كيف يميّز التنزيل بين الحالات دون تغيير المخطط

لا يحتوي سجل المرفق عمود فحص، وجدول الفحص (0072) لا يقبل عند الإدراج إلا حالتي الانتظار أو السليم، فلا يمكن لأيٍّ منهما أن يعبّر بصدق عن "خُزّن والفحص معطّل". الدليل المستخدم هو حدث تدقيق الرفع (التدقيق التجاري 1600) المكتوب في المعاملة نفسها مع سجل المرفق ضمن سلسلة تدقيق الشركة الإلحاقية. ولا يقرأ مسار القرار إلا نص الحدث؛ فلا يتحقق من تسلسل التدقيق ولا من رمز مصادقة الرسائل المفتاحي (MAC) عند اتخاذ القرار، ولذلك فإن هذا الدليل موثوق بقدر قاعدة بيانات الشركة تمامًا (نطاق الثقة نفسه لجدول الفحص؛ إذ تستطيع شيفرة تملك بيانات اعتماد دور التشغيل إلحاق حدث كهذا). ينتهي نصه بـ `scan=off` أو `scan=clean` لكل رفع جرى في ظل سياسة الفحص، بينما لم تكتب الشيفرة السابقة لسياسة الفحص أي حقل `scan=`. ويُشترط وجود حدث رفع واحد بالضبط لكل مرفق، وقاعدة المطابقة مثبّتة باختبارات الوحدة (`AttachmentScanPolicyEvidenceTests`). الحدود: (أ) لا يوجد فهرس على موضوع الحدث في جدول التدقيق، لذا فإن كل استعلام غير محفوظ في الذاكرة يقرأ سلسلة تدقيق الشركة كاملة؛ وتُحفظ الإجابة، الإيجابية والسلبية معًا (إذ لا يمكن لملف قديم أن يكتسب حدث رفع، لأن الحدث 1600 لا يُكتب إلا مع سجل جديد)، لكل شركة ومرفق في ذاكرة محدودة داخل العملية، فلا يكلّف كل ملف أكثر من قراءة واحدة كهذه في كل عملية خادم إلى أن تمتلئ الذاكرة (فتُفرَّغ وتُعاد قراءة الإجابات)؛ ومصدر دليل مفهرس يحتاج إلى ترحيل، ومن ثم إلى قرار المالك (V-58)؛ (ب) إذا فُقد سجل تدقيق شركة أو استُبدل، تعود ملفاتها إلى معاملة الملفات القديمة (الرفض)، وهو فشل آمن؛ (ج) بعد استعادة نسخة احتياطية أقدم، تسجّل خطوة التحويل المخططة للاستعادة كل ملف بلا دليل فحص على أنه قيد الانتظار (`ReenrolAfterRestoreAsync`)، فتُرفض هذه الملفات مع تعطيل الفحص إلى أن تُفحص (فشل آمن؛ والقرار بشأن إبقاء ذلك للتثبيتات التي لا تستخدم الماسح يعود إلى شريحة تحويل الاستعادة، وهي غير منفّذة).

### 2.4 ضوابط حسم الخاصة (متحقَّق منها في الشيفرة على هذا الفرع؛ وما عداها غير متحقَّق منه)

| الضابط | الحالة |
|---|---|
| قائمة الأنواع المسموح بها (PDF وPNG وJPEG والنص العادي وCSV وXLSX وDOCX) مع فحص توقيع المحتوى (البايتات الأولى؛ والنص يجب أن يكون UTF-8 بلا محارف NUL) | متحقَّق منه في `AttachmentService.UploadAsync` |
| حدود الحجم: لكل ملف (25 ميغابايت افتراضيًا، والحد الأقصى الصارم 100 ميغابايت)، وحصة لكل شركة، وحدود الرفع المتزامن ولكل مستخدم، ومهلة الرفع والحد الأدنى لمعدل البيانات | متحقَّق منه |
| السلامة: تُخزَّن بصمة SHA-256 للنص الأصلي ويُتحقق منها عند كل قراءة؛ ويُسجَّل عدم التطابق ولا يُعاد شيء | متحقَّق منه (`OpenAsync`) |
| التشفير أثناء التخزين: للملفات الحساسة فقط (غلاف AES-256-GCM مرتبط بالشركة والمرفق). الملفات العادية يخزّنها حسم دون تشفير، وتشفير القرص أو وحدة التخزين مسؤولية العميل | متحقَّق منه للحساسة؛ الملفات العادية غير مشفّرة من حسم |
| الصلاحيات: جلسة موثّقة وشركة مختارة وصلاحيات أدوار (العرض والرفع والإزالة وصلاحية منفصلة للحساس) ومجلدات تخزين معزولة لكل شركة | متحقَّق منه |
| التدقيق: الرفع (مع وسم الفحص) والإزالة وتنزيل الحساس وفشل السلامة والعزل ونتائج الفحص ومستويات الحصة | متحقَّق منه؛ أما تنزيل الملفات العادية والتنزيلات المرفوضة فلا تُسجَّل (V-55) |
| تحصين التنزيل: `Content-Disposition: attachment` (لا عرض مضمّن أبدًا)، و`X-Content-Type-Options: nosniff`، و`Content-Security-Policy: sandbox; default-src 'none'`، و`Cache-Control: no-store`، ولا طلبات نطاق | متحقَّق منه (`AttachmentEndpoints.Download`) |
| عدم التنفيذ على الخادم: شيفرة المرفقات تحسب البصمة وتفحص التوقيع الأولي وتشفّر وتخزّن وتقرأ البايتات فقط، ولا تفتح الملفات أو تعرضها أو تفك ضغطها أو تنفّذها | متحقَّق منه لمسارات شيفرة المرفقات؛ والإثبات على مستوى التطبيق كله غير متحقَّق منه |
| مسارات التخزين: أسماء مولّدة فقط ومجلدات خاصة بالمالك ورفض الروابط الرمزية ونقاط الوصل | متحقَّق منه (`AttachmentFileStore`) |
| إظهار أن الملف غير مفحوص في واجهة المستخدم | غير منفّذ (الترويسة موجودة في الواجهة البرمجية، ولا تعرضها شاشة المرفقات بعد، V-56) |

### 2.5 المخاطر السيبرانية المتبقية (مع تعطيل الفحص، أو عند إخفاق حماية العميل)

| التهديد | الخطر المتبقي وسبل التخفيف |
|---|---|
| رفع برمجية خبيثة ثم تنزيلها من مستخدمين آخرين | مرتفع دون حماية أجهزة لدى العميل: يقبل حسم النوع المسموح ذا التوقيع الصحيح دون فحص محتواه. التخفيف: قائمة الأنواع، والتنزيل كمرفق فقط، وnosniff وسياسة sandbox، والصلاحيات، وتدقيق الرفع؛ ويجب أن تفحص حماية العميل الملفات عند فتحها. |
| الانتشار الجانبي عبر الملفات المنزّلة | كما سبق؛ فالملف المنزّل يخرج عن سيطرة حسم. وعلامة "غير مفحوص" موجودة في استجابة الواجهة البرمجية فقط إلى أن تعرضها الواجهة (V-56). |
| تعطّل الماسح (مع تفعيل الفحص) | فشل آمن: يُرفض الرفع أو يُعزل، ويُرفض تنزيل الملفات التي لا تملك دليل فحص (أثر على التوافر، لا تجاوز أمني). |
| الملفات القديمة | تُرفض إلى أن تُفحص (Q3=B): أثر على التوافر في التثبيتات التي لا تفعّل الماسح أبدًا. |
| برمجيات الفدية عبر المرفقات | لا ينفّذ حسم الملفات؛ والجهاز الذي يفتح مستندًا مصابًا لا تحميه إلا ضوابط العميل. وبرمجية الفدية التي تشفّر مخزن المرفقات تُكتشف عند القراءة (عدم تطابق البصمة، مع التسجيل) ولكن لا تُمنع؛ ويعتمد التعافي على نسخ العميل الاحتياطية (تتضمن مجموعات النسخ الاحتياطي في حسم ملفات المرفقات). |
| انتحال نوع المحتوى والملفات متعددة الصيغ | يُفحص التوقيع الأولي فقط: قد يكون الملف PDF أو ZIP صالحًا ويحمل محتوى نشطًا (JavaScript في PDF أو كائنات مضمّنة). وامتداد اسم العرض غير مرتبط بالنوع المعلن (مثل اسم `.docm` بنوع DOCX)، وقد يعرض Office عندها تشغيل وحدات الماكرو. المتابعة الموصى بها: ربط الامتداد بالنوع. وقد تحمل ملفات CSV والنص صيغ جداول بيانات (حقن CSV) تعمل عند فتحها في برنامج جداول بيانات. |
| قنابل الحجم وفك الضغط | لا يفك الخادم ضغط الملفات أبدًا ويقيّد الحجم المخزَّن؛ لكن XLSX وDOCX حاويات ZIP، فقد يتمدد ملف صغير تمددًا هائلًا على جهاز العميل الذي يفتحه. |
| العبث بالتخزين | يُكتشف الملف المعدَّل أو المستبدل عند كل قراءة (بصمة النص الأصلي؛ وللملفات الحساسة أيضًا التشفير الموثّق المرتبط بالمرفق). ويستطيع من يملك صلاحية الكتابة في قاعدة البيانات والتخزين معًا تجاوز ذلك؛ والملفات العادية مقروءة لكل من يصل إلى التخزين. |
| العبث بالتدقيق أو بحالة الفحص من مهاجم على مستوى قاعدة البيانات | لا يستطيع دور التشغيل حذف جداول التدقيق أو الفحص أو إفراغها؛ أما المهاجم بصلاحيات المستخدم الأعلى فيستطيع، والدليل المستخدم في الخيار A ليس أقوى من قاعدة البيانات التي يقيم فيها. |
