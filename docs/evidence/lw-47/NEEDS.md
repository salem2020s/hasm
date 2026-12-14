# LW-47 NEEDS (blockers and existing expectations that must change; nothing here needed the owner during the session)

## N-1 (task 1, 2, 3): existing pin test `LogRedactorTests.Only_the_adopting_sinks_use_the_redactor_S2_S5` must change at integration
* Test: `tests/unit/Hasm.Infrastructure.Tests/LogRedactorTests.cs` line 259-271. It pins the exact set of production files that mention `LogRedactor`/`FieldAllowList` to `["SupportBundle.cs", "WindowsServiceHost.cs"]` ("a new user must be added here deliberately after review").
* This package REQUIRES new users of `LogRedactor` (assignment: every alert and mail text passes `LogRedactor`; task 2 sections too). New files that mention it: `Alerts/AlertChannel.cs`, `Alerts/SmtpAlertSender.cs`, and (task 2) `Diagnostics/SupportBundleSections.cs`.
* The existing test was left UNCHANGED (rule) and therefore FAILS on this branch. Cloud must, at integration, change line 270 to expect
  `["AlertChannel.cs", "SmtpAlertSender.cs", "SupportBundle.cs", "SupportBundleSections.cs", "WindowsServiceHost.cs"]` (alphabetical, ordinal) after reviewing those new users.
* Not worked around on purpose (no facade class hidden inside `SupportBundle.cs` to dodge the pin): the pin exists to force exactly this review.
* This failure is caused by this branch; it is NOT one of the two failures known on `main`.
