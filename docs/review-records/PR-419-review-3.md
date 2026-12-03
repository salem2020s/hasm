# Independent review record

* **Pull request:** #419
* **Head SHA reviewed (full 40 characters):** 8a43c65447d285c692fc8eb2af637edcc9436119
* **Reviewer context:** separate agent (Claude Sonnet 5.5), same reviewer as reviews 1 and 2 (re-review of the full diff after the author's second rewrite); not the author's context
* **Scope read:** full `git diff origin/main...8a43c65447d285c692fc8eb2af637edcc9436119` (docs/SESSION-ROTATION.md section 12, docs/SESSION-WATCHDOG-PROMPT.md, review records 1 and 2); session-lock.sh behaviour as read for review 2 (last_activity = now on every transition, NONE has no timestamps)
* **Checks run (commands and results):**
  * `session-lock.sh verify-owner --for finish`: OWNER
  * file list: docs only; no CLAUDE.md, .github or tools/verify change
  * text check of review-2 fixes: M-1 bands 60 min wide ([45,105) min, [3h,4h), [9h,10h)): fixed in text; with a 30-minute cadence and at most 15 minutes lateness the maximum gap is 45 minutes, so a 60-minute band cannot be skipped by jitter alone. M-2 window applies only to HANDOVER_READY/NONE in prompt step 4 and section 12: fixed. M-3 repository notification limited to 09:00-09:44 and 18:00-18:44: fixed (see L-2). M-4 limits stated plainly: fixed.
  * arithmetic: 6 notifications (band 1, band 2 unverifiable, band 3, each at most twice) and 2 firings per episode: consistent for ACTIVE/DRAINING; for HANDOVER_READY/NONE band 2 fires (at most twice), notifications 4: within the stated bound. A first fired session acquiring changes the lock (new episode), so a second firing 30 minutes later sees a fresh ACTIVE and stays silent; if the first has not acquired yet, the second session loses the race or WAITs (wasteful, not unsafe).
  * bands vs the 21:30 rotation: HANDOVER_READY from about 21:10 reaches band 1 at 21:55, band 2 at 00:10; the 21:00-21:45 suppression only touches idle locks, so a missed 21:30 acquisition is handled later; no conflict found.
* **Findings:** 0 High, 2 Medium, 3 Low
  * M-1 (Medium) Contradiction between document and prompt: section 12 still says the idle age of HANDOVER_READY/NONE is measured "from the lock's `acquired_at`/`last_activity`", while the prompt (and the script) require last_activity only. acquired_at is the previous owner's acquisition instant (hours earlier): implementing from the doc gives an age above 10 h, so the idle path would never act. Fix: delete "acquired_at/" in section 12 (review-2 L-1 was fixed only in the prompt).
  * M-2 (Medium) False reliability claim: "a missed band is retried by the next band". The next band is a different action (band 1 notify, band 2 fire, band 3 final notify), so a missed band 2 (platform outage, failed firing, gap above 60 minutes) is NOT retried; band 3 only notifies, and the outage lasts until the 21:30 rotation. Fix: state that a missed firing band is not retried and the consequence (up to about 24 h, one final notification).
  * L-1 (Low) Section 12 still calls band 2 "the only age at which `recover` can succeed"; after widening, recover succeeds at any age above 3 h (script threshold), band 2 is only the age at which the watchdog fires.
  * L-2 (Low) The repository notification window is 45 minutes wide and the cadence includes two firings per window (about 09:07 and 09:37, 18:07 and 18:37), so up to 4 messages per day, not "one"; NONE has no last_activity (age undefined, fails closed).
  * L-3 (Low) Section 12 incident paragraph still labels observations only the lead made as VERIFIED; unreadable lock status (exit 9) fails silently without notification.
* **Blocker or High findings open:** none
* **Safety conclusions:** no path to two development sessions or to takeover on a stale heartbeat alone: watchdog never writes the lock; firing only starts a fresh session whose acquire is atomic and whose recover is script-gated (3 h, 30 min, five evidence keys).
* **NOT VERIFIED:** availability of fire_trigger, PushNotification, get_session, list_triggers in a watchdog-fired session; real cron lateness.
* **Verdict:** request changes
