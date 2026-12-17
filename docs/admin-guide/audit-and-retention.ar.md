<div dir="rtl">

# التدقيق: المفاتيح والتحقق والتصدير والاحتفاظ (دليل المسؤول، مسودة)

النسخة الإنجليزية: [audit-and-retention.md](audit-and-retention.md)

**الحالة: مسودة، كُتبت من المصدر (Q-L12).** كل أمر وخيار ورمز خروج ورسالة أدناه قُرئ في `src/backend/Hasm.Admin/Program.cs` (يُشار إليه بالصيغة `Program.cs:<السطر>`) أو في `src/backend/Hasm.Infrastructure/Audit/AuditExportCommands.cs` (يُشار إليه بالصيغة `Export.cs:<السطر>`). لم يُشغَّل شيء مما هنا على خادم حقيقي. **غير متحقَّق منه:** السلوك على قاعدة بيانات إنتاج أو على سلسلة تدقيق حقيقية طويلة. الصيغ الكاملة ورموز الخروج في [cli-reference.md](cli-reference.md) ولا تُكرَّر هنا. لا يُدَّعى وجود مراجعة بشرية للنص العربي.

## 1. المسارات والأحكام
**المسار** (stream) هو `system` أو معرّف شركة أو `business:<company-id>` (`Program.cs:52`). يقبل `audit-anchor` في نص الاستخدام `system` أو معرّف شركة (`Program.cs:60`) لكن نص الخطأ فيه يسرد الصيغ الثلاث (`Program.cs:233`).

الأحكام ورموز الخروج في أوامر التحقق: 0 تم التحقق (VERIFIED)، 6 فشل (FAILED)، 7 غير مكتمل (INCOMPLETE) (`Program.cs:52`، `:1035`، `:1042`، `Export.cs:159`). يطبع التقرير رموزاً وأرقام تسلسل فقط: المسار والحكم وعدد السجلات ونطاق التسلسل و«Verified through sequence» ونقاط الفحص والسجلات غير المثبّتة، ثم سطراً لكل ملاحظة (`Program.cs:2295-2307`). ولا يطبع مفاتيح ولا بيانات اعتماد ولا محتوى الأحداث.

## 2. المفاتيح ونقاط الفحص
1. **إنشاء مفتاح تدقيق:** `Hasm.Admin audit-keygen <key-id>` يكتب ملف مفتاح عشوائياً بصلاحيات لصاحبه فقط في دليل مفاتيح التدقيق المضبوط، ولا يستبدل مفتاحاً موجوداً، ويطبع معرّف المفتاح فقط ويطلب منك نسخه احتياطياً ثم ضبط `Hasm__Audit__ActiveKeyId` (`Program.cs:302-314`). فشل الإنشاء رمز الخروج 1؛ وإعداد التدقيق غير الصالح رمز الخروج 3.
2. **فحص عمر المفاتيح (للقراءة فقط):** `Hasm.Admin key-rotation-check [--max-age-days N]` (N من 1 إلى 3650) يسرد معرّفات مفاتيح التدقيق والتشفير وأعمارها ورموز حالتها، ولا يطبع مادة المفتاح أبداً؛ رمز الخروج 0 لا شيء مستحق، 8 تنبيهات، 3 إعداد، 1 فشل (`Program.cs:58`، `:346-356`). خطوات تدوير كل صنف من المفاتيح في [../RUNBOOK-KEY-ROTATION-AND-SUPPORT-BUNDLE.md](../RUNBOOK-KEY-ROTATION-AND-SUPPORT-BUNDLE.md) ولا تُكرَّر هنا.
3. **تثبيت رأس المسار:** `Hasm.Admin audit-anchor <stream> [--establish-baseline]` يسجّل رأس مسار سليم في مخزن نقاط الفحص ولا يغيّر قاعدة البيانات. يطبع `Stream head anchored at sequence N.` أو يذكر أن المسار فارغ. والمسار الذي فيه سجلات ولا نقطة فحص له لا يُنشأ له خط أساس تلقائياً أبداً؛ و`--establish-baseline` هو التعافي الصريح المراجَع (`Program.cs:60`، `:1116-1122`، `:1452`).
4. **بوابة الجاهزية:** `Hasm.Admin audit-readiness` يتحقق من أن المفتاح ودليل نقاط الفحص صالحان للاستخدام وغير قابلين للكتابة من الآخرين، ثم يتحقق من مسار النظام ومساري الوصول والأعمال لكل شركة جاهزة. لا ينشئ نقطة فحص ولا خط أساس. رمز الخروج 0 فقط حين يكون كل مسار VERIFIED؛ والمسار الأعمالي بلا بيانات اعتماد تشغيل الشركة يُبلَّغ عنه `NOT VERIFIED` (شغّل `grant-company-runtime <company-id>`) وتكون النتيجة INCOMPLETE، رمز الخروج 7 (`Program.cs:59`، `:1423-1453`).

