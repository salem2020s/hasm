# Operations runbook: log redaction, support bundle, key-rotation check, alerts / دليل التشغيل: إخفاء البيانات الحساسة وحزمة الدعم وفحص تدوير المفاتيح والتنبيهات

Status / الحالة: 2026-12-13, Phase 4.6 (LW-47). Source of truth for behaviour: the code and `docs/PHASE-4.6.md`. / مرجع السلوك: الشيفرة والملف `docs/PHASE-4.6.md`.

**English note.** The Arabic text in this runbook has NOT had an independent editorial review. No human sign-off is claimed. Where the two languages differ, the English text and the code are authoritative.

**ملاحظة بالعربية.** لم تخضع الصياغة العربية في هذا الدليل لمراجعة تحريرية مستقلة، ولا يُدّعى وجود أي اعتماد بشري لها. عند أي اختلاف بين اللغتين يُعتمد النص الإنجليزي والشيفرة.

Labels used in both languages / التسميات المستخدمة: **delivered** = موجود في الشيفرة ومُختبر؛ **planned** = مخطط له ولم يُنفَّذ بعد؛ **NOT VERIFIED** = لم يُجرَّب فعليًا في بيئة حقيقية.

Related runbook / دليل ذو صلة: `docs/RUNBOOK-KEY-ROTATION-AND-SUPPORT-BUNDLE.md` (key rotation steps per key class / خطوات تدوير كل نوع من المفاتيح).

---

## 1. Log redaction / إخفاء البيانات الحساسة من السجلات

### 1.1 English
**What is delivered.** One central component (`LogRedactor`) removes recognised secrets from text before it is written to a log file, put in a support bundle or put in an alert. It recognises, among others: passwords, tokens, API keys and connection-string credentials written as `name=value` or JSON, `Authorization` and `Cookie` headers, Bearer and Basic tokens, JWTs, credentials inside URLs, PEM key blocks, TOTP URIs, HASM licence and recovery tokens, long token-like or hex strings, sensitive URL query parameters, and PostgreSQL `Key (column)=(value)` detail lines. It also defeats several disguises: percent-encoding, zero-width characters, look-alike letters (Cyrillic, Greek, full-width) in the key name, a key name split over line breaks (also when an earlier value precedes it), JSON-escaped key names such as `\u0070assword` (read as `password`), and base64-wrapped `password=...` text. Line breaks and control characters are neutralised so that one log entry cannot forge another (log forging). If the redactor times out or fails, it outputs `[REDACTED-UNSAFE]`, never the original text.
**What is wired today.** The daily file log sink of the API service, the console and debug log providers of every other run mode of the API (the Windows Event Log provider is removed there and exceptions are logged by type name only), the printed failure messages of `Hasm.Admin`, the support bundle and the alert channel use the redactor (see `docs/PHASE-4.6.md`, S2).
**Known limits (do not rely on the redactor for these).**
* A secret written as ordinary prose with no key name and no recognisable pattern (for example "the code is hunter2") cannot be detected.
* Recovery word lists (mnemonics) without a key name are not detected.
* A quoted value inside free text (for example a rejected input echoed in a validation message) is removed only by the dedicated SQL/validation entry points and for exceptions, not by the general text entry point. Therefore: log messages and alert messages must be fixed text; variable data should reach an alert only as an exception object.
* Over-redaction (safe direction): an ordinary word at the end of a line can be joined with a name/value on the next line, e.g. `user logged in` + `key: rotated` is shown redacted.
* Look-alike characters outside the built-in folding table, a key name split by anything other than line breaks (any line-break character, or a written `\n`/`\r` escape inside a quoted key such as JSON; outside quotes a written `\n` is treated as ordinary text so that Windows paths stay intact; blank lines and surrounding spaces or tabs are allowed), a name fragment that follows a long token-like value at the end of the previous line (the value is never folded into the name), in the support bundle a key name split over three or more log lines (the bundle checks pairs of adjacent lines), and base64 runs shorter than 16 characters are not covered.
**Operator rule.** Never type secrets into free-text fields that are logged. If you suspect a secret reached a log, treat it as exposed: rotate it (see the key rotation runbook) and keep the log restricted.

