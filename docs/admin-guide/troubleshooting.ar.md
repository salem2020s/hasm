<div dir="rtl">

# استكشاف أعطال أداة الإدارة وسكربتات لينكس (دليل المسؤول، مسودة)

النسخة الإنجليزية: [troubleshooting.md](troubleshooting.md)

**الحالة: مسودة، كُتبت من المصدر (Q-L12).** كل رمز ورسالة ورمز خروج أدناه قُرئ في `src/backend/Hasm.Admin/Program.cs` (يُشار إليه بالصيغة `Program.cs:<السطر>`) أو في `scripts/linux/*` أو في الشيفرة المذكورة بجانبه. لا تُسرد إلا الرموز التي ظهرت في الأسطر المذكورة: فهذه ليست المجموعة الكاملة للرموز التي يمكن أن ينتجها المنتج، ومعنى الرمز فوق اسمه والسلوك المذكور غير موصوف. لم يُعاد إنتاج شيء على خادم حقيقي. رموز أخطاء الواجهة البرمجية HTTP فهرس منفصل: [../api-reference/error-codes.md](../api-reference/error-codes.md) و[../api-reference/CONVENTIONS.md](../api-reference/CONVENTIONS.md)؛ ولا تُكرَّر هنا. لا يُدَّعى وجود مراجعة بشرية للنص العربي.

## 1. الخطوات الأولى لأي عطل
1. اقرأ رمز الخروج ثم الرسالة الأخيرة. كل رفض من `Hasm.Admin` يقول «nothing was changed» أو يسمّي ما تُرك؛ والرسائل تحمل رموزاً ثابتة ولا تحمل مفاتيح ولا كلمات مرور ولا أسماء قواعد بيانات فعلية (`Program.cs:93`).
2. ابحث عن رمز الخروج في القسم 2، ثم عن الرمز في الأقسام 3 إلى 8.
3. لمشكلة في الإعداد شغّل `Hasm.Admin postgres-preflight [--lang en|ar]` (للقراءة فقط؛ وعلى لينكس `bash check-postgres.sh`، انظر [linux-operations.ar.md](linux-operations.ar.md) القسم 3).
4. إذا لزم إرسال معلومات تشخيص فأنشئ حزمة دعم (القسم 9)؛ ولا تنسخ `admin.env` أو السجلات يدوياً أبداً.

## 2. رموز خروج `Hasm.Admin` (`Program.cs:95`)
| الرمز | الاسم | السبب المعتاد في المصدر |
|---|---|---|
| 0 | Ok | نجاح |
| 1 | Failed | رفض الأمر أو فشل؛ وكذلك الرفض من بوابة «التحديث مفتوح» أو من بوابة مسار المخرجات (`Program.cs:257-276`) |
| 2 | Usage | وسائط خاطئة أو ناقصة (يُطبع نص الاستخدام كاملاً، `Program.cs:233`)؛ أو أمر غير مصنَّف للاعتماد المستقل (`Program.cs:237-240`)؛ أو سر أو رمز يجب أن يأتي من متغير أو مطالبة والإدخال مُعاد توجيهه |
| 3 | BadConfig | إعدادات قاعدة البيانات أو التدقيق أو التشفير أو النسخ الاحتياطي غير صالحة (`Program.cs:572-576`)؛ أو حلقة مفاتيح التشفير غير متاحة؛ أو مسار مغلق؛ أو حذف الاحتفاظ غير مفعَّل |
| 4 | InProgress | تشغيلة أخرى أو وجهة مشغولة |
| 5 | AdminExists | الأمر `bootstrap-admin` حين يوجد مسؤول هوية |
| 6 | AuditFailed | فشل التحقق من التدقيق أو السلسلة المخزّنة غير متسقة |
| 7 | AuditIncomplete | التحقق من التدقيق غير مكتمل |
| 8 | PartialFailure | فشل جزئي أو تحذيرات أو تنبيهات |
| 9 | ApprovalRequired | يلزم طلب معتمد، أو رُفض اعتماد |

