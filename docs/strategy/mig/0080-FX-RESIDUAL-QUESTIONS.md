# Company 0080 (FX rate sources): residual questions after D-646 (PROPOSAL; nothing authorized)

The draft `company-0080-fx-rate-sources.cjs.draft` is built from the owner answers FX-2 and FX-3 (D-646). FX-1, FX-4 and FX-5 need NO schema in 0080 (revaluation run, carrying-value history and settlement tables are slices (d) and (e), their own migrations, D-214 closed; translation is a report). The draft assumes the first (recommended) option of each question below; it is void if the owner chooses otherwise.

| # | Genuine question | Options | Draft assumes |
|---|---|---|---|
| FXQ-1 | Relationship to the existing exchange-rate table (0008: one rate per currency and valid-from, insert-only, used by postings; PHASE-3.18 F10 says R1 holds ONE rate per currency and date, Q-FX-2) | (a) sidecar: a confirmed sourced rate causes the application to write the 0008 row in the same transaction and the link `exchange_rate_id` records it (a closing and a spot rate on the same date then cannot both feed 0008: needs (a1) one 0008 row only for the kind the postings use, or (a2) a later change of 0008); (b) the sourced-rate table becomes the rate source for the new FX features only and 0008 stays the posting rate | (a), link nullable, no DB rule on it |
| FXQ-2 | Rate kinds | spot, closing, estimated (as PHASE-3.18 slice (c)); or add average (needed by FX-5 translation at "transaction or approximating average rate") | three kinds; adding one later is a CHECK change (a new migration) |
| FXQ-3 | Estimated rate (IAS 21.19A) content | free-text method note plus mandatory evidence reference (draft); or a structured method code list (needs accounting specialist, DP-22) | free text 1..2000 characters, evidence mandatory |
| FXQ-4 | Correction of a confirmed rate | supersede by a new proposed rate that, once independently confirmed, supersedes it (draft); or never correct (only a later effective date) | supersede (status 3 + superseded-by) |
| FXQ-5 | Classification granularity (FX-2) | per account (draft); additionally per document type and per party class (F7 (i)/(ii) are today code rules over registered document types) | per account only; document-type rules stay code |
| FXQ-6 | Who may confirm (permissions) | catalog-only codes `company.fx.rates.enter`, `company.fx.rates.confirm`, classification propose/approve, in NO preset until the owner authorizes (D-554 pattern); the database enforces only "decider is not the enterer" | as stated |

None of these needs an accounting-policy decision to START the code against ports; they fix bytes. DP-22 (rate evidence for a production source) stays open and keeps the tables EMPTY (no source, no rate, no classification is seeded).
