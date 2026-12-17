<div dir="rtl">

# مسؤولو الهوية ومنح الأدوار والاعتمادات المستقلة (دليل المسؤول، مسودة)

النسخة الإنجليزية: [identity-and-approvals.md](identity-and-approvals.md)

**الحالة: مسودة، كُتبت من المصدر (Q-L12).** كل أمر وخيار ورمز خروج ورسالة أدناه قُرئ في `src/backend/Hasm.Admin/Program.cs` (يُشار إليه بالصيغة `Program.cs:<السطر>`). لم يُشغَّل شيء مما هنا على خادم حقيقي. **غير متحقَّق منه:** التدفق كاملاً على تثبيت حقيقي مع تطبيقات مصادقة حقيقية. الصيغ الكاملة في [cli-reference.md](cli-reference.md) ولا تُكرَّر. لا يُدَّعى وجود مراجعة بشرية للنص العربي. لا يظهر في هذا الدليل أي سر أو رمز أو مفتاح أو شخص حقيقي؛ وكل اسم دخول ومعرّف أدناه عنصر نائب.

## 1. المبادئ التي ينص عليها المصدر
- لا تُقبل كلمة مرور المسؤول الأول في سطر الأوامر أبداً: استخدم `HASM_BOOTSTRAP_ADMIN_PASSWORD` أو المطالبة المخفية (مرتين). وإذا كان الإدخال مُعاد توجيهه والمتغير فارغاً يتوقف الأمر برمز الخروج 2 (`Program.cs:600-617`).
- رمز العامل الثاني ليس وسيطاً أبداً: `HASM_OPERATOR_MFA_CODE` (أوامر المسؤول المسمّى) أو `HASM_BOOTSTRAP_OPERATOR_MFA_CODE` (المسؤول الثاني) أو مطالبة مخفية؛ وعند إعادة توجيه الإدخال دون المتغير يتوقف الأمر برمز الخروج 2 (`Program.cs:679-685`، `:737-742`، `:766-771`).
- تحتاج هذه الأوامر حلقة مفاتيح التشفير (`Hasm__Encryption__KeyDirectory` و`Hasm__Encryption__ActiveKeyId`)؛ وبدونها تتوقف مع «Nothing was changed.» ورمز الخروج 3 (`Program.cs:629`، `:677`، `:733`).
- يُنشأ الطلب ويُعتمد بواسطة مسؤولَي هوية مختلفين متحقَّق من عاملهما الثاني؛ ويرفض الإطار مُقدِّم الطلب والمستهدف وغير المؤهَّل (`Program.cs:25`، `:30`).
- كل رفض يطبع «nothing was changed»؛ وأوامر الطوارئ والمسؤول الثاني واستعادة التعافي من الكوارث (DR) تدقّق الرفض أيضاً.

## 2. مسؤول الهوية الأول والثاني
1. **المسؤول الأول:** `Hasm.Admin bootstrap-admin <login> [display name]`. يحتاج حلقة مفاتيح التشفير وينشئ المسؤول بوسم سلامة. رمز الخروج 0 مع `Initial identity administrator created (id ...)`؛ 5 إذا وُجد مسؤول هوية فعلاً؛ 2 لكلمة مرور ضعيفة (يُطبع الحد الأدنى للطول) (`Program.cs:600-647`).
2. **المسؤول الثاني (دون اتصال، مرة واحدة لكل تثبيت):** `Hasm.Admin bootstrap-second-admin <target-login> --operator <first-administrator-login>`. فقط ما دام يوجد مسؤول هوية واحد بالضبط. يثبت المسؤول الأول عامله الثاني في `HASM_BOOTSTRAP_OPERATOR_MFA_CODE` أو المطالبة المخفية. ويحصل المسؤول الجديد على رمز تسجيل لمرة واحدة يُعرض عندئذ فقط (صالح للمدة التي تطبعها الأداة) وعليه تسجيل مصادِق قبل أن يعتمد أي شيء. رمز الخروج 9 عندما يكون التهيئة لمرة واحدة قد استُهلكت أو وُجد حدث أو لا يوجد مسؤول واحد بالضبط؛ وتُرفض الحالات الأخرى برمز الخروج 1 وتُدقَّق (`Program.cs:26`، `:763-792`).

