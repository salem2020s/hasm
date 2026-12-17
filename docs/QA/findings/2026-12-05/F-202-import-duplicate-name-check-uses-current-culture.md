# F-202: Chart-of-accounts import "possible duplicate" check depends on the server's Windows culture

- **Finding ID:** F-202
- **Title:** `SameName` compares account names with `StringComparison.CurrentCultureIgnoreCase` on a server whose culture is the Windows user/system culture
- **Severity:** Low
- **Classification:** Improvement opportunity (culture/time-zone dependence, area 6)
- **Area:** 6 (Windows runtime configuration: culture dependence)
- **Source commit:** 3dfb0f15bc244dc202b387bff3e3d8ab585c56a0
- **Affected components:** `src/backend/Hasm.Infrastructure/Imports/ChartOfAccountsImportAdapter.cs:184` (definition), `:128` (only use)

## Evidence
```
private static bool SameName(string? a, string? b) => a is not null && b is not null && string.Equals(a.Trim(), b.Trim(), StringComparison.CurrentCultureIgnoreCase);   // :184
var same = siblings.FirstOrDefault(s => SameName(d.NameAr, s.NameAr) || SameName(d.NameEn, s.NameEn));                                                              // :128
```
The API on Windows is started from the setup/upgrade scripts as a normal user process (`setup-test-environment.ps1` starts `Hasm.Api.exe` through `cmd.exe`, no culture setting). No `InvariantGlobalization`/`DOTNET_SYSTEM_GLOBALIZATION_INVARIANT` setting exists in any csproj, props, appsettings or script (grep over `*.csproj *.json *.props *.sh *.ps1`). The rest of this adapter formats numbers with `CultureInfo.InvariantCulture` (e.g. `:175-176`), so this is the one culture-dependent rule in the file. A search of `src/backend` (excluding tests) found no other `DateTime.Now`/`TimeZoneInfo.Local`/`CurrentCulture` use.

## Impact
On a machine whose culture is Turkish or Azeri, `"I"` and `"i"` do not compare equal case-insensitively, so an English account name differing only in `I`/`i`/`İ`/`ı` is not flagged as a possible duplicate of an existing sibling, while the same import on an `en-US` or `ar-*` server is flagged. The outcome of a data import (Valid vs Conflict) therefore depends on the host's regional settings, which is an environmental dependence of an accounting data-entry path. It only affects an advisory conflict classification, not posting or balances, hence Low.

## Recommended action
Use an explicit culture-independent comparison (`StringComparison.OrdinalIgnoreCase`, or `InvariantCultureIgnoreCase` after the project's Arabic/English normalisation) and consider setting a fixed invariant culture for the API/Admin processes in the Windows launch scripts.

## Owner approval required
No (routine technical fix, no accounting-rule change); confirm that the intended duplicate rule is the invariant one, which is already how the surrounding code behaves.

## Confidence
High that the comparison is culture-dependent; medium on practical impact (needs a tr-TR host to reproduce).

## Proposed verification tests
Unit test that runs the analysis under `CultureInfo.CurrentCulture = new("tr-TR")` and `"en-US"` with sibling names `"Income"`/`"INCOME"` (and `"Işık"`/`"IŞIK"`) and asserts identical outcomes.

## Duplicate check
Searched docs/*.md (excluding docs/QA) for `CurrentCultureIgnoreCase`, `tr-TR`, `Turkish`, `InvariantGlobalization`: no match. No overlapping finding in docs/QA/findings/2026-12-05/.
