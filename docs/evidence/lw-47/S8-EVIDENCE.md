# Phase 4.6 S8 evidence (LW-47, 2026-12-13): completion criteria vs tests

Scope: the components merged on `main` plus the LW-47 deliverables (alert channel, SMTP sender, redactor revision, bundle sections). Audit export/retention (S3b/S4) is assignment LW-46 and is NOT part of this package.
Consolidated suite: `tests/unit/Hasm.Infrastructure.Tests/OperationsEvidenceTests.cs` (one unique fake secret per corpus item, 26 items of 12 kinds: exception, header, query, sql, validation, nested-json, multi-line, look-alike, split-key, escaped-key, url, encoded). Each secret is also checked in its base64 form; every output is also checked for CR/LF.
Command: `dotnet test tests/unit/Hasm.Infrastructure.Tests --no-restore --filter "FullyQualifiedName~OperationsEvidenceTests"` (100 passed, 0 failed when run; see METRICS.md for the full-suite result).

## Sinks covered by the consolidated suite
| Sink | Test(s) in OperationsEvidenceTests |
|---|---|
| `LogRedactor` (RedactText, RedactSqlOrValidationText, RedactException, RedactJson, RedactHeaders, FieldAllowList, RedactQuery) | `LogRedactor_entry_points_never_output_the_secret`, `LogRedactor_structured_entry_points_hide_sensitive_names_and_unknown_fields` |
| Support bundle writer, plain, encrypted, decrypted and the file written to disk | `Support_bundle_plain_and_encrypted_forms_never_contain_the_secret` |
| Alert channel event, mail builder (also with a forged event), mail subject/body/from/to, SMTP credentials | `Alert_channel_events_and_mails_never_contain_the_secret` |
| Quoted attempted values (SQL/validation echo) through the dedicated entry points and the alert exception path | `Quoted_attempted_values_are_removed_by_the_dedicated_entry_points_and_by_the_alert_exception_path` |
| Bundle sections (health detail, schema versions) and the document built with them | `Bundle_sections_never_contain_the_secret` |
| `key-rotation-check` output (key material in file, hex and base64 forms, any 20-character fragment, directory paths, bad-config path echo) | `Key_rotation_check_output_never_contains_key_material_or_paths` |
| The scan is not vacuous | `The_scan_itself_detects_a_leak`, `The_echo_set_is_exactly_the_quoted_value_items` |

## Defects the evidence suite found (fixed in this package)
1. The bundle writer redacts line by line: a key name split over two lines hid its value. Fixed (`SupportBundle.RedactLines` + `LogRedactor.JoinedLinesExposePair`), tests `BundleLineRedactionRevisionTests`.
2. PostgreSQL detail text `Key (email)=(value) already exists` leaked row data through every entry point. Fixed in `LogRedactor` (`PgKeyDetail`), same test file.