## 3. الاعتمادات المستقلة لمنح الأدوار المميّزة
1. **تقديم الطلب** بصفة مسؤول مسمّى: `Hasm.Admin approval-request <login> <company-id> --role <key> --operator <administrator-login>` مع `--role` أحد `company-admin` أو `fiscal-approver` أو `journal-approver` أو `import-approver` أو `cash-account-manager` أو `cash-account-sensitive-viewer` (`Program.cs:144`، `:233`). يطبع `Approval request <id> filed (role grant <key>)` والخطوة التالية (`Program.cs:718-727`). رمز الخروج 1 إذا لم يوجد مستخدم بهذا الاسم؛ و9 إذا رفض الإطار.
2. **مراجعته:** `Hasm.Admin approval-show <request-id>` للقراءة فقط، لا يحتاج عاملاً ثانياً، ويطبع الطلب مع بصمة حمولته؛ رمز الخروج 0، أو 1 حين لا يوجد الطلب أو يفشل فحص سلامته (`Program.cs:29`، `:654-664`).
3. **اعتماده** بصفة مسؤول مختلف: `Hasm.Admin approval-approve <request-id> --operator <administrator-login> [--confirm-hash <hash or prefix of at least 16 hex characters>]`. تعرض الأداة الطلب أولاً وتتطلب إعادة كتابة بصمة الحمولة (أو `--confirm-hash`؛ وبدونه مع إدخال مُعاد توجيهه يتوقف الأمر برمز الخروج 2). عدم التطابق يُرفض (`confirmation_hash_mismatch`، رمز الخروج 9)؛ والطلب غير المعلّق يُرفض (`approval_not_pending`، رمز الخروج 9). عند النجاح: `Approval request <id> approved; run the grant command with --approval <id>.` (`Program.cs:30`، `:654-678`، `:728-731`).
4. **تنفيذ المنح** بالمعرّف (القسم 4).

## 4. منح الأدوار وسحبها دون اتصال على مستوى الشركة
- `grant-company-admin <login> <company-id>` دون `--approval` هو التهيئة الأولى للشركة: يُسمح به مرة واحدة، وفقط لشركة ليس لها تاريخ مدير شركة ولا علامة دائمة مستهلكة. وبعد ذلك يرفض برمز الخروج 9 ولا يعمل إلا `--approval <request-id>`. والشركة غير الموجودة أو غير الجاهزة رمز الخروج 1 (`Program.cs:24`، `:793-834`).
- `grant-fiscal-approver` و`grant-journal-approver` و`grant-import-approver` و`grant-cash-account-manager` و`grant-cash-account-sensitive-viewer` تحتاج `--approval <request-id>`؛ وبدونه يرفض الأمر برمز الخروج 9 (`Program.cs:25`، `:968`). يُستهلك الاعتماد في معاملة المنح نفسها. والمستخدم الذي يملك الدور فعلاً: «nothing changed»، رمز الخروج 0، ولا يُستهلك الاعتماد.
- `grant-commercial-document-closer <login> <company-id>` غير مميّز ولا يحتاج اعتماداً (`Program.cs:41`، `:967`).
- السحب: `revoke-fiscal-approver` و`revoke-journal-approver` و`revoke-import-approver` و`revoke-cash-account-manager` و`revoke-cash-account-sensitive-viewer` و`revoke-commercial-document-closer` تأخذ `--approval <id>` اختيارياً، ويلزم فقط حين يزيل السحب تغطية المستخدم بسياسة العامل الثاني للشركة؛ وعندها يطبع الأمر نوع الطلب الواجب تقديمه (`approval-request-access mfa-coverage-offline-removal <company-id> --user <login> --role <role-id> --operator <administrator-login>`) ويخرج برمز 9 (`Program.cs:1016-1018`، `:177`).
- يجب أن يكون المستخدم عضواً نشطاً في الشركة أصلاً: لا تُنشئ هذه الأوامر العضوية أبداً (رمز الخروج 1، `Program.cs:1019-1021`).

