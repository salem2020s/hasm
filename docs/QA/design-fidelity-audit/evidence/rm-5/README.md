# RM-5 calculator placement

Base `b94ceecd0b62e9a36af756e06dda52a6f82958c1`. Requirements D-446 (1), REQ-CALC-1/3/5, RG-3, RG-6 and RG-9. The existing calculator reducer and insert-target contract drive all three placements. The View menu and calculator controls select placement. Old device preferences with `mode: "docked"` inherit the approved side default. Existing floating preferences are retained and verified before display.

| Browser fixture | Side width | Side height AR / EN | Editor width | Bottom placement |
| --- | ---: | ---: | ---: | --- |
| 1920×1080 | 295 px | 383 / 362 px | 1354 px | Calculator ends at 1068 px, two complete journal lines above Save |
| 1366×768 | 295 px | 383 / 362 px | 800 px | Calculator ends at 768 / 756 px, one complete journal line above Save |
| 960×600 | 295 px | 314 / 295 px | 578 px | Moves to the side bay with a notice when there is too little height |

[Browser measurements](measurements/calculator-bounds.json) use a production Web build and synthetic journal. With Learning Mode and Information Panel enabled, the calculator display, digits, Equals, Copy and Insert were wholly in view in Arabic and English at all three sizes. Bottom placement used about 96% of the region width and retained the two-column body. Floating at 1366×768 and 1920×1080 used the reserved strip beside the editor. No visible form field, total or action was covered at the default position. The 960×600 window and wide windows without enough room at a 20 px root font used the safe side fallback.

The six placement transitions were verified in each direction and language with a journal draft open. The browser checks the same calculator display, history, precision, insertion target, focused placement control and unsaved journal fields, plus the absence of a journal write. A focused axe scan of each placement found no serious or critical violations. Legacy parsing, calculator arithmetic, insertion and optional bottom Widgets integration have focused unit coverage.

The [visual comparisons](side-by-side/) use Revision 3 reference captures from [RM-4](../rm-4/reference/), the production-Web journal captures from the preceding RM-6a review, and this slice's production-Web captures. The RM-6a references predate the final merge but retain the relevant journal, calculator and shell behavior. Reference and production fixtures have different sample data. [Production images](production/) show the three placements or the 960×600 fallback directly.

The protected journal geometry subset passed its hard assertions. Four cases still fail on DF-01 and DF-02 values that describe the old default bottom region, clipping and unavailable floating mode. The authorized follow-up must replace them with positive default-bay, bounded-calculator and float-availability assertions, retaining the existing case count and unrelated pins. RM-6b owns the separate combined-tool journal acceptance and design follow-ups. Native Windows/Tauri, real-backend and manual assistive-technology acceptance remain open.
