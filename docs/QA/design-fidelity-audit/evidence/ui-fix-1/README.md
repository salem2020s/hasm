# UI-FIX-1 · Pinned-command customization

Issue #563 and UI-REC-1 review on #553. Revision 5 acceptance requires a usable Quick Access customization surface and keyboard reachability. Desktop-resize requirement #551 applies to short dialogs. This slice keeps the existing shared dialog tokens and permission-filtered commands. It bounds just this modal and lets its option list scroll independently of Save, Cancel and Reset. Shared application CSS and the scroll reservation are untouched.

| Acceptance | Before | After |
|---|---|---|
| Dialog and Save fit at 1366×768 and 960×600, EN and AR | Visual QA failed all four. Baseline modal bottom y=833 EN / 860 AR; Save bottom y=809 EN / 836 AR. | The original rectangle check and the new full-viewport Save check pass in all four cases. |
| Last command can receive focus while Save stays visible at 960×600 | The list and footer occupied one unbounded box. | Last command focused and fully in view. Save stayed fully visible, including after expanding to 1366×768 and restoring to 960×600. |
| Preserve existing selection and save behavior | Permission-filtered candidates and bounded pin model already present. | Checked Items remains selected after resize. Save applies the pins and reopens the palette in the existing flow. |

Before images use Chromium production-bundle synthetic captures from UI-REC-1 at 0d6c20f3bfb8b934bab7f571b87f8fe503a16417. The frontend tree was unchanged through implementation base df477980f7bce005ba334fc32d8e94fe4282c876. The original focused suite on that base had four passes and four failures. The 960×600 after images show the last focused command, demonstrating that the footer remains visible at the end of the list. These images are browser evidence. Native Windows/Tauri manual verification and real-backend validation remain open.

Command: QA_CHROMIUM_PATH=/usr/bin/chromium npm run qa:screens -- pinnedCommands.spec.ts. After the fix, eight cases passed, including 390×844 mobile and all three desktop viewports in both locales.
