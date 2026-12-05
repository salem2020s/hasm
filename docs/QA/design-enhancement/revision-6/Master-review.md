---
title: "HASM Revision 6"
subtitle: "Multilingual architecture, language packs and regional localization"
lang: en
---

**Owner review · 4 December 2026 · Europe/Vienna**  
**Production reference:** `b182de0c36535a21873b2f3488dcc7dba30aa54c`

## Recommendation

Extend the existing translation provider into a registry-backed resolver. Bundle English as the immutable fallback and continue to ship Arabic as a core supported language. Deliver German first as a release-versioned resource set with explicit scope and human review. Add centralized, signed and independently updated packs only if installations need separate translation release cycles. A third language requires a focused refactor of shared localization, preferences, output and packaging boundaries. Ordinary translated screens should continue to use stable keys and the existing localization hooks. Country-specific accounting remains a separate future workstream.

The production Web catalog is about 617 kB in a materialized two-language UTF-8 representation and 143 kB gzipped. On this evidence, storage savings alone are insufficient to justify separate release and trust infrastructure.

## Current state and reconciliation

| Surface | Evidence at pinned main | Assessment |
|---|---|---|
| Frontend | `packages/ui/src/i18n.tsx` contains `Locale = "ar" \| "en"`, hardwired direction and initial stored-value validation. `t` interpolates tokens and falls back to English then raw key. `tp` uses current-language CLDR categories, then the current implementation tests English for the same key before choosing other. `messages.ts` merges domain catalogs. `LanguageSwitcher.tsx` flips between two labels. | **Partially implemented.** Reuse the provider and plural API; make resolver and direction registry-derived. Compute plural category per fallback language. Production must substitute safe localizable copy when no valid message exists. |
| Source strings and terminology | Literal development labels in `App.tsx` and preview modules are source findings outside production routes. Timestamp components such as Security and MfaPolicy coerce locale to two options. Domain display data uses `nameAr/nameEn` in party and inventory views. Backend report definitions and adapter field definitions carry inline pairs. Catalog guards find duplicate keys. | **Partially implemented.** Externalize true product strings, distinguish domain names from messages, and join key declarations by context. Twelve Web source files matched the focused Arabic-comparison heuristic, including development previews and legitimate bilingual-name decisions. This is a lead list, independent of hardcoded-text count. |
| ASP.NET Core | Stable error codes and field names, frontend catalogs for presentation. `UserPreferenceRegistry` accepts only ar/en for `language`, `ConfigurationValidation.Languages` lists those two, with company settings including independent date/number/time choices. `TaxLocalization.cs` is separate from application language. | **Partially implemented.** Centralize accepted language metadata at this boundary. Preserve structured errors even for old clients. Production targeted tests found missing `invoice_link_after_accounting`; #502 supplies an ar/en fix. |
| Preferences | D-296/297/301 and `PreferenceSync.tsx`: authenticated per-user preference, one-time explicit device language import, then a readable company default, then provider default. Current Web bootstrap passes Arabic. Explicit switch wins in-flight. Company settings read requires permission; sign-out resets shell resolution. | **Already implemented** for ar/en. **New implementation required** for a safe effective company-language hint, distinct requested/effective state, inheritance across company switches, registry-compatible backend validation and old-client behavior. |
| Tauri | `src/desktop/src-tauri/tauri.conf.json` serves the shared Web bundle through WebView, bilingual native window caption, NSIS target, restricted connectivity. Native shell uses HTTPS API. | **Partially implemented.** Reuse Web UI engine. Native title/dialog/installer text needs separate handoff and validation on Windows. Do not expand CSP or network trust casually for updates. |
| Installation | Approved SRS §§2, 17.1 and Roadmap 4.5 cover standalone and server deployments, first admin/company, local or external PostgreSQL, certificates, health, offline licensing/update scope. Phase 4.5 early preview and Windows scripts cover selected service/preflight/recovery work. `Hasm.Admin postgres-preflight --lang` accepts en/ar; the app default in this build is a provider value. | **Partially implemented.** No production three-platform language step located in reviewed configuration and scripts. Extend the planned installer, including a terminal-accessible Linux route. No actual installer artifacts were measured. Preserve D-273 Trial/licensing and signed-update dependencies. |
| Report outputs | `ReportModel.cs` stores paired headings; PDF and XLSX renderers check Arabic explicitly; current UI export routes forward UI ar/en. Numeric exports have distinct invariant and exactness contracts. Cash movement reporting merged in #487/#495. | **Partially implemented.** Keep report definitions and add explicit output context. Regression-test selected headings, correct RTL, embedded glyph coverage and exact machine-readable values. Visual Report Designer and Document Designer are future integration points, not established editing capabilities at this SHA. |
| Learning, domain names and import | D-362/368/370/371 and Revision 3 distinguish four opt-in learning settings, scoped events and terminology. Lessons, tours and steps are structured content with bilingual copies. Imports use five adapters, deterministic mapping and permission/review layers; header aliases and data decoding have independent ingestion rules. | **Partially implemented.** Keep learning event/target IDs, permissions and preference state. Add reviewed content bundles. Existing Arabic/English import aliases and CSV encodings keep working regardless of UI language. German aliases are independently tested format mappings. |
| Revision 4/5 | D-380 and R4 tracker define field roles, tab behavior, sealed summaries, list toolbar and Locate. D-390 adopts Revision 5; D-393/398/399/401/410 and source show Compact Hybrid pieces, app menu bar, registry, File import and local command palette. `paletteSearch.ts` normalizes supported scripts and indexes authorized entries only. | **Already implemented** foundations. Integrate language selection at existing shell anchor and registry. Do not rebuild palette or tab implementation. German display names may expand; aliases and collation belong to localization. |