## Completion criteria of docs/PHASE-4.6.md
| Criterion | Proven by | Status |
|---|---|---|
| Redaction tests (canary corpus) green | `LogRedactorTests` (existing, S1), `RedactorRevisionTests` (split, look-alike, escaped, base64), `BundleLineRedactionRevisionTests`, `OperationsEvidenceTests` | covered for the listed field types; limits below |
| Planted canaries in exceptions, headers, query strings, SQL text, model-validation errors, nested JSON: zero occurrences in logs, health and the bundle | exceptions: corpus kind `exception` + `RedactException`; headers: kind `header` + `RedactHeaders`; query: kind `query` + `RedactQuery`; SQL/validation: echo set via `RedactSqlOrValidationText`/`RedactException`; nested JSON: kind `nested-json` + `RedactJson`; logs: `LogRedactorTests` combined-line scan and the S2 file-sink test (existing); health: only the SECTION renderer (`Bundle_sections_never_contain_the_secret`) | covered for the components; the live `/health` endpoint is NOT covered (see S2 audit, task 6) |
| Bundle contains no secrets (canary scan) | `SupportBundleTests.Plain_document_contains_no_planted_secret_and_keeps_harmless_facts`, `...Encrypted_bundle_has_no_plaintext_and_round_trips_without_canaries`, `...Configuration_rendering_hides_sensitive_names...`, `OperationsEvidenceTests.Support_bundle_plain_and_encrypted_forms_never_contain_the_secret`, `SupportBundleSectionsTests.Whole_bundle_with_sections_and_poisoned_inputs_contains_no_canary` | covered |
| Bundle encryption and access | `SupportBundleTests.Wrong_passphrase_tampering_and_short_passphrase_fail_with_stable_codes`, `...Trivial_passphrases_are_refused`, `...Destination_with_a_symlinked_parent_is_refused_and_the_file_mode_is_owner_only`, `...Write_uses_generated_name_never_overwrites...` | covered (existing, S5) |
| Log forging via CR/LF | CR/LF check in every `Clean` call of the evidence suite; `AlertChannelTests.Message_and_exception_text_are_redacted_and_neutralised`; `SupportBundleSectionsTests.Health_detail_is_redacted_neutralised_bounded...` | covered |
| SMTP header injection | `SmtpAlertSenderTests` (`Header_injection_and_malformed_addresses_are_refused_in_from_and_to`, `A_subject_prefix_with_control_or_non_ascii_characters_is_refused`, `The_subject_never_contains_message_text_and_an_invalid_code_is_refused_at_build`, `Mail_body_is_bounded_and_redacted_again_even_for_a_forged_event`) | covered with a fake transport; the real transport is NOT VERIFIED |
| Alerts: local event log first, SMTP optional, TLS required, credentials in the secret store, rate-limited, content redacted | `AlertChannelTests`, `SmtpAlertSenderTests` (TLS refusal, secret source permissions, credentials never in strings, retry/backoff, hourly cap) | covered as components; NOT wired (4.5) |
| Key rotation dry run never prints material | `KeyRotationCheckTests` (existing, S7), `OperationsEvidenceTests.Key_rotation_check_output_never_contains_key_material_or_paths` | covered |
| Audit-chain verification after export green | `AuditExportTests.A_complete_export_with_keys_and_an_anchor_is_verified` (existing, pure verifier on `main`) | existing tests only; the Admin commands and the file export belong to LW-46, NOT covered here |
| Tamper test (edit export, verification fails) | `AuditExportTests.Editing_any_record_field_fails_verification`, `...Manifest_tampering_is_detected_for_every_field`, `...Deleting_inserting_reordering_or_duplicating_records_fails`, `...Coherent_truncation_with_a_rewritten_manifest_is_caught_by_the_anchor_only` (existing) | existing pure-verifier tests only; tamper tests of the real export file/command belong to LW-46, NOT covered here |
| Export is company-scoped / no other company's data | `AuditExportTests.Another_streams_rows_or_a_wrong_expected_stream_are_refused` (existing) | pure part only; NOT covered end to end |
| PostgreSQL tests only where S4 stores state | none needed here (no PostgreSQL tests written; S4 not part of this package) | not applicable to this package |
| Independent full-diff security review (Sonnet) | not in scope: Cloud performs it | NOT done by this package |
| Exact-head CI | not run by this package | NOT done |
| Tracker updated | `docs/PHASE-4.6.md` sections "S6 and S1-revision implementation notes" and "TR-4.6-BUNDLE-CONTENTS component notes"; TR-4.6-BUNDLE-CONTENTS stays OPEN (wiring), TR-4.6-REDACTOR-LIMITS stays OPEN for the limits below | partial; Cloud decides row status |

## Criteria / areas NOT covered (honest list)
* **Audit export and verification evidence** (`Hasm.Admin audit-export`, `audit-verify`, file output, external copy, retention model): delivered by LW-46, not by this package; tamper tests of the export file belong there. Only the older pure-verifier tests of `main` are mapped above.
* **Live health endpoint** and anonymous `version` field: analysed in `S2-AUDIT.md` (task 6), no test written or changed.
* **Logging adoption (S2)** beyond the one file sink: the audit lists call sites; no code changed.
* **TR-4.6-BUNDLE-AUDIT-APPROVAL**: bundle creation audit and 4.1 independent approval: open (needs 4.5 wiring).
* **TR-4.6-BUNDLE-CONTENTS** wiring: only the pure renderer exists; no real health or migration data was read.
* **Redactor limits still open** (pinned by `RedactorRevisionTests.Remaining_open_limits_are_real_and_documented`): free-prose secrets, recovery word lists, quoted attempted values in generic text that go through `RedactText` instead of the SQL/validation entry points (alert messages and log lines must be static text; dynamic data only through exceptions), look-alikes outside the folding table, names split over three or more lines in the bundle, base64 runs shorter than 16 characters.
* **Real SMTP transport, Windows ACL behaviour, TLS/certificate behaviour:** NOT VERIFIED (fakes only; no network).
* **The existing pin test** `LogRedactorTests.Only_the_adopting_sinks_use_the_redactor_S2_S5` fails until Cloud updates it (NEEDS.md N-1).
