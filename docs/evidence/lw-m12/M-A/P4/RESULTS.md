# M-A P4 RESULTS

Delivered: `PrintHostileInputTests` (23 cases) and `PrintRenderedPagesTests` (6 PNG renders), plus two engine fixes found by the suite.

Command: `dotnet test --no-restore tests/unit/Hasm.Infrastructure.Tests --filter FullyQualifiedName~Print` -> 203 passed, 0 failed (includes existing PrintTemplateRenderingTests, P1/P2/P3 tests).

Defects found and fixed (own files):
1. `HugeTablesAndTenThousandPagesAreStoppedByNamedLimits` hung: a 400k-char single word made wrapping quadratic. Fixed with `MaxValueChars = 20000` (`print_value_too_long`) and a bounded binary-search cut in `PrintTextMetrics.Wrap`. Test passes in about 3 s.
2. Arabic ink smoke threshold was too strict at scale 1 (test fix).

Historic reproduction over real PostgreSQL is covered by `DocumentPrintServiceTests` (9/9, see PG-RUNS.md).

PNGs: `docs/evidence/lw-m12/M-A/P4/png/*.png` (A4/A5/thermal x ar/en). NOT human-reviewed; visual quality NOT VERIFIED.
