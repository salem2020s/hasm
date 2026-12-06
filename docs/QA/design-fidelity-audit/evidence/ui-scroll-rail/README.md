# Issue #551 — native horizontal rail foundation

The component mirrors an existing overflow owner. It adds a native horizontal control at the block end of the enclosing vertical scroll area and uses the same logical offsets in Arabic RTL and English LTR. It disappears when the owner fits. If the rail held focus, focus returns to the same viewport without scrolling the document or remounting its content.

Use the approved [desktop resize and scrolling requirements](../ui-rec-1/DESKTOP-RESIZE-AND-SCROLLING.md). Integrate into one owner per scope. The caller must pass the focusable scroll viewport and its width-defining content, provide a localized accessible name, and ensure the viewport and rail use the same direction. Place the rail as a sibling of the horizontal viewport within the vertical scroll area. Where the horizontal rail is used, prevent a duplicate native horizontal bar without hiding the independent vertical control or blocking normal scroll input. The consumer must account for any sticky action bar when setting the visible block-end boundary.

This first reservation covers the shared primitive and tests. The production shell and table wiring remains a distinct integration step after their file reservations are recorded. Vertical scrolling remains with the existing container and requires integration verification.

## Verification

Base `b94ceecd0b62e9a36af756e06dda52a6f82958c1`. UI package typecheck and three focused component tests passed. The tests cover synchronization in both directions, physical arrows and logical Home/End, focus return, and draft control identity through the loss of overflow.

In a local Chromium fixture with 50 rows, ten columns and an editable draft description, the 18 px rail stayed against the visible block end while the document was vertically scrollable. Keyboard travel reached the full range in both directions without changing the document's vertical offset. At 960×600 the range was 456 px. At 1024×768, 1280×720 and 1366×768 it was 392, 136 and 50 px, respectively. It disappeared at 1600×900, 1920×1080 and 2560×1440. Restoring to the 800×500 stress size and returning to 960×600 preserved the draft and restored the rail. The fixture verifies the primitive. Production screen adoption and native Windows scrollbar rendering remain open.
