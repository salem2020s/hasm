<div dir="rtl">

# النسخ الاحتياطي والاستعادة وتمارين الاسترداد (دليل المسؤول، مسودة)

النسخة الإنجليزية: [backup-restore.md](backup-restore.md)

**الحالة: مسودة، كُتبت من المصدر (Q-L12).** كل أمر وخيار ورمز خروج ورسالة أدناه قُرئ في `src/backend/Hasm.Admin/Program.cs` (يُشار إليه بالصيغة `Program.cs:<السطر>`) أو في الشيفرة التي يستدعيها. لم يُشغَّل شيء مما هنا على خادم حقيقي. **غير متحقَّق منه:** أي نسخ احتياطي أو استعادة على مضيف إنتاج أو على وسائط نسخ حقيقية أو على خوادم لينكس أو ويندوز؛ فتمرين الاستعادة تشغيلٌ لاحق للمالك أو للسحابة (`docs/evidence/lw-batch1/lw-m20/T-QA-006-DRILLS.md`). لا يُدَّعى وجود مراجعة بشرية للنص العربي.

لكل أمر صيغته الكاملة ورموز خروجه في [cli-reference.md](cli-reference.md)؛ وهذا الدليل يرتّب الأوامر في إجراءات فقط ولا يكرّر ذلك الجدول. وحيث يختلف هذا الدليل عن `cli-reference.md` فإن سطر المصدر المذكور هنا هو المرجع (انظر «الفروق التي وُجدت» في الخاتمة).

## 1. كيفية تشغيل الأمر
`Hasm.Admin` أداة إدارية صريحة، لا تشغّلها الواجهة البرمجية أبداً، وتستخدم حساب قاعدة البيانات ذا الصلاحيات العالية (`Program.cs:20`). على خادم لينكس تشغّلها الوحدات بالصيغة `/usr/bin/dotnet /opt/hasm/admin/Hasm.Admin.dll <command>` (`deploy/linux/hasm-backup.service`)، وتأتي الإعدادات من `/etc/hasm/admin.env` (`deploy/linux/admin.env.example`). يأتي الإعداد من متغيرات البيئة فقط (`Program.cs:92`). المسارات الموسومة بأنها مطلقة يجب أن تكون مؤهّلة بالكامل (`Program.cs:205-217`). رموز الخروج: انظر [cli-reference.md](cli-reference.md).

الإعدادات التي تستخدمها أوامر النسخ الاحتياطي (بأسمائها في المصدر): `Hasm__Backup__RecoveryPublicKeyFile` (`Program.cs:534`) و`Hasm__Backup__SigningKeyDirectory` (`Program.cs:68`، `:1816`) و`Hasm__Backup__SigningKeyId` (`Program.cs:1827`) و`Hasm__Backup__Destinations` (`Program.cs:1679`، `:1699`) و`Hasm__Backup__UnencryptedDevTestOnly` (`Program.cs:1585`؛ للتطوير والاختبار فقط).

## 2. قواعد السلامة التي ينص عليها المصدر
- التشفير هو الأصل: النسخ الاحتياطي دون ضبط مفتاح الاسترداد ومفتاح التوقيع يُرفض كخطأ في الإعداد برمز الخروج 3، ولا يوجد رجوع صامت إلى وضع آخر (`Program.cs:1734-1735`، `BackupOptions.cs`).
- المجموعة غير المشفّرة موجودة للتطوير والاختبار فقط خلف إعداد صريح، وتطبع تحذير DEGRADED، ولا تُستخدم أبداً في الإنتاج (`Program.cs:1585`).
- انسخ احتياطياً أدلة المفاتيح بمعزل عن البيانات بالأمر `backup-keys` (`Program.cs:1605`، `:1847`). وبدون المفاتيح لا يمكن قراءة الملفات المشفّرة (`Program.cs:558`).
- التشغيلة ليست لحظة زمنية واحدة عبر قواعد البيانات (`Program.cs:1668-1669`).
- حذف النسخ الاحتياطية غير مفعَّل؛ ولا يحذف أي شيء في هذا الدليل نسخةً احتياطية (`Program.cs:71`، القسم 8).
- تحويل الاستعادة الحي (cutover) غير متاح: إنه محجوب (BLOCKED) (`Program.cs:1631`، القسم 9).

