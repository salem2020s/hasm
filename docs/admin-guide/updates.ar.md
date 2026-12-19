<div dir="rtl">

# التحديثات: التحقق والفحص المسبق والاعتماد والحالة (دليل المسؤول، مسودة)

النسخة الإنجليزية: [updates.md](updates.md)

**الحالة: مسودة، كُتبت من المصدر (Q-L12).** كل أمر وخيار ورمز خروج ورسالة أدناه قُرئ في `src/backend/Hasm.Admin/Program.cs` (يُشار إليه بالصيغة `Program.cs:<السطر>`) أو في `src/backend/Hasm.Infrastructure/Updates/` (يُشار إليه باسم الملف). لم يُشغَّل شيء مما هنا على خادم حقيقي أو حزمة تحديث حقيقية. لا يُدَّعى وجود مراجعة بشرية للنص العربي.

## 1. ما يعمل اليوم وما لا يعمل
| القدرة | الحالة كما ينص المصدر |
|---|---|
| التحقق من حزمة (`update-verify`) | للقراءة فقط، دون قاعدة بيانات، ولا مسار تطبيق (`Program.cs:91`، `:329-344`) |
| الفحص المسبق للحزمة مقابل قواعد البيانات الحية (`update-preflight`) | للقراءة فقط؛ ولا يُشغَّل الترحيل التجريبي (`Program.cs:1157-1178`) |
| تقديم طلب اعتماد لحزمة واحدة ومنصة واحدة (`update-approval-request`) | يعمل كطلب؛ ويعتمده مسؤول مختلف بالأمر `approval-approve` (`Program.cs:735-762`) |
| قراءة حالة تحديث (`update-status`) | للقراءة فقط (`UpdateApplyCommands.cs:138-148`) |
| تطبيق تحديث (`update-apply`) والتراجع (`update-rollback`) والاستئناف والتثبيت والإفراج | **غير موصولة.** ترفض بالرمز `update_apply_not_wired` ولا تغيّر شيئاً (`Program.cs:90`، `:292-300`، `UpdateApplyCommands.cs:94-95`). |

**لا يمكن تشغيل مسار التطبيق اليوم.** ضبط `Hasm__Update__ApplyEnabled=true` لا يفعّله: يُرفض الأمر بالرمز `update_apply_prerequisites_unbuilt` ما دام شرطان مسبقان غير مبنيين (`run_retention_restore_provisioning_locks` و`runtime_grants_after_migration`) ويطبع تلك القائمة (`Program.cs:246-247`، `:286-291`، `UpdateApplyReadiness.cs:13-24`). لا تصف ترقيةً أو تخطط لها على أنها متاحة. خطوات المثبّت والترخيص خارج هذا الدليل وهي مقيّدة بقرار المالك.

## 2. التحقق من حزمة (للقراءة فقط)
`Hasm.Admin update-verify <absolute package.hup> --trust <absolute file> [--installed-version V] [--platform P] [--postgres-major N] [--system-level N] [--company-level N] [--desktop-version V] [--api-level N]`.
- يُفحص التوقيع مقابل ثقة الناشر قبل تحليل البيان؛ ثم بصمات المدخلات وقواعد ZIP وقائمة الثقة أحادية الاتجاه وحقائق التوافق التي تذكرها (`Program.cs:91`).
- يظهر كل خيار مرة واحدة كحد أقصى؛ والمسارات مطلقة؛ والأرقام أرقام فقط (`Program.cs:1901-1927`).
- يطبع النجاح `Verified: package version <v> signed by <key id>. Nothing was changed.` ثم `Checked: ...` و`Not checked (no facts given): ...`. لا يُجرى فحص التوافق إلا للحقيقة التي قدّمتها، فقدّم كل الحقائق (`Program.cs:336-338`).
- يطبع الفشل `Refused: <code>. Nothing was changed.` ويخرج برمز 1. الرموز الظاهرة في المصدر تشمل `signature_missing` و`signature_invalid` و`signing_key_unknown` و`signing_key_retired` و`signing_key_compromised` و`package_digest_mismatch` و`package_malformed` و`package_entry_symlink` و`trust_list_regression` و`version_not_newer` و`database_level_downgrade` و`platform_unsupported` و`postgres_unsupported` و`desktop_client_unsupported` و`api_compatibility_downgrade` و`file_unreadable` (`Program.cs:341-343`، `Updates/UpdatePackageVerifier.cs` وما جاورها). معنى كل رمز فوق اسمه غير موصوف هنا.

## 3. الفحص المسبق (للقراءة فقط)
`Hasm.Admin update-preflight <absolute package.hup> --trust <file> [the same stated facts] [--install-dir <absolute dir>] [--db-space-ack <text>]` يتحقق من الحزمة ثم يقارن سجلات الترحيل الحية؛ لا تطبيق ولا ترحيل تجريبي ولا تغيير.
- يحتاج إعدادات قاعدة البيانات (الحساب ذو الصلاحيات العالية).
- عند النجاح: `Preflight ok for package version <v>: <n> database(s); checks 3, 5 (database part) and 6 (snapshot readable only)`، مع `and 7` عند إعطاء `--install-dir`، وإلا `check 7 NOT run (no --install-dir)`؛ ثم `Trial migration was NOT run. Nothing was changed.`
- تطبع الإخفاقات `Refused: <code> (<tag>).` لكل ملاحظة، رمز الخروج 1؛ وقاعدة البيانات التي لا يمكن الوصول إليها `Refused: database_unreachable` (`Program.cs:1157-1178`).
- يرفض `update-verify` الخيارين `--install-dir` و`--db-space-ack`؛ ولا يقبلهما إلا `update-preflight` (`Program.cs:1899`، `:1915-1916`).