### 1.2 العربية
**ما هو منفَّذ.** يوجد مكوّن مركزي واحد (`LogRedactor`) يُخفي الأسرار المعروفة من النص قبل كتابته في ملف السجل أو وضعه في حزمة الدعم أو في تنبيه. ومن الأسرار التي يتعرّف عليها: كلمات المرور والرموز (tokens) ومفاتيح الواجهة البرمجية وبيانات الاتصال بقاعدة البيانات بصيغة `name=value` أو JSON، وترويسات `Authorization` و`Cookie`، ورموز Bearer وBasic، وJWT، وبيانات الدخول داخل الروابط، وكتل المفاتيح الخاصة بصيغة PEM، وروابط TOTP، ورموز الترخيص والاسترداد الخاصة بالنظام، والسلاسل الطويلة الشبيهة بالرموز أو السداسية العشرية، ومعاملات الاستعلام الحساسة في الروابط، وأسطر `Key (column)=(value)` الصادرة عن PostgreSQL. كما يتصدّى لعدة أساليب تمويه: الترميز بالنسبة المئوية، والمحارف عديمة العرض، والحروف المشابهة شكلًا (السيريلية واليونانية وعريضة العرض) في اسم المفتاح، وتقسيم اسم المفتاح على عدة أسطر (حتى لو سبقته قيمة أخرى)، وأسماء المفاتيح المكتوبة بصيغة JSON المُهرَّبة مثل `\u0070assword` (تُقرأ `password`)، والنص `password=...` المغلَّف بترميز base64. ويُحيَّد فاصل السطر والمحارف الخاصة حتى لا يستطيع سطر في السجل أن يزوّر سطرًا آخر (تزوير السجلات). وعند انتهاء مهلة المعالجة أو حدوث خطأ يُخرج المكوّن العبارة `[REDACTED-UNSAFE]` ولا يُخرج النص الأصلي أبدًا.
**ما هو موصول حاليًا.** يستخدم المكوّنَ مُخرَجُ السجل اليومي لخدمة الواجهة البرمجية، ومزوّدا سجل وحدة التحكم والتصحيح في كل أوضاع التشغيل الأخرى للواجهة البرمجية (يُزال فيها مزوّد سجل أحداث ويندوز ولا يُسجَّل من الاستثناء إلا نوعه)، ورسائل الفشل التي يطبعها `Hasm.Admin`، وحزمة الدعم، وقناة التنبيهات (انظر `docs/PHASE-4.6.md`، الشريحة S2).
**حدود معروفة (لا تعتمد على المكوّن فيها).**
* السر المكتوب كنص عادي بلا اسم مفتاح ولا نمط معروف (مثل «الرمز هو hunter2») لا يمكن اكتشافه.
* قوائم كلمات الاسترداد (mnemonics) بلا اسم مفتاح لا تُكتشف.
* القيمة المقتبسة داخل نص حر (مثل مُدخل مرفوض تعيده رسالة التحقق) لا تُحذف إلا عبر نقاط الدخول المخصّصة لنصوص SQL والتحقق وعند معالجة الاستثناءات، ولا تُحذف عبر نقطة معالجة النص العامة. لذلك يجب أن تكون رسائل السجل ورسائل التنبيه نصًا ثابتًا، وألّا تصل البيانات المتغيّرة إلى التنبيه إلا في كائن استثناء.
* إخفاء زائد (في الاتجاه الآمن): قد تُضمّ كلمة عادية في نهاية سطر إلى اسم وقيمة في السطر التالي، فمثلًا يظهر `user logged in` مع `key: rotated` مُخفًى.
* الحروف المشابهة شكلًا خارج جدول الحروف المعتمد، واسم المفتاح المقسوم بغير فواصل الأسطر (أي محرف فاصل أسطر، أو تهريب `\n`/`\r` مكتوب نصًا داخل مفتاح بين علامتي اقتباس كما في JSON؛ أما خارج الاقتباس فيُعامل `\n` المكتوب كنص عادي حتى تبقى مسارات ويندوز سليمة؛ مع الأسطر الفارغة وما حولها من مسافات)، وجزء الاسم الذي يلي قيمة طويلة شبيهة بالرموز في نهاية السطر السابق (لا تُضمّ القيمة إلى الاسم أبدًا)، واسم المفتاح المقسوم على ثلاثة أسطر أو أكثر داخل حزمة الدعم (إذ تفحص الحزمة كل سطرين متجاورين)، وسلاسل base64 الأقصر من 16 محرفًا غير مشمولة.
**قاعدة للمشغّل.** لا تكتب أسرارًا في حقول نصية حرة تُسجَّل. وإذا اشتبهت في وصول سر إلى سجل فاعتبره مكشوفًا: غيّره (انظر دليل تدوير المفاتيح) وأبقِ السجل مقيّد الوصول.

