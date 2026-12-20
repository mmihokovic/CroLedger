# O05.3 Historical import for trades

After CLIF 1.0 proposal review, transfer historical invoices and opening balances without issuing documents or posting receipts. Preserve the submitted evidence and distinguish prior settlements from effective KPR payments. Never contact an external service. Use synthetic fixtures only.

## Delivery checklist

- [x] O05.3.1 Preserve dated invoice snapshots, source identity and lines. Show read-only history alongside issued invoices.
- [x] O05.3.2 Archive original PDF and Excel files by digest, support shared files and require reasons for missing evidence.
- [x] O05.3.3 Record opening balances and evidenced prior settlements at cutover. Reuse open items for handover.
- [x] O05.3.4 Preview and separately confirm numbering continuity by year and series. Never rewind.
- [x] O05.3.5 Add administrator preview, explicit atomic apply and results in both languages.
- [x] O05.3.6 Protect against stale data, conflicts, locked periods and retries. Retain reasoned reversal history and block dependent changes.

## Interface and verification

Extend /api/imports with batch transfer, documents, apply, result and reverse operations. Use a request ID, a current review digest and the installation lock. Preserve CLIF 1.0. Bank matching and reconstruction of actual KPR payments belong to O05.4–7.

Test December to January, GBP 4,000 less 3,999, unpaid November invoices, opening GBP 5,000, duplicate files, changed amounts, number 23-1-1 to 24-1-1, rollback, stale reviews and a single handover item. Check PostgreSQL migrations, API and browser. Update this checklist and the changelog after each verified local commit. Resume at the first unchecked step.

## Operational contract

- Administrator access is limited to the active trade. GET /api/imports/{id}/transfer reconstructs accepted rows by proposal identity, position and fingerprint. Only invoices and openingBalances transfer. The browser shows EUR, GBP and USD invoices and uses their original currency for settlement. Other sections remain proposals.
- POST /api/imports/{id}/documents accepts a file and selected identities. PDF, XLS and XLSX are stored as untrusted bytes up to 1,000,000 bytes per file. Type checks are basic signature checks. GET /api/imports/documents/{id}?batch={batchId} verifies the SHA-256 before download. This does not parse the document or verify its contents.
- POST /api/imports/{id}/apply requires an ID, current source digest, cutover, explicit confirmation and one adjustment per accepted row. Each adjustment carries the identity, missing reason and dated prior settlements. The request snapshot retains the evidence. Only dates before cutover are historical. The open cutover year owns the new entries. Prior years, KPR, PO-SD and bank transactions remain unchanged. Separate batches are required for different opening dates.
- Numbering uses the active series in the current Zagreb year. The optional suffix and separate confirmation select an observed sequence. Native numbers retain their existing year prefix. External continuations accept a positive numeric counter and two hyphen-separated suffix components before the first local issue. Counters do not infer missing documents or establish legal compliance. Check the internal act and applicable obligations under [Article 9](https://narodne-novine.nn.hr/clanci/sluzbeni/2025_06_89_1233.html) before opting in. The domestic UBL and F1 workflows remain separate.
- GET /api/imports/{id}/result returns dated applications and reversals. POST /api/imports/{id}/reverse requires its own request ID, application ID, confirmation and reason. A reversal preserves the archive and excludes the application from active queries. Reviewed handovers, linked movements and consumed reservations block reversal. Reapplying needs a fresh review. GET /api/imports/invoices?page=1 lists active historical invoices with optional search.
- Back up PostgreSQL before applying the HistoricalImports migration. Downgrade refuses to discard evidence or applications. Continue at O05.4 with synthetic multi-currency statement fixtures. O05.5–7 must reconcile subsequent payments, differences and KPR before treating imported balances as a full cash ledger.
