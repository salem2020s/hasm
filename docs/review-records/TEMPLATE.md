# Independent review record

* **Pull request:** #<number>
* **Head SHA reviewed (full 40 characters):** <sha>
* **Reviewer context:** <separate agent / other session / human>; state honestly if this is NOT independent
* **Scope read:** <files or diff ranges>
* **Checks run (commands and results):** <only what was actually executed>
* **Findings:** severity, location, problem, resolution (fixed in <sha> / accepted with reason)
* **Blocker or High findings open:** none | <list>
* **NOT VERIFIED:** <what could not be checked and why>
* **Verdict:** approve | request changes

## Design fidelity (required for every PR that changes a visible screen, layout, component, token, workspace tool or UI string; otherwise write "no UI effect" and why)
* **References inspected (path or image name; the reviewer opened each personally):** <list; "none" means the review is functional-only>
* **Requirement checklist (ID, requirement, measured value vs target, DONE / DEFERRED with tracker row / OPEN):** <table or path>
* **Side-by-side image paths (reference vs production, per screen, locale, viewport, tool state):** <paths>
* **Measured values (gates G1 to G8 of `docs/DESIGN-FIDELITY-DOD.md`, rechecked by the reviewer):** <values>
* **Evidence layers (source / browser mock / real backend / native Windows/Tauri), each stated separately:** <what exists, what is NOT VERIFIED>
* **Design verdict:** design gate closed | design gate open | functional-only (references not inspected; the design gate stays open and the PR is not design-complete). A documented deviation is not an accepted deviation; a material difference from the approved design means request changes.
