<div dir="rtl">

# تشغيل خادم لينكس (دليل المسؤول، مسودة)

النسخة الإنجليزية: [linux-operations.md](linux-operations.md)

**الحالة: مسودة، كُتبت من المصدر (Q-L12).** كل أمر وخيار ورمز خروج ومسار ورسالة أدناه قُرئ في `scripts/linux/*` أو `deploy/linux/*` أو `src/backend/Hasm.Admin/Program.cs` (مع ذكر الملف والسطر). **غير متحقَّق منه على خادم لينكس حقيقي.** دليل التنفيذ الوحيد هو تشغيل Q-L3 على WSL2 (دليل محلي وليس مضيف خادم) الملخّص في القسم 7. النطاق وفق الدليل التشغيلي: خلفية لينكس مع خادم PostgreSQL خارجي؛ ولا ادعاء دعم لأي توزيعة. المثبّت والترخيص خارج هذا الدليل. لا يُدَّعى وجود مراجعة بشرية للنص العربي.

**لا يُكرَّر التثبيت هنا.** اتبع [../runbooks/linux/INSTALL.md](../runbooks/linux/INSTALL.md) (جدول التخطيط، وخطوات المشغّل السبع، وحدود السلامة، والحدود المعروفة). يغطي هذا الدليل ما يفعله المسؤول بعد تلك الخطوات. ترقية الخادم والتراجع عنها ليسا جزءاً من الدليل التشغيلي وغير متاحين (انظر [updates.ar.md](updates.ar.md)).

## 1. التخطيط والملكية
تُعرَّف المسارات والمالكون والأذونات مرة واحدة في الدليل التشغيلي القسم 1 وفي `deploy/linux/hasm-tmpfiles.conf` (مثلاً `/etc/hasm` ملكية root:hasm بإذن 0750، و`/var/lib/hasm` وما تحته ملكية hasm بإذن 0700، و`/srv/hasm-backups` ملكية hasm بإذن 0700). تقع الإعدادات في `/etc/hasm/api.env` (الخلفية، حساب قاعدة البيانات للتشغيل) و`/etc/hasm/admin.env` (أداة الإدارة، الحساب ذو الصلاحيات العالية)؛ وكلاهما يأتي من قوالب `*.env.example` ولا يستبدل `install-layout.sh` ملفاً حقيقياً أبداً (`scripts/linux/install-layout.sh:5`، `:66-70`). أبقِ `Hasm__Database__SslMode=VerifyFull` (`deploy/linux/admin.env.example`).

يستبدل `install-layout.sh` الدليلين `/opt/hasm/api` و`/opt/hasm/admin` بمحتوى الحزمة (`scripts/linux/install-layout.sh:55-57`). هذا نسخ ملفات وليس إجراء ترقية موثّقاً: فهو لا يوقف الخدمات ولا يرحّل قواعد البيانات ولا يأخذ نسخة احتياطية.

## 2. الخدمات والمؤقتات
| الوحدة | ما تفعله (من ملف الوحدة) |
|---|---|
| `hasm-api.service` | تشغّل `/usr/bin/dotnet /opt/hasm/api/Hasm.Api.dll` بالمستخدم `hasm`، وتستمع على `http://127.0.0.1:5000` فقط، و`Restart=on-failure` بعد 5 ثوانٍ، وتسجّل في السجل (journal) بالمعرّف `SyslogIdentifier=hasm-api`، ولا تكتب إلا تحت `/var/lib/hasm` و`/var/log/hasm` |
| `hasm-backup.service` و`hasm-backup.timer` | `Hasm.Admin backup-run /srv/hasm-backups` بالمستخدم `hasm` مع `EnvironmentFile=/etc/hasm/admin.env`؛ والمؤقت `OnCalendar=*-*-* 02:17` و`Persistent=true` |
| `hasm-backup-status.service` و`hasm-backup-status.timer` | `Hasm.Admin backup-status /srv/hasm-backups --max-age-hours 26` كل ساعة؛ ورمز خروج غير صفري يُفشل الوحدة |

شغّلها بأمر الخطوة 7 من الدليل التشغيلي: `systemctl enable --now hasm-api.service hasm-backup.timer hasm-backup-status.timer`. قراءة السجل وحالة `systemctl` استخدام عادي لـ systemd ولا يُوثَّق هنا أبعد من المعرّف المذكور. وما تفعله أوامر النسخ الاحتياطي وكيفية قراءة رموز خروجها في [backup-restore.ar.md](backup-restore.ar.md) القسمان 4 و5. حذف الاحتفاظ غير آلي (الدليل التشغيلي القسم 3).

