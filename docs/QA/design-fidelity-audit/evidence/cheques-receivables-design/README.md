# Cheques, open items and ageing · الشيكات والبنود المفتوحة وأعمار الديون

Review draft for Web and Tauri. The diagrams specify the reading order. Place the first control or column at inline start, on the right in Arabic and the left in English. Use shared PageHeader, Tabs, semantic fields, TableViewport, DataTable and Pagination. Implementation requires a merged API and Claude’s readiness confirmation. [Batch 8 contract snapshot](https://github.com/salem2020s/hasm/blob/1bb61b11f897ba9dc3649a01f5ecc73c3a0c2160/docs/api-contracts/cheques-receivables-read.md)

## Cheque register · سجل الشيكات

| Region | English LTR | العربية RTL |
|---|---|---|
| Page and sections | Cheque register → Register · Due soon | سجل الشيكات ← السجل · المستحقة قريبًا |
| Register filters | Branch · Party · Direction · Status · Due from · Due through · Open only · Apply · Clear | الفرع · الطرف · الاتجاه · الحالة · الاستحقاق من · الاستحقاق إلى · المفتوحة فقط · تطبيق · مسح |
| Register table | Cheque no. · Direction · Status · Bank · Party · Branch · Issue date · Due date · Amount · Currency · Open | رقم الشيك · الاتجاه · الحالة · البنك · الطرف · الفرع · تاريخ الإصدار · تاريخ الاستحقاق · المبلغ · العملة · عرض |
| Due soon filters | As of · Days ahead · Branch · Direction · Apply · Clear | اعتبارًا من · الأيام القادمة · الفرع · الاتجاه · تطبيق · مسح |
| Due soon table | Cheque no. · Due date · Time to due · Party · Amount · Currency · Open | رقم الشيك · تاريخ الاستحقاق · المدة حتى الاستحقاق · الطرف · المبلغ · العملة · عرض |
| Detail | Cheque details → Status and dates → Transition history | تفاصيل الشيك ← الحالة والتواريخ ← سجل انتقالات الحالة |

Use the returned effective cutoff and horizon. Overdue, due today and in N days are distinct text states. Due soon includes overdue open cheques. Status chips include their localized label and use shared color tokens. Render transitions in server order with time, previous state, next state, actor and note. An unavailable cheque uses the same localized detail state as a missing cheque. Return to the current filters and page on Close. [Cheque terminology: SRS contract](https://github.com/salem2020s/hasm/blob/1bb61b11f897ba9dc3649a01f5ecc73c3a0c2160/docs/api-contracts/cheques-receivables-read.md#cheques)

| State | English | العربية |
|---|---|---|
| Direction | Incoming · Outgoing | وارد · صادر |
| Status | In portfolio · Deposited · Under collection · Collected · Returned · Cancelled · Endorsed | في الحافظة · مودع · قيد التحصيل · محصّل · مرتجع · ملغى · مظهّر |

## Open items and ageing · البنود المفتوحة وأعمار الديون

| Region | English LTR | العربية RTL |
|---|---|---|
| Page and sections | Receivables and payables → Open items · Ageing | الذمم المدينة والدائنة ← البنود المفتوحة · أعمار الديون |
| Direction | Receivables · Payables | مدينة · دائنة |
| Open-item filters | Branch · Party · Apply · Clear | الفرع · الطرف · تطبيق · مسح |
| Open-item table | Document · Party · Branch · Document date · Due date · Amount · Allocated · Open amount · Currency | المستند · الطرف · الفرع · تاريخ المستند · تاريخ الاستحقاق · المبلغ · المخصّص · المبلغ المفتوح · العملة |
| Ageing filters | As of · Ageing bands, in days · Branch · Party · Run report · Reset | اعتبارًا من · شرائح الأعمار بالأيام · الفرع · الطرف · تشغيل التقرير · إعادة ضبط |
| Ageing table, default bands | Party · Currency · Not yet due · 1–30 days · 31–60 days · 61–90 days · Over 90 days · No due date · Total | الطرف · العملة · غير مستحق بعد · ١–٣٠ يومًا · ٣١–٦٠ يومًا · ٦١–٩٠ يومًا · أكثر من ٩٠ يومًا · بلا تاريخ استحقاق · الإجمالي |

Use the returned ageing bands and server order. Display currency totals in labelled rows following the same columns and keep currencies separate. An open item without a due date remains in the list and its amount is reported in the dedicated ageing column. Bind the open-item pager to the server count. Ageing returns one report with no server paging. Show an empty state while eligible commercial document types are unavailable in production. Preserve the decimal strings through shared formatters and keep document references, currency codes and cheque numbers directionally isolated.

## Layout and interaction · التخطيط والتفاعل

| Viewport | Layout | التخطيط |
|---|---|---|
| 1920×1080, 1366×768 | Full-width report with a compact filter grid. Open cheque detail beside the register where space permits. | تقرير بعرض مساحة العمل مع شبكة تصفية مدمجة. تُفتح تفاصيل الشيك بجوار السجل إذا سمحت المساحة. |
| 960×600 | Filter rows wrap as needed. Wide ageing scrolls within the table region. Cheque detail uses a scrollable dialog with its close action visible. | تلتف صفوف التصفية حسب المساحة. يتم تمرير أعمدة الأعمار داخل منطقة الجدول. تظهر تفاصيل الشيك في حوار قابل للتمرير مع زر إغلاق ظاهر. |
| Phone | Stack filter fields. Keep native touch targets and keyboard access. Scroll wide columns inside their region. | تُعرض الحقول عموديًا مع الحفاظ على أهداف اللمس والتنقل بلوحة المفاتيح. تُمرّر الأعمدة العريضة داخل منطقتها. |

Use explicit filter submission with submitted values kept during loading and recoverable errors. Reset offset on applied filter changes. Keep filter errors associated with the relevant field. Restore focus to the selected row when detail closes. All four catalogue states have distinct text in both languages.

| State | English | العربية |
|---|---|---|
| Empty | No results match these filters. | لا توجد نتائج تطابق عوامل التصفية. |
| Refused | You do not have permission to view this report. | ليست لديك صلاحية عرض هذا التقرير. |
| Detail unavailable | This cheque is unavailable. | هذا الشيك غير متاح. |
| Read failed | The report could not be loaded. Try again. | تعذّر تحميل التقرير. حاول مجددًا. |

Read-only treatment applies throughout. Lists, counts and totals use the returned branch-scoped data. Use authorized picker data for labels. Any party or document drill-through requires an independently confirmed route and source permission. Test actual AR/EN layouts, keyboard/focus, pagination and loading/refusal paths once the backend is ready.

The contract’s path on main resolves after Batch 8 merges. The pinned Batch 8 snapshot remains the design reference.
