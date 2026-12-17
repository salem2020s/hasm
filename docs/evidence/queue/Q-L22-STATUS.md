# Q-L22 STATUS

| Field | Value |
|---|---|
| Work item | Q-L22 (OS slice of the four install-transaction ports) |
| Implementation owner | Claude Local (CLI) |
| Responsible | Local agent C |
| Working branch | local/q-l22-install-os-ports |
| Starting commit | local/q-l20-install-transaction (STACKED: depends on Q-L20's Cloud review; contains Q-L20 and Q-L8) |
| Functional scope | Windows adapters for IInstallFileSystem, IAclApplier, IServiceController (incl. IsRunning/Current/Start), IInstallJournal over the Q-L8 seams (WinFileSeam, WinServiceSeam, Win32Fs, IWinFs/IWinServices); fake-seam unit tests per guarantee, Windows-guarded native tests in %TEMP%. Nothing registered or wired. Real service creation NOT RUN (needs admin). |
| Shared-file reservations | src/backend/Hasm.Infrastructure/Installer/Windows/** ; tests/unit/Hasm.Infrastructure.Tests/Installer/Windows/** ; docs/evidence/queue/Q-L22-* |
| Start UTC | 2026-12-17 |
| Status | ACTIVE |