---

## 2. Support bundle / حزمة الدعم

### 2.1 English
**Command (delivered).** `Hasm.Admin support-bundle --out <absolute existing directory> [--log-dir <absolute log directory>] [--passphrase-stdin]`
* The result is one file `hasm-support-bundle-<UTC time>.hsb`. It is encrypted (AES-256-GCM; the key is derived from a passphrase with PBKDF2-SHA256, 600 000 iterations). The passphrase has at least 12 characters, at least 4 different characters, and is typed twice at a hidden prompt or read from standard input. It is never a command argument.
* Contents (allow-list): environment facts, `Hasm__*` configuration with secrets replaced, and the newest three daily log tails, every line redacted again. No company data rows, no database access, no key material.
* The command never overwrites an existing file, refuses relative paths, `..`, missing directories and links, creates the file owner-only (0600) where the operating system supports it and removes a partial file on failure. On Windows the file inherits the folder permissions: choose a protected folder (not natively verified: NOT VERIFIED).
**Recipient and key handling (default for owner question 4.6-Q2).** The bundle is encrypted to a passphrase that the installation owner provides. The owner decides who may hold it (for example HASM support, or nobody until needed). Send the file and the passphrase through DIFFERENT channels. Do not store the passphrase next to the file. Delete the bundle from the server once delivered. The bundle must be treated as confidential even though it is redacted.
**Limits.** A secret written as free prose cannot be detected, so review the file policy before sending it to a third party. Creation of a bundle is not yet recorded in the audit chain and the independent approval step is not yet required (tracker row TR-4.6-BUNDLE-AUDIT-APPROVAL: planned): until then only the named administrator runs the command.
**Health and schema/migration sections (planned).** A renderer for these two sections exists as a tested component (`SupportBundleSections`), but it is NOT connected to the command. Until the 4.5 wiring lands, the bundle contains no health and no migration-level sections.

