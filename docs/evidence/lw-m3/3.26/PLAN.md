# Phase 3.26 PLAN (print template backend; inert, no UI, no wiring)

Finding: schema 0075 has no draft/publish status: versions are immutable on insert, the template is active/inactive, a document is sealed to one version. Mapping: DRAFT = in-memory only (check/preview), PUBLISH = add next immutable version after validation, RETIRE = deactivate. No engine decision was found in DECISIONS (D-048 is a standing authorization), so a restricted JSON-node model is used instead of any third-party template engine (no package).

Tasks
1. `PrintTemplateRendering.cs`: limits, allow-listed `PrintDataDictionary`, vocabulary (tags, attributes), validator (depth, nodes, size, duplicate keys, placeholders), renderer (HTML encode / plain text, strip control and bidi override chars, output and repeat bounds).
2. `PrintTemplateLifecycle.cs`: permission codes (own class), principal seam, dictionary provider seam (default: none registered), port + adapter, publish/retire/reactivate/seal/reprint with hash re-verification, preview.
3. `PrintTemplateRenderingTests.cs`: valid rendering, escaping, hostile tags/attributes/placeholders/JSON, limits, recursion, lifecycle, reflection and source-scan guards.
4. Mutation check, whole-project run, commit.
