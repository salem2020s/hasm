# Proposed revision of the 0055 draft (PROPOSAL TEXT ONLY; NOT authorized; the `.sql.draft` is untouched)

Source: `docs/strategy/mig/0055-DESIGN-RESOLUTION.md`, question 3. Base draft: `0055_system_dr_stores.sql.draft`, sha256 `e8705d29a6fab6e5fe1c4274b011ecc13f38e80ec2b952dfb5dd403f82756f04`.

The SQL changes proposed (plus a header update that re-issues the number text; any header edit also changes the hash):

In function `f_390545f2`, replace

    IF TG_OP = 'DELETE' AND OLD.c_c9148926 < now() - interval '24 hours' THEN

with

    IF TG_OP = 'DELETE' AND OLD.c_c9148926 < now() - interval '25 hours' THEN

Reason: the documented retention is expiry + 24 h + skew (`docs/PHASE-4.1.md:230`); 25 h is strictly more conservative and gives about one hour of tolerance between the application clock and the database clock (expiry itself gets no skew in code).

Second change (review H-1, the L-6 high-water mark as a store invariant): extend the same condition so the newest consumed row can never be deleted:

    IF TG_OP = 'DELETE' AND OLD.c_c9148926 < now() - interval '25 hours'
       AND EXISTS (SELECT 1 FROM t_83041ff6 n WHERE n.c_25106141 > OLD.c_25106141
                   OR (n.c_25106141 = OLD.c_25106141 AND n.c_247c0fa6 > OLD.c_247c0fa6)) THEN

(`c_25106141` is the consumed-at column and `c_247c0fa6` the nonce, inferred from the draft; SYNTAX AND BEHAVIOUR NOT VERIFIED; the guard function must stay non-SECURITY-DEFINER, no dynamic SQL.) Without it the purge allows replay after a clock set-back. Alternative without SQL change: never purge, or a code-only rule (weaker). The comment line above the function ("deleted only when it expired more than 24 hours ago") and the header line "NOT DECIDED HERE (OPEN ...)" must be edited to match (retention 25 h; high-water mark decided as code, not schema; signature algorithm decided by D-557; restore-epoch link decided as code). The header must also replace "(PROPOSED number, lead allocates)" with the allocated number text once recorded in `docs/INTEGRATION-STATUS.md`.

Any of these changes alters the bytes, so the hash `e8705d29...6f04` would change. The revised file and its hash are produced only when the owner asks for an authorization request; this proposal carries no hash and authorizes nothing.
