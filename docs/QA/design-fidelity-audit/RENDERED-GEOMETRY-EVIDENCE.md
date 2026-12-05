# Rendered geometry evidence (agent B)

Scope: Web only, mocked backend. No native Windows or Tauri verification was performed or is claimed. Production = frontend build of `origin/main` `0f5c9bb5` (Chromium 1243 headless on Linux, deviceScaleFactor 1, fixed clock, reduced motion). Labels: FACT = measured with `getBoundingClientRect` in this run; INTERPRETATION = reasoning from facts.

## 1. Method

1. `git diff --stat 3dfb0f15 origin/main -- src/frontend/apps/web/src/app.css src/frontend/packages/ui/src/tokens.css src/frontend/apps/web/src/workspace` printed nothing (FACT): the files in scope are identical to `3dfb0f15`.
2. Scratch worktree of `origin/main` (outside the deliverable), `npm ci`, `npm run build` with `VITE_API_BASE_URL=http://127.0.0.1:9 VITE_E2E_WORKSPACE=1`, served with `vite preview` on 127.0.0.1:4173. The API is the in-memory `MockApi` of `src/frontend/e2e/mockApi.ts`, installed with `page.route`; login and company selection as in `e2e-qa/workspace.spec.ts`. Learning Mode was enabled through the mock preference (as the QA harness does). No repository file was edited.
3. For each locale (ar RTL, en LTR) and viewport (1920x1080, 1366x768, 960x600): journal entry (new entry, 2 blank lines) and chart of accounts, with (a) no tools, (b) calculator only (View menu), (c) calculator + Learning + Information panel. Measurements by script 1 below.
4. Reference: the Codex packages were unzipped into scratch directories (untrusted data, opened read-only from `file://`). Reference screens measured: the R3 lab (`revision-4/.../revision3/index.html`, the interactive reference that carries the side tool rail, the Float button and the "Side dock" option) driven through its own `prefs`/`toolsUpdate()` (equivalent to its View menu), and the R5 lab (`revision-5/Lab/index.html`, hybrid mode). The R4 `prototype/` is the production bundle with CSS refinements, not an independent reference, and was not measured. Script 2 below.
5. Images were opened with the image reader and inspected; descriptions are in section 6.

## 2. Key findings (FACT unless stated)

1. Content width. At 1920 the production `.content` is 1152 px (the 72rem cap), i.e. 68.6% of the 1680 px main column with no tools, 528 px of it unused beside the content (264 px each side, centred). With the Information panel open it is 85.1% of the 1354 px column. The R3 reference uses the whole main column: 1738 px (1698 px table, 20 px inset) with no tools, 1418 px with the side rail. At 1366 and 960 the cap does not bind (100%).
2. Calculator placement. Production always places the calculator in the bottom region, spanning the full main width (1680 px at 1920, 1126 at 1366, 720 at 960; 904 when the compact navigation frees the nav column), 200 px tall, with the keypad box (768 wide, 215 to 231 tall) starting at about x+12 and left-aligned in LTR (right-aligned in RTL) and the rest empty. R3 defaults to a side tool rail of 320 px (calculator 303 px wide, 377 px tall) at the inline end; its bottom dock is an option (`Side dock` toggle), 200 px tall as well.
3. The production calculator box is taller than its region: its bottom edge is at y 1155 (en) / 1171 (ar) at 1920, 843 / 859 at 1366 and 675 / 691 at 960, against viewport heights of 1080, 768 and 600. The two lowest keypad rows and the Copy button are cut by the viewport; the region must be scrolled inside (see images).
4. Journal lines visible with the calculator open: at 960x600, 0 of 2 lines are visible above the sticky footer (calculator only and combined, ar and en); at 1366x768 and 1920x1080, 2 of 2. With no tools all 2 are visible at every size. At 960x600 the Lines card is hidden behind the Save bar (images `sbs-journal-*-960x600-*.png`).
5. Field widths (production): date 168, branch 256, description 638 at 1920 (612 at 1366, 294 at 960 with no tools); at 1920 they do not change when tools open (same 1152 px content), at 1366 they shrink to 144/192/374 in the combined state. R3 uses three equal fields (545 each at 1920 with no tools, 439 with the rail, 258 at 1366 with rail, 166 at 960 with rail). INTERPRETATION: the production size roles (S/M/Fluid) are a deliberate, defensible difference and are not themselves a geometry defect; the unused space is outside the content column.
6. Table body height: the journal lines table is capped at `min(65vh, 40rem)` (640, 499.2, 390 px at the three sizes), well above its 133 px with two lines, so the cap is not binding in this data set. The chart of accounts table has no max-height at all in this build (wrapper without `sticky-head`, computed `max-height: none`); its top is at y 502 to 598 across the 1920 and 1366 states and y 672 to 720 at 960x600 (viewport height 600): at 960x600 the first table row is below the fold in every state (needs page scroll), because the intro, two hint cards and filters stack above it. R3 chart of accounts: header row at about y 144 to 313, 10 rows visible at 1920 and 1366, 7 at 960.
7. Horizontal scroll: none in any production or reference state (`scrollWidth <= innerWidth`).
8. INTERPRETATION: the data are consistent with RC-1, RC-2 and RC-4 of `ROOT-CAUSE-ANALYSIS.md`. At 1920 the reference default (side rail, fluid column) differs measurably from production (31.4% of the main column unused with no tools, calculator bottom-docked at full width). At 960x600 production loses the lines grid whenever the calculator is open. R3 itself is not better in every respect at 960x600: its journal (tall line cards) shows 1 of 3 rows even with no tools, so that size is tight in the reference too (not like-for-like, see section 5).