## 5. اعتماد تغييرات الوصول المميّزة التي تُجرى عبر الواجهة البرمجية
`Hasm.Admin approval-request-access <kind> <company-id> --executor <login> [kind options] --operator <administrator-login>` يقدّم طلباً لتغيير وصول مميّز؛ الأنواع: `role-create` و`role-permissions` و`membership` و`role-assignment` و`mfa-policy-downgrade` و`mfa-coverage-removal` و`mfa-coverage-membership-removal` و`mfa-coverage-offline-removal` و`user-reactivation`. يأخذ `user-reactivation` اسم دخول المستخدم بدل معرّف الشركة و`--companies <id,id,...>`؛ ويأخذ `mfa-coverage-offline-removal` الخيارين `--user` و`--role` ولا يأخذ `--executor`. بعد أن يعتمده مسؤول مختلف (القسم 3) ينفّذ المنفِّذ المسمّى التغيير نفسه بالضبط عبر الواجهة البرمجية مع `approvalRequestId`؛ وللنوع غير المتصل تشغّل أمر `revoke-*-approver` المطابق مع `--approval` (`Program.cs:28`، `:696-717`). تُحلَّل خيارات الأنواع بواسطة `AccessApprovalRequestSpec`، وأسماء خياراتها الدقيقة غير موصوفة هنا.

## 6. حساب الطوارئ وأوامر التعافي من الكوارث
- **الطلب:** `emergency-approval-request create <login> --operator <administrator-login>` أو `emergency-approval-request rotate --operator <administrator-login>`؛ ويعتمده مسؤول مختلف بالأمر `approval-approve` (`Program.cs:32`، `:854-887`).
- **الإنشاء:** `emergency-create <login> (--approval <request-id> | --token <file>)` ينشئ حساب الطوارئ الوحيد: معطَّلاً، ولا يكون مسؤولاً أبداً. تذهب كلمة المرور المولَّدة إلى STDOUT («CUSTODIAN A») وسر المصادِق إلى STDERR («CUSTODIAN B») ليتسلمهما الأمينان عبر قناتين منفصلتين؛ وكلاهما يُعرض مرة واحدة ولا يُخزَّن نصاً صريحاً (`Program.cs:33`، `:938-944`).
- **التدوير:** `emergency-rotate (--approval <request-id> | --token <file>)` يعيد إحكام بيانات اعتماد الحساب المعطَّل؛ ويلزم بعد الاستخدام وبعد أي استعادة للنظام (`Program.cs:36`).
- **الإيقاف:** `emergency-deactivate [--expired]` يعطّل الحساب ويلغي كل الجلسات ويدوّر بيانات الاعتماد (تُطبع المادة الجديدة مرة واحدة). و`--expired` لا يعمل إلا عند انتهاء النافذة، وإلا «No emergency window is due; nothing was changed.» (`Program.cs:35`، `:926-929`).
- **مقيّدة، وترفض دائماً اليوم:** `emergency-activate --minutes <1-120> --reason <text> --token <file>` و`mfa-dr-reset <login> --token <file>` و`grant-first-approver <login> <company-id> --token <file>` تحتاج رمز نصاب أمناء التعافي من الكوارث. وهي ترفض (`dr_verifier_unavailable`؛ رمز الخروج 1؛ مع التدقيق) إلى أن توجد المخازن الدائمة المقيّدة بقرار المالك. وصف ما كانت ستفعله ليس ادعاءً بأنها تعمل (`Program.cs:34`، `:37`، `:31`، `:835-853`، `:911`).
- يُقرأ ملف الرمز بحد أقصى ولا يُطبع أبداً؛ والملف المفقود أو الأكبر من الحد يُرفض برمز الخروج 1 (`Program.cs:897-900`، `:842`).