## 3. إعداد المفاتيح لمرة واحدة
1. **زوج مفاتيح الاسترداد (على محطة عمل غير متصلة، وليس على الخادم).** `Hasm.Admin backup-recovery-keygen <out-dir> [--separate-passphrases] [--passphrase-stdin]`. يرفض الأمر (`recovery_keygen_on_server`، رمز الخروج 3) حيثما توجد إعدادات `Hasm__Database__*`. تُطلب عبارات المرور مرتين أو تُقرأ من الإدخال القياسي، وتفرض الأداة حداً أدنى للطول؛ ومع `--separate-passphrases` تحصل النسختان على عبارتي مرور مختلفتين. المفتاح العام `<key id>.pub.pem` وحده يذهب إلى الخادم (`Hasm__Backup__RecoveryPublicKeyFile`)؛ انقل النسخة 1 والنسخة 2 إلى وسيطين منفصلين غير متصلين واحذف ملفات المفتاح الخاص من محطة العمل (`Program.cs:503-539`).
2. **مفتاح توقيع النسخ الاحتياطي (على الخادم).** يُنشئ الأمر `Hasm.Admin backup-signing-keygen` مفتاح ECDSA P-256 في `Hasm__Backup__SigningKeyDirectory`، لصاحبه فقط، ولا يستبدل مفتاحاً موجوداً، ويُسجَّل في التدقيق. يطبع بصمة SHA-256 للمفتاح العام (سجّلها في حقيبة الاسترداد) ويطلب منك ضبط `Hasm__Backup__SigningKeyId` ثم تشغيل `backup-keys` (`Program.cs:1814-1829`).
3. **مفتاح التشفير الرئيسي** (للمرفقات والاستيراد): `Hasm.Admin encryption-keygen <key-id>`؛ انسخه احتياطياً بمعزل عن البيانات (`Program.cs:550-562`).

## 4. أخذ النسخ الاحتياطية
- **كل الشركات:** `Hasm.Admin backup-run <absolute root>` يكتب قاعدة بيانات النظام وكل شركة جاهزة (Ready) في `<root>/<run id>/` ويكتب `run.json` أخيراً. رمز الخروج 0 نجاح، 8 جزئي، 1 فشل، 4 تشغيلة أخرى قيد التنفيذ (`Program.cs:67`، `:1656-1673`). على لينكس تشغّله الوحدة `hasm-backup.service` للمسار `/srv/hasm-backups`، ويبدؤه المؤقت `hasm-backup.timer` يومياً الساعة 02:17 (`deploy/linux/hasm-backup.timer`).
- **شركة واحدة:** `Hasm.Admin backup-company <company-id> <absolute destination-dir>`. رمز الخروج 8 عندما يفتقر دليل المفاتيح إلى معرّفات مفاتيح تحتاجها المجموعة (`Program.cs:1589-1609`).
- **المفاتيح:** `Hasm.Admin backup-keys <absolute destination-dir>` يصدّر كل أدلة المفاتيح كتصدير واحد مشفّر وموقّع لا يحوي إلا مفاتيح التوقيع العامة؛ ويحتاج دائماً مفتاح الاسترداد ومفتاح التوقيع، ويرفض وجهة داخل وجهة نسخ احتياطي مضبوطة (`Program.cs:1830-1848`).
- عند ضبط `Hasm__Backup__Destinations` ينسخ `backup-run` التشغيلة بعد ذلك إلى كل وجهة، ويكون رمز الخروج الأسوأ بين التشغيلة ونتيجة النسخ المتماثل (`Program.cs:1658-1672`، `:1784-1800`).