## 3. Production measurements (Web, mocked API)

### P1. Production workspace usage (journal and accounts, content width)

| locale | viewport | tools | nav px (mode) | .app-main w | .workspace-main w | .content w | content % of available | unused px beside content | tool region |
|---|---|---|---|---|---|---|---|---|---|
| ar | 1920x1080 | none | 240 (full) | 1680 | (no regions) | 1152 | 68.6% of 1680 | 528 | - |
| ar | 1920x1080 | calc | 240 (full) | 1680 | 1680 | 1152 | 68.6% of 1680 | 528 | bottom 0,880 1680x200 |
| ar | 1920x1080 | combined | 240 (full) | 1680 | 1354 | 1152 | 85.1% of 1354 | 202 | secondary 0,69 320x441; bottom 0,880 1680x200 |
| ar | 1366x768 | none | 240 (full) | 1126 | (no regions) | 1126 | 100.0% of 1126 | 0 | - |
| ar | 1366x768 | calc | 240 (full) | 1126 | 1126 | 1126 | 100.0% of 1126 | 0 | bottom 0,568 1126x200 |
| ar | 1366x768 | combined | 240 (full) | 1126 | 800 | 800 | 100.0% of 800 | 0 | secondary 0,69 320x441; bottom 0,568 1126x200 |
| ar | 960x600 | none | 240 (full) | 720 | (no regions) | 720 | 100.0% of 720 | 0 | - |
| ar | 960x600 | calc | 240 (full) | 720 | 720 | 720 | 100.0% of 720 | 0 | bottom 0,400 720x200 |
| ar | 960x600 | combined | 56 (compact) | 904 | 578 | 578 | 100.0% of 578 | 0 | secondary 0,69 320x394; bottom 0,400 904x200 |
| en | 1920x1080 | none | 240 (full) | 1680 | (no regions) | 1152 | 68.6% of 1680 | 528 | - |
| en | 1920x1080 | calc | 240 (full) | 1680 | 1680 | 1152 | 68.6% of 1680 | 528 | bottom 240,880 1680x200 |
| en | 1920x1080 | combined | 240 (full) | 1680 | 1354 | 1152 | 85.1% of 1354 | 202 | secondary 1600,69 320x421; bottom 240,880 1680x200 |
| en | 1366x768 | none | 240 (full) | 1126 | (no regions) | 1126 | 100.0% of 1126 | 0 | - |
| en | 1366x768 | calc | 240 (full) | 1126 | 1126 | 1126 | 100.0% of 1126 | 0 | bottom 240,568 1126x200 |
| en | 1366x768 | combined | 240 (full) | 1126 | 800 | 800 | 100.0% of 800 | 0 | secondary 1046,69 320x421; bottom 240,568 1126x200 |
| en | 960x600 | none | 240 (full) | 720 | (no regions) | 720 | 100.0% of 720 | 0 | - |
| en | 960x600 | calc | 240 (full) | 720 | 720 | 720 | 100.0% of 720 | 0 | bottom 240,400 720x200 |
| en | 960x600 | combined | 56 (compact) | 904 | 578 | 578 | 100.0% of 578 | 0 | secondary 640,69 320x394; bottom 56,400 904x200 |

(accounts rows have identical content/region numbers to journal rows at the same locale, viewport and tools, except .workspace-main of the secondary region height.)

### P2. Production calculator region (journal)

| locale | viewport | tools | bottom region x,y w x h | region w vs viewport | calculator box x,y w x h | calc bottom edge vs viewport h | visible journal lines above sticky footer (of 2) | Save bar y,h (in viewport) |
|---|---|---|---|---|---|---|---|---|
| ar | 1920x1080 | calc | 0,880 1680x200 | 1680 of 1920 | 900,940 768x231 | 1171 vs 1080 | 2 | 610,55 (True) |
| ar | 1920x1080 | combined | 0,880 1680x200 | 1680 of 1920 | 900,940 768x231 | 1171 vs 1080 | 2 | 610,55 (True) |
| ar | 1366x768 | calc | 0,568 1126x200 | 1126 of 1366 | 346,628 768x231 | 859 vs 768 | 2 | 507,55 (True) |
| ar | 1366x768 | combined | 0,568 1126x200 | 1126 of 1366 | 346,628 768x231 | 859 vs 768 | 2 | 507,55 (True) |
| ar | 960x600 | calc | 0,400 720x200 | 720 of 960 | 12,460 696x231 | 691 vs 600 | 0 | 339,55 (True) |
| ar | 960x600 | combined | 0,400 904x200 | 904 of 960 | 124,460 768x231 | 691 vs 600 | 0 | 339,55 (True) |
| en | 1920x1080 | calc | 240,880 1680x200 | 1680 of 1920 | 252,940 768x215 | 1155 vs 1080 | 2 | 595,55 (True) |
| en | 1920x1080 | combined | 240,880 1680x200 | 1680 of 1920 | 252,940 768x215 | 1155 vs 1080 | 2 | 595,55 (True) |
| en | 1366x768 | calc | 240,568 1126x200 | 1126 of 1366 | 252,628 768x215 | 843 vs 768 | 2 | 507,55 (True) |
| en | 1366x768 | combined | 240,568 1126x200 | 1126 of 1366 | 252,628 768x215 | 843 vs 768 | 2 | 507,55 (True) |
| en | 960x600 | calc | 240,400 720x200 | 720 of 960 | 252,460 696x215 | 675 vs 600 | 0 | 339,55 (True) |
| en | 960x600 | combined | 56,400 904x200 | 904 of 960 | 68,460 768x215 | 675 vs 600 | 0 | 339,55 (True) |

