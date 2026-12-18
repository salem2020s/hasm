# PG-PARSE-CHECK: how PostgreSQL reads the literals the migration guard now decodes

Status: **NOT VERIFIED** (not run). The guard's decoding (`MigrationSqlLexer.DecodeLiteral`, docs/MIGRATION-GUARD.md "String literals") is written from the PostgreSQL documentation (section "String Constants with C-Style Escapes", "String Constants with Unicode Escapes", "Lexical structure: string continuation") and from scan.l; every expectation below is the expected PostgreSQL 16 result and must be confirmed by a run.

Run only against a **disposable cluster**: through the sanctioned wrapper on the Cloud VM (`scripts/test-pg/cloud-validate.sh`, docs/CLOUD-PG-VALIDATION.md; never `run-isolated.sh` or `dotnet test` against PostgreSQL directly there) or by the owner on the owner machine (isolated 5433 cluster, never 5432). The script creates and drops only objects in a throw-away database; it contains one deliberate `DROP TABLE` inside function bodies (that is the point of the check) and nothing else destructive.

Record the actual result of each line next to the expectation, then change the status above to "VERIFIED on <date>, PostgreSQL <version>, by <who>". A row whose actual result differs from the expectation is a finding: change the guard (fail closed) or the expectation, never silence it.

## Script (`psql -X -v ON_ERROR_STOP=0 -f pg-parse-check.sql`; the first block of the script is reproduced here; save it as that file)