## 3. فحص الاتصال بقاعدة البيانات (للقراءة فقط)
`bash /opt/hasm/scripts/linux/check-postgres.sh [--env-file /etc/hasm/admin.env] [--admin-dll /opt/hasm/admin/Hasm.Admin.dll] [--lang en|ar]` يقرأ ملف البيئة بنفسه (أسطر KEY=VALUE، دون تحميله أو تنفيذه، ولا تُطبع القيم)، ويرفض وضع TLS غير المتحقِّق (أي `Hasm__Database__SslMode` غير `VerifyFull` أو `VerifyCA`) و`Hasm__Database__AllowInsecureTransport=true` برمز الخروج 3، ثم يشغّل `Hasm.Admin postgres-preflight --lang <en|ar>` (`scripts/linux/check-postgres.sh:12-32`).
- رمز الخروج 2: وسائط أو لغة خاطئة. رمز الخروج 1: ملف بيئة غير مقروء أو ملف الأداة غير موجود. رمز الخروج 3: TLS مرفوض أو إعدادات غير صالحة. وفيما عدا ذلك رمز خروج `postgres-preflight`: 0 جاهز، 3 إعدادات غير صالحة، 1 فشل فحص آخر (`Program.cs:23`، `:394-416`).
- يطبع سطراً `[status] id: message` لكل فحص ثم `Result: ready (nothing was changed).` أو `Result: NOT ready (nothing was changed).`، وبالعربية مع `--lang ar` (`Program.cs:405-407`).

## 4. فحص أن الخدمة حية وجاهزة
`bash /opt/hasm/scripts/linux/V3-health-smoke.sh [base-url] [--allow-remote]` (الافتراضي `http://127.0.0.1:5000`) يقرأ `GET /api/v1/health` (يجب أن يكون 200 مع الحالة `healthy`) و`GET /api/v1/health/ready` (200 مع الحالة `ready`؛ و503 تعني أن قاعدة البيانات غير قابلة للوصول). لا يرسل بيانات اعتماد، ولا يطبع إلا كلمات الحالة ولا يطبع متن الاستجابة أبداً؛ ويحتاج `curl` و`python3`. والهدف غير الحلقي (loopback) مرفوض ما لم يُعطَ `--allow-remote` (`scripts/linux/V3-health-smoke.sh:1-56`).

| رمز الخروج | المخرجات | المعنى |
|---|---|---|
| 0 | `alive and ready` | الحيوية والجاهزية كلتاهما كما هو متوقع |
| 2 | `not alive (...)` أو `unexpected readiness answer (...)` | فشل نقل أو إجابة غير متوقعة |
| 3 | `alive but not ready` | أجابت الجاهزية بـ 503 |
| 4 | `refused: ...` | رُفض الاستخدام (وسيط زائد أو عنوان مشوّه أو منفذ أو هدف غير حلقي دون `--allow-remote`) |

الفحص نفسه الذي تعطيه الخطوة 7 في الدليل التشغيلي هو `curl -fsS http://127.0.0.1:5000/api/v1/health/ready`.

## 5. الوكيل العكسي
قالب nginx `deploy/linux/nginx-hasm.conf.template` يحوّل المنفذ 80 إلى 443 وينهي TLS (إصدارا TLS 1.2 و1.3) ويضع ترويسات أمان ويحدّ متن الطلب بـ 25 ميغابايت ويمرّر إلى `127.0.0.1:5000`، ويضبط (لا يُلحق) `X-Forwarded-For`. يجب أن يكون الوكيل الطريق الوحيد إلى الواجهة البرمجية؛ املأ العناصر النائبة واحصل على الشهادات من عمليتك الخاصة. والإعدادات التي تجعل الواجهة البرمجية تثق بالوكيل المحلي فقط هي `Hasm__ReverseProxy__Enabled=true` و`Hasm__ReverseProxy__KnownProxies__0/1` في `api.env.example`؛ واضبط `Cors__AllowedOrigins__0` على الأصل العام. لم يُشغَّل `nginx -t` على القالب (لم يكن nginx مثبّتاً في تشغيل Q-L3).