### P3. Production journal editor and field widths

| locale | viewport | tools | date | branch | description | amount input w | lines card/table x,y w x h | table max-height (CSS) | lines fully visible above footer (before any scroll) |
|---|---|---|---|---|---|---|---|---|---|
| ar | 1920x1080 | none | 168 | 256 | 638 | 142 | 297,375 1086x133 | 640px | 2 of 2 |
| ar | 1920x1080 | calc | 168 | 256 | 638 | 142 | 297,375 1086x133 | 640px | 2 of 2 |
| ar | 1920x1080 | combined | 168 | 256 | 638 | 142 | 460,375 1086x133 | 640px | 2 of 2 |
| ar | 1366x768 | none | 168 | 256 | 612 | 138 | 33,375 1060x133 | 499.2px | 2 of 2 |
| ar | 1366x768 | calc | 168 | 256 | 612 | 138 | 33,375 1060x133 | 499.2px | 2 of 2 |
| ar | 1366x768 | combined | 144 | 192 | 374 | 120 | 359,375 734x133 | 499.2px | 2 of 2 |
| ar | 960x600 | none | 144 | 192 | 294 | 120 | 33,375 654x133 | 390px | 2 of 2 |
| ar | 960x600 | calc | 144 | 192 | 294 | 120 | 33,375 654x133 | 390px | 0 of 2 |
| ar | 960x600 | combined | 144 | 192 | 512 | 120 | 359,444 512x133 | 390px | 0 of 2 |
| en | 1920x1080 | none | 168 | 256 | 638 | 120 | 537,366 1086x130 | 640px | 2 of 2 |
| en | 1920x1080 | calc | 168 | 256 | 638 | 120 | 537,366 1086x130 | 640px | 2 of 2 |
| en | 1920x1080 | combined | 168 | 256 | 638 | 120 | 374,366 1086x130 | 640px | 2 of 2 |
| en | 1366x768 | none | 168 | 256 | 612 | 120 | 273,366 1060x130 | 499.2px | 2 of 2 |
| en | 1366x768 | calc | 168 | 256 | 612 | 120 | 273,366 1060x130 | 499.2px | 2 of 2 |
| en | 1366x768 | combined | 144 | 192 | 374 | 120 | 273,366 734x130 | 499.2px | 2 of 2 |
| en | 960x600 | none | 144 | 192 | 294 | 120 | 273,366 654x130 | 390px | 2 of 2 |
| en | 960x600 | calc | 144 | 192 | 294 | 120 | 273,366 654x130 | 390px | 0 of 2 |
| en | 960x600 | combined | 144 | 192 | 512 | 120 | 89,483 512x130 | 390px | 0 of 2 |

### P4. Production chart of accounts (list/table screen)

| locale | viewport | tools | table wrap x,y w x h | first table row visible above footer? (table top y vs footer top) | document scroll height |
|---|---|---|---|---|---|
| ar | 1920x1080 | none | 297,502 1086x127 | table top 502 vs limit 1080: yes | 1080 |
| ar | 1920x1080 | calc | 297,502 1086x127 | table top 502 vs limit 874: yes | 1080 |
| ar | 1920x1080 | combined | 460,502 1086x127 | table top 502 vs limit 874: yes | 1080 |
| ar | 1366x768 | none | 33,502 1060x127 | table top 502 vs limit 768: yes | 862 |
| ar | 1366x768 | calc | 33,502 1060x127 | table top 502 vs limit 562: NO (below the fold / under the dock) | 1068 |
| ar | 1366x768 | combined | 359,574 734x127 | table top 574 vs limit 562: NO (below the fold / under the dock) | 1140 |
| ar | 960x600 | none | 33,672 654x127 | table top 672 vs limit 600: NO (below the fold / under the dock) | 1054 |
| ar | 960x600 | calc | 33,672 654x127 | table top 672 vs limit 394: NO (below the fold / under the dock) | 1260 |
| ar | 960x600 | combined | 359,720 512x127 | table top 720 vs limit 394: NO (below the fold / under the dock) | 1307 |
| en | 1920x1080 | none | 537,509 1086x125 | table top 509 vs limit 1080: yes | 1080 |
| en | 1920x1080 | calc | 537,509 1086x125 | table top 509 vs limit 874: yes | 1080 |
| en | 1920x1080 | combined | 374,509 1086x125 | table top 509 vs limit 874: yes | 1080 |
| en | 1366x768 | none | 273,509 1060x125 | table top 509 vs limit 768: yes | 861 |
| en | 1366x768 | calc | 273,509 1060x125 | table top 509 vs limit 562: NO (below the fold / under the dock) | 1067 |
| en | 1366x768 | combined | 273,598 734x125 | table top 598 vs limit 562: NO (below the fold / under the dock) | 1175 |
| en | 960x600 | none | 273,673 654x125 | table top 673 vs limit 600: NO (below the fold / under the dock) | 1044 |
| en | 960x600 | calc | 273,673 654x125 | table top 673 vs limit 394: NO (below the fold / under the dock) | 1250 |
| en | 960x600 | combined | 89,719 512x125 | table top 719 vs limit 394: NO (below the fold / under the dock) | 1317 |


## 4. Reference measurements (Codex)

### R1. Reference R3 lab geometry (side tool rail, default placement)

