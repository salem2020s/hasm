# PR 393 review 2
- Head reviewed: f1a51dc05955898ce698dc61970e7d0de9dd47c9 (review 1 was 49091c96); base main 2622b5ed (plan PR 392 merged). Same reviewer session (Opus family); full diff, 2 new files.
- Checks: 28 filtered tests pass incl. TaxRecognitionMatrix and carrier inertness tests; independent oracle written from plan section 4 rows (not from the PR) over 98 pairs / 168 document results: 0 mismatches; no pair with two revenue carriers; invoice gets RECON exactly when the delivery gets THIS; no tax outcome resolves to a carrier; no protected files, no migration, no references outside the two files.
- M1 FIXED (direct mode ignores the paired line). M2 FIXED (neutral accounting_tax_carrier_unresolved for every tax trigger > 0; no invented rule). Delivery/separate (1,1) now pending per the merged plan. L1-L4 FIXED.
- N1 (Low): CarrierKind has no "carried by the other document" value; S4d-7 adds it. N2 (Low): AR/EN texts for the three new accounting_* carrier codes deferred to the wiring slice.
- Verdict: APPROVE. No Critical/High/Medium open. Not verified by reviewer: hosted CI exact head (lead gate).