## 3. التحقق من مسار حي
`Hasm.Admin audit-verify <stream> [--checkpoint-dir <dir>]` للقراءة فقط ويستخدم حساب التشغيل ذا الصلاحيات الدنيا (`Program.cs:570`، `:1037-1043`). رمز الخروج 0 أو 6 أو 7 كما سبق. ويشير `audit-export` نفسه إلى `audit-verify` حين تكون السلسلة المخزّنة غير متسقة (القسم 4).

للأمر نفسه صيغة تجريبية أثناء التحديث (`audit-verify <stream> --trial-database <hupdt name> --update-id <id>`)؛ وهي مرفوضة ما لم يكن مفتاح التحديث مفعَّلاً (`Program.cs:280-285`، `:1027-1036`). هذا المسار جزء من إجراء التحديث ولا يُوصف أكثر هنا ([updates.ar.md](updates.ar.md)).

## 4. تصدير الأدلة والتحقق منها ونسخها
1. **التصدير:** `Hasm.Admin audit-export <stream> --out <absolute file> [--from-seq N] [--to-seq M]` يأخذ لقطة للقراءة فقط من مسار واحد إلى ملف جديد خاص بالمالك ولا يستبدل ملفاً موجوداً. رمز الخروج 0 كُتب، 1 رُفض، 6 حين تكون السلسلة المخزّنة غير متسقة. رموز الرفض في الرسالة: `no_records_in_range` و`stream_isolation_violation` و`chain_inconsistent` (شغّل `audit-verify`) و`export_too_large` (ضيّق النطاق بـ `--from-seq` و`--to-seq`) و`stream_unreadable` (`Program.cs:53`، `Export.cs:83-100`). ويطبع النجاح اسم الملف وعدد السجلات ونطاق التسلسل وSHA-256 للملف. ويرفض التصدير مساراً داخل شجرة حالة التحديث أو التثبيت (`Program.cs:263-276`).
2. **التحقق من التصدير دون اتصال:** `Hasm.Admin audit-export-verify <export file> [--checkpoint-dir <dir>]` لا يحتاج قاعدة بيانات. ومع حلقة مفاتيح التدقيق ونسخة نقاط الفحص يمكن أن يبلغ VERIFIED؛ وبدون حلقة مفاتيح أو بدون دليل نقاط فحص يكون أفضل حكم ممكن INCOMPLETE، ويقول ذلك. وعندما لا يكون الرأس مثبّتاً يطبع الإجراء: شغّل `audit-anchor` للمسار، ثم صدّر بـ `--to-seq <the anchored sequence>`؛ ولا تجعل `--allow-incomplete` أمراً روتينياً. وتنتهي كل نتيجة بملاحظة أن `exportedAt` في البيان وأي ملف `.sha256` مرافق معلومات فقط وليسا دليلاً (`Program.cs:54`، `:316-327`، `Export.cs:162-189`).
3. **نسخ التصدير إلى التخزين:** `Hasm.Admin audit-copy <export file> --dest <absolute dir> [--allow-incomplete]` يتحقق أولاً ثم ينسخ ذرياً دون استبدال، مع ملف `.sha256` مرافق وقراءة راجعة؛ ولا يحذف المصدر أبداً. رمز الخروج 0 نُسخ، 6 فشل (`export_failed_verification`)، 7 غير مكتمل (`export_incomplete`؛ استخدم `--allow-incomplete` عن قصد فقط)، 1 رُفض (`Program.cs:55`، `Export.cs:191-204`).

احتفظ بملف التصدير ونسخ نقاط الفحص في موضعين منفصلين (`Export.cs:99`).