### 2.2 العربية
**الأمر (منفَّذ).** `Hasm.Admin support-bundle --out <مجلد موجود بمسار مطلق> [--log-dir <مجلد السجلات بمسار مطلق>] [--passphrase-stdin]`
* الناتج ملف واحد باسم `hasm-support-bundle-<وقت UTC>.hsb`، وهو مشفَّر (AES-256-GCM، ويُشتق المفتاح من عبارة المرور بخوارزمية PBKDF2-SHA256 بعدد 600 000 تكرار). يجب أن تتكوّن عبارة المرور من 12 محرفًا على الأقل تتضمن 4 محارف مختلفة على الأقل، وتُكتب مرتين في موجّه مخفي أو تُقرأ من الدخل القياسي، ولا تُمرَّر أبدًا كوسيط في سطر الأوامر.
* المحتويات (قائمة سماح): معلومات البيئة، وإعدادات `Hasm__*` بعد استبدال الأسرار، وآخر ثلاثة سجلات يومية (يُعاد إخفاء القيم الحساسة في كل سطر منها). لا صفوف بيانات شركات، ولا وصول إلى قاعدة البيانات، ولا مواد مفاتيح.
* لا يستبدل الأمر ملفًا موجودًا، ويرفض المسارات النسبية و`..` والمجلدات غير الموجودة والروابط الرمزية، وينشئ الملف بصلاحيات المالك فقط (0600) حيث يدعم نظام التشغيل ذلك، ويحذف الملف الناقص عند الفشل. في ويندوز يرث الملف صلاحيات المجلد، لذا اختر مجلدًا محميًا (لم يُتحقق منه فعليًا على ويندوز: NOT VERIFIED).
**المستلِم وإدارة المفتاح (الافتراضي للسؤال 4.6-Q2).** تُشفَّر الحزمة بعبارة مرور يقدّمها مالك التثبيت، ويقرّر المالك من يجوز له الاحتفاظ بها (مثل دعم HASM، أو لا أحد إلى حين الحاجة). أرسل الملف وعبارة المرور عبر قناتين مختلفتين، ولا تحفظ العبارة بجانب الملف، واحذف الحزمة من الخادم بعد تسليمها. وتُعامل الحزمة كمادة سرية حتى بعد إخفاء القيم الحساسة منها.
**الحدود.** السر المكتوب كنص حر لا يمكن اكتشافه، فراجع سياسة السجلات قبل إرسال الحزمة إلى طرف ثالث. إنشاء الحزمة غير مسجَّل بعد في سلسلة التدقيق، وخطوة الموافقة المستقلة غير مطلوبة بعد (بند المتابعة TR-4.6-BUNDLE-AUDIT-APPROVAL: مخطط). وإلى أن يتم ذلك يشغّل الأمر المسؤول المُسمّى فقط.
**قسما الحالة الصحية ومستوى المخطط/الترحيلات (مخطط).** يوجد مكوّن مُختبر لإعداد هذين القسمين (`SupportBundleSections`) لكنه غير موصول بالأمر. وإلى حين ربط 4.5 لا تحتوي الحزمة على قسم للحالة الصحية ولا على قسم لمستوى الترحيلات.

---

## 3. Key rotation check / فحص تدوير المفاتيح

### 3.1 English
**Command (delivered).** `Hasm.Admin key-rotation-check [--max-age-days N]` (default 365). It is read-only: it creates, changes and deletes nothing and does not use the database.
* For the audit MAC keys and the encryption master keys it lists each key id, its age in days (last write time of the key file), whether it is active or retained, and a status code: `ok`, `ok_permissions_not_checked`, `permissions_open`, `unreadable_or_invalid`, `link_refused`, `open_timeout`. It never prints key material, paths or exception text.
* Findings: `rotation_due`, `previous_key_file_missing`, `insecure_permissions_switch_set`.
* Exit codes: 0 nothing to do; 8 advisories; 3 configuration missing or invalid, or the active key unusable (the service would refuse it); 2 wrong arguments; 1 failure.
* The age comes from the file's last write time: a restored or copied key looks younger. Keep your own record of key creation dates.
* Not covered: backup signing and recovery keys, the licence verification key (planned with phase 4.2) and session keys. Steps to rotate keys are in `docs/RUNBOOK-KEY-ROTATION-AND-SUPPORT-BUNDLE.md`.

