# O05.3 Historical import for trades

After CLIF 1.0 proposal review, transfer historical invoices and opening balances without issuing documents or posting receipts. Preserve the submitted evidence and distinguish prior settlements from effective KPR payments. Never contact an external service. Use synthetic fixtures only.

## Delivery checklist

- [x] O05.3.1 Preserve dated invoice snapshots, source identity and lines. Show read-only history alongside issued invoices.
- [ ] O05.3.2 Archive original PDF and Excel files by digest, support shared files and require reasons for missing evidence.
- [ ] O05.3.3 Record opening balances and evidenced prior settlements at cutover. Reuse open items for handover.
- [ ] O05.3.4 Preview and separately confirm numbering continuity by year and series. Never rewind.
- [ ] O05.3.5 Add administrator preview, explicit atomic apply and results in both languages.
- [ ] O05.3.6 Protect against stale data, conflicts, locked periods and retries. Retain reasoned reversal history and block dependent changes.

## Interface and verification

Extend /api/imports with batch transfer, documents, apply, result and reverse operations. Use a request ID, a current review digest and the installation lock. Preserve CLIF 1.0. Bank matching and reconstruction of actual KPR payments belong to O05.4–7.

Test December to January, GBP 4,000 less 3,999, unpaid November invoices, opening GBP 5,000, duplicate files, changed amounts, number 23-1-1 to 24-1-1, rollback, stale reviews and a single handover item. Check PostgreSQL migrations, API and browser. Update this checklist and the changelog after each verified local commit. Resume at the first unchecked step.
