# Windows standalone backend publish (slice P45-E1)

**INTERNAL PREVIEW. NOT PRODUCTION-READY. UNSIGNED.** This is slice P45-E1 of `docs/PHASE-4.5-EARLY-PREVIEW-PLAN.md`; it is not Phase 4.5. It only changes how the existing backend and `Hasm.Admin` are *published*; no code, schema, identity, TLS or accounting behavior changes, and the normal Debug/Release build and test flow is untouched (the profiles apply only with `-p:PublishProfile=win-x64-selfcontained`).

## Build (on a build machine with the .NET SDK; the target needs none)

```
scripts/windows-preview/publish-backend.sh <output-dir>
```

Equivalent manual commands (per project, `Hasm.Api` and `Hasm.Admin`):
`dotnet publish src/backend/<Project>/<Project>.csproj -p:PublishProfile=win-x64-selfcontained -p:DebugType=none -p:DebugSymbols=false -o <dir>`.
Profiles: `src/backend/Hasm.Api/Properties/PublishProfiles/` and `src/backend/Hasm.Admin/Properties/PublishProfiles/`. Settings: Release, `win-x64`, self-contained, not trimmed (EF/reflection safety), not single-file, no ReadyToRun, English-only satellite resources.

## Output layout

```
<output-dir>/
  backend/Hasm.Api.exe        self-contained ASP.NET Core API (+ runtime and dependency DLLs, appsettings.json, web.config)
  admin/Hasm.Admin.exe        self-contained administrative tool (+ runtime and dependency DLLs)
  README-INTERNAL-PREVIEW.txt label and "not included" list
  manifest.sha256             SHA-256 of every other file (sha256sum -c, or Get-FileHash -Algorithm SHA256)
```

Reference run on Linux (`dotnet 10.0.115`): 567 manifest entries, about 252 MB total (backend about 141 MB, admin about 112 MB), `sha256sum -c` clean.

## Safety guarantees checked by the script

* `appsettings.Development.json` is excluded from the publish; only `appsettings.json` (logging, empty CORS list, no secrets) ships. No default passwords, connection strings, certificates or keys exist in the output; the script (a best-effort denylist, not a proof; binary content is not scanned) fails on any `*.pfx`, `*.p12`, `*.pem`, `*.key`, `.env*`, `*.pdb`, `appsettings.Development.json` or private-key text.
* **PDB policy:** no debug symbols are shipped (smaller output, no source paths); crash analysis would need symbols from the build. Revisit with the signing/support decision.
* Authentication, RBAC, HTTPS redirection and audit behavior are the unchanged application code; TLS certificate and database settings are supplied by the operator at run time (see `docs/WINDOWS-PREVIEW.md` section 2).

## NOT included (later slices or phases)

Windows Service host (E2), PostgreSQL preflight (E3), installer/bundle (E4 decision, later slices), install/config wizard (E6), PostgreSQL bundling (E7), licensing/Trial, code signing (E9), the desktop installer (see `docs/WINDOWS-PREVIEW.md`), and any CI job. No clean-Windows run of the published files has been performed: **NOT VERIFIED on Windows** (built and inspected on Linux only).

## Later CI packaging check (needs a protected-file change, not part of this slice)

A new workflow or job (for example a `windows-latest` job triggered by `src/backend/**` and `scripts/windows-preview/**`) would run this script, execute `backend\Hasm.Api.exe --help`-style start checks and `Hasm.Admin.exe` with no SDK on PATH, verify `manifest.sha256`, and upload the layout. It must be registered in `.github/required-checks.json` and the CI guard if required; both are owner-protected.