## 6. الإدارة الروتينية
شغّل أوامر `Hasm.Admin` بصفة المشغّل بالصيغة `dotnet /opt/hasm/admin/Hasm.Admin.dll <command>` مع تحميل إعدادات `admin.env`. أي دليل يغطي ماذا:
| المهمة | الدليل |
|---|---|
| النسخ الاحتياطية والاستعادة التجريبية واختبار الاسترداد والنسخ المتماثل | [backup-restore.ar.md](backup-restore.ar.md) |
| التحقق من التدقيق والتثبيت والتصدير وفحص عمر المفاتيح | [audit-and-retention.ar.md](audit-and-retention.ar.md) |
| المسؤولون والاعتمادات ومنح الأدوار وحساب الطوارئ | [identity-and-approvals.ar.md](identity-and-approvals.ar.md) |
| التحقق من الحزمة والفحص المسبق | [updates.ar.md](updates.ar.md) |
| الأعطال ورموز الخروج | [troubleshooting.ar.md](troubleshooting.ar.md) |
| حزمة الدعم وتدوير المفاتيح | [../RUNBOOK-KEY-ROTATION-AND-SUPPORT-BUNDLE.md](../RUNBOOK-KEY-ROTATION-AND-SUPPORT-BUNDLE.md) |

## 7. ما نُفِّذ حتى الآن (Q-L3، WSL2 Ubuntu 24.04.5، مستخدم غير مميّز؛ دليل محلي)
منقول من الدليل التشغيلي القسم 5 و`docs/evidence/queue/Q-L3-STATUS.md`؛ ولم يُعَد تشغيل شيء لهذا الدليل.
| البند | النتيجة المسجّلة في Q-L3 |
|---|---|
| حزمة اختبارات لينكس `scripts/linux/tests/test-linux-package.sh` | passed=44 failed=0 |
| حزمة اختبارات فحص الصحة V3 `scripts/linux/tests/V3-health-smoke-test.sh` | passed=39 failed=0 |
| `systemd-analyze verify` على الوحدات والمؤقتات الخمسة | رمز الخروج 0 دون تحذيرات |
| بناء الحزمة ومجاميع التحقق | رمز الخروج 0؛ 148 مدخلاً في البيان؛ المجاميع سليمة |
| `install-layout.sh --dry-run` بمستخدم غير جذر | الحزمة الحقيقية رمز الخروج 0؛ وحالات التلاعب السبع كل منها رمز الخروج 4 |
| مسارات الفشل المغلق في `check-postgres.sh` | رمز الخروج 3 لتعطيل TLS والنقل غير الآمن وللإعدادات الفارغة |
| تثبيت حقيقي بصلاحية الجذر؛ `check-postgres.sh` على خادم حقيقي؛ واجهة برمجية حقيقية مع سكربت الفحص؛ `nginx -t` | لم يُشغَّل / غير متحقَّق منه |

## 8. قائمة التحقق: من الخطوة إلى المصدر
| # | الخطوة | الأمر أو الملف | المصدر |
|---|---|---|---|
| 1 | التثبيت | خطوات الدليل التشغيلي 1 إلى 7 | `docs/runbooks/linux/INSTALL.md` القسم 2 |
| 2 | تجربة التخطيط | `sudo bash install-layout.sh --package <dir> --dry-run` | `scripts/linux/install-layout.sh:1-76` |
| 3 | قوالب الإعدادات | `/etc/hasm/api.env` و`/etc/hasm/admin.env` | `deploy/linux/api.env.example`، `deploy/linux/admin.env.example` |
| 4 | تشغيل الخدمات | `systemctl enable --now hasm-api.service hasm-backup.timer hasm-backup-status.timer` | `docs/runbooks/linux/INSTALL.md` الخطوة 7؛ `scripts/linux/install-layout.sh:73-76` |
| 5 | فحص قاعدة البيانات | `bash check-postgres.sh [...]` | `scripts/linux/check-postgres.sh:12-32`، `Program.cs:394-416` |
| 6 | فحص الصحة | `bash V3-health-smoke.sh [url] [--allow-remote]` | `scripts/linux/V3-health-smoke.sh:1-56` |
| 7 | النسخ الليلي وحالته كل ساعة | المؤقتان | `deploy/linux/hasm-backup.timer:6`، `deploy/linux/hasm-backup-status.timer:6` |
| 8 | الوكيل العكسي | قالب nginx | `deploy/linux/nginx-hasm.conf.template` |

## 9. ما لا يُدَّعى
- أي شيء على خادم لينكس حقيقي، أو أي توزيعة متوافقة مع RHEL، أو SELinux أو AppArmor، أو قواعد الجدار الناري، أو تجديد الشهادات، أو تدوير السجلات (يعدّها الدليل التشغيلي من مسؤولية المشغّل أو غير مضبوطة).
- ترقية الخادم والتراجع والمثبّت؛ وتخطيط خدمة ويندوز.
- أن مؤقتات `Hasm.Admin` تنجح دون إشراف: النسخ الليلي يحتاج إعدادات المفاتيح والتوقيع في [backup-restore.ar.md](backup-restore.ar.md) القسم 3، ولا ينشئها `install-layout.sh`.

</div>