### 3.2 العربية
**الأمر (منفَّذ).** `Hasm.Admin key-rotation-check [--max-age-days N]` (الافتراضي 365). الأمر للقراءة فقط: لا ينشئ ولا يغيّر ولا يحذف شيئًا ولا يستخدم قاعدة البيانات.
* لمفاتيح التوقيع الخاصة بالتدقيق (MAC) ومفاتيح التشفير الرئيسية يعرض معرّف كل مفتاح وعمره بالأيام (وقت آخر كتابة لملف المفتاح) وهل هو مفتاح نشط أم محتفظ به، ورمز الحالة: `ok` و`ok_permissions_not_checked` و`permissions_open` و`unreadable_or_invalid` و`link_refused` و`open_timeout`. ولا يطبع أبدًا مواد المفاتيح ولا المسارات ولا نص الاستثناءات.
* الملاحظات: `rotation_due` و`previous_key_file_missing` و`insecure_permissions_switch_set`.
* رموز الخروج: 0 لا إجراء مطلوب؛ 8 ملاحظات تنبيهية؛ 3 إعداد ناقص أو غير صالح أو مفتاح نشط غير صالح للاستخدام (ترفضه الخدمة)؛ 2 وسائط خاطئة؛ 1 فشل.
* العمر مأخوذ من وقت آخر كتابة للملف، فالمفتاح المنسوخ أو المستعاد يبدو أحدث مما هو عليه. احتفظ بسجلك الخاص لتواريخ إنشاء المفاتيح.
* غير مشمول: مفاتيح توقيع النسخ الاحتياطي ومفاتيح الاسترداد، ومفتاح التحقق من الترخيص (مخطط مع المرحلة 4.2)، ومفاتيح الجلسات. وخطوات التدوير في `docs/RUNBOOK-KEY-ROTATION-AND-SUPPORT-BUNDLE.md`.

---

## 4. Alerts and SMTP / التنبيهات والبريد الإلكتروني (SMTP)

### 4.1 English
**Status: components delivered and tested with fakes, NOT wired.** The alert channel and the SMTP sender exist as code, but no service, scheduler or setting uses them yet. Nothing sends mail today and no alert is raised by the running service. Wiring is planned with phase 4.5 (installer and service). The real SMTP transport was never run against a server (NOT VERIFIED).
**Local alert channel (delivered, in memory only).** An alert has a severity (Info, Warning, Critical), a code, a redacted message, a UTC time and a source. Messages are redacted, control characters are neutralised, and length is limited (512 characters by default). A message identical to any message already delivered for the same code inside a 60-second window is suppressed, and at most 3 different messages per code are delivered per window (defaults chosen under D-048). Nothing is stored on disk: the durable record is the log and the audit chain.
**SMTP settings (delivered as options; configuration key names are planned with the 4.5 wiring).**
| Setting | Default | Notes |
|---|---|---|
| Enabled | false | Disabled by default. When disabled nothing is sent and the other settings are not checked. |
| Host / Port | none / 587 | Host name only: no user name or password inside it. |
| UseTls | true | TLS (STARTTLS) is REQUIRED. Implicit TLS on port 465 is not supported by the current transport: TLS with port 465 is refused at start with the code `smtp_implicit_tls_unsupported` (use 587 with STARTTLS). |
| AllowPlaintext | false | Plaintext needs UseTls=false AND AllowPlaintext=true AND an alert channel; a Warning alert `smtp_plaintext_in_use` is then always raised (without a channel the sender is refused at start with `smtp_plaintext_requires_alert_channel`). Not recommended: mail and credentials can be read on the network. |
| From / To | none | Plain addresses only (no display names), at most 10 recipients, no duplicates. Anything else is refused at start. |
| SubjectPrefix | `[HASM]` | Printable ASCII only. The subject is the prefix, the severity and the alert code; message text is never in the subject. |
| Timeout | 15 s | Allowed 1 to 120 s. |
| MaxAttempts / BaseDelay / MaxDelay | 3 / 0.5 s / 8 s | Retry only for temporary failures, with doubling delay. Permanent failures are not retried. |
| MaxMailsPerHour | 20 | Global cap; further alerts are refused with the code `smtp_rate_limited`. |
| MinimumSeverity | Warning | Lower severities are skipped. |
**Credentials.** The user name and password are read ONLY from a secret file (`FileSecretSource`), never from ordinary configuration. The file contains lines `smtp.username=<value>` and `smtp.password=<value>`, is at most 4 KiB, must not be a link, and must be owner-only: no group or other access on the file AND on its folder (mode 0600 for the file, 0700 for the folder on Linux; the equivalent restrictive ACL on Windows, not verified: NOT VERIFIED). Otherwise the sender refuses to send and reports a fixed code such as `secret_file_permissions`. Credentials are never logged and never appear in results, exceptions or mail text.
**Mail content.** Severity, code, source, UTC time, number of suppressed repeats and the redacted message. Invalid addresses, line breaks in any header value, non-ASCII or control characters in the subject are refused (header injection defence).
**Failure codes you may see:** `smtp_tls_required`, `smtp_host_invalid`, `smtp_from_invalid`, `smtp_recipients_invalid`, `smtp_credentials_missing`, `smtp_credentials_invalid`, `smtp_rate_limited`, `smtp_failed_permanent`, `smtp_failed_after_retries`, `secret_file_missing`, `secret_file_permissions`, `secret_file_link_refused`, `secret_file_too_large`, `secret_file_malformed`, `secret_file_unreadable`.
**Planned (not delivered).** Service wiring and a background worker that sends channel events; alerts raised by the service for disk, backup, licence and audit problems; configuration key names; implicit TLS; a test-mail command.