Reviewed the approved Revision 3 Final reference, UI design spec v1.0, Revision 4 package/tracker, Revision 5 adopted design and tracker, SRS, the 4.5 plan, VISUAL-LOCALIZATION-QA, NUMBER-FORMATTING-POLICY, release traceability and canonical decisions. The language model must preserve Arabic accounting conventions such as البيان and سطور القيد. Main already contains R4 form adoption slices through cash vouchers (#474), R5 palette (#486) and extended axe coverage (#492). Verify active slices before starting work.

| Active PR as assessed | Relevance |
|---|---|
| #502 · `704a6f1cf60044240557218d5195f877a3b6362a` | Adds missing error label in both catalogs; defer that correction to the active patch. |
| #501 · `8c5ecccf2ceb0e942691522df7ac243453474d5d` | Shared Combobox adoption; account/cost-center labels and keyboard parity remain relevant. |
| #500 · `f965e7dc7f67cedad7cfd91cab61501e3fd1e86a` | Inbound goods receipt. Include new error codes and captions in release key inventory. |
| #488 · `68c33cd9293448a434447983c2e43a93bf46333d` | Attachments backend. No language-pack installation or parser approval claimed. |
| #476 · `2fffa9ad3fb8af358f84a383ff4fd00a64075063` | Import list adapter filter. Extend tested wording/adapter label contract after landing. |
| #475 · `bf03602e77df1e5d3a82009bb493675f81d1f909` | Revision 4 tab guard. Preserve stable tab identities across locale switches. |

## Architecture alternatives and sizes

| Approach | Benefits | Costs and decision |
|---|---|---|
| Eager bundled catalogs | Simple offline startup; application and resources version together. | More initial bytes and application releases for changes. Preserve core fallback in bundle. |
| App-versioned lazy resources | Split resource delivery by language and optional namespaces; core fallback always available and offline media can carry every selected resource. | Needs cache/failure handling and atomic resolution. **Recommended first**, with a unified engine and release manifest. |
| Independently signed packs | Offline admin import, central fleet updates and translation patch cadence without application release. | Publisher trust, rollback, API authorization, storage and operational/support costs. Add only with approved operational need and security design. Compose with app-versioned lazy resources using same catalog format. |

Measured from evaluated TypeScript Web catalog data serialized as minified UTF-8 JSON. This is the size of the materialized catalog on disk, not a byte attribution in a production JS build or installer. Gzip uses level 9 and Brotli uses default quality 11.

| Resource | Entries | Installed JSON bytes | Gzip bytes | Brotli bytes |
|---|---:|---:|---:|---:|
| Production Arabic | 4,460 | 343,617 | 75,416 | 59,714 |
| Production English | 4,460 | 273,418 | 67,270 | 55,116 |
| Production Arabic + English | 8,920 | 617,048 | 142,552 | 108,903 |
| Representative German lab sample | 139 | 4,962 | 2,274 | 2,038 |

Fonts, renderer and installer code, package envelope, server catalogs and help media excluded. The German sample is unaudited coverage of representative workflows, not an estimate of a full German pack. For release, record package file size, compressed payload, extracted resource size, transport response and disk delta by target. Healthy server caching should avoid clients fetching unopened locale catalogs. Unselecting optional de can save only its measured installation delta; keep ar supported and locally available at release unless owner changes policy.

![Server activation and client consumption](Architecture.png){width=95%}

## Registry, resource model and resolution

Use a typed manifest-owned registry shared by generated TypeScript and C# contracts. Stable language IDs use canonical BCP 47 tags. Registry schema includes native label, localized display key, text direction, supported presentation locales, translation version, compatible app/key schema range, installed generation/state, source and digest, coverage by namespace and review status, eligible fallback list, required/core marker, and explicitly released surfaces. Store stable IDs in preferences. Publish a catalog snapshot as a typed data-only map. Distinguish fallback for an unavailable preferred language from fallback for one missing key.

| ID | Native label | Direction | Example regions | Proposed installation policy |
|---|---|---|---|---|
| en | English | LTR | en-GB, en-US | Bundled, required, non-removable. Full critical coverage. |
| ar | العربية | RTL | ar-JO plus reviewed variants | Core, bundled and supported. No removal in initial policy. |
| de | Deutsch | LTR | de-AT, de-DE | Optional catalog enabled when its released scope and reviews pass. |
| Future | Registry-provided | Explicit | Individually approved | Add manifest, translations, font/shaping and QA coverage. |

Resource boundaries: bootstrap/installer, shared shell, business modules, error and field codes, report/document labels/templates and structured assistance. Namespaced keys are stable regardless of wording. Keep registry and loader in the same engine as the current `t`/`tp` hooks. Bundle English bootstrap with the client and local installation media, and install ar locally as planned. Resolve requested compatible pack, parent language when applicable, then mandatory English. For plurals, ask `Intl.PluralRules` for the *pack being consulted*, then its other category, then try the next pack. Validate exact placeholder signatures and safe interpolation types; mixed direction needs isolation at its render boundary. For required accounting/validation/issuance namespaces, fail activation when required keys are missing. For optional fallback, expose an ordinary localized notice and mark fallback spans with correct lang/dir. Avoid raw keys in production. Installer recovery copy must work even when central resources are unavailable.

Retain the D-301 one-time legacy key migration and schema/prefs revisions. After resolving a transition, atomically publish a single locale context with document lang and dir and complete effective resources. Preserve component identity. Derive visual menu labels from keys without remounting controllers. Keep a stable focus token and selection range, restore it if still eligible, or use the nearest labeled region when direction/reflow moves nodes. Abort stale switch requests and preserve the old usable presentation until the new snapshot verifies. Invariance tests should see zero transactions and stable draft, workspace/tab, filters, selections, tools, learning settings, company and fiscal context.

### Preference precedence

1. Installer display language selects signed wizard/bootstrap resources only.
2. Installation-wide enabled list defines eligibility. Installer seeds a separate initial app default. Standalone and server use the same validated profile.
3. Before sign-in resolve explicit legacy device preference if applicable under D-301, then initial application default, then English. During sign-in load authorized current company and per-user settings.
4. An explicit eligible user language wins. Inherit from permitted company default when absent or the user explicitly selects inherit, then installation default, then fallback. Preserve unavailable explicit requests, show requested/effective reason, and automatically offer recovery when availability returns. Never write fallback as a user selection. Company changes alter only inherited resolution. Existing user or admin authorization remains authoritative.
5. Output selection comes from an explicit render request, then authorized output preference/template and company output policy, then available fallback for permitted ordinary previews. Show effective language at generation. Require explicit user confirmation or block if an issued document cannot use its mandated output language. An issued snapshot is determined by its original stored policy.

Use the existing Revision 5 shell language affordance to open a multilingual picker showing native names and current selection. Register an authorized navigation command and aliases through the existing registry. Reserve browser shortcuts unless separately verified. A distinct menu item provides access without memorizing a shortcut.

## Installer flow and deployment

One language step after installer bootstrap and before company setup. Select model, set Installer display language, choose Application languages and Initial application default. Show native names, required/core/optional status and known compressed/installed size by platform and version, with “size unavailable” until measured. English is selected and locked. Initially ship Arabic as core. If user deselects the selected optional default, require choosing an eligible replacement before continuation. Preserve explicit preferences on upgrades. Keyboard tab sequence, group descriptions, visible focus, selected/default state and validation announcements are mandatory. Never recolor or restyle outside shared tokens.

- **Windows Standalone:** Ship local resources on installation media. Local services validate and atomically activate allowed packs; the WebView discovers them over the trusted loopback service.
- **Windows Server:** Deployment admin imports or selects media packs on the HASM host; remote Web and Tauri clients use the same server registry. Preserve service identity and certificate boundaries.
- **Linux Server:** Use a keyboard-accessible terminal or setup wizard with a documented unattended profile. CLI may support separate installer language, enabled language IDs, and initial default via validated config. Service paths owned by dedicated identity. Machine-readable result stays culture-invariant.
- **Offline media and upgrades:** Bundle required known-good resources and optionally supplied signed packs. Make no contact with cloud services mandatory. On upgrade compare compatibility, stage compatible generations and keep the previous state until activation succeeds. Keep native/setup startup independent of remote application pack reachability.

## Management and trust

The proposed system-level language capability is distinct from company setting permissions. Authorized operators can list, upload local file, preview and install, update and stage removal. Show publisher identity and verification verdict, package/version compatibility, release notes, translation coverage, source, effective generation and blockers. Apply the server’s existing identity, anti-CSRF and authorization model. Expose a read-only public/bootstrap subset as policy permits, and require authentication for full administration. Do not return company/user dependency lists across tenancy. Use aggregated blocker counts with role-scoped details.

A pack is untrusted until server validation. The manifest signs or cryptographically binds package language/schema/compatibility, approved namespace/key sets, resource digests and sizes. Verify via an owner-approved trust root with rotation, expiry and revocation policy available offline. Candidate design uses a signed canonical manifest and digest allow-list; exact format and verifier follow Phase 4.4 security review. Verify before exposing any runtime content. Reject unexpected files, path aliases, symlinks, duplicate entries or keys, format/type/placeholder mismatches, unsafe bidirectional overrides, unsupported compression, excess lengths, expanded sizes and resource counts. Do not permit scripts, plugins, arbitrary markup, active templates or external fetches. Display structured text through normal rendering and escape templates. Keep translations unable to change roles, accounting/validation rules, ACLs or application routing.

Stage in a restricted same-volume store. Stream bounded content, verify hashes and signature, parse and validate to a separate immutable generation. Test read/compile; switch current pointer with a compare-and-swap revision after audit and preconditions, then clean only unreferenced generations. Startup validates current and last-known-good generation. On failure retain current or recover to verified prior version; log bounded stable codes without filenames, identifying data or resource content. Audit actor, action, version, publisher/digest and outcome, with a controlled support export. Prevent downgrades except authorized compatibility/rollback procedure.

Block removal of mandatory en and preserve initially core ar. Reject optional removal when any company default, user explicit preference, pinned active session or report profile requires the pack. Show the dependency types and remediation allowed by the caller's authority. Allow explicit reassignments through their normal preference workflows; do not silently rewrite preferences. Use one scope-consistent dependency check and reservation against new references. Mark old issued generations retained where evidence policy requires. Optional pack withdrawal can prevent new selections while preserving readable archive evidence. The lab simulates these controls and does not run cryptography.

## Server and client lifecycle

Client fetches an available manifest from the configured HASM server over existing HTTPS, validates supported schema/range, resolves desired generation and fetches immutable resources by digest. Candidate contracts are read-only manifest plus authenticated administration and staged activation. Cache by server identity, app ABI/schema, locale, namespace and digest. Use ETags and versioned URLs for immutable public translation assets. Keep session, company and preference data outside this cache. Shared resources contain no tenant-specific values or entitlement assertions.

On first connection use bundled fallback until selected pack is ready. For stale cache/offline, accept only a verified generation compatible with this app and present its active version. Discard partial staging on interruption; resume only verified ranged transfer if supported. Validate length/digest after complete retrieval and switch one snapshot. On update notification refresh on a safe boundary or explicit switch and avoid overwriting a user's in-flight language selection. If app schema newer/older than pack, choose a verified compatible staged version or bundled resources, then explain the effective fallback. For revoked material prevent new activation and retire as allowed by retention policy. No package cache grants rights to import data, post transactions or work financially offline.

## Language, formatting and jurisdiction

| Layer | Applies to | Boundary |
|---|---|---|
| A · Language | UI copy, labels, diagnostics, help, localized templates | Language choice changes only presentation and lookup. Keep user-entered names and identifiers. |
| B · Regional preferences | Dates/time, allowed grouping and separators, localized sorting/search, currency placement | Use a separate presentation locale and timezone override where authorized. de-AT/de-DE share German resources while allowing reviewed calendar/text/punctuation patterns. Keep exact decimal data types and explicit approved rounding/precision. |
| C · Jurisdiction | Tax, statutory statements, frameworks, e-invoicing, chart templates, audit exports | Future versioned jurisdiction modules with legal entity, effective dates, signed policies and test fixtures. Owner, accounting, tax and legal approval required. No inference from UI language or region. |

Preserve D-340/D-352 and NUMBER-FORMATTING-POLICY. Apply locale separators and grouping after exact scale/render policy. Do not coerce stored precision, FX, currency or sign via JavaScript numeric conversion. Use exact decimal-string adapters and tests with leading zeros, negative/positive values, right-to-left labels, long ungrouped quantities and high-precision rates. UI dates require timezone and date-only distinction. Reports retain the stored or independently requested locale context. Machine-readable CSV/XLSX and ingestion contracts keep their existing exact representability, safety and delimiters until separately migrated. German terms are concept translations and make no Austrian or German statutory compliance claim.

## Reports and historical documents

Introduce one explicit render context carrying requested/effective language, direction, regional locale, timezone/date rules, output/template ID and immutable version, language resource version, font plan and number-format policy version. Reports and financial statements can select an output language independent of UI. Printed invoices and commercial documents need approved per-template language settings. Future Report and Document Designers should reference stable field and heading keys and allow reviewed per-language text variants. Third-party metadata or user content is rendered as authored. Draft, preview, export and issued output have distinct policies.

Keep original document identity, financial values, currency and references. Layout needs localized width budgets, repeatable page headers, safe long German labels and Arabic shaping and bidi. Validate font license, coverage and PDF embedding, browser printing and accessibility. Language templates must be declarative and isolated from report queries and security. Operational CSV and XLSX preserve numeric and identifiers contracts and implement locale-dependent labels only when format permits.

For legally significant issued artifacts, retain original issued bytes and hash in approved audited storage. Record document revision, actual render context, template/translation generation, relevant font and renderer provenance. Authorized downloads return the issued artifact and never silently re-render. If law or policy permits a translated copy, create a separately labeled derivative with audit and explicit version. Define retention, restore and missing-resource policies with qualified reviewers. Legal archival requirements are pending approval.

## Translation governance and quality

Own a global key manifest with namespace, stable key, English source text, semantic usage, originating screen, approved placeholders, plural requirements, description, screenshots, width/focus constraints, translator/reviewer status and revision. Separate volatile domain data from localization. Tag release statuses draft, translated, terminology-reviewed, accessibility-reviewed and approved. Version the key contract separately from translations and compatibility ranges. Stable keys or reviewed aliases survive deployment skew. Reserve intentional dynamic families and track deprecated keys with replacement and expiry. Emit a per-module, per-language completeness denominator and separate hard requirements for bootstrap, safety, validation and issuance.

Automate exact placeholder names/types and plural category checks, duplicate and undeclared keys before object merging, fallback tests, message length budgets and hardcoded text heuristics with reviewed exemptions for proper names, identifiers and business content. Compare locale inventories, validate structured learner assets and resolver grammars, and verify native/script fonts. Generate a pseudo-locale with expansion, bidi pressure and sentinel accents, preserving placeholders. Exercise focused flows before adding German. Normalization may assist search, and canonical code identity must remain exact. Apply this to Revision 5 menu labels, preference entry and authorized aliases, plus Revision 4 tabs and Locate targets. There is no runtime translation service or AI dependency.

The glossary workbook includes 47 concept terms with usage notes and unresolved legal/editorial nuances. German translations are prototype copy pending professional bilingual review, including Geschäftsjahr, Summen- und Saldenliste, Stornobuchung, Wareneinsatz, context-dependent Eröffnungssaldo and any statutory labels. Approved Arabic accounting terms remain authoritative for scope. Use HASM/حسم identity and neutral import terminology.

## Prioritized implementation workstreams

![Workstream dependencies](Dependencies.png){width=95%}

| Priority | Workstream and classification | Deliverables and gate |
|---|---|---|
| P0 | A · Localization engine and shared foundations — **Partially implemented** | Reuse current provider, t/tp and key-based controllers. Document legacy two-locale paths. Add optional resources and per-language plural resolution after owner approval. Do not duplicate #502 or R4/5. |
| P0 | B · Registry and resource architecture — **New implementation required** | Canonical manifest, generated contracts, immutable catalog generations, capability negotiation. Migrate the current company setting's varchar(2) and ar/en check only under explicit schema authorization. Preserve defaults and old-client eligibility. Verify user language validator and backup/restore paths. |
| P1 | C · Installer — **Partially implemented** | Reuse early preview and Phase 4.5 design. Stage the language profile after bootstrap and before company setup. Separate setup UI, enabled resources and initial default. Use real package sizes when artifacts exist. |
| P2 | D · Administrative Language Management — **Requires owner decision** | Confirm support need for independent signed packs and security ownership. Enable registry list/help and metadata first; implement authorized activation, update, removal and recovery after trust review. |
| P1 | E · German and terminology — **New implementation required** | Review workbook, German catalog, native language label, optional pack scope, de-AT/de-DE, and actual translated release coverage. Key-preserving review for accounting, inventory and learning. |
| P2 | F · Reports/document localization — **Partially implemented** | Independent output option first for permitted reports. Versioned templates and immutable issued copies later under approved evidence policy. Future designer integration after its own prerequisites. |
| P0 | G · QA and release — **Requires release acceptance testing** | Add pseudolocale, tri-language route/key/format parity, pack trust tests and target parity. Include human validation with product, accounting and accessibility specialists. |
| P3 | H · Country-specific accounting — **Deferred** | Separate jurisdiction policy and owner/legal/tax/accounting approval. No dependency from A–G to H. |

### Measurable acceptance and regressions

1. **Catalog contract.** Required English and critical released-surface keys are 100% present. Placeholders and types match, no duplicate key or invalid ICU/plural forms, every structured production refusal is translated or documented as a reviewed internal-only code. Pseudo-locale and new RTL fixtures find unlocalized product strings and truncation.
2. **Preference/state.** Exercise explicit/implicit preferences, a newer company default, old clients, timed-out/superseded fetch, cached and incompatible pack, inheritance on company switch and after sign-out, two users in one company, locale switching while form input remains in progress. Maintain zero financial writes, stable filter/tab/fiscal context, and correct focus and selection. Fallback must preserve the requested setting.
3. **Storage/trust.** Alter bytes, manifests, versions, duplicate keys, publisher approval and size. Prove failed installs and interruptions leave last-known-good state. Exercise removal dependencies concurrently, revocation offline and downgrade/rollback recovery. Retain prior referenced versions and logs. Verify exact deployment size on all three supported models and offline boot with mandatory resources.
4. **RTL/LTR and accessibility.** At 1920 × 1080, 1366 × 768 and 960 × 600, test menu and overflow, long German labels, toolbars, workspace and form tabs, fields, dialogs, tables, installer and import and output views. With all workspace tools open, require no document-wide horizontal overflow at these baseline widths, readable focus and labels, keyboard reachable actions, navigable in-region scroll when needed, and no arithmetic/layout changes from fmt. Run baseline browser and 200% zoom plus NVDA/Tauri release checks; visual inspection and automated scans are distinct.
5. **Output.** Switch output language without changing UI or stored values. Compare title, numeric precision, currency/date, glyphs, bidi and exact embedded data. Export old issued bytes after pack update and confirm same hash. Exercise support for extended scripts, field name expansion, authorized template fetch and correct evidence behavior.
6. **Financial invariants.** Changing language or de-AT/de-DE does not select Austrian/German jurisdiction or tax settings and must not change sealed amounts, posting, rounding, input parse rules or report meaning. No national compliance claim before independent professional approval.

### Owner decisions

- Approve German release scope and qualified translation reviewers. Confirm de-AT/de-DE presentation variants and when incomplete modules become selectable.
- Confirm English as immutable fallback, Arabic as core, fallback visibility rules, and whether to ship optional lazy resources before independent packs.
- Choose whether deployment needs signed administratively managed independent updates, trust owner, offline trust distribution, revocation policy, removal dependencies and delegated permissions.
- Approve preference compatibility and additive schema steps, early safe company-language hint, inheritance semantics, and installer media and unattended contracts.
- Approve output policy, issued copy retention and evidence, PDF font and template choices, independent reporting preferences and localized copy policy.
- Keep country accounting features out of language rollout. Decide their jurisdiction scope, statutory responsibilities and acceptance separately.

### Claude Code handoff

Proceed only after owner authorizes production work. Reconcile current main and active PRs at the start of each slice. Start A/B with read-only registry and resolver semantics, no widening of accounting or auth tests. Pilot E on a bounded set of German screens against the existing engine. Develop C, D and F against the same manifest and gate schema/update work by the owning release policies. Coordinate R5 menu search/placement and R4 tab/layout owners without replacing their primitives. Carry G from the first slice. Model H as optional, separate and policy-reviewed. Use the workbook and invariant matrix as review inputs.

## Prototype and source verification

| Layer | Result |
|---|---|
| Production source test, isolated clean main | UI targeted command: 68 passed in two files. Web targeted localization/keys, errors, preferences and command suite: 106 passed, 2 failed in six files. Both failures identify `invoice_link_after_accounting`; see targeted log and #502. The two suites used repository Vitest with installed dependencies, without modifying production files. |
| Prototype | Nine Chromium journeys across all locale and viewport combinations, each including combined navigation, calculator, information and learning states. 108 axe A/AA scans with zero violations detected. Journeys checked preserved memo, active form tab, filter and focus, cross-language palette, installer models/selection, fallback, scoped removal, package failures, independent report language and migration states. |
| Representative manual evidence | Archived PNGs show every combined journal state and narrow installer, settings, report, import/migration and pack-error screens. Browser checks exercised document-wide overflow and keyboard interaction. A viewport capture may omit content available by vertical scrolling. |
| Release evidence remaining | Real signed installer media, native Windows/Tauri, production backend resource activation/authorization, previous-version upgrade, full German language review, accounting and tax acceptance. No native screen reader, physical installer, real pack security, live document rendering or finance operations executed. |

The browser lab is isolated, synthetic, in-memory and contains no server writes. Its file input uses a filename placeholder and errors are fixture outcomes. Its regional formatting displays fixed synthetic values using Intl. Production must keep decimal exactness as specified above. The shell illustrates global menus, tabs and tools using shared tokens and HASM mark. Prototype report and archive captions are illustrations. Source, log and test snapshots are reproducible from Evidence.

### Representative narrow screens

![German journal with combined workspace tools](Evidence/journal-de-960x600.png){width=88%}

![Arabic RTL installer language selection](Evidence/installer-ar-960x600.png){width=88%}

![German language administration](Evidence/languages-de-960x600.png){width=88%}

The combined journal used 93 px for header and menu at all measured sizes. Its main column measured 1,538 px at 1920 × 1080, 984 px at 1366 × 768 and 654 px at 960 × 600 in each language. The narrow language management table combines compatibility with the version cell to reduce wrapping. Browser-owned file-input captions depend on the installed browser locale. Native installer and WebView localization remain open.
