# Flat-rate and actual-income sole traders

<a id="paušalni-obrt-i-obrt-dohodaš"></a>

**English** · [Hrvatski](obrti.hr.md)

[Feature book](feature-book.md) · [Roadmap](roadmap.md#croatian-tax-management) · [Tax requirements](requirements/tax.md) · [Verification](implementation-status.md) · [Glossary](glossary.md)

<a id="kako-pratimo-napredak"></a>

## Reading this checklist

The 17 December 2026 baseline (`409a8d0`) covered a foreign invoice through to PO-SD preparation. Actual-income traders could use part of invoicing and collections. Full books and income calculation were outstanding. By 20 December, profile history, estimates, the 2026 close and archive, domestic preparation, [historical import](feature-book.md#import-an-existing-business), statement review, GBP matching and reconciliation were available locally. External acceptance remains a separate check.

Record each feature and its examples before development. Mark a box `[x]` only after verification. Update the roadmap and implementation status with scope, date, evidence and limits. Check the linked results for later changes.

<a id="početna-procjena"></a>

<a id="što-je-radilo-u-početnoj-verziji"></a>

## Original scope estimate

| Area | Flat-rate | Actual income |
| --- | ---: | ---: |
| Business setup | 75% | 40% |
| Customers and invoices | 80% | 60% |
| International trade | 80% | 55% |
| Revolut GBP and statements | 65% | 30% |
| Receipt recording | 90% | 35% |
| Expenditure | Excluded | 0% |
| Statutory books | 85% | 10% |
| Tax calculation | 75% | 0% |
| Contributions | 70% | 10% |
| Annual returns | 75% | 0% |
| VAT and related forms | 15% | 10% |
| Fiscalisation and e-invoices | 10% | 10% |
| ePorezna integration | 15% | 5% |
| **Overall** | **60–65%** | **20–25%** |

UK B2B services with GBP receipts were estimated at 80%. These historical, subjective estimates measure neither test coverage nor legal readiness.

The baseline included supported EU and non-EU B2B invoices outside VAT in EUR, GBP and USD, EUR equivalents, PDF archives, partial payments, rate evidence, English CSV matching and duplicate checks. KPR combined linked and standalone receipts, exclusions, corrections and daily totals. PO-SD initially covered a single continuous individual activity in 2025 and 2026, relief evidence, advances, settlement and unsigned XML. The bilingual [menu](../src/croledger-web/src/app/app.ts) exposed flat-rate features. The 2025–27 calendar showed recorded contribution periods, with the 2027 base subject to confirmation. PKK reconciliation distinguished balances, refunds and reallocations.

The initial checks passed 58 unit tests, 9 PostgreSQL tests and TypeScript checks. See [report tests](../tests/CroLedger.IntegrationTests/FlatRateTaxReportTests.cs) and [bank verification](implementation-status.md#revolut-gbp-verification-on-10-december-2026).

<a id="kritični-prioriteti"></a>

## Critical priorities

<a id="o01-porezni-profil-obrta"></a>

### O01 Sole trader tax profile

- [x] Separate legal form, flat-rate, actual-income and profit regimes, VAT registration and VAT ID. Record dates, evidence of changes and RPO data.
- [x] Cover activities, business locations, primary or secondary insurance basis, individual or joint operation, residence and relief.
- [x] Record start, suspension, resumption, seasonal periods and closure. Allow manual regime changes by period. Handle transition entries in O03A.
- [x] Preserve issued documents, books and filings on upgrade. Require confirmation before calculating under an unknown regime.
- [x] [O01.1 · First UK invoice](feature-book.md#o011-first-uk-business-invoice). The owner separately verifies real details.

[17 December results](implementation-status.md#trade-profiles-and-2027-estimates). Switch the same OIB between regimes. Verify both periods through the UI and API and compare old PDFs and XML byte for byte. [Contracts](../src/CroLedger.Application/Contracts.cs) · [Book access](../src/CroLedger.Infrastructure/BusinessDirectory.cs)

<a id="o02-paušalni-porez-i-doprinosi-za-2027"></a>

### O02 Flat-rate tax and contributions for 2027

- [x] Version bands, bases and calculations by year. Check the two highest bands.
- [ ] Confirm the applicable 2027 form and schema, the annual contribution base order and the transitional deadline for the 2026 report. Until confirmed, use estimates for 2027 and require evidence of manual deadline verification.
- [x] Where applicable use prior PO-SD receipts and the official annual base. Cover missing prior returns, partial months, changes in insurance and secondary activities.
- [x] Generate expected monthly charges and flag periods with unconfirmed amounts.

[17 December results](implementation-status.md#trade-profiles-and-2027-estimates). Test one cent below, on and above each boundary. Recompute 2026 under prior rules. Record the source for every active version. [Tax](../src/CroLedger.Domain/FlatRateTax.cs) · [Contributions](../src/CroLedger.Domain/FlatRateContributionRules.cs) · [Tax amendment](https://narodne-novine.nn.hr/eli/sluzbeni/2026/142/1785) · [Contribution amendment](https://narodne-novine.nn.hr/eli/sluzbeni/2026/142/1788)

<a id="o03-kpr-i-zatvaranje-2026"></a>

### O03 KPR and the 2026 close

- [x] [2027 monthly advance](feature-book.md#po-sd-for-2026-and-advance-for-2027) for an individual trade without relief. ePorezna acceptance remains open.
- [x] Produce statutory KPR printouts and PDFs per business location where needed, plus an annual overview.
- [x] Compare KPR and separately entered domestic turnover with their thresholds at the 2026 close. Warn and suggest a bookkeeping start date. See O03A.1 for monitoring, O03A.2 for cases and deadlines and O03A.3 for documentation.
- [x] Display issued and collected invoices, unmatched transactions, cash, exchange rates, exclusions and missing evidence. Trace each discrepancy to its source.
- [x] Reconcile bank, KPR, PO-SD, advances and PKK. Cover interruptions, joint activity, PO-SD-Z and preparation of a correction linked to the original.
- [x] Lock the year, record reopening reasons and export a yearly ZIP with originals, books, XML and acknowledgements.
- [ ] **Taxpayer check.** Reconcile actual figures with the bank statement and the PKK taxpayer account. Run Import (Uvezi) and Validate (Provjeri) in ePorezna and record each outcome separately. Filing requires a separate decision.

[17 December results](implementation-status.md#2026-year-close) · [Scope](requirements/tax.md#2026-closing). Bank, PKK and domestic turnover comparisons rely on confirmed figures. Joint activity covers the lead partner of one activity with confirmed distribution. Check full-year suspension and mixed regimes separately. Omitting a payment or changing an advance must expose the exact difference. Trace every reconciled field and retain the old archive on correction. [Flat-rate ordinance](https://porezna-uprava.gov.hr/Propisi/Propis/pravilnik-o-pausalnom-oporezivanju-samostalnih-djelatnosti-redakcijski-procisceni-tekst/5)

<a id="o03a-izlazak-iz-paušala"></a>

### O03A Leaving flat-rate taxation

[User workflow](feature-book.md#leaving-flat-rate-taxation) · [Technical requirements](requirements/tax.md#leaving-flat-rate-taxation). O03A.1–3 became available locally on 18 December. O03A.4 adds a separate confirmation and provisional records. Reuse the historical import controls for opening items.

<a id="što-već-postoji-i-gdje-postupak-staje"></a>

<a id="pravila-za-odluku"></a>

#### Decisions and evidence

1. Check both figures in the dashboard, KPR or tax calendar for the selected year. For the 2026 flat-rate test use actual domestic and foreign business receipts in EUR. EUR 60,000 reaches the threshold. Another cent exceeds it. Keep the [KPR source](../src/CroLedger.Infrastructure/KprReceipts.cs) independent of any [personal alert](../src/CroLedger.Infrastructure/ReceiptService.cs). [Income tax law](https://narodne-novine.nn.hr/clanci/sluzbeni/full/2016_12_115_2525.html) · [Flat-rate rules](https://porezna-uprava.gov.hr/Propisi/Propis/pravilnik-o-pausalnom-oporezivanju-samostalnih-djelatnosti-redakcijski-procisceni-tekst/5)
2. Review domestic supplies separately. Compare UBL and F1 proposals, add missing supplies and confirm dates and completeness. Do not infer the VAT base from bank credits. For a confirmed general-rule B2B service to a UK establishment the foreign receipt alone does not trigger domestic VAT registration. Check exceptions separately. [VAT law](https://narodne-novine.nn.hr/clanci/sluzbeni/full/2013_06_73_1451.html) · [Amendment](https://narodne-novine.nn.hr/clanci/sluzbeni/full/2024_12_152_2508.html)
3. Confirm loss of eligibility, start of books, VAT registration and assessed advance dates independently. The proposed books start next month except in the final month, when the proposal uses the loss date and advances start next period. [Article 82 amendment](https://narodne-novine.nn.hr/clanci/sluzbeni/full/2024_12_152_2505.html) · [Article 4](https://porezna-uprava.gov.hr/Propisi/Propis/pravilnik-o-pausalnom-oporezivanju-samostalnih-djelatnosti-redakcijski-procisceni-tekst/5)
4. Open the case and evidence. Review the event date, eighth day and proposed deadline separately for the RPO change and any P-PDV threshold crossing. Count from the actual event even on late import. Check next-day VAT registration separately. Count intervening days and verify any final-day adjustment for office closures, weekends and holidays. Track authority response time separately. [Procedure](https://narodne-novine.nn.hr/clanci/sluzbeni/2009_04_47_1065.html) · [Holidays](https://narodne-novine.nn.hr/clanci/sluzbeni/full/2019_11_110_2212.html) · [Reporting](https://porezna-uprava.gov.hr/Propisi/Propis/pravilnik-o-pausalnom-oporezivanju-samostalnih-djelatnosti-redakcijski-procisceni-tekst/5) · [VAT registration](https://narodne-novine.nn.hr/clanci/sluzbeni/2025_01_16_152.html)

Reading an alert leaves obligations open. Confirm each deadline with evidence. Record dates and references for submission, receipt and decision. Inspect invoices via the case history or compare manual references, amounts and notes. A later VAT entry does not invalidate an earlier confirmed RPO change. Review evidence again if it moves the effective date earlier.

Review the [close](../src/CroLedger.Infrastructure/TradeClosing.cs) and [UI](../src/croledger-web/src/app/year-close.html), [profile periods](../src/CroLedger.Domain/TradeProfile.cs), [tax calculation](../src/CroLedger.Domain/FlatRateTax.cs), [PO-SD](../src/CroLedger.Infrastructure/FlatRateTaxReports.cs) and [calendar](../src/CroLedger.Infrastructure/FlatRateTaxCalendar.cs) together. The profile rejects simultaneous flat-rate taxation and domestic VAT registration. An out-of-range calculation requires review.

<a id="redoslijed-izrade"></a>

#### Implementation order

- [x] **O03A.1 · Early warning.** Show both indicators, remaining headroom, source coverage and last check on the dashboard, KPR and tax calendar. The initial 90% warning is a product setting. Distinguish reaching the threshold, exceeding it and forecast collections. Recalculate affected years after posting, reversal, rate correction or late import. Avoid duplicate alerts on replay.
- [x] **O03A.2 · Case and deadlines.** Show before and after amounts, date, excess, source, rate and linked documents. For daily totals show all relevant rows. Record VAT registration as a separate cause even below the receipts threshold. Distinguish reviewed, submitted, received and confirmed by decision. Flag potentially missed deadlines immediately on late import.
- [x] **O03A.3 · Documentation.** Prepare the specified package. Allow manual outstanding liabilities until O06. When sources are incomplete, require confirmation of completeness or an explicit declaration of no items. Mark incomplete packages as drafts and keep deadlines visible even when attachments are missing.
- [x] **O03A.4 · Profile and books.** After evidence review compare old and new periods, separate calculations and prepare open items for the same OIB. Keep provisional records from the proposed date while awaiting a decision. Confirm application separately. O04 uses the confirmed VAT date.
- [ ] **Follow-up to O05.5–7 and O06–O11.** Reconcile historical imports, final books, contributions, advances, the mixed-regime annual return and period locks.

<a id="prijelaz-i-knjige"></a>

#### Transition and books

Review the proposed split while awaiting the decision. Verify the decision, VAT entry where applicable, profile dates, source package and opening figures before confirming. Review and save the package again after a case change. Use one OIB and a separate confirmation. Keep confirmed years protected and compare changed sources with the original package.

An opening balance creates no receipt or expense. For a GBP 1,200 invoice with GBP 200 collected before transition, carry GBP 1,000. Later receipts of GBP 100 and 900 close the item once at their respective rates. Provisional records do not determine deductibility. Joint trades, confirmed schedule corrections and final mixed-year submission require further work.

<a id="paket-za-prijelaz"></a>

#### Transition package

From the case choose the documentation action. Prepare balances at the start of the proposed transition date. Review earlier foreign invoices, archived UBL documents and payments. Add missing sales and purchases, settlements and credits in document currency with evidence. Confirm each list, including explicit empty lists, the cut-off, office, sources, assets and PO-SD/DOH notes. Keep incomplete packages as drafts.

Download a versioned ZIP with working PDFs, CSV records and JSON sources and checksums. Review does not constitute filing. Check the following before external use.

- [RPO change](https://e-porezna.porezna-uprava.hr/Upute/G2B/Korisni%C4%8Dke%20upute%20-%20Zahtjev%20za%20izmjenom%20podataka%20u%20registru%20poreznih%20obveznika.pdf) draft with taxpayer, office, reason, dates, amounts and evidence.
- [Separate outstanding sales and purchases](https://porezna-uprava.gov.hr/Propisi/Propis/pravilnik-o-pausalnom-oporezivanju-samostalnih-djelatnosti-redakcijski-procisceni-tekst/5) with document, partner, currency, settlement and remaining balance at transition.
- Conditional [P-PDV draft](https://e-porezna.porezna-uprava.hr/Upute/G2B/Korisni%C4%8Dke%20upute%20-%20Obrazac%20P-PDV.pdf) with domestic supplies, crossing date, basis and proposed registration date.
- KPR through cut-off, statements, exchange evidence, exclusions, advances and PKK. Verify period, form, band and payments for PO-SD.
- Accountant handover with open items for TO and KPI, DI assets, advances, contributions, DOH preparation and supporting records.

Confirm the actual ePorezna procedure, final-month crossing receipt, allocation between periods and applicable [rule version](https://narodne-novine.nn.hr/clanci/sluzbeni/full/2026_12_142_1785.html) before any real export.

<a id="obvezni-sintetski-scenariji"></a>

#### Required synthetic checks

| Event | Expected application behaviour |
| --- | --- |
| EUR 59,999.99 → 60,000 → 60,000.01 | One cent remaining, reached, then one case for the excess regardless of personal alerts |
| UK payment on 14 October | Propose 1 November for books. No P-PDV from this payment alone |
| Domestic VAT crossing on 14 October before collection | Review VAT from 15 October, books from 1 November and intervening sales |
| Eligibility lost on 18 December 2026 | Propose books from that day and assessed advances from 1 January 2027. Verify crossing treatment |
| December invoice paid in January | Carry the receivable, recognise collection once in January |
| Part-paid sale and purchase | Carry only outstanding amounts and settle each once |
| Late import, duplicate, reversal, locked or filed year | Preserve event date, deadlines, audit trail and filed versions. Reassess without overwriting |

<a id="o04-domaći-računi-i-fiskalizacija-za-oba-obrta"></a>

### O04 Domestic invoices and fiscalisation

- [x] Route domestic B2B by date and VAT status. Outside the VAT register, record receipt and receipt fiscalisation from 2026, prepare issuance and record issue fiscalisation from 2027.
- [x] Process supported EUR UBL locally, annual KPD classifications, credits, advances and final invoices. Track channel, original, status, attempts and evidence. Prepare unsigned fiscalisation, rejection and collection messages with KPR receipt selection.
- [x] Archive external F1 invoices with premises, device and operator identifiers, registration evidence and internal policy. Verify sequence, JIR, ZKI, QR content, refund and delayed JIR after an outage.
- [ ] Verify the authorised channel, live exchange, signed responses in both directions and eIzvještavanje (eReporting). Check the intermediary or in-house access point as applicable.
- [ ] For direct F1 fiscalisation, add premises registration, message generation and signing, ZKI and QR generation, printing, JIR retrieval and device failure recovery.

[Integration test](../tests/CroLedger.IntegrationTests/TradeFiscalTests.cs) · [18 December local checks](implementation-status.md#domestic-trade-invoices) · [eInvoice guidance](https://porezna.gov.hr/fiskalizacija/bezgotovinski-racuni/eracun) · [Fiscalisation law](https://narodne-novine.nn.hr/clanci/sluzbeni/full/2025_06_89_1233.html). Verify the authorised channel separately.

<a id="visoki-prioriteti"></a>

## High priorities

<a id="o05-bankovni-izvodi-naplate-i-povrati"></a>

### O05 Statements, collections and refunds

See the [completion plan](requirements/o05-zavrsetak.md) for more granular implementation checks. The main checklist records verification separately.

- [x] O05.1 · [CLIF 1.0](requirements/clif.md) schema and examples for nine groups. [Format tests](../tests/CroLedger.UnitTests/ClifTests.cs)
- [x] O05.2 · Review amounts, overlaps and duplicates. Confirm and download JSON without posting. [Tests](../tests/CroLedger.IntegrationTests/ImportReviewTests.cs)
- [x] O05.3 · Transfer reviewed invoices and opening balances separately with evidence. Preserve dates and numbers without reissue.
- [x] O05.4 · Archive [Revolut PDF and CSV statements](feature-book.md#revolut-statements). Verify balances, duplicates and overlaps.
- [x] O05.5 · Link GBP collections to historical invoices and PDF entries.
- [x] O05.6 · Prepare CLIF using ChatGPT. [Browser test](../src/croledger-web/e2e/demo.cjs)
- [x] O05.7 · [Reconcile](implementation-status.md#o057-reconciliation) bank payments, [historical collections](feature-book.md#import-an-existing-business), KPR and a saved PO-SD.
- [ ] O05.8 · Optional in-app AI processing.
- [ ] Import historical invoices and multi-year statements with explicit posting review.
- [x] [O05.9](implementation-status.md#o059-revolut-format-checks) · Compare anonymised samples to the [format](requirements/tax.md#revolut-gbp-statement) and test synthetic equivalents.
- [x] Archive the original with a checksum. Check balances per account and currency where present.
- [ ] Reconcile opening balances, join adjacent statements and cover additional banks.
- [ ] Separate gross, fee, net, conversions and own transfers. Record dated exchange evidence and offer HNB lookup.
- [ ] Allocate one payment to multiple invoices. Show unmatched items and prevent duplicating manual receipts.
- [ ] Cover partial credits, credits on paid invoices, actual dated refunds, advances and final invoices.

[Import](../src/CroLedger.Infrastructure/RevolutStatements.cs) the same synthetic CSV twice via the UI. Expect zero new transactions on replay and atomic rejection of changed amounts under the same ID. Fees and own transfers add no receipts. Compare balances, open invoices, KPR, PO-SD and, after O07, KPI.

<a id="uzorak-za-provjeru-formata"></a>

#### Format sample

Use a header and 5–10 rows covering customer payments, fees, conversions, transfers and refunds where available. Preserve delimiter, quotes, date and amount formats, currencies, signs and blanks. Replace names, addresses, identifiers, account data, descriptions and references consistently with fictional values. Publish synthetic data only.

<a id="o06-dobavljači-i-izdaci"></a>

### O06 Suppliers and expenditure

- [ ] Maintain a supplier register. Capture incoming invoices, original PDFs or XML, eInvoice imports, due dates and bank-linked partial payments.
- [ ] Classify domestic and foreign costs, including SaaS, travel orders, per diems, vehicles and entertainment. Split business and personal use and distinguish fully, partly and non-deductible amounts.

Verify that two partial payments settle one liability. Trace each date, expense share and document.

<a id="o07-knjige-dohodaša"></a>

### O07 Books for sole traders taxed on actual income

- [ ] Post collected sales and paid purchases to the KPI receipts and expenditure book on a cash basis. Cover bank and cash transactions, receipts and expenses in kind, VAT, corrections and depreciation.
- [ ] Track outstanding amounts in TO (receivables and payables). Check when a separate TO or KPR is required and apply exemptions.
- [ ] Provide monthly and annual totals, statutory printouts and book exports.

Check December and January instalments, annual KPI totals and the December receivable. Repeat for liabilities. [Law](https://narodne-novine.nn.hr/clanci/sluzbeni/full/2016_12_115_2525.html) · [Ordinance](https://narodne-novine.nn.hr/clanci/sluzbeni/2017_02_10_289.html)

<a id="o08-dugotrajna-imovina"></a>

### O08 Fixed assets

- [ ] Cover acquisition, placement in service, classification, effective-dated rates, depreciation and posting to KPI.
- [ ] Handle sales, write-offs, withdrawals, the DI fixed asset register and rollover to the following year.

Follow an asset through acquisition, two years and disposal. Compare DI and KPI. [Company module](../src/CroLedger.Infrastructure/CompanyAssets.cs)

<a id="o09-pdv-za-oba-režima"></a>

### O09 VAT across both sole trader regimes

- [ ] Separate the effective dates of VAT registration and VAT ID assignment. Record VIES verification and retain the result.
- [ ] Distinguish domestic, EU and other foreign supplies and purchases, services received, reverse charge, input VAT and adjustments.
- [ ] Maintain applicable purchase and sales records including U-RA and I-RA. Prepare and validate PDV, PDV-S and ZP forms. Reconcile amounts due or refundable.

Trace each return field for a UK service, EU business service and foreign subscription purchase. [Profiles](requirements/tax.md#tax-profiles-and-work-still-needed)

<a id="o10-dohodak-i-doprinosi"></a>

### O10 Income tax and social contributions

- [ ] Calculate business income from KPI with tax add-backs, deductions and carried-forward losses.
- [ ] Record personal allowances, dependants, other relevant income, residence and effective dates of lower and higher local rates.
- [ ] Calculate contributions for actual-income sole traders, monthly advances and annual settlement. Reconcile postings against PKK.

Compare independent calculations for two places of residence, a rate change, loss and partial advances.

<a id="o11-godišnja-prijava-dohodaša"></a>

### O11 Annual return for actual-income sole traders

- [ ] Prepare P-PPI and DOH with attachments, including DI and DOH-Z where applicable. Support review, supported XML formats, validation, filing records, corrections and archiving.
- [ ] Reconcile books, close the year, carry open items forward and determine advances for the next period.

Trace receipts and expenses through KPI and P-PPI to DOH. Check authorised import separately. [Catalogue](https://porezna-uprava.gov.hr/UserDocsImages/arhiva/bi/Documents/ePorezna%20-%20Katalog%20Usluga.pdf#page=13)

<a id="daljnje-proširenje"></a>

## Further work

<a id="o12-eporezna-pkk-i-plaćanja"></a>

### O12 ePorezna, taxpayer account reconciliation and payments

- [ ] Import PKK and match it to bank entries and liabilities. Track interest, additional charges, refunds and reallocations by liability. Prepare orders and HUB3 barcodes from confirmed data.
- [ ] Provide profile-specific reminders and calendars including non-working days and transition rules. Distinguish filing, acceptance, rejection, assessment and payment.
- [ ] Verify authorised service availability, grant and revocation of permissions and resolution of unknown outcomes before retrying.

Show one settlement for a bank payment and its PKK entry. Simulate interrupted submission without resending.

<a id="o13-zaposlenici-i-posebne-obveze"></a>

### O13 Employees and activity-specific obligations

- [ ] Support registrations, payroll, contributions and JOPPD according to the employer profile. Check chamber dues, exemptions, tourism fees and other obligations by activity.

Compare the calendar without employees to a trade with one employee and an activity-specific obligation.

<a id="o14-pomoćnik-i-automatizacija"></a>

### O14 Assistant and automation

- [ ] Connect document-processing suggestions to the integration roadmap. Show sources and require user confirmation before changing the books.

Rejection leaves books unchanged. Revoking access prevents further document access. [Integrations](requirements/integrations.md)

<a id="uvjeti-za-izdavanje-svake-faze"></a>

## Release criteria for every phase

- [ ] Check dated sources, user permissions and restricted accountant access.
- [ ] Repeat synthetic UI checks in both languages and API checks.
- [ ] Test upgrade, backup and restoration. Compare books, original PDF and XML files, attachments, acknowledgements and history.
- [ ] Publish supported scenarios, limitations and outstanding external checks.
