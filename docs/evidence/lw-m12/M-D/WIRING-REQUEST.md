# WIRING-REQUEST (M-D)

Nothing in M-D is wired. For Cloud, when decided:
1. Support bundle: apply `P3/ADMIN-WIRING.patch` to `src/backend/Hasm.Admin/Program.cs` (not verified by application). No change of `SupportBundleSectionsTests` is needed (the patch does not name `SupportBundleSections`). Decide TR-4.6-BUNDLE-AUDIT-APPROVAL first.
2. Alerts: in the host composition, after registering `AlertChannel` and `SmtpAlertSender`, call `services.AddHasmAlertDispatch();` and run `AlertDispatchWorker.StartAsync(ct)` at host start and `StopAsync(ct)` at stop (it is not a `BackgroundService`; wrap it in the host's own hosted service). The sender stays disabled unless its options enable it.
3. Installer executors: no wiring (a later Windows slice supplies the port adapters).

CATALOG-REQUEST: none (no permission, no endpoint). ERRORCODES-REQUEST: none (no endpoint or error code).
