# CroLedger feature book

**UAT-022.** Start manual setup and check that the latest active period has **No end date** selected. Paste a draft with two open periods, confirm the suggested end only if consecutive, then verify both insurance bases and dates in Settings. Repeat with an explicit end date and a later change of regime.

**UAT-030.** In [Customers → Import customers](requirements/clif.md#customer-directory), paste a CLIF list with domestic and UK customers, fill a missing address, confirm selected rows and select a customer in a new invoice. Repeat by file and from a saved proposal. Verify the directory gains each customer once and the books remain unchanged.

**UAT-008.** [Upgrade an installation](../README.md#backups-and-upgrades) with the same database and state. Verify sign-in, existing records and language selection.

**UAT-018–020.** Use the same sections for manual setup, JSON review and subsequent editing. Test a GBP-only trade, missing values, multiple items, narrow screens and keyboard navigation. Review field guidance and prior activity separately. Navigation must preserve edits without recording payments or advancing numbering.

<a id="knjiga-značajki-croledgera"></a>

**English** · [Hrvatski](feature-book.hr.md)

[Roadmap](roadmap.md) · [Verification](implementation-status.md) · [Sole trader checklist](obrti.md) · [Glossary](glossary.md)

Use these workflows to understand what a feature does and how to check it. Examples use synthetic records. Follow the linked acceptance checks for scope and external limitations.

<a id="uat-001--prva-prijava"></a>

[Setup and prior activity](requirements/setup-import.md#setup-sections-and-prior-activity) explains the four paths, statement coverage and separate confirmation steps.

## UAT-001 · First sign-in

Explain the one-time setup code and administrator password separately. A 13-character password should show one character missing. With a code, 14 characters enable submission. Keep the existing policy.

<a id="uat-002--postavljanje-obrta"></a>

## UAT-002 · Set up a trade

An administrator on an empty installation starts on the dashboard. Save the business before the tax profile. Returning after the first save opens step two. Review the periods before confirming. The guide disappears after saving the profile. Resume between saved steps only. Do not retain unfinished forms in the browser. Hide the guide in demo, for companies and for non-administrators.

**UAT-009 and UAT-011–017.** Choose manual setup or [CroLedgerSetup 1.0](requirements/setup-import.md). Copy the instructions and blank template to ChatGPT, answer its questions, check the summary and paste the final JSON. Follow highlighted fields to missing values and expand sources when needed. Add one row per activity or location. For an open period select **Još traje** (ongoing). End the previous period before changing regimes.

Open the [bank account editor](requirements/setup-import.md) in Settings. Add or deactivate accounts, select a default per currency and override it for a customer. Verify beneficiary, bank and due date on the draft. Import historical invoices separately with CLIF.

<a id="uat-003--dohvat-po-oib-u"></a>

## UAT-003 · Registry lookup

Check the [registry workflow](requirements/registry-lookup.md) for setup, customers and supplier documents. Compare the proposal before applying it. Changing the OIB clears the proposal. Test manual entry, duplicates and multiple trades per owner. **UAT-005** validates the [owner OIB](requirements/registry-lookup.md) and searches local extracts and single-owner trade certificates during setup. Try the offline simulation with two trades and check the active selection, read-only deregistered record and missing postal code. With [direct lookup](requirements/registry-lookup.md#direct-owner-lookup) enabled, verify explicit trade selection, review and manual fallback. The portal must accept the request before live lookup can be confirmed.

<a id="uat-004--pregled-numeracije"></a>

## UAT-004 · Numbering preview

For cross-border invoices preview year, series, current counter and next number. Changing the series or starting number reserves nothing. Test changing 1 to 24, an existing counter, historical continuation, a collision and exhausted range.

To continue without importing, save the business and enter the last external number, for example `23-1-1`, for an unused series in Settings. Verify the year and `24-1-1` preview before separate confirmation. Refresh and verify persistence. Reject a second confirmation.

<a id="o011-prvi-račun-za-poslovnog-kupca-u-uk-u"></a>

## O01.1 First UK business invoice

1. Use a separate Local installation with its own database, state directory, backup and unique passwords. Practise with fictitious details in demo.
2. Confirm business name, address, OIB, flat-rate status, VAT registration and VAT ID separately. Check the customer's address, business identifier and receiving establishment.
3. For historical import attach originals and check the year, last number and series against the numbering policy. Otherwise review the continuation above.
4. Choose GBP, English and the intended payment route. Verify the recipient and bank details independently.
5. Check place of supply, treatment and note against the [verified case](implementation-status.md#o011-first-uk-invoice). Review service date, lines, totals and due date.
6. Compare the proposed number and payment route in the draft PDF. Reload on a change warning. Preview does not reserve a number.
7. Save the issued PDF with its final number and reference and retain a backup. Verify collection separately before recording it.

<a id="upute-za-uplatu-na-revolut-gbp"></a>

## Revolut GBP payment instructions

Use the details shown by [Revolut Business](https://help.revolut.com/business/help/receiving-payments/with-a-bank-transfer/transferring-money-into-my-account/) for the chosen currency and route. Retain leading zeros in the UK sort code and account number. For international GBP check IBAN, SWIFT/BIC and any intermediary. Include the invoice number as payment reference.

### Verification

Compare UK local GBP, international GBP and ordinary EUR PDFs. An exact bank reference suggests the invoice. Confirm an eligible match and reimport. Expect one non-cash KPR receipt. The demo covered these routes and PostgreSQL checks preserved issued PDFs after bank detail changes. The owner verifies real instructions. [Details](requirements/tax.md#gbp-payment-instructions)

<a id="porezni-profil-obrta"></a>

## Sole trader tax profile

[O01](obrti.md#o01-sole-trader-tax-profile) separates legal form, regime, domestic VAT, VAT ID and effective dates. Check activities, locations, insurance basis, individual or joint operation, residence, relief and supporting evidence. Review gaps, overlaps and changes. Confirming a new period must preserve prior invoices, books and reports. Unknown history needs explicit review.

<a id="standardni-format-i-pregled-uvoza"></a>

## Standard import and proposal review

**O05.1–2.** Start with [CLIF](requirements/clif.md), the [minimal example](../src/CroLedger.Application/Imports/example.json) or [all nine groups](examples/clif-complete.json). Upload UTF-8 JSON. Review dates, totals, sources, overlaps and duplicate candidates. Keep uncertain fields visible and resolve errors before confirmation. Saving and downloading a proposal does not issue invoices or post receipts. [Review checks](implementation-status.md#clif-import-review)

**O05.6 and UAT-010.** In Import copy the Excel/PDF prompt and download the schema. Select text manually if clipboard access is blocked. Use only a permitted, redacted copy with external services. CroLedger sends no documents automatically. Check extracted fields against the original locally. Preserve unit prices and separate [line and invoice discounts](examples/clif-discount.json). Resolve unexplained differences. Use the statement importer directly for bank exports.

<a id="uvoz-postojećeg-poslovanja"></a>

## Import an existing business

**O05.3.** Review the historical invoices and opening balances separately from the proposal. Attach evidence, preserve external numbers and dates, confirm the opening position and review the sequence before issuing. Transfer only eligible records. Verify the historical list, duplicates and partial balances. A carried balance is not a new receipt. [Bank checklist](obrti.md#o05-statements-collections-and-refunds) · [Completion plan](requirements/o05-zavrsetak.md)

<a id="revolut-izvodi"></a>

### Revolut statements

**O05.4 · Archive**

1. Open KPR and Revolut statements. Use a unique stable account reference across separate and combined exports.
2. Preview a text-based Croatian Revolut Business PDF with balance summary or English UTF-8 CSV with IDs. Compare opening and closing balances, inflows and outflows by currency. Without balance columns only movements can be checked.
3. Inspect new, duplicate and overlapping rows. Same day and amount alone do not prove identity. Verify before import. The archive retains original bytes, SHA-256 and the import review. Import alone makes no KPR entry.

**O05.5 · Match collections**

1. Find PDF inflows under their UTC year. Check description, page, balance and actual receipt date in Zagreb, especially around New Year.
2. Compare invoice reference, open amount and customer. Confirm any third-party payer separately. Review the remaining balance, rate, effective date and evidence before confirming.
3. GBP 3,999 collected on a GBP 4,000 invoice leaves GBP 1 open. Compare overlapping exports and prefer CSV for an unmatched entry. Never post an already linked PDF payment twice.

**O05.7 · Reconcile 2026**

Compare Revolut and other non-cash KPR receipts with independent statements. Review invoices, collections and open amounts at year-end. Do not count the remaining pound as collected. For a payment recorded before migration verify an active standalone receipt by invoice number, date, amount and currency. Check identity before linking. Choose a PO-SD version and compare each form amount less the corresponding KPR or advance total. Inspect source IDs even for a zero difference.

**O05.9 · Combined CSV**

Opposite conversion legs in different currencies can share an ID. Use a combined statement for fees in another currency. Keep legitimate identical payments distinct, classify conversions without generating receipts and verify replay, balances and year boundaries. Only use [synthetic samples](obrti.md#format-sample) in the repository.

<a id="o0510--povezivanje-izvoda"></a>

## O05.10 · Statement coverage

Check account, currency, dates, opening and unique movements. A penny difference, a gap, overlap or unknown period must stay visible. [Instructions and example](requirements/statement-coverage.md)

<a id="o0511--razvrstavanje-bankovnih-stavki"></a>

## O05.11 · Classify bank entries

Review top-ups, transfers, conversion pairs and fees with evidence. A net amount alone cannot identify a short payment. [Classification and exchange rates](requirements/bank-review.md)

<a id="o0512--raspodjela-gbp-uplate"></a>

## O05.12 · Allocate GBP receipts

Check existing manual receipts before selecting an allocation. Compare document, date, evidence and amount. Split GBP 4,000 into GBP 2,500 and GBP 1,500 and check the remainder, open balances and KPR. A retry must leave one allocation per share.

<a id="o0513--odobrenja-predujmovi-i-povrati"></a>

## O05.13 · Credit notes, advances and refunds

Open the issued invoice. Enter an existing credit note's number, date and amount. For an advance choose the original standalone receipt. For a refund select the credit and bank outflow. Verify customer, currency, evidence and remaining balance. [Scope and limits](requirements/invoice-adjustments.md)

## O05.14 · Import and restore

Compare [browser and API results](release-0.10.md) separately. Reversal and replacement with the same amount must change receipt identity. Check the December invoice paid in January, conversion rate and carried balance. Retry without new postings.

<a id="kpr-i-zatvaranje-godine"></a>

## KPR and year-end close

[O03](obrti.md#o03-kpr-and-the-2026-close) connects receipts and cash/non-cash totals to annual figures. Review bank, PKK and domestic turnover separately. Inspect unresolved items, evidence, advances and document versions before locking and archiving. Reopen with a reason and preserve earlier versions. [2026 checks](implementation-status.md#2026-year-close)

**O03.1.** From a saved PO-SD inspect KPR composition and statements. Follow receipts back to report versions. Older versions provide IDs only, without reconstructed statement links.

<a id="izlazak-iz-paušala-i-prijelaz-na-dohodaša"></a>

## Leaving flat-rate taxation

[O03A.1–4](obrti.md#o03a-leaving-flat-rate-taxation) were available locally on 19 December 2026. A synthetic UK payment on 14 October brings receipts to EUR 60,100, exceeding the test threshold by EUR 100. Open the alert, inspect the event and proposed 1 November start, and verify domestic VAT independently. Keep the same OIB.

Review evidence, dates and deadlines for each obligation. Assemble the two outstanding lists, assets and supporting records. Keep drafts distinct from confirmed decisions. Review the [transition and books](obrti.md#transition-and-books) before applying changes. [Checklist](obrti.md#o03a-leaving-flat-rate-taxation) · [Rules and limitations](requirements/tax.md#leaving-flat-rate-taxation)

**O03A.5.** Compare open sales in `TO-KPI/Izdani.csv` with balances at the start of the transition day. Later receipts settle openings without increasing flat-rate receipts again.

<a id="domaći-računi-i-fiskalizacija-obrta"></a>

## Domestic invoices and fiscalisation

Use the [domestic checklist](obrti.md#o04-domestic-invoices-and-fiscalisation) for both regimes. Distinguish structured B2B e-invoices from final-consumer fiscalisation. Review invoice data, applicable profile, document status, linked responses and corrections. Check duplicates, failed delivery and recovery. Local preparation and simulated responses do not prove authorised exchange. [Results](implementation-status.md#domestic-trade-invoices) · [Integration tests](../tests/CroLedger.IntegrationTests/TradeFiscalTests.cs)

<a id="porez-i-doprinosi-za-2027"></a>

## Tax and contributions for 2027

Check [O02](obrti.md#o02-flat-rate-tax-and-contributions-for-2027) against the applicable [dated rules](requirements/tax.md#changes-published-on-9-december-2026). Test band edges and keep 2026 calculations reproducible. Confirm assessment and contribution bases separately from estimates. [Source check and pending evidence](requirements/tax.md#2027-verification)

**O02.1.** From the dashboard select year, month, bank reference and currency. Date coverage cannot prove a balance. Compare the assessment and payments against PKK for each obligation.

<a id="po-sd-za-2026-i-predujam-za-2027"></a>

## PO-SD for 2026 and advance for 2027

Select 2026 in Taxes. For the individual no-relief case, the monthly advance for 2027 in bands VI and VII is EUR 150 and EUR 270 respectively. The 2026 annual tax, payments and difference retain their own rule year. Check the [supported cases and limitations](requirements/tax.md#po-sd-for-2025-and-2026) before real use. Confirm the advance with an accountant before export. Existing XML stays unchanged. For an unfiled report save a new version if needed. For a filed return first check whether a correction is necessary. External acceptance remains separate.

<a id="doprinosi-paušalnog-obrta"></a>

## Flat-rate contributions

Track pension pillars I and II and health separately. Compare the primary monthly and secondary annual cases and the selected pension pillars. Use the full-month proposals for 2025–26. Confirm the 2027 base from the assessment or PKK. [Contributions law](https://narodne-novine.nn.hr/clanci/sluzbeni/2008_07_84_2716.html) · [Amendment](https://narodne-novine.nn.hr/eli/sluzbeni/2026/142/1788)

### Verification

Save confirmed charge, due date and evidence. Review partial payments and dated PKK balances per type with previous versions. Keep contributions separate from PO-SD tax advances. [Checks](requirements/tax.md#flat-rate-contributions)

<a id="porezni-kalendar-paušalnog-obrta"></a>

## Flat-rate tax calendar

For 2025–27 sort advances, confirmed contribution dates and PO-SD filing by date. Show quarter ends provisionally pending confirmation. Verify any transitional deadline and retain date, reference and history. Apply Croatian local time when distinguishing open, overdue and settled obligations. Record filing from archived evidence. Multiple filings require selection. [Ordinance](https://porezna-uprava.gov.hr/Propisi/Propis/pravilnik-o-pausalnom-oporezivanju-samostalnih-djelatnosti-redakcijski-procisceni-tekst/5) · [Amendment](https://narodne-novine.nn.hr/eli/sluzbeni/2026/142/1785)

### Verification

Check a EUR 30 unpaid advance, a next-year deadline, EUR 59.58 contribution balance and a pending PKK review. Verify deadline history and the EUR 152.55 difference from the selected filed return. [Calendar](requirements/tax.md#flat-rate-tax-calendar)

<a id="podmirenje-godišnje-razlike-po-sd"></a>

## Annual PO-SD settlement

For a filed version with an amount payable, record payment date, EUR amount and confirmed PKK reference. Retain archived forms and quarterly advances. [Ordinance](https://porezna-uprava.gov.hr/Propisi/Propis/pravilnik-o-pausalnom-oporezivanju-samostalnih-djelatnosti-redakcijski-procisceni-tekst/5) · [PKK guidance](https://e-porezna.porezna-uprava.hr/Upute/G2B/Korisni%C4%8Dke%20upute%20-%20Uvid%20u%20Porezno%20knjigovodstvenu%20karticu%20%28PKK%29.pdf)

### Verification

Against EUR 152.55, apply EUR 100 and check EUR 52.55 outstanding. Pay the remainder and check settled status. Test replay and duplicate active references across IDs and advances. Corrections preserve history and recompute balances. Multiple filings require review. [Settlement](requirements/tax.md#annual-po-sd-settlement)

<a id="povrati-i-preknjiženja-prema-pkk-u"></a>

## PKK refunds and reallocations

Compare the return's credit with the actual PKK opening credit for the obligation. Record refunds and reallocations separately. [Ordinance](https://porezna-uprava.gov.hr/Propisi/Propis/pravilnik-o-pausalnom-oporezivanju-samostalnih-djelatnosti-redakcijski-procisceni-tekst/5) · [Reallocation guidance](https://e-porezna.porezna-uprava.hr/Upute/G2B/Korisni%C4%8Dke%20upute%20-%20Obrazac%20Preknji%C5%BEenja.pdf#page=7)

### Verification

A confirmed EUR 80 less EUR 30 refunded and EUR 20 reallocated leaves EUR 30. Reject excessive amounts, duplicate references across posting types and duplicate retries. Keep reasons, evidence and prior opening versions after corrections. Check the calendar and unchanged advances and archived return. [Checks](requirements/tax.md#annual-tax-credit-refunds-and-reallocations)

<a id="odabir-predanog-po-sd-a-za-usklađenje"></a>

## Select a filed PO-SD for reconciliation

Use processing evidence to select the applicable version for a year with multiple filings. Keep prior decisions, payments, XML and acknowledgements with their original versions. [Procedure](https://narodne-novine.nn.hr/clanci/sluzbeni/full/2016_12_115_2519.html) · [Portal guidance](https://e-porezna.porezna-uprava.hr/Upute/G2B/ePorezna_G2B_Korisnicki_prirucnik.pdf#page=72)

### Verification

With EUR 152.55 on the original and EUR 102.55 on the correction, require review. After selection use EUR 102.55 and the confirmed due date or leave the date blank. A EUR 40 payment leaves EUR 62.55. A retry creates no duplicate version. Another filing requires confirmation against the current list before new entries. [Checks](requirements/tax.md#reviewed-po-sd-filings)
