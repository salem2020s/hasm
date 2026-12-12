# PR #751 routine-import review evidence

[Claude’s review findings](https://github.com/salem2020s/hasm/pull/751#issuecomment-7646367318). Each comparison shows the approved R5 routine-import lab on the left and the rendered production bundle with synthetic data on the right. Both frames were captured at the stated CSS viewport. Each frame shows the full viewport. The lab clips part of its footer at 960×600. In production, the progress indicator, stage title and footer stay visible while the stage content scrolls.

| Viewport | Arabic RTL | English LTR |
|---|---|---|
| 1920×1080 | [Comparison](routine-mapping-ar-1920x1080.jpg) | [Comparison](routine-mapping-en-1920x1080.jpg) |
| 1366×768 | [Comparison](routine-mapping-ar-1366x768.jpg) | [Comparison](routine-mapping-en-1366x768.jpg) |
| 960×600 | [Comparison](routine-mapping-ar-960x600.jpg) | [Comparison](routine-mapping-en-960x600.jpg) |

| Finding | Verification |
|---|---|
| R5-B4 stage presentation | The modal presents one active stage. The header shows the stage name and seven-step progress. Back and Continue change the active stage and move focus to its heading. Only the body scrolls when the stage is taller than the viewport. |
| Save and close and Cancel operation | The footer groups Save and close and Cancel operation at inline start, with Back and Continue at inline end. Save and close uses the existing upload or mapping write when applicable and returns to the history list. Closing and reopening uses the server’s saved checkpoint. Cancelling an existing batch still requires permission and confirmation. |
| Uncropped evidence | All six production captures show the complete footer and progress indicator. The rendered checks also exercise modal dismissal, nested confirmation and focus return. |
| Panel width Home/End | Combined-tool keyboard tests focus the slider, send Home and End and assert 240 and 640. The calculator regression retains its existing visibility and geometry assertions. |

## Local verification

- 34 unit tests covering import behavior, mapping and templates.
- 70 Chromium regressions covering mapping, history, deep links, filters and the combined calculator. All 30 mapping cases were also rerun against the final bundle.
- 24 geometry cases with no skips, flakes or retries. Targeted axe scans found no serious or critical violations in the mapping dialog and validation panel in Arabic and English at 960×600.
- Four real-backend import tests covering submission, authorization refusals, approval and apply, and validation without changes to business data.
- Typecheck, production build, QA and documentation checks passed. Native Windows and manual screen-reader testing were outside this focused pass.

[Approved R5 design package](../../../../design-enhancement/revision-5/HASM-Revision-5.zip)