## 3. النسخ الاحتياطي والاستعادة
مصدر هذا الجدول: `Program.cs:1730-1738` (رمز الخروج حسب الرمز)، و`:1665-1666`، و`:1691`، و`:1607` (التحذيرات)، و`:489-497` (أسطر `backup-status`).
| الرمز أو النص | رمز الخروج | ما يُفحص |
|---|---|---|
| `backup_encryption_not_configured` و`recovery_key_invalid` و`signing_key_unavailable` و`unencrypted_ack_invalid` و`unencrypted_ack_with_recovery_key` | 3 | إعدادا مفتاح الاسترداد العام ومفتاح التوقيع ([backup-restore.ar.md](backup-restore.ar.md) القسمان 1 و3)؛ ولا تستخدم إعداد التطوير غير المشفّر في الإنتاج أبداً |
| `attachment_storage_not_configured` و`database_not_configured` و`destination_config_invalid` و`destination_duplicate` و`destination_overlaps_source` و`destination_unknown` و`symbolic_link_refused` و`retention_below_minimum` و`invalid_run_id` | 3 | `Hasm__Backup__Destinations` وإعدادات المرفقات وقاعدة البيانات؛ ولا تُتخطى وجهة أبداً |
| `recovery_keygen_on_server` | 3 | `backup-recovery-keygen` مرفوض حيث توجد إعدادات `Hasm__Database__*`؛ شغّله على محطة عمل غير متصلة |
| `run_in_progress` و`company_busy` و`destination_busy` و`retention_in_progress` | 4 | تشغيلة أخرى أو نسخ شركة أو نسخ متماثل يمسك القفل؛ انتظر وأعد المحاولة |
| `recovery_key_required` و`unencrypted_set_refused` | 1 | الاستعادة التجريبية لمجموعة مشفّرة تحتاج `--recovery-key` وخيار ثقة |
| `key_ids_missing` (تحذير) | 8 | يفتقر دليل المفاتيح إلى معرّفات تحتاجها المجموعة؛ انسخ المفاتيح الناقصة احتياطياً ثم `backup-keys` |
| `link_check_unavailable` (تحذير) | 8 | لم يُفحص استقلال النسخة المتماثلة عن تخزين آخر على هذه المنصة |
| `Backup status: <code> (exit <n>)` | 0 أو 8 أو 1 | تشغيلات جزئية أو فائتة (8)، فشل أو غياب أو تقادم (1) |
| `[WARNING] company_missed_runs` و`incomplete_runs` و`unreadable_reports` و`retention_deletion_incomplete` | 8 | اقرأ الأسطر التي يطبعها `backup-status`؛ ملف `run.json` غير مقروء يعني التحقيق قبل الاعتماد على أحدث تشغيلة |
| `audit_unreadable` | حالة إجمالية غير صفرية | مع ضبط وجهات تعذّرت قراءة مسار تدقيق النظام |
| نسخة متماثلة تالفة (`Re-verification ... CORRUPT`) | 1 | تُترك النسخة كما هي: انقل المجلد بعيداً ثم `backup-replicate` (`Program.cs:1686`) |
| `retention_deletion_inactive` | 3 | `backup-retention-apply` غير مفعَّل بالتصميم؛ ولا يُحذف شيء |
| أي `<command> stopped (<code>)` آخر | 1 | يسمّي الرمز المرحلة؛ وأعطال PostgreSQL تطبع `PostgreSQL error <SqlState>` فقط (`Program.cs:1722`، `:1742`) |

## 4. التدقيق
| الرمز أو النص | رمز الخروج | ما يُفحص |
|---|---|---|
| حكم FAILED في `audit-verify` | 6 | لا تثق بالمسار؛ احتفظ بالدليل وصعّد؛ وقارن بتصدير مثبّت |
| حكم INCOMPLETE | 7 | حلقة مفاتيح أو دليل نقاط فحص ناقص، أو رأس غير مثبّت (`audit-anchor`) |
| `audit-readiness` مع `NOT VERIFIED: stream business:<id>` | 7 | شغّل `grant-company-runtime <company-id>` أو استعد ملف بيانات الاعتماد (`Program.cs:1439`) |
| `Audit readiness: NOT READY` | 6 أو 7 | المسار الذي فيه سجلات ولا نقطة فحص له لا يُنشأ له خط أساس تلقائياً أبداً؛ و`audit-anchor --establish-baseline` هو التعافي الصريح المراجَع (`Program.cs:1452`) |
| `audit-export refused (no_records_in_range)` و`(stream_isolation_violation)` و`(export_too_large)` و`(stream_unreadable)` | 1 | النطاق واسم المسار؛ ضيّق بـ `--from-seq`/`--to-seq` |
| `audit-export refused (chain_inconsistent)` | 6 | شغّل `audit-verify` أولاً |
| `audit-copy refused (export_incomplete)` | 7 | تعذّر التحقق الكامل من التصدير؛ و`--allow-incomplete` عن قصد فقط |
| `audit-copy refused (export_failed_verification)` | 6 | يفشل التصدير في التحقق؛ ولم يُنسخ شيء |
| «no audit key ring is available» / «no checkpoint directory is given» | 7 (أفضل حكم) | أعطِ `--checkpoint-dir` أو اضبط دليل مفاتيح التدقيق |
| `The key could not be created (it may already exist ...)` (`audit-keygen` و`encryption-keygen`) | 1 | لا تُستبدل المفاتيح الموجودة أبداً |