## 5. المراقبة
الأمر `Hasm.Admin backup-status <absolute root> [--max-age-hours N]` (N من 1 إلى 8760؛ الافتراضي 26) للقراءة فقط ولا يحتاج إعدادات قاعدة بيانات إلا عند ضبط وجهات. يطبع `Backup status: <code> (exit <n>).` وآخر تشغيلة مكتملة؛ وتسمّي التحذيرات التشغيلات غير المكتملة وملف `run.json` غير المقروء وعمليات حذف الاحتفاظ غير المنتهية. رمز الخروج 0 سليم، 8 جزئي أو تشغيلات فائتة، 1 فشل أو غياب أو تقادم (`Program.cs:87`، `:418-501`). على لينكس يشغّله المؤقت `hasm-backup-status.timer` كل ساعة مع `--max-age-hours 26`، ورمز خروج غير صفري يُفشل الوحدة؛ اربط مراقبتك بفشل الوحدة (`deploy/linux/hasm-backup-status.service`، `docs/runbooks/linux/INSTALL.md` القسم 3).

## 6. النسخ المتماثل إلى وجهات (اختياري)
- `Hasm.Admin backup-replicate <root> [--run <run id>] [--destination <id>] [--newest-first]` ينسخ كل تشغيلة مكتملة موقّعة ومشفّرة تفتقر إليها الوجهة، بايتاً ببايت، ويتحقق بقراءة راجعة، ثم يعيد تسميتها إلى مكانها. لا يفك التشفير ولا يحذف. وبدون وجهة مضبوطة يرفض (رمز الخروج 3) (`Program.cs:80-83`، `:1694-1713`).
- `Hasm.Admin backup-replica-verify [--destination <id>] [--all]` يعيد التحقق من النسخ المنشورة فعلاً؛ والنسخة التالفة يُبلَّغ عنها (التدقيق 2042) وتُترك كما هي تماماً: انقل المجلد بعيداً ثم شغّل `backup-replicate` (`Program.cs:84-86`، `:1674-1693`).

## 7. تمارين الاستعادة
هذه استعادات تجريبية فقط: لا تمس قواعد البيانات الحية ولا مجلداتها.
1. **استعادة تجريبية لشركة واحدة:** `Hasm.Admin trial-restore-company <set-dir> <company-id> <attachment-target-dir> [--keep] [--recovery-key <file> (--signing-trust <file> | --signing-public-key <pem>) [--passphrase-stdin]]`. يستعيد إلى قاعدة بيانات جديدة غير مسجّلة، ويجري فحوص ما قبل التحويل، ثم يحذفها ما لم يُستخدم `--keep`. المجموعة المشفّرة تحتاج مفتاح الاسترداد (وإن غاب: `recovery_key_required`). رمز الخروج 0 سليم، 8 تحذيرات، 1 فشل. يطبع زمن الاستعادة المقيس لتسجيله في سجل التمرين، وينص على أن التحويل والإقرار المدقَّق بالاستعادة غير متاحين (`Program.cs:62-63`، `:1610-1637`). ولا يجوز أن يقع هدف المرفقات داخل وجهة نسخ احتياطي مضبوطة (`Program.cs:1614`).
2. **إزالة قاعدة بيانات تجريبية محفوظة:** `Hasm.Admin drop-trial-restore <kept-file>` يحذف فقط القاعدة التي سجّلها تشغيل `--keep` في ذلك الملف الخاص بالمالك (`Program.cs:66`، `:1714-1717`).
3. **اختبار استرداد تشغيلة كاملة:** `Hasm.Admin backup-recovery-test <run-dir> --recovery-key <file> (--signing-trust <file> | --signing-public-key <pem>) [--keys-export <dir>] [--passphrase-stdin]` يتحقق من تشغيلة مشفّرة كاملة ويفك تشفيرها ويستعيدها إلى قواعد بيانات مؤقتة (تُحذف بعد ذلك). عند نجاحه يكتب `recovery-test.json`، وبعدها يحتسب `backup-status` مفتاح الاسترداد مُختبَراً؛ أزل ملف المفتاح الخاص من الجهاز بعد ذلك. رمز الخروج 0 نجح، 8 نجح مع تحذيرات، 1 فشل (`Program.cs:64-65`، `:1638-1655`).
4. **إجراء تمرين العزل** (نسخ شركة واحدة، استعادة تجريبية، مقارنة البصمات، تمرين سلبي) هو الإجراء المكتوب D-1 في `docs/evidence/lw-batch1/lw-m20/T-QA-006-DRILLS.md`؛ وهو إجراء وليس نتيجة. **غير متحقَّق منه:** لم يُجرَ على وسائط شبيهة بالإنتاج.