## 5. الاحتفاظ (السياسة وما تفعله الأداة)
السياسة هي الاحتفاظ غير المحدود مع تعطيل الحذف؛ وحذف التدقيق غير منفَّذ (سؤال المالك 4.6-Q1 في نص الاستخدام).
- `Hasm.Admin audit-retention-report <stream>` للقراءة فقط: العمر والحجم والأعداد لكل سنة (`Program.cs:56`، `Export.cs:207-216`).
- `Hasm.Admin audit-retention-preview <stream> --keep-days N` (N من 1 إلى 100000) للقراءة فقط: ما كانت السياسة ستزيله؛ ولا يُحذف شيء (`Program.cs:57`، `Export.cs:17`، `:218-225`).
كلاهما يُرجع رمز الخروج 1 مع `stream_unreadable` حين يتعذر قراءة المسار.

الاحتفاظ بالنسخ الاحتياطية موضوع آخر: [backup-restore.ar.md](backup-restore.ar.md) القسم 8.

## 6. تقارير سلامة الهوية (للقراءة فقط)
- `Hasm.Admin identity-audit-report [--out <file> [--overwrite]]` يطابق صفوف المستخدمين مع الحالة الصافية لمسار تدقيق النظام المتحقَّق منه، ويطبع رموزاً وأعداداً ومعرّفات وبصمة التقرير، ولا يكتب إلا ملف `--out` الاختياري (لصاحبه فقط، ولا يُستبدل دون `--overwrite`). رمز الخروج 6 حين يُرفض التقرير، وإلا 0 (`Program.cs:1097-1115`).
- `Hasm.Admin identity-verify` تحقق للقراءة فقط من سلامة الهوية ولا يطبع مادة مفاتيح (`Program.cs:1071-1075`).
وسم الهويات وإعادة وسمها في [identity-and-approvals.ar.md](identity-and-approvals.ar.md).

## 7. قائمة التحقق: من الخطوة إلى المصدر
| # | الخطوة | الأمر | المصدر |
|---|---|---|---|
| 1 | إنشاء مفتاح تدقيق | `audit-keygen <key-id>` | `Program.cs:179`، `:302-314` |
| 2 | فحص عمر المفاتيح | `key-rotation-check [--max-age-days N]` | `Program.cs:202`، `:346-356` |
| 3 | تثبيت رأس المسار | `audit-anchor <stream> [--establish-baseline]` | `Program.cs:204`، `:1116-1122` |
| 4 | بوابة الجاهزية | `audit-readiness` | `Program.cs:184`، `:1423-1453` |
| 5 | التحقق من مسار حي | `audit-verify <stream> [--checkpoint-dir <dir>]` | `Program.cs:181-183`، `:1037-1043` |
| 6 | تصدير مسار | `audit-export <stream> --out <file> [--from-seq N] [--to-seq M]` | `Program.cs:185`، `Export.cs:83-100` |
| 7 | التحقق من التصدير دون اتصال | `audit-export-verify <file> [--checkpoint-dir <dir>]` | `Program.cs:186`، `:316-327`، `Export.cs:178-189` |
| 8 | نسخ التصدير | `audit-copy <file> --dest <dir> [--allow-incomplete]` | `Program.cs:187`، `Export.cs:193-204` |
| 9 | تقرير الاحتفاظ | `audit-retention-report <stream>` | `Program.cs:188`، `Export.cs:209-216` |
| 10 | معاينة الاحتفاظ | `audit-retention-preview <stream> --keep-days N` | `Program.cs:189`، `Export.cs:218-225` |
| 11 | تقرير تدقيق الهوية | `identity-audit-report [--out <file> [--overwrite]]` | `Program.cs:153`، `:1097-1115` |
| 12 | التحقق من الهوية | `identity-verify` | `Program.cs:151`، `:1071-1075` |

## 8. ما لا يُدَّعى
- لا يحذف أي أمر هنا أي سجل تدقيق؛ وحذف التدقيق غير منفَّذ.
- لا يُوصف تخطيط مخزن نقاط الفحص ولا بناء رمز المصادقة (MAC) ولا رموز الملاحظات الدقيقة لكل حالة (إلا الرموز التي ظهرت في الأسطر المذكورة).
- السلوك على خادم حقيقي والمراجعة التحريرية الثنائية اللغة المستقلة لم يتما.

</div>
