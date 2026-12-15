# Proposed revision of the 0055 draft (PROPOSAL TEXT ONLY; NOT authorized; the `.sql.draft` is untouched)

Source: `docs/strategy/mig/0055-DESIGN-RESOLUTION.md`, question 3. Base draft: `0055_system_dr_stores.sql.draft`, sha256 `e8705d29a6fab6e5fe1c4274b011ecc13f38e80ec2b952dfb5dd403f82756f04`.

The ONLY SQL change proposed (plus a header update that re-issues the number text; any header edit also changes the hash):

In function `f_390545f2`, replace

    IF TG_OP = 'DELETE' AND OLD.c_c9148926 < now() - interval '24 hours' THEN

with

    IF TG_OP = 'DELETE' AND OLD.c_c9148926 < now() - interval '25 hours' THEN

Reason: the documented retention is expiry + 24 h + skew (`docs/PHASE-4.1.md:230`; skew is 60 s, `DrTokenVerifier.ClockSkew`); the drafted 24 h is 60 s short. The comment line above the function ("deleted only when it expired more than 24 hours ago") and the header line "NOT DECIDED HERE (OPEN ...)" must be edited to match (retention 25 h; high-water mark decided as code, not schema; signature algorithm decided by D-557; restore-epoch link decided as code). The header must also replace "(PROPOSED number, lead allocates)" with the allocated number text once recorded in `docs/INTEGRATION-STATUS.md`.

The revised file and its hash are produced only when the owner asks for an authorization request; this proposal carries no hash and authorizes nothing.