## 8. الاحتفاظ وتعليق الإتلاف لأسباب قانونية
- `Hasm.Admin backup-retention-preview <root> --keep-last N [--keep-days D]` للقراءة فقط دون قاعدة بيانات، ويسرد ما كانت السياسة ستزيله؛ ولا تُختار أحدث تشغيلة مكتملة أبداً (`Program.cs:89`، `:426-433`).
- `Hasm.Admin backup-retention-plan <root> [--destination <id>] [--json <file>]` معاينة تقرأ قواعد البيانات ولا تحذف شيئاً وتكتب حدث التدقيق 2014؛ و`--json` يكتب الخطة في ملف جديد خاص بالمالك (`Program.cs:70`، `:2094-2151`).
- `Hasm.Admin backup-hold-place (--run <run-id> | --company <id> [--from <yyyy-mm-dd>] [--to <yyyy-mm-dd>]) --reason <text>` يضع تعليق الإتلاف لأسباب قانونية فوراً؛ ولا تستطيع هذه الأداة رفعه. ويسرد `backup-hold-list` التعليقات (`Program.cs:72-73`، `:2077-2093`).
- `Hasm.Admin backup-retention-apply <root> [--destination <id>]` غير مفعَّل: يكتب التدقيق 2017 ويرفض بالرمز `retention_deletion_inactive` ولا يُحذف شيء. ويربط المصدر هذا الرفض برمز الخروج 3 (`Program.cs:71`، `:2177`، `RetentionService.cs:352-357`).
- `Hasm.Admin encryption-key-retirement-report <backup-root> [<backup-root> ...] [--all-backup-copies-listed] [--json <file>]` للقراءة فقط ولا يسحب أي مفتاح من الخدمة. وبدون خيار الإقرار يكون التقرير غير مكتمل (رمز الخروج 8) ولا يُعدّ أي مفتاح قابلاً للسحب؛ ولا تُقرأ إلا الجذور المعطاة (`Program.cs:74-79`، `:2027-2062`).

## 9. المسارات المغلقة
الأوامر `restore-cutover-request` و`restore-cutover-execute` و`restore-cutover-resume` و`backup-destination-retire-request` و`backup-destination-retire-approve` و`backup-destination-attest` و`backup-destination-attest-revoke` و`backup-destination-confirm-independence` ترفض دائماً ويُدقَّق الرفض؛ فلا يُقرأ شيء ولا يُسجَّل طلب ولا يتغير شيء؛ وتقول الرسالة «This workflow is not activated» ورمز الخروج 3 (`Program.cs:1136-1151`). لذلك لا يمكن إجراء استعادة حية إلى الإنتاج بهذه الأداة.