### 4.2 العربية
**الحالة: المكوّنات منفَّذة ومُختبرة بنماذج محاكاة، وغير موصولة.** توجد قناة التنبيهات ومُرسِل البريد كشيفرة، لكن لا خدمة ولا جدولة ولا إعداد يستخدمها بعد. لا يُرسَل أي بريد حاليًا، ولا تُصدر الخدمة العاملة أي تنبيه. الربط مخطط مع المرحلة 4.5 (المثبّت والخدمة). ولم يُجرَّب ناقل SMTP الفعلي مع خادم حقيقي (NOT VERIFIED).
**قناة التنبيهات المحلية (منفَّذة، في الذاكرة فقط).** للتنبيه درجة خطورة (Info أو Warning أو Critical) ورمز ورسالة أُخفيت قيمها الحساسة ووقت UTC ومصدر. تُخفى القيم الحساسة في الرسائل وتُحيَّد المحارف الخاصة ويُحدَّد الطول (512 محرفًا افتراضيًا). تُمنع الرسالة المطابقة لأي رسالة سبق تسليمها لنفس الرمز خلال نافذة 60 ثانية، ويُسلَّم 3 رسائل مختلفة كحد أقصى لكل رمز في النافذة (قيم افتراضية بحسب D-048). لا يُخزَّن شيء على القرص: السجل المعتمد هو سجل التشغيل وسلسلة التدقيق.
**إعدادات SMTP (منفَّذة كخيارات؛ أسماء مفاتيح الإعداد مخططة مع ربط 4.5).**
| الإعداد | الافتراضي | ملاحظات |
|---|---|---|
| Enabled | false | معطَّل افتراضيًا. عند التعطيل لا يُرسَل شيء ولا تُفحص بقية الإعدادات. |
| Host / Port | لا شيء / 587 | اسم المضيف فقط، دون اسم مستخدم أو كلمة مرور داخله. |
| UseTls | true | التشفير TLS (STARTTLS) **مطلوب**. التشفير الضمني على المنفذ 465 غير مدعوم في الناقل الحالي: يُرفض الجمع بين TLS والمنفذ 465 عند البدء بالرمز `smtp_implicit_tls_unsupported` (استخدم المنفذ 587 مع STARTTLS). |
| AllowPlaintext | false | الإرسال بلا تشفير يتطلب UseTls=false مع AllowPlaintext=true مع قناة تنبيهات، ويُصدر عندها دائمًا تنبيه Warning بالرمز `smtp_plaintext_in_use` (وبدون قناة يُرفض المُرسِل عند البدء بالرمز `smtp_plaintext_requires_alert_channel`). لا يُنصح به: يمكن قراءة البريد وبيانات الدخول على الشبكة. |
| From / To | لا شيء | عناوين بسيطة فقط (دون أسماء عرض)، حتى 10 مستلمين، دون تكرار. أي شيء آخر يُرفض عند البدء. |
| SubjectPrefix | `[HASM]` | محارف ASCII القابلة للطباعة فقط. الموضوع هو البادئة ثم درجة الخطورة ثم رمز التنبيه، ولا يرد نص الرسالة في الموضوع أبدًا. |
| Timeout | 15 ثانية | المسموح من 1 إلى 120 ثانية. |
| MaxAttempts / BaseDelay / MaxDelay | 3 / 0.5 ثانية / 8 ثوانٍ | تُعاد المحاولة عند الأعطال المؤقتة فقط، مع مضاعفة المهلة. الأعطال الدائمة لا تُعاد. |
| MaxMailsPerHour | 20 | حد عام؛ التنبيهات الزائدة تُرفض بالرمز `smtp_rate_limited`. |
| MinimumSeverity | Warning | الدرجات الأدنى تُتجاوز. |
**بيانات الدخول.** يُقرأ اسم المستخدم وكلمة المرور **من ملف أسرار فقط** (`FileSecretSource`) ولا يُقرآن من الإعدادات العادية. يحتوي الملف على السطرين `smtp.username=<قيمة>` و`smtp.password=<قيمة>`، ولا يزيد حجمه على 4 كيلوبايت، ولا يجوز أن يكون رابطًا رمزيًا، ويجب أن يكون لصاحبه فقط: لا وصول للمجموعة أو للآخرين إلى الملف **وإلى مجلده** (الصلاحية 0600 للملف و0700 للمجلد على لينكس؛ وما يعادلها من قائمة تحكم مقيّدة على ويندوز، لم يُتحقق منها: NOT VERIFIED). وإلا يرفض المُرسِل الإرسال ويعيد رمزًا ثابتًا مثل `secret_file_permissions`. لا تُسجَّل بيانات الدخول أبدًا ولا تظهر في النتائج أو الاستثناءات أو نص البريد.
**محتوى البريد.** درجة الخطورة والرمز والمصدر ووقت UTC وعدد التكرارات الممنوعة والرسالة بعد إخفاء القيم الحساسة. تُرفض العناوين غير الصالحة وفواصل الأسطر في أي ترويسة والمحارف غير ASCII أو الخاصة في الموضوع (حماية من حقن الترويسات).
**رموز الأعطال التي قد تظهر:** `smtp_tls_required` و`smtp_host_invalid` و`smtp_from_invalid` و`smtp_recipients_invalid` و`smtp_credentials_missing` و`smtp_credentials_invalid` و`smtp_rate_limited` و`smtp_failed_permanent` و`smtp_failed_after_retries` و`secret_file_missing` و`secret_file_permissions` و`secret_file_link_refused` و`secret_file_too_large` و`secret_file_malformed` و`secret_file_unreadable`.
**مخطط (غير منفَّذ).** ربط الخدمة وعامل خلفي يرسل أحداث القناة؛ تنبيهات تُصدرها الخدمة لمشكلات القرص والنسخ الاحتياطي والترخيص والتدقيق؛ أسماء مفاتيح الإعداد؛ التشفير الضمني؛ أمر لإرسال بريد تجريبي.

---

## 5. Summary of what is not delivered / ملخص ما لم يُنفَّذ

| Item / البند | Status / الحالة |
|---|---|
| Alerts raised by the service, SMTP wiring, configuration keys / إصدار التنبيهات من الخدمة وربط SMTP ومفاتيح الإعداد | planned (4.5) / مخطط |
| Real SMTP server test, implicit TLS / تجربة مع خادم SMTP حقيقي والتشفير الضمني | NOT VERIFIED / planned |
| Support bundle: audit record, independent approval / سجل التدقيق والموافقة المستقلة لحزمة الدعم | planned (TR-4.6-BUNDLE-AUDIT-APPROVAL) |
| Support bundle: health and migration-level sections wired / ربط قسمي الحالة والترحيلات | planned (TR-4.6-BUNDLE-CONTENTS) |
| Redaction of free-prose secrets / إخفاء الأسرار المكتوبة كنص حر | not possible by design; see section 1 / غير ممكن بطبيعته، انظر البند 1 |
| Audit export, verification command, retention / تصدير التدقيق وأمر التحقق والاحتفاظ | outside this runbook (separate assignment) / خارج هذا الدليل |