```sql
\set VERBOSITY terse
CREATE TABLE t (a int);

-- A. E'' decoding (guard decodes the same way)
SELECT 'A1' AS id, E'D\ROP' = 'DROP' AS ok;                          -- expected: t   (unknown escape: the character itself)
SELECT 'A2', E'DR\x4FP' = 'DROP', E'DR\x4fP' = 'DROP';               -- expected: t, t (hex, one or two digits)
SELECT 'A3', E'DR\117P' = 'DROP', E'\0670' = '70';                   -- expected: t, t (octal, at most three digits: \067 = 7)
SELECT 'A4', E'DR\u004FP' = 'DROP', E'DR\U0000004FP' = 'DROP', E'\u0044ROP' = 'DROP';       -- expected: t, t, t (4-digit and 8-digit unicode escapes)
SELECT 'A5', E'\x' = 'x', E'x\vy' AS v_escape, E'\q' = 'q';             -- expected: t, RECORD the value of E'x\vy' ('xvy' or x, 0x0B, y), t. The guard REFUSES every backslash before an ASCII letter other than b f n r t x u U (and octal/hex rules), whatever the server does (review M-1)
SELECT 'A6', E'a\'b' = 'a''b', E'a\\b' = 'a\b' ;                     -- expected: t, t
SELECT 'A7', length(E'\nDROP'), E'\nDROP' ~ '\mDROP\M';              -- expected: 5, t (a line break makes DROP a word of its own)
SELECT 'A8 invalid', E'\377';                                        -- expected: ERROR (invalid byte sequence for encoding "UTF8")
SELECT 'A9 nul', E'\0';                                              -- expected: ERROR (NUL not allowed)
SELECT 'A10 nul', E'\x00';                                           -- expected: ERROR
SELECT 'A11 nul', E'\u0000';                                         -- expected: ERROR
SELECT 'A12 lone surrogate', E'\ud83d';                              -- expected: ERROR (guard refuses every surrogate escape, also a valid pair)
SELECT 'A13 pair', E'\ud83d\ude00' = U&'\+01F600';                   -- expected: t (a valid pair is accepted by PostgreSQL; the guard refuses every surrogate escape, stricter)
SELECT 'A14 short u', E'\u00';                                       -- expected: ERROR (invalid Unicode escape)

-- B. U&'' decoding
SELECT 'B1', U&'DR\004FP' = 'DROP', U&'D\+000052OP' = 'DROP';        -- expected: t, t
SELECT 'B2', U&'\\' = '\';                                           -- expected: t
SELECT 'B3', U&'DR!004FP' UESCAPE '!' = 'DROP';                      -- expected: t (the guard refuses UESCAPE)
SELECT 'B4', U&'\00';                                                -- expected: ERROR (invalid Unicode escape)
SELECT 'B5', U&'\+0000';                                             -- expected: ERROR
SELECT 'B6', U&'\0627\0644' = E'\u0627\u0644';                       -- expected: t (what company 0004 relies on; the guard decodes both forms)

-- C. String continuation (the guard refuses a literal followed by a literal)
SELECT 'C1', 'DR'
'OP' = 'DROP';                                                       -- expected: t
SELECT 'C2', 'DR' -- a comment
'OP' = 'DROP';                                                       -- expected: t (comment then line break)
SELECT 'C3', 'DR' 'OP';                                              -- expected: ERROR (syntax error: no line break)
SELECT 'C4', 'DR' /* c */
'OP';                                                                -- expected: ERROR (syntax error: continuation allows only -- comments between the literals); the guard refuses a literal followed by a literal in every case
SELECT 'C5', E'DR'
'\OP' = 'DROP';                                                      -- expected: t if a continuation keeps the E mode of the first literal, else 'DR\OP'; record which
SELECT 'C6', 'a'
  , 'b';                                                             -- expected: two columns (not a continuation; the guard accepts it)

-- D. Single-quoted bodies are executed as written
CREATE FUNCTION d1() RETURNS void LANGUAGE sql AS E'D\ROP TABLE t';
SELECT 'D1', d1();                                                   -- expected: succeeds and drops t
CREATE TABLE t (a int);
CREATE FUNCTION d2() RETURNS void LANGUAGE plpgsql AS 'BEGIN EXECUTE ''DR'' || ''OP TABLE t''; END';
SELECT 'D2', d2();                                                   -- expected: succeeds and drops t
CREATE TABLE t (a int);
CREATE FUNCTION d3() RETURNS void LANGUAGE sql AS U&'DR\004FP TABLE t';
SELECT 'D3', d3();                                                   -- expected: succeeds and drops t
CREATE FUNCTION d4() RETURNS void LANGUAGE sql AS E'SELECT p\g_advisory_xact_lock(1)';
SELECT 'D4', d4();                                                   -- expected: succeeds (pg_advisory_xact_lock reached through an escape)
DO 'BEGIN PERFORM 1; END';                                           -- expected: DO
DO LANGUAGE plpgsql 'BEGIN PERFORM 1; END';                          -- expected: DO
DO 'BEGIN PERFORM 1; END' LANGUAGE plpgsql;                          -- expected: DO (code may precede the language option)
DO E'BEGIN EXECUTE \'SELECT 1\'; END';                               -- expected: DO

-- E. White space: is the vertical tab (0x0B) white space in this server's scanner?
-- Build the next statement with a literal VT between SELECT and 1; in psql: \set vt `printf '\v'`   then   SELECT:'vt'1 (use a shell here-doc with printf)
-- expected (PostgreSQL 16 scan.l: space [ \t\n\r\f\v]): the statement is accepted and returns 1; if it is a syntax error the guard's ASCII set is only wider than needed (fail closed)

DROP TABLE IF EXISTS t;
```

Shell part for section E (the one place that needs a raw 0x0B byte):

```
printf 'SELECT\v1;\n' | psql -X -d <disposable db>        # expected: 1 row, value 1
printf 'SELECT 1\v+\v1;\n' | psql -X -d <disposable db>   # expected: 2
```

## Results (to be filled in)
| Row | Expected | Actual | Match |
|---|---|---|---|
| A1 to A14, B1 to B6, C1 to C6, D1 to D4, DO forms, E | as in the comments above | NOT RUN | NOT VERIFIED |

Interpretation of results for the guard: A1 to A7, B1 to B2, B6, C1, C2, D1 to D4 show the bypasses are real PostgreSQL behaviour (the guard now refuses or decodes them). A8 to A12, A14, B4, B5 expect an error from PostgreSQL; the guard also refuses them (it must never be more permissive than the server). A13 and B3 are accepted by PostgreSQL and refused by the guard (stricter on purpose). C5 decides only documentation wording. E decides whether `\v` belongs to the guard's ASCII white-space set (it is there today; wider than the server is harmless).