## 10. قائمة التحقق: من الخطوة إلى المصدر
| # | الخطوة | الأمر | المصدر |
|---|---|---|---|
| 1 | زوج مفاتيح الاسترداد دون اتصال | `backup-recovery-keygen <out-dir> [--separate-passphrases] [--passphrase-stdin]` | `Program.cs:210`، `:503-539` |
| 2 | مفتاح توقيع النسخ الاحتياطي | `backup-signing-keygen` | `Program.cs:214`، `:1814-1829` |
| 3 | مفتاح التشفير الرئيسي | `encryption-keygen <key-id>` | `Program.cs:180`، `:550-562` |
| 4 | نسخ كل الشركات | `backup-run <root>` | `Program.cs:211`، `:1656-1673` |
| 5 | نسخ شركة واحدة | `backup-company <company-id> <dir>` | `Program.cs:205`، `:1589-1609` |
| 6 | تصدير المفاتيح | `backup-keys <dir>` | `Program.cs:215`، `:1830-1848` |
| 7 | المراقبة | `backup-status <root> [--max-age-hours N]` | `Program.cs:224-225`، `:418-501` |
| 8 | النسخ المتماثل | `backup-replicate <root> [...]` | `Program.cs:212`، `:1694-1713` |
| 9 | إعادة التحقق من النسخ | `backup-replica-verify [--destination <id>] [--all]` | `Program.cs:213`، `:1674-1693` |
| 10 | استعادة تجريبية | `trial-restore-company <set-dir> <company-id> <target-dir> [...]` | `Program.cs:206-207`، `:1610-1637` |
| 11 | حذف قاعدة تجريبية محفوظة | `drop-trial-restore <kept-file>` | `Program.cs:209`، `:1714-1717` |
| 12 | اختبار استرداد تشغيلة كاملة | `backup-recovery-test <run-dir> --recovery-key <file> ...` | `Program.cs:208`، `:1638-1655` |
| 13 | معاينة الاحتفاظ (دون قاعدة بيانات) | `backup-retention-preview <root> --keep-last N [--keep-days D]` | `Program.cs:226-228`، `:426-433` |
| 14 | خطة الاحتفاظ | `backup-retention-plan <root> [--destination <id>] [--json <file>]` | `Program.cs:216`، `:2094-2151` |
| 15 | وضع التعليق القانوني وسرده | `backup-hold-place ...`، `backup-hold-list` | `Program.cs:221-222`، `:2077-2093` |
| 16 | تطبيق الاحتفاظ (غير مفعَّل) | `backup-retention-apply <root> [--destination <id>]` | `Program.cs:217`، `:2152-2169`، `:2177` |
| 17 | تقرير سحب مفتاح التشفير | `encryption-key-retirement-report <root>... [--all-backup-copies-listed] [--json <file>]` | `Program.cs:223`، `:2027-2062` |
| 18 | المسارات المغلقة | أوامر `restore-cutover-*` و`backup-destination-*` الثمانية | `Program.cs:218-220`، `:1136-1151` |
| 19 | نسخ ليلي وحالة كل ساعة (لينكس) | الوحدات `hasm-backup.service` و`hasm-backup.timer` و`hasm-backup-status.service` و`hasm-backup-status.timer` | `deploy/linux/` (أسماء الملفات)، `docs/runbooks/linux/INSTALL.md` القسم 3 |

## 11. الفروق التي وُجدت وما لا يُدَّعى
- يذكر `cli-reference.md` رمز الخروج 1 للأمر `backup-retention-apply` وللأوامر المغلقة الثمانية؛ أما المصدر فيُرجع 3 لها (`Program.cs:2177`، `:1150`). سُجّل ذلك طلباً إلى السحابة (`docs/evidence/queue/CLOUD-REQUESTS.md`)؛ وهذا الدليل يتبع المصدر.
- غير موصوف لأنه ليس في نص الاستخدام أو لم يُتحقَّق منه: محتوى `Hasm__Backup__Destinations` (تقرؤه `BackupDestinations.FromConfiguration`)، وأسماء خيارات الاحتفاظ، وبنية مجلد التشغيلة عدا `run.json`.
- غير مُدَّعى: أن الاستعادة تعمل على خادم إنتاج، أو أن المؤقتات تعمل بصورة صحيحة على مضيف لينكس حقيقي، أو أن النص العربي خضع لمراجعة تحريرية مستقلة.

</div>