## 4. اعتماد حزمة واحدة لمنصة واحدة
1. `Hasm.Admin update-approval-request <absolute package.hup> --platform <p> --operator <administrator-login>`. يُقرأ العامل الثاني للمشغّل من `HASM_OPERATOR_MFA_CODE` أو مطالبة مخفية (ليس وسيطاً أبداً؛ ومع إدخال مُعاد توجيهه ودون المتغير يتوقف الأمر برمز الخروج 2). يقدّم الطلب مرتبطاً بـ SHA-256 للحزمة والمنصة، ويطبع `Approval request <id> filed (update.apply, package ...)` مع الخطوة التالية (`Program.cs:192`، `:735-762`). الملف غير المقروء: `Refused (file_unreadable)` رمز الخروج 1؛ ورفض الإطار: رمز الخروج 9.
2. يعتمده مسؤول هوية مختلف مسجَّل: `approval-approve <request-id> --operator <login>` ([identity-and-approvals.ar.md](identity-and-approvals.ar.md) القسم 3).
3. الخطوة التالية المطبوعة هي `update-apply ... --operator ... --approval <id>`، وهي غير موصولة اليوم (القسم 1). يقبل اسم المنصة حروفاً وأرقاماً و`-` و`_` و`.` فقط حتى 32 محرفاً (`UpdateApplyCommands.cs:34`).

## 5. حالة التحديث
`Hasm.Admin update-status --state-dir <absolute dir>` للقراءة فقط. يطبع `Update state: <outcome>. Records: <n>. Steps done: <a>/<b> started.` وحسب الحالة: `Interrupted in step: ...` و`Failed step: ... (<code>)` وملاحظة الذيل المبتور و`Rollback failed: an operator must act (update-rollback to retry).` و`Past the point of no return: forward only.` (`UpdateApplyCommands.cs:138-148`). تعليمة التراجع هي نص الأداة؛ أما `update-rollback` نفسه فغير موصول اليوم.

## 6. أوامر تحديث أخرى (للاكتمال؛ لا تصلح كترقية)
الأمر `update-health` (فحص صحة للقراءة فقط لهذا الملف التنفيذي: الإعداد صالح وقاعدة بيانات النظام قابلة للوصول؛ يطبع `healthy`) و`update-health --catalog <system or company-id>` (يثبت صلاحيات دور التشغيل مقابل فهرس هذا الإصدار؛ رمز الخروج 0 أو 1 أو 2) تستخدمهما خطوة الصحة في التحديث (`Program.cs:193`، `:1179-1201`). أما `migrate-database` والصيغة التجريبية من `audit-verify` فتعملان فقط على نسخة تجريبية وسمها التحديث بأنها له، وهما مرفوضتان ما لم يكن مفتاح التحديث مفعَّلاً (`Program.cs:280-285`، `:1202-1212`). وما دام تحديث مفتوحاً ترفض كل الأوامر المغيِّرة ولا تغيّر شيئاً (`Program.cs:249-261`).

## 7. قائمة التحقق: من الخطوة إلى المصدر
| # | الخطوة | الأمر | المصدر |
|---|---|---|---|
| 1 | التحقق من الحزمة | `update-verify <pkg> --trust <file> [facts]` | `Program.cs:190`، `:329-344`، `:1901-1927` |
| 2 | الفحص المسبق | `update-preflight <pkg> --trust <file> [facts] [--install-dir <dir>] [--db-space-ack <text>]` | `Program.cs:199`، `:1157-1178` |
| 3 | تقديم طلب الاعتماد | `update-approval-request <pkg> --platform <p> --operator <login>` | `Program.cs:192`، `:735-762` |
| 4 | الاعتماد | `approval-approve <request-id> --operator <login>` | `Program.cs:148`، `:728-731` |
| 5 | حالة التحديث | `update-status --state-dir <dir>` | `Program.cs:198`، `UpdateApplyCommands.cs:138-148` |
| 6 | التطبيق والتراجع والاستئناف والتثبيت والإفراج (غير موصولة) | `update-apply` و`update-rollback` و`update-resume` و`update-commit` و`update-release` | `Program.cs:194-198`، `:292-300`، `UpdateApplyReadiness.cs:13-24` |

## 8. ما لا يُدَّعى
- لم يُطبَّق ولم يُتراجع عن ولم يُفرَج عن أي تحديث بهذا التوثيق أو بواسطة Local. مسار التطبيق خامل ولا يمكن تفعيله اليوم.
- صيغة الحزمة وإنشاؤها وقائمة ثقة الناشر ومفاتيح التوقيع غير موصوفة (لا يوجد أمر لإنشائها في نص الاستخدام)؛ وتوقيع التحديثات مقيّد بقرار المالك.
- سلوك المثبّت على ويندوز ولينكس في التحديثات غير متحقَّق منه وخارج هذا الدليل.

</div>
