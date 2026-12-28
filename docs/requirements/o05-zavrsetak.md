# O05 completion plan for sole traders

<a id="plan-završetka-o05-za-obrte"></a>

**English** · [Hrvatski](o05-zavrsetak.hr.md)

This plan starts at `4b1f4d3`. O05.9–14 break down the remaining [bank work](../obrti.md#o05-statements-collections-and-refunds). The boxes here track implementation. Mark the main checklist only after verification.

<a id="što-već-radi"></a>

<a id="redoslijed-rada"></a>

## Baseline and dependencies

O05.1–5 cover [CLIF 1.0](clif.md), proposal review, [historical invoices and opening balances](o05-3-historical-import.md), Revolut PDF/CSV archives and eligible GBP collections against one invoice. Only invoices and opening balances transfer from CLIF. Other sections remain proposals. O05.7 compares payments with KPR and PO-SD versions in the [2026 close](../implementation-status.md#o057-reconciliation).

| Step | Depends on | Outcome |
| --- | --- | --- |
| O05.6 | O05.1–3 | Review irregular spreadsheets or PDFs |
| O05.9 | O05.4 | Repeatable statement format tests |
| O05.10 | O05.3–4, O05.9 | Find gaps, overlaps and balance differences |
| O05.11 | O05.10 | Distinguish payments, fees, conversions and transfers |
| O05.12 | O05.5, O05.11 | Pay several invoices without duplicate receipts |
| O05.13 | O05.12 | Separate documents and dates for credits, refunds and advances |
| O05.8 | O05.6 | Optional recognition with the same review |
| O05.14 | Previous manual steps | End-to-end verification with AI disabled |

<a id="zadaci-i-kriteriji-završetka"></a>

## Acceptance criteria

<a id="o056-priprema-nestandardnih-računa-uz-chatgpt"></a>

### O05.6 Prepare non-standard invoices with ChatGPT

- [x] Provide a copyable prompt, downloadable schema and example for manual use. CroLedger sends no files.
- [x] Preserve source, sheet and cells or page, number, date, customer, country, currency, lines and total. Treat embedded instructions as data. List missing required fields, flag `uncertainFields` and never invent values.
- [x] Check [expected CLIF output](clif.md#o056--preparing-an-invoice-with-chatgpt) from two spreadsheets and a PDF of one synthetic invoice. Detect replay and block ambiguous dates or bad totals. Review and saving a proposal leave invoices and KPR unchanged.

<a id="o059-provjera-formata-izvoda"></a>

### O05.9 Verify bank statement formats

- [x] Compare an anonymised CSV sample against the parser. Record header, delimiter, quotation, date, blank field, sign, currency and fee differences. Commit only a synthetic reproduction.
- [x] Import the same statement twice through the UI. The second import adds zero transactions. A changed amount under the same ID rejects the entire confirmation. Preserve equal payments with distinct IDs. Test PDF and CSV in both orders.
- [x] Record real-sample coverage, simulations and rejections per format. Check UTC to Zagreb date conversion at year-end.

[Sample](../obrti.md#format-sample) · [Results and limits](../implementation-status.md#o059-revolut-format-checks)

<a id="o0510-početna-stanja-i-povezivanje-izvoda"></a>

### O05.10 Opening balances and statement continuity

- [ ] Link bank, account and currency to O05.3 opening balances. Use statement periods and currencies for coverage. Mark unknown balances or periods as unverifiable. Transaction endpoints alone do not establish coverage.
- [ ] Show opening balance, unique activity, expected and actual closing balances and discrepancy. Flag gaps and partial overlaps. Combine unconfirmed, unmatched and disputed items.
- [ ] Separate bank parsers from shared verification. Add at least one documented format with fixtures and an independent identifier namespace. Preserve Revolut archive compatibility.
- [ ] Test a GBP 5,000 opening balance, adjacent statements, overlap, a missing period and a GBP 0.01 discrepancy. Matched totals must be independent of import order.

[Statement coverage](statement-coverage.md)

<a id="o0511-naknade-konverzije-vlastiti-prijenosi-i-tečajevi"></a>

### O05.11 Fees, conversions, own transfers and exchange rates

- [ ] Preserve gross, fee, net, currency and evidence. Support classification and pairing both sides of conversions and transfers. Show incomplete pairs. Verify rules and examples in official sources before posting new event types.
- [ ] Suggest HNB rates with source, effective date, quotation direction and a manual evidence option. Verify applicability and non-working-day rules before implementation. Freeze confirmed rates with receipts. Later retrieval must preserve prior postings.
- [ ] Compare GBP 4,000 with a GBP 1 fee against a genuine GBP 3,999 partial payment without fees. Net alone cannot establish open debt. Avoid duplicate receipts on GBP to EUR conversion and own transfers. Test an unavailable rate source.

[Classification and HNB evidence](bank-review.md). After #34 check TOPUP evidence and overlapping exports.

<a id="o0512-raspodjela-naplate-i-već-evidentirani-primici"></a>

### O05.12 Allocate receipts and match previously recorded payments

- [x] Support a single payment split across issued and historical invoices. Migrate unique links in Payments and StandaloneReceipts preserving receipt identity, reversals, evidence and saved calculations. Verify backup and restore first.
- [x] Offer confirmed matching to manual receipts. A date and amount match is only a suggestion. Prevent reuse and show residuals separately.
- [x] Atomically check balances, currency, date, confirmed rate, locks and replay. Allocations plus remainder must equal available funds without EUR rounding drift.
- [x] Test GBP 4,000 split into GBP 2,500 and 1,500, two payments on one invoice, manual collection, overpayment, repeated confirmation and reversal. Recheck KPR, open items, actual-income transition and PO-SD differences after each change.

[Payments](../../src/CroLedger.Infrastructure/Persistence.cs) · [StandaloneReceipts](../../src/CroLedger.Infrastructure/KprPersistence.cs) · [BankSplitTests](../../tests/CroLedger.IntegrationTests/BankSplitTests.cs) · [Browser scenario](../../src/croledger-web/e2e/first-invoice.cjs). Synthetic PO-SD amounts only. No filing.

<a id="o0513-odobrenja-povrati-i-predujmovi"></a>

### O05.13 Credit notes, refunds and advances

- [x] Document verified rules by regime, year and document type before posting. Align issuance with O04, VAT with O09 and future books with O07. Flag unresolved questions for manual review.
- [x] Link partial credits and credits on paid invoices to originals and actual refunds to outbound transactions. Separate document date, refund date and data corrections. Cap cumulative amounts.
- [x] Link advances to final invoices and show the outstanding amount. Check partial and following-year refunds, reimports and closed periods. Preserve archived originals.

[Document links](invoice-adjustments.md) · [Verification](../implementation-status.md#o0513--existing-document-links). Refund tax treatment requires manual review.

<a id="o058-opcionalna-ai-obrada-u-aplikaciji"></a>

### O05.8 Optional in-app AI processing

- [ ] Follow integration requirements. Let users choose the processing method, document and data to send. Show availability, cost and disconnection controls. Confirm Plus support separately for the selected integration.
- [ ] Review output through the O05.6 CLIF flow. AI cannot issue documents, post entries, change books or submit forms. Test denied consent, interruptions, invalid results, incorrect OIB and instructions embedded in documents.
- [ ] With AI off, manual imports and matching must work without external calls. Record simulated and live provider checks separately.

[Integration requirements](integrations.md)

<a id="o0514-završna-provjera-postojećeg-poslovanja"></a>

### O05.14 End-to-end verification for existing businesses

- [x] On an empty demo use both languages to transfer synthetic invoices and balances, load separate and combined multi-year statements, review proposals and confirm postings. Include a December invoice paid in January, unpaid invoice, third-party payer, GBP 1 difference, transfer, fee and refund.
- [x] Compare balances, open amounts and KPR against an independent table prepared beforehand. For 2026 compare PO-SD and receipt identities before and after reversal and equal-value replacement. Replay without new postings.
- [x] Verify regime changes, locked year, concurrent confirmation, missing evidence and restoration. Repeat KPI checks after O07 and record results there.
- [x] Run unit, PostgreSQL, EF model, Angular build and lint and browser checks. Update the feature book, checklist, results and changelog. Identify unverified external steps separately.

[Independent calculations](../release-0.10.md). December to January with a GBP 1 difference was checked in the UI and API. KPI remains in O07.

<a id="kada-označiti-završetak"></a>

## Completion

O05.14 can verify the banking workflow independently with AI disabled. Complete O05 only when all remaining main checklist items including O05.6 and O05.8 have been verified. Track real-data and ePorezna user acceptance under O03. This plan excludes filing, real account access and sending documents to external services.