## 5. الهوية والاعتمادات
المصدر: `Program.cs:662-675`، `:786-788`، `:813-833`، `:934-935`، `:1016-1024`.
| الرمز أو النص | رمز الخروج | ما يُفحص |
|---|---|---|
| `approval_not_found` | 1 (العرض والاعتماد) | معرّف الطلب |
| `approval_integrity_failed` و`approval_not_pending: <status>` و`confirmation_hash_mismatch` | 9 | تغيّر الطلب أو لم يعد معلّقاً أو البصمة المكتوبة تختلف عن التي طبعها `approval-show` |
| `Refused (<code>)` بعد التقديم أو الاعتماد | 9 | رفض الإطار (مقدّم الطلب هو المعتمِد، أو المستهدف، أو شخص غير مؤهَّل، أو غير مسجَّل)؛ استخدم مسؤول هوية مسجَّلاً مختلفاً |
| `Set HASM_OPERATOR_MFA_CODE or run interactively to be prompted.` | 2 | الإدخال مُعاد توجيهه ولا يوجد متغير للرمز |
| `marker_consumed` و`bootstrap_event_exists` و`not_exactly_one_administrator` (`bootstrap-second-admin`) | 9 | استُهلكت التهيئة لمرة واحدة أو لم يتحقق الشرط؛ ولا يوجد مسار إعادة محاولة في هذه الأداة |
| `This company is past its initial provisioning ...` (`grant-company-admin`) | 9 | استخدم `--approval <request-id>` |
| `grants a privileged role and needs --approval <request id>` | 9 | قدّم طلباً واعتمده أولاً |
| `This revocation would remove the user's coverage by the company MFA policy ...` | 9 | قدّم طلب `approval-request-access mfa-coverage-offline-removal` واعتمده ثم أعد التشغيل مع `--approval` |
| `The user is not an active member of this company` | 1 | لا تُنشئ أوامر المنح العضوية أبداً |
| `dr_verifier_unavailable` (`emergency-activate` و`mfa-dr-reset` و`grant-first-approver`) | 1 | متوقع اليوم: ترفض هذه الأوامر إلى أن توجد المخازن الدائمة المقيّدة بقرار المالك |
| رفض الطوارئ `approval_not_found` و`not_approved` و`operation_not_wired` و`payload_mismatch` و`expired` و`cooling_off` و`epoch_mismatch` و`already_executed` | 9 | الاعتماد مفقود أو غير معتمد أو غير مطابق أو مستخدم؛ والأسباب الأخرى للطوارئ رمز الخروج 1 |
| «The encryption key ring is not available» | 3 | `Hasm__Encryption__KeyDirectory` و`Hasm__Encryption__ActiveKeyId` |

## 6. التحديثات
| الرمز أو النص | رمز الخروج | ما يُفحص |
|---|---|---|
| `Refused: update_apply_not_wired` | 1 | متوقع: التطبيق والتراجع والاستئناف والتثبيت والإفراج غير موصولة ([updates.ar.md](updates.ar.md) القسم 1) |
| `Refused: update_apply_prerequisites_unbuilt. Hasm__Update__ApplyEnabled cannot be used until these are built: ...` | 1 | متوقع: لا يستطيع المفتاح تفعيل التطبيق اليوم؛ ألغِ ضبطه |
| `Refused: <package code>. Nothing was changed.` (`update-verify` و`update-preflight`) | 1 | يسمّي الرمز الفحص الذي فشل؛ احصل على حزمة وملف ثقة صحيحين |
| `Refused: file_unreadable` و`package_malformed` و`database_unreachable` | 1 | أذونات الملف أو المسار؛ الحزمة؛ إعدادات قاعدة البيانات وإمكانية الوصول |
| `Refused: <marker code>. Nothing was changed.` لأي أمر آخر | 1 | يوجد تحديث مفتوح؛ ترفض الأوامر المغيِّرة حتى يُفرَج عنه (`Program.cs:249-261`) |

