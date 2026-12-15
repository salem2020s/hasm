# LB-1 OWNER QUESTIONS (each asked once)

## OQ-LB1-1 forward resume after an ambiguous stop inside the point-of-no-return step
The `applied-marker` step writes the `UpdateApplied` audit event and is journaled Done only afterwards. A stop between the two leaves an intent without a done: the audit event may or may not exist. D-176 offers the operator the restore procedures, and the engine refuses automatic rollback (`point_of_no_return_ambiguous`). Question: may `update-resume` re-run that step (risking a duplicate `UpdateApplied` event, which is harmless to the chain but not unique), after the operator has checked the system audit stream and typed an acknowledgement? Until answered the command stays fail-closed: it refuses `point_of_no_return_ambiguous` and changes nothing.
