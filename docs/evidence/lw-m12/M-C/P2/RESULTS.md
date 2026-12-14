# M-C P2 RESULTS

Delivered: `lib/stage3/writes.js` (W1 journal chain, W2 stock chain with a second approving user, W4 party and item create+update, `runWriteSet`, `verifyEffects`), command `writes`, tests `stage3-writes.test.js`.
`node --test tools/loadtest/tests/stage3-writes.test.js` -> 5 tests, 5 passed (seen). Re-ran `stage3-foundation.test.js` after the stub change: see M-C RESULTS.
W3 (no commercial-document route in Hasm.Api) and W5 (inbox read-only, FR-NC-3) are reported `implemented:false` with reasons; W2 is reported skipped without approver credentials. Mutation: a lost update (server returns 200, stores nothing) is caught by read-back.
NOT VERIFIED: response shapes of partyGet/itemGet/stock create against the real server (the stub mirrors the harness registry, not the server); PUT bodies of party/item update (sent: code+displayName; full item fields) are validated only by the real backend.