## 7. سكربتات لينكس
| السكربت | رمز الخروج | المعنى |
|---|---|---|
| `install-layout.sh` | 2 | استخدام خاطئ أو ليس دليل حزمة |
| `install-layout.sh` | 4 | فشل فحص سلامة الحزمة (بيان مفقود أو فارغ أو مشوّه؛ ملف زائد أو ناقص؛ عدم تطابق مجموع التحقق؛ مدخل مكرر؛ مسار غير آمن؛ رابط رمزي أو ملف خاص؛ اسم ملف فيه سطر جديد)؛ ولم يتغير شيء، حتى مع `--dry-run` |
| `install-layout.sh` | 1 | ليس جذراً وليس `--dry-run` |
| `check-postgres.sh` | 1 و2 و3 | ملف بيئة غير مقروء أو ملف أداة مفقود؛ استخدام خاطئ؛ وضع TLS مرفوض أو نقل غير آمن (ثم رمز `postgres-preflight`) |
| `V3-health-smoke.sh` | 2 و3 و4 | ليس حياً أو إجابة غير متوقعة؛ حي لكن غير جاهز (503: قاعدة البيانات غير قابلة للوصول)؛ رُفض الاستخدام |
المصادر: `scripts/linux/install-layout.sh:9-50`، `scripts/linux/check-postgres.sh:12-32`، `scripts/linux/V3-health-smoke.sh:1-56`.

## 8. الفحص المسبق لـ PostgreSQL
يطبع `postgres-preflight` سطراً `[status] id: message` لكل فحص ثم النتيجة؛ رمز الخروج 0 جاهز، 3 إعدادات غير صالحة، 1 فشل فحص آخر؛ والخطأ غير المتوقع يطبع «The preflight failed with an unexpected error; nothing was changed.» (`Program.cs:394-416`). معرّفات الفحوص ورسائلها تأتي من `PostgresPreflight` وغير مسرودة هنا.

## 9. حزمة الدعم
`Hasm.Admin support-bundle --out <absolute dir> [--log-dir <absolute dir>] [--passphrase-stdin]` يكتب ملفاً واحداً جديداً مشفّراً باسم مولَّد: إصدارات الأداة ونظام التشغيل، وإعدادات `Hasm__*` مع إخفاء الأسرار، وذيول السجلات من `--log-dir`؛ ولا تُقرأ قاعدة بيانات ولا بيانات شركة. تأتي عبارة المرور من مطالبة مخفية (مرتين) أو من الإدخال القياسي، وليست وسيطاً أبداً؛ أرسل الحزمة مع عبارة المرور فقط عبر قناة منفصلة. وتطبع حالات الرفض `Refused: <code>` (`support_bundle_failed` عند فشل غير متوقع)، ولا يُترك ملف جزئي، رمز الخروج 1؛ والاستخدام الخاطئ أو الإدخال المُعاد توجيهه دون `--passphrase-stdin` رمز الخروج 2 (`Program.cs:358-382`). حدود الإخفاء وخطوات تدوير المفاتيح في [../RUNBOOK-OPERATIONS-ALERTS-AND-DIAGNOSTICS.md](../RUNBOOK-OPERATIONS-ALERTS-AND-DIAGNOSTICS.md) و[../RUNBOOK-KEY-ROTATION-AND-SUPPORT-BUNDLE.md](../RUNBOOK-KEY-ROTATION-AND-SUPPORT-BUNDLE.md).

## 10. قائمة التحقق: من الخطوة إلى المصدر
| # | الخطوة | الأمر | المصدر |
|---|---|---|---|
| 1 | اقرأ رمز الخروج | جدول رموز الخروج | `Program.cs:95` |
| 2 | رفض الاستخدام والتصنيف | أي أمر | `Program.cs:231-241` |
| 3 | الفحص المسبق | `postgres-preflight [--lang en|ar]` | `Program.cs:203`، `:394-416` |
| 4 | حالة النسخ الاحتياطي | `backup-status <root> [--max-age-hours N]` | `Program.cs:224-225`، `:418-501` |
| 5 | ربط رموز خروج النسخ الاحتياطي | أوامر النسخ الاحتياطي | `Program.cs:1730-1738` |
| 6 | أحكام التدقيق | `audit-verify` و`audit-readiness` | `Program.cs:1037-1043`، `:1423-1453` |
| 7 | رفض الاعتمادات | `approval-*` | `Program.cs:662-675`، `:728-731` |
| 8 | رفض التحديثات | `update-*` | `Program.cs:280-300`، `:341-343` |
| 9 | سكربتات لينكس | `install-layout.sh` و`check-postgres.sh` و`V3-health-smoke.sh` | `scripts/linux/` |
| 10 | حزمة الدعم | `support-bundle --out <dir> [...]` | `Program.cs:201`، `:358-382` |

## 11. ما لا يُدَّعى
هذا الدليل ليس فهرساً لكل الرموز؛ ولا يصف التعافي من قاعدة بيانات تالفة أو مفتاح مفقود أو مفتاح استرداد مفقود (قرارات سحب المفاتيح والتعافي شأن المالك والسحابة)، ولم يُعاد إنتاج شيء منه على خادم حقيقي.

</div>