| locale | viewport | screen | tools | nav w | main (#primary) x,y w x h | rail x,y w x h | calculator x,y w x h | first 3 inputs w | amount w | rows fully visible / rows |
|---|---|---|---|---|---|---|---|---|---|---|
| ar | 1920x1080 | journal | none | 182 | 0,52 1738x1028 | - | - | 545,545,545 | 384,213,213 | 3/3 |
| ar | 1920x1080 | journal | calc | 182 | 320,52 1418x1028 | 0,52 320x1028 | 8,150 303x377 | 439,439,439 | 307,169,169 | 3/3 |
| ar | 1920x1080 | journal | combined | 182 | 320,52 1418x1028 | 0,52 320x1028 | 8,284 303x377 | 439,439,439 | 307,169,169 | 3/3 |
| ar | 1920x1080 | accounts | none | 182 | 0,52 1738x1028 | - | - | 825,825,67 |  | 10/10 |
| ar | 1920x1080 | accounts | calc | 182 | 320,52 1418x1028 | 0,52 320x1028 | 8,150 303x377 | 665,665,67 |  | 10/10 |
| ar | 1920x1080 | accounts | combined | 182 | 320,52 1418x1028 | 0,52 320x1028 | 8,284 303x377 | 665,665,67 |  | 10/10 |
| ar | 1366x768 | journal | none | 182 | 0,52 1184x716 | - | - | 361,361,361 | 269,146,146 | 3/3 |
| ar | 1366x768 | journal | calc | 182 | 320,52 864x716 | 0,52 320x716 | 8,150 303x377 | 258,258,258 | 157,150,150 | 3/3 |
| ar | 1366x768 | journal | combined | 182 | 320,52 864x716 | 0,52 320x716 | 8,284 303x377 | 258,258,258 | 157,150,150 | 3/3 |
| ar | 1366x768 | accounts | none | 182 | 0,52 1184x716 | - | - | 548,548,67 |  | 10/10 |
| ar | 1366x768 | accounts | calc | 182 | 320,52 864x716 | 0,52 320x716 | 8,150 303x377 | 394,394,67 |  | 10/10 |
| ar | 1366x768 | accounts | combined | 182 | 320,52 864x716 | 0,52 320x716 | 8,284 303x377 | 394,394,67 |  | 10/10 |
| ar | 960x600 | journal | none | 182 | 0,52 778x548 | - | - | 231,231,231 | 236,236,236 | 1/3 |
| ar | 960x600 | journal | calc | 56 | 320,52 584x548 | 0,52 320x548 | 8,150 303x377 | 166,166,166 | 171,171,171 | 1/3 |
| ar | 960x600 | journal | combined | 56 | 320,52 584x548 | 0,52 320x548 | 8,284 303x377 | 166,166,166 | 171,171,171 | 1/3 |
| ar | 960x600 | accounts | none | 182 | 0,52 778x548 | - | - | 353,353,67 |  | 7/10 |
| ar | 960x600 | accounts | calc | 56 | 320,52 584x548 | 0,52 320x548 | 8,150 303x377 | 256,256,67 |  | 7/10 |
| ar | 960x600 | accounts | combined | 56 | 320,52 584x548 | 0,52 320x548 | 8,284 303x377 | 256,256,67 |  | 7/10 |
| en | 1920x1080 | journal | none | 182 | 182,52 1738x1028 | - | - | 545,545,545 | 346,213,213 | 3/3 |
| en | 1920x1080 | journal | calc | 182 | 182,52 1418x1028 | 1600,52 320x1028 | 1609,150 303x377 | 439,439,439 | 276,169,169 | 3/3 |
| en | 1920x1080 | journal | combined | 182 | 182,52 1418x1028 | 1600,52 320x1028 | 1609,284 303x377 | 439,439,439 | 276,169,169 | 3/3 |
| en | 1920x1080 | accounts | none | 182 | 182,52 1738x1028 | - | - | 825,825,67 |  | 10/10 |
| en | 1920x1080 | accounts | calc | 182 | 182,52 1418x1028 | 1600,52 320x1028 | 1609,150 303x377 | 665,665,67 |  | 10/10 |
| en | 1920x1080 | accounts | combined | 182 | 182,52 1418x1028 | 1600,52 320x1028 | 1609,284 303x377 | 665,665,67 |  | 10/10 |
| en | 1366x768 | journal | none | 182 | 182,52 1184x716 | - | - | 361,361,361 | 240,146,146 | 3/3 |
| en | 1366x768 | journal | calc | 182 | 182,52 864x716 | 1046,52 320x716 | 1055,150 303x377 | 258,258,258 | 144,150,150 | 3/3 |
| en | 1366x768 | journal | combined | 182 | 182,52 864x716 | 1046,52 320x716 | 1055,284 303x377 | 258,258,258 | 144,150,150 | 3/3 |
| en | 1366x768 | accounts | none | 182 | 182,52 1184x716 | - | - | 548,548,67 |  | 10/10 |
| en | 1366x768 | accounts | calc | 182 | 182,52 864x716 | 1046,52 320x716 | 1055,150 303x377 | 394,394,67 |  | 10/10 |
| en | 1366x768 | accounts | combined | 182 | 182,52 864x716 | 1046,52 320x716 | 1055,284 303x377 | 394,394,67 |  | 10/10 |
| en | 960x600 | journal | none | 182 | 182,52 778x548 | - | - | 231,231,231 | 236,236,236 | 1/3 |
| en | 960x600 | journal | calc | 56 | 56,52 584x548 | 640,52 320x548 | 649,150 303x377 | 166,166,166 | 171,171,171 | 1/3 |
| en | 960x600 | journal | combined | 56 | 56,52 584x548 | 640,52 320x548 | 649,284 303x377 | 166,166,166 | 171,171,171 | 1/3 |
| en | 960x600 | accounts | none | 182 | 182,52 778x548 | - | - | 353,353,67 |  | 7/10 |
| en | 960x600 | accounts | calc | 56 | 56,52 584x548 | 640,52 320x548 | 649,150 303x377 | 256,256,67 |  | 7/10 |
| en | 960x600 | accounts | combined | 56 | 56,52 584x548 | 640,52 320x548 | 649,284 303x377 | 256,256,67 |  | 7/10 |

### R2. Reference R3 lab, bottom-dock OPTION (journal, combined)

| locale | viewport | main w x h | bottom dock x,y w x h | calc box w x h | journal rows fully visible |
|---|---|---|---|---|---|
| ar | 1920x1080 | 1418x828 | 0,880 1738x200 | 760x243 | 3/3 |
| ar | 1366x768 | 864x516 | 0,568 1184x200 | 760x243 | 1/3 |
| ar | 960x600 | 584x348 | 0,400 904x200 | 760x243 | 0/3 |
| en | 1920x1080 | 1418x828 | 182,880 1738x200 | 760x243 | 3/3 |
| en | 1366x768 | 864x516 | 182,568 1184x200 | 760x243 | 1/3 |
| en | 960x600 | 584x348 | 56,400 904x200 | 760x243 | 0/3 |

### R3. Reference R5 lab (hybrid), simplified lab

| locale | viewport | screen | tools | business column (#work) x,y w x h | calculator x,y w x h |
|---|---|---|---|---|---|
| ar | 1920x1080 | journal | none | 205,138 1561x482 | - |
| ar | 1920x1080 | journal | calc | 205,138 1561x482 | 10,148 195x249 |
| ar | 1920x1080 | journal | combined | 205,138 1561x558 | 10,436 195x249 |
| ar | 1366x768 | journal | none | 205,138 1007x482 | - |
| ar | 1366x768 | journal | calc | 205,138 1007x482 | 10,148 195x249 |
| ar | 1366x768 | journal | combined | 205,138 1007x558 | 10,436 195x249 |
| ar | 960x600 | journal | none | 170,118 662x482 | - |
| ar | 960x600 | journal | calc | 170,118 662x482 | 10,128 160x199 |
| ar | 960x600 | journal | combined | 170,118 662x482 | 10,384 160x199 |
| en | 1920x1080 | journal | none | 154,138 1561x482 | - |
| en | 1920x1080 | journal | calc | 154,138 1561x482 | 1715,148 195x249 |
| en | 1920x1080 | journal | combined | 154,138 1561x598 | 1715,477 195x249 |
| en | 1366x768 | journal | none | 154,138 1007x482 | - |
| en | 1366x768 | journal | calc | 154,138 1007x482 | 1161,148 195x249 |
| en | 1366x768 | journal | combined | 154,138 1007x598 | 1161,477 195x249 |
| en | 960x600 | journal | none | 128,118 662x482 | - |
| en | 960x600 | journal | calc | 128,118 662x482 | 790,128 160x199 |
| en | 960x600 | journal | combined | 128,118 662x531 | 790,443 160x199 |


## 5. Uncertainties and limits

1. Web only, Chromium on Linux with DejaVu and Unifont as the only fonts that match `fc-list :lang=ar`; Arabic glyph shapes and text metrics differ from Segoe UI on Windows, so field heights and text wrapping can differ; widths are layout-driven and mostly unaffected. No Tauri/WebView2 measurement.
2. The reference labs are lighter than production (R3 journal lines are cards with fixed sample data: 3 lines; R5 lab is simplified with one business column of 1561/1007/662). Row counts and field widths are therefore not like-for-like; calculator placement and column width are. R5 field widths are not compared (its journal is a single text area).
3. The R3 lab was driven by setting its `prefs` and calling `toolsUpdate()`; this is the code behind its View menu but is not a click-through of the menu. The R3 rail is `overflow:auto`, so its calculator at 960x600 (bottom edge 661) also needs scrolling in the combined state.
4. "Available width" is `.workspace-main` when tool regions are active and `.app-main` otherwise (the frame is not mounted without regions); the percent is content width divided by that value, not by the viewport. Nav is 240 px full or 56 px compact.
5. Production data are two blank journal lines and a two-row chart (the mock). Real data with many rows will make tables taller; the chart-of-accounts table has no cap, the journal cap is 40rem or 65vh.
6. The sticky-footer limit for "lines visible" is the footer top; the visible count is a first-paint measure at scroll 0 with no further user scrolling.
7. R3 reference screenshots are one rendering by this agent, not the Codex PNGs; Codex's own evidence images (`revision-4/evidence`, `revision-5/Evidence`) were not re-measured. The R5 `lab-results.json` figures (businessWidth 1561/1007/662) match this run.

## 6. Images inspected (in `evidence/`)

All side-by-side images: left = Codex R3 lab, right = production, same viewport and locale, label strip on top; 1920 images scaled 0.5, 960 images at 1.0.

| file | what is seen |
|---|---|
| `sbs-journal-en-1920x1080-combined.png` | Reference: journal editor fills the column beside the nav, a 320 px right rail holds Assistance panel and a compact calculator, entry lines show three filled sample rows, Save visible. Production: centred 1152 px editor, Information panel on the right, wide empty bands on both sides of the editor, and a full-width bottom region whose calculator keypad sits at the left and is cut at the screen bottom; the lower half of the screen is calculator chrome and white space. |
| `sbs-journal-ar-1920x1080-calc.png` | Same in RTL: reference rail at the left (inline end) with the calculator; production calculator sits at the right of a full-width bottom band (keypad box at the right), editor centred, large gaps either side. |
| `sbs-journal-en-1920x1080-calc.png`, `sbs-journal-ar-1920x1080-combined.png` | Same pattern as the images above. |
| `sbs-journal-en-960x600-calc.png` | Reference: nav collapsed to icons, journal editor in 584 px beside a 320 px rail with the calculator, document details and entry lines visible. Production: the bottom dock occupies the lower third; of the editor only the header, Entry details and the top of the Lines card show, the Lines card is covered by the sticky Save bar, and the calculator keypad is cut at row 1-2-3. |
| `sbs-journal-ar-960x600-combined.png` | Reference: right rail (RTL, left side) with assistance panel and calculator, editor 584 px. Production: compact nav, side panel with Information tab and the calculator bottom band; the editor shows only Entry details, no lines, Save bar over the Lines card. |
| `sbs-journal-*-960x600-calc.png` (ar) | Same as en. |
| `sbs-accounts-en-1920x1080-combined.png` | Reference: chart of accounts table 10 rows beside the rail, full width. Production: centred 1152 px column with two hint cards, filters, only two account rows, the Information panel and the bottom calculator region. |
| `sbs-accounts-ar-960x600-combined.png` | RTL chart at 960x600 with all tools (production shows header and filters; the table starts below the fold). |
| `prod-journal-en-960x600-calc.png`, `prod-journal-ar-960x600-combined.png`, `prod-journal-en-1920x1080-calc.png`, `prod-journal-ar-1920x1080-combined.png` | Full-resolution production captures used for the composites. |

Raw data: `evidence/production-measurements.jsonl`, `evidence/reference-measurements.json`.

## 7. Scripts (verbatim; run outside the repository)

Script 1, `e2e-scratch/measure.spec.ts` in a scratch worktree of main (Playwright test, imports `MockApi` and `makeDeterministic` from the repository, unmodified):

```ts
import { expect, test, type Page } from "@playwright/test";
import { writeFileSync, mkdirSync, appendFileSync } from "node:fs";
import { catalog } from "../apps/web/src/messages";
import { MockApi, PASSWORD } from "../e2e/mockApi";
import { makeDeterministic } from "../e2e-qa/capture";

const OUT = "/tmp/claude-0/shots";
const COMPANY = { ar: "شركة الأمل", en: "Amal Co" } as const;
const VPS = [[1920, 1080], [1366, 768], [960, 600]] as const;

const MEASURE = () => {
  const r = (el: Element | null) => { if (!el) return null; const b = el.getBoundingClientRect(); return { x: Math.round(b.x), y: Math.round(b.y), w: Math.round(b.width), h: Math.round(b.height) }; };
  const q = (s: string) => document.querySelector(s);
  const vw = window.innerWidth, vh = window.innerHeight;
  const content = r(q(".app-main .content")), main = r(q(".app-main")), wsMain = r(q(".workspace-main"));
  const calc = q("[data-testid=calculator]"), bottom = q("[data-testid=workspace-bottom]"), footer = q("[data-testid=workspace-footer]");
  const calcWin = q("[data-testid=calc-float]");
  const sec = q("[data-testid=workspace-secondary]") ?? q("#workspace-secondary");
  const nav = q(".app-sidebar");
  const f = (id: string) => r(document.getElementById(id));
  const footerTop = footer ? footer.getBoundingClientRect().top : vh;
  const actions = q(".jrn-actions");
  const rows = Array.from(document.querySelectorAll("[data-testid=jrn-lines] tbody tr"));
  const vis = (lim: number) => rows.filter((e) => { const b = e.getBoundingClientRect(); return b.top >= 0 && b.bottom <= lim; }).length;
  const wrap = q(".table-wrap.sticky-head") ?? q(".table-wrap");
  const cs = wrap ? getComputedStyle(wrap) : null;
  return {
    vw, vh, nav: r(nav), appMain: main, wsMain, content, secondary: r(sec), bottom: r(bottom), footer: r(footer), calc: r(calc), calcFloat: r(calcWin),
    navMode: q(".app-shell")?.getAttribute("data-nav-mode"), contentPctOfWsMain: content && wsMain ? +(100 * content.w / wsMain.w).toFixed(1) : null,
    contentPctOfViewport: content ? +(100 * content.w / vw).toFixed(1) : null,
    unusedPx: content && wsMain ? wsMain.w - content.w : null,
    fields: { date: f("jrn-date"), branch: f("jrn-branch"), desc: f("jrn-desc") },
    amountInputs: Array.from(document.querySelectorAll("[data-testid=jrn-lines] input[inputmode=decimal], [data-testid=jrn-lines] td.num input")).slice(0, 2).map((e) => r(e)),
    jrnRows: rows.length, rowsFullyAboveFooter: vis(footerTop), rowsFullyInViewport: vis(vh), actionsBar: r(actions), actionsInViewport: actions ? (() => { const b = actions.getBoundingClientRect(); return b.top >= 0 && b.bottom <= vh; })() : null,
    tableWrap: r(wrap), tableMaxHeight: cs?.maxHeight ?? null, tableRows: document.querySelectorAll("table tbody tr").length,
    docScrollH: document.documentElement.scrollHeight, hScroll: document.documentElement.scrollWidth > vw,
  };
};

async function enter(page: Page, locale: "ar" | "en") {
  const t = (k: string) => catalog[locale][k]!;
  const api = new MockApi("web");
  api.prefs.set("learningMode|", { value: true, revision: 1 });
  await makeDeterministic(page);
  await api.install(page);
  await page.goto("/");
  await page.locator("input[name=login]").waitFor();
  if (locale === "en") { await page.locator(".auth-lang button").click(); await expect(page.locator("html")).toHaveAttribute("lang", "en"); }
  await page.getByLabel(t("login.user")).fill("amal");
  await page.getByLabel(t("login.password")).fill(PASSWORD);
  await page.getByRole("button", { name: t("login.submit") }).click();
  await page.getByRole("button", { name: COMPANY[locale] }).click();
  await expect(page.getByTestId("company-name")).toContainText(COMPANY[locale]);
}
async function snap(page: Page, name: string) {
  await page.evaluate(() => document.fonts.ready.then(() => true));
  await page.waitForTimeout(400);
  await page.evaluate(() => { const a = document.activeElement; if (a instanceof HTMLElement && a !== document.body) a.blur(); });
  await page.screenshot({ path: `${OUT}/${name}.png` });
}
for (const locale of ["ar", "en"] as const) for (const [w, h] of VPS) {
  test(`measure ${locale} ${w}x${h}`, async ({ page }) => {
    test.setTimeout(120_000);
    await page.setViewportSize({ width: w, height: h });
    const t = (k: string) => catalog[locale][k]!;
    await enter(page, locale);
    const toggle = async (id: string) => { await page.getByTestId("view-menu-button").click(); await page.getByTestId(`view-menu-${id}`).click(); await page.waitForTimeout(300); };
    const rec = async (screen: string, state: string) => {
      const m = await page.evaluate(MEASURE);
      appendFileSync(`${OUT}/measurements.jsonl`, JSON.stringify({ locale, vp: `${w}x${h}`, screen, state, ...m }) + "\n");
      await snap(page, `prod-${screen}-${locale}-${w}x${h}-${state}`);
    };
    for (const screen of ["journal", "accounts"] as const) {
      await page.evaluate((s) => { window.location.hash = s === "journal" ? "#/accounting/journal" : "#/company/accounts"; }, screen);
      if (screen === "journal") { await page.getByRole("button", { name: t("jrn.new") }).click(); await expect(page.getByTestId("jrn-lines")).toBeVisible(); }
      else { await expect(page.getByRole("heading", { name: t("accounts.title"), level: 1 })).toBeVisible(); await expect(page.locator("table tbody tr").first()).toBeVisible(); }
      await rec(screen, "none");
      await toggle("calculator"); await expect(page.getByTestId("calculator")).toBeVisible();
      await rec(screen, "calc");
      await toggle("learning"); await toggle("info");
      await rec(screen, "combined");
      // reset: close all three
      for (const id of ["info", "learning", "calculator"]) await toggle(id);
    }
  });
}

```

Config `pw.config.ts` (browser path adapted to the preinstalled Chromium):

```ts
import { defineConfig, devices } from "@playwright/test";
const { defaultBrowserType: _d, ...chrome } = devices["Desktop Chrome"]!;
export default defineConfig({ testDir: ".", testMatch: "measure.spec.ts", workers: 1, reporter: [["list"]], captureGitInfo: { commit: false, diff: false },
  use: { baseURL: "http://127.0.0.1:4173", ...chrome, channel: "chromium", launchOptions: { executablePath: "/opt/pw-browsers/chromium-1243/chrome-linux64/chrome" }, contextOptions: { reducedMotion: "reduce" }, locale: "en-US", timezoneId: "UTC", colorScheme: "light", deviceScaleFactor: 1 },
  webServer: { command: "npm run preview -w @hasm/web -- --host 127.0.0.1 --port 4173 --strictPort", url: "http://127.0.0.1:4173", reuseExistingServer: true } });

```

Run: `npx playwright test -c e2e-scratch/pw.config.ts` (after the production build above).

Script 2, `refmeasure.js` (node, plain Playwright; reference zips unzipped to `/tmp/claude-0/ref4`, `/tmp/claude-0/ref5`):

```js
// Reference geometry: Codex R3 lab (revision-4/revision3) and R5 lab (revision-5/Lab). Untrusted data: opened read-only from file://, scratch dir.
const { chromium } = require('/tmp/claude-0/wtMain/src/frontend/node_modules/playwright-core');
const fs = require('fs');
const OUT = '/tmp/claude-0/shots';
const VPS = [[1920,1080],[1366,768],[960,600]];
const r = (e) => { if (!e) return null; const b = e.getBoundingClientRect(); return { x: Math.round(b.x), y: Math.round(b.y), w: Math.round(b.width), h: Math.round(b.height) }; };
const M3 = () => {
  const r = (e) => { if (!e) return null; const b = e.getBoundingClientRect(); return { x: Math.round(b.x), y: Math.round(b.y), w: Math.round(b.width), h: Math.round(b.height) }; };
  const q = (s) => document.querySelector(s);
  const inputs = [...document.querySelectorAll('#primary input:not([type=hidden]), #primary select')];
  const rows = [...document.querySelectorAll('#primary tbody tr')];
  const bd = q('#bottomDock'); const lim = bd && !bd.hidden ? bd.getBoundingClientRect().top : innerHeight;
  const rail = q('#rail'), calc = q('.calcbox');
  const wrap = q('#primary .table, #primary table')?.closest('div');
  return { vw: innerWidth, vh: innerHeight, nav: r(q('#navigation')), main: r(q('#primary')), rail: rail && !rail.hidden ? r(rail) : null, bottom: bd && !bd.hidden ? r(bd) : null, calc: calc ? r(calc) : null,
    firstInputs: inputs.slice(0, 3).map(r), amount: inputs.filter(e => e.tagName==='INPUT' && e.type==='text').slice(2,5).map(r),
    rows: rows.length, rowsFullyVisible: rows.filter(e => { const b = e.getBoundingClientRect(); return b.top >= 0 && b.bottom <= lim; }).length, firstRowTop: rows[0] ? Math.round(rows[0].getBoundingClientRect().top) : null, tableWrap: r(wrap), hScroll: document.documentElement.scrollWidth > innerWidth };
};
const M5 = () => {
  const r = (e) => { if (!e) return null; const b = e.getBoundingClientRect(); return { x: Math.round(b.x), y: Math.round(b.y), w: Math.round(b.width), h: Math.round(b.height) }; };
  const q = (s) => document.querySelector(s);
  const inputs = [...document.querySelectorAll('#work input:not([type=hidden]), #work select, #work textarea')];
  const rows = [...document.querySelectorAll('#work tbody tr')];
  return { vw: innerWidth, vh: innerHeight, nav: r(q('nav.side')), main: r(q('#work')), calc: r(q('.panel.calc')), panels: [...document.querySelectorAll('.panel')].map(e => [e.className, r(e)]),
    firstInputs: inputs.slice(0, 4).map(r), rows: rows.length, rowsFullyVisible: rows.filter(e => { const b = e.getBoundingClientRect(); return b.top >= 0 && b.bottom <= innerHeight; }).length, hScroll: document.documentElement.scrollWidth > innerWidth };
};
(async () => {
  const b = await chromium.launch({ executablePath: '/opt/pw-browsers/chromium-1243/chrome-linux64/chrome' });
  const res = [];
  for (const lang of ['ar','en']) for (const [w,h] of VPS) {
    // ---- R3 ----
    let p = await b.newPage({ viewport: { width: w, height: h }, deviceScaleFactor: 1, reducedMotion: 'reduce' });
    await p.goto('file:///tmp/claude-0/ref4/revision3/index.html'); await p.waitForTimeout(400);
    if (lang === 'ar') { await p.getByRole('button', { name: 'العربية' }).first().click(); await p.waitForTimeout(300); }
    for (const [screen, nav] of [['journal', lang==='ar'?'قيود اليومية':'Journal entries'], ['accounts', lang==='ar'?'دليل الحسابات':'Chart of accounts']]) {
      await p.getByRole('button', { name: nav }).first().click(); await p.waitForTimeout(250);
      for (const state of ['none','calc','combined']) {
        await p.evaluate((s) => { prefs.learn = s==='combined'; prefs.info = s==='combined'; prefs.calc = s!=='none'; prefs.bottom = false; prefs.float = false; toolsUpdate(); }, state);
        await p.waitForTimeout(300);
        const m = await p.evaluate(M3);
        res.push({ ref: 'R3', lang, vp: `${w}x${h}`, screen, state, ...m });
        await p.screenshot({ path: `${OUT}/ref3-${screen}-${lang}-${w}x${h}-${state}.png` });
      }
    }
    // R3 bottom-dock option (documented alternative), journal combined
    await p.getByRole('button', { name: lang==='ar'?'قيود اليومية':'Journal entries' }).first().click(); await p.waitForTimeout(250);
    await p.evaluate(() => { prefs.learn = true; prefs.info = true; prefs.calc = true; prefs.bottom = true; toolsUpdate(); }); await p.waitForTimeout(300);
    res.push({ ref: 'R3-bottomdock-option', lang, vp: `${w}x${h}`, screen: 'journal', state: 'combined', ...(await p.evaluate(M3)) });
    await p.screenshot({ path: `${OUT}/ref3-journal-${lang}-${w}x${h}-combined-bottomdock.png` });
    await p.close();
    // ---- R5 lab (hybrid mode) ----
    p = await b.newPage({ viewport: { width: w, height: h }, deviceScaleFactor: 1, reducedMotion: 'reduce' });
    await p.goto(`file:///tmp/claude-0/ref5/Lab/index.html?lang=${lang}&mode=hybrid`); await p.waitForTimeout(400);
    for (const screen of ['journal','accounts']) {
      await p.evaluate((s) => { document.querySelector(`[data-command=${s}]`)?.click(); }, screen); await p.waitForTimeout(250);
      for (const state of ['none','calc','combined']) {
        await p.evaluate((s) => { panels.calc = s!=='none'; panels.info = s==='combined'; panels.learn = s==='combined'; render(); }, state);
        await p.waitForTimeout(250);
        res.push({ ref: 'R5', lang, vp: `${w}x${h}`, screen, state, ...(await p.evaluate(M5)) });
        await p.screenshot({ path: `${OUT}/ref5-${screen}-${lang}-${w}x${h}-${state}.png` });
      }
    }
    await p.close();
  }
  fs.writeFileSync(`${OUT}/ref-measurements.json`, JSON.stringify(res));
  await b.close();
})();

```

Side-by-side images were composed with Pillow (`PIL`, resize with LANCZOS, 0.5 for 1920, 0.7 for 1366, 1.0 for 960).
