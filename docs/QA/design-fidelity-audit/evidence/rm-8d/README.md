# RM-8d tab strip geometry gate

Owner authorization `OWNER-2026-12-07-RM8D-TABSTRIP-GATE`. Revision 4 R4-6/R4-F10 requires the active tab to stay in view when the strip shrinks, text grows or direction changes. The production Web bundle runs the commercial document editor with synthetic API responses. The existing two scenarios per locale and viewport retain the original width, focus, selection, draft, long-label and no-write assertions. The resize scenario now also enlarges the label text and uses the real language switch in each direction.

| Check | Result |
| --- | --- |
| Original geometry suite | 24/24 locally, 71.4 seconds wall time |
| Added tab-strip command | 12/12 locally, 28.2 seconds wall time including startup |
| Total local sequential estimate | 99.6 seconds for the two browser commands |
| Original hosted UI geometry job | 116 seconds on main `cf34ec89`, run [47917330271](https://github.com/salem2020s/hasm/actions/runs/47917330271) |
| Hosted geometry on reviewed head `480a9acf` | 195 seconds from Actions job start to completion, run [47920321377](https://github.com/salem2020s/hasm/actions/runs/47920321377) |
| Added hosted verification step | 24 seconds, of which the tab-strip command took 23.638 seconds |

The hosted jobs differ by 79 seconds in total wall time. The added step accounts for 24 seconds, with the remaining difference outside that step. The independent review reports 193 seconds under its timing convention. These measurements refer to the first reviewed head.

The added CI step keeps the original 24-case report and verifier unchanged. It writes its own JSON and requires all 12 exact cases to pass on their first execution. The protected integrity suite has 15 passing tests, including malformed execution report checks. This is Chromium Web evidence with synthetic data. Native Windows/Tauri remains open.