## 7. أوامر سلامة الهوية
- `identity-audit-report [--out <file> [--overwrite]]` و`identity-verify` للقراءة فقط ([audit-and-retention.ar.md](audit-and-retention.ar.md) القسم 6).
- `identity-tag --report-hash <64-hex> --dispositions <absolute file> --operator <login>` يَسِم فقط المستخدمين المدرجين في التقرير المراجَع؛ ويحوي ملف التصرفات `user-id accept reason`، سطراً لكل مستخدم (نص الاستخدام، `Program.cs:233`). والأمر `identity-tag` المجرّد يُرفض مع تعليمة تشغيل `identity-audit-report` ومراجعته ثم الوسم؛ ولا تُوسم حسابات المسؤولين وصفوف الطوارئ؛ رمز الخروج 0 عند النجاح و1 عند الرفض (`Program.cs:541-548`، `:1087-1093`).
- `identity-retag --operator <login>` يعيد توقيع صفوف المستخدمين من مفتاح مقبول سابقاً إلى المفتاح النشط؛ وتطلب منك الأداة ضبط إعداد `IdentityPreviousKeyIds` في قسم التشفير أولاً إن لم يكن مضبوطاً؛ رمز الخروج 0 فقط عند الاكتمال (COMPLETED)، وإلا 1 (`Program.cs:1079-1086`).

## 8. قائمة التحقق: من الخطوة إلى المصدر
| # | الخطوة | الأمر | المصدر |
|---|---|---|---|
| 1 | المسؤول الأول | `bootstrap-admin <login> [display name]` | `Program.cs:141`، `:600-647` |
| 2 | المسؤول الثاني | `bootstrap-second-admin <target-login> --operator <login>` | `Program.cs:142`، `:763-792` |
| 3 | تقديم طلب منح دور | `approval-request <login> <company-id> --role <key> --operator <login>` | `Program.cs:144-145`، `:718-727` |
| 4 | تقديم طلب تغيير وصول | `approval-request-access <kind> ...` | `Program.cs:146`، `:696-717` |
| 5 | عرض الطلب | `approval-show <request-id>` | `Program.cs:149`، `:654-664` |
| 6 | اعتماد الطلب | `approval-approve <request-id> --operator <login> [--confirm-hash <h>]` | `Program.cs:148`، `:654-678`، `:728-731` |
| 7 | مدير الشركة (أولي أو معتمد) | `grant-company-admin <login> <company-id> [--approval <id>]` | `Program.cs:163-165`، `:793-834` |
| 8 | منح الأدوار المميّزة | `grant-fiscal-approver` وغيره مع `--approval <id>` | `Program.cs:163-165`، `:950-1026` |
| 9 | مُغلِق المستندات غير المميّز | `grant-commercial-document-closer <login> <company-id>` | `Program.cs:175-178`، `:967` |
| 10 | سحب الأدوار | `revoke-*-approver ... [--approval <id>]` | `Program.cs:175-178`، `:1002-1018` |
| 11 | طلب الطوارئ والإنشاء والتدوير والإيقاف | `emergency-approval-request` و`emergency-create` و`emergency-rotate` و`emergency-deactivate` | `Program.cs:167-172`، `:854-949` |
| 12 | المقيّدة بالتعافي من الكوارث (ترفض اليوم) | `emergency-activate` و`mfa-dr-reset` و`grant-first-approver` | `Program.cs:170`، `:173-174`، `:835-853`، `:907-912` |
| 13 | سلامة الهوية | `identity-audit-report` و`identity-tag` و`identity-verify` و`identity-retag` | `Program.cs:150-153`، `:541-548`، `:1060-1115` |

## 9. الفروق التي وُجدت وما لا يُدَّعى
- يذكر `cli-reference.md` رمزي الخروج `1, 2` للأمر `identity-tag`؛ أما المصدر فيُرجع 0 أيضاً عند النجاح (`Program.cs:1093`). ويحذف `cli-reference.md` الخيار `--operator` من صيغة `identity-tag`، بينما يشترطه نص الاستخدام والمحلِّل (`Program.cs:150`، `:233`). سُجّل ذلك طلباً إلى السحابة.
- غير مُدَّعى: أن أي تدفق اعتماد يعمل بمصادِقات حقيقية على خادم حقيقي؛ أو خطوات هوية المثبّت والترخيص (مستبعدة)؛ أو أسماء خيارات الأنواع الدقيقة للأمر `approval-request-access`.

</div>
