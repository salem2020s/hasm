# REQUEST-001 update-open marker guard call sites (item d) - PENDING-CLOUD

What: add `UpdateOpenMarkerGuard.Require(<update state dir>)` as the first statement (before any change) of each command in `UpdateOpenMarkerGuard.PendingCommands`: `grant-company-runtime` (Program.cs ~1199), `provision-company`, `register-company` (~542), `backup-company` (~1444), `backup-run` (~1511), `backup-replicate` (~1549), `backup-retention-apply`, `approval-approve`, `backup-destination-retire-approve`, and their implementing files.
Why: D-175 step 2; today only update-apply and update-rollback check the marker.
Proposed: map `UpdateApplyException` code `update_in_progress` to the usual refusal output; per command add a refusal test (marker present, nothing changed) and remove the command from `PendingCommands` plus update the pin test `Pins_the_CURRENT_pending_set...` in `UpdateOpenMarkerGuardTests`. Remove `update_open_marker_in_other_commands` from `UnbuiltPrerequisites` when the list is empty.

**CORRECTION (H-2):** the list above is superseded. The call sites are EVERY command in `UpdateOpenMarkerGuard.GuardRequired` (the mutating default class; `provision-company` is not a Program.cs command and was removed); read-only commands are on `ReadOnly`. State dir from configuration, not a free argument. The pin test parses Program.cs, so a new command fails until classified.
