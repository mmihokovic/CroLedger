# CroLedger implementation status

**#142** Manual and JSON setup share an open-ended period control with Settings. Earlier periods must end before the next start. Setup distinguishes missing dates from an open period and preserves separate insurance records under the same regime. See the [period rules](requirements/setup-import.md#contract-and-limits) and `SetupImportTests.cs`. No database change.

**#150** Administrators can import selected CLIF customers after reviewing editable details. The PostgreSQL test in `CustomerImportTests.cs` covers wrong taxpayer, repeated and concurrent requests, stale edits, source conflicts and unchanged accounting data. Migration `ImportCustomers` adds the customer source links. Existing directory records retain their identifiers.

**#112** The API, EF tools, Compose and language selection use CroLedger keys. [Upgrade instructions](../README.md#backups-and-upgrades) cover the offline environment converter, data checks and rollback. No database migration or document rewrite.

**#127–129** Shared setup sections, bilingual field guidance and prior activity. On fresh local HTTPS installations with disposable PostgreSQL, the browser checks in `e2e/onboarding.cjs` exercise manual GBP-only setup with two periods, a contact edit retaining the bank details and a 23-1-1 → 24-1-1 preview (`TEST_MANUAL=1`), and the default JSON path with correction, cancellation, repeatable activities, statement-only review, bank edits and customer overrides. Use a separate empty database per run. Mocked `e2e/setup.cjs` covers keyboard navigation, 390 px layout, English and Croatian guidance, deferred history, independent choices, a one-day coverage gap and explicit counter confirmation. The history planner reuses existing CLIF, statement, receipts and close workflows. No database or form changes. Live data and user acceptance remain separate.

**#125** Guided setup supports earlier tax periods, repeatable activity and unit fields, account preferences and a specific due date. The user controls all communication with ChatGPT. No automatic uploads or live bank verification.

**#109** First setup checks the owner OIB and accepts [local extracts and single-owner trade certificates](requirements/registry-lookup.md) through document review and automatic matching in the private folder. The [offline prototype](../src/croledger-web/e2e/registry-prototype.cjs) tests six synthetic scenarios in an isolated HTML file and a simulated signed-in session. The [direct server connector](requirements/registry-lookup.md#direct-owner-lookup) replaces the browser extension. It is off by default. Synthetic checks cover selection, isolated sessions, owner and trade matching, refusal, throttling and empty lists. The public form returned a rejection page before any OIB submission. Verify operator terms and a live lookup separately. No schema change.

**#113** [Local setup import](requirements/setup-import.md) was exercised on an isolated HTTPS installation. Paste, cancel, file input, missing email, correction, explicit confirmation and a bank-only update passed. Existing production data was not used. No database migration.

**#114** CLIF import accepts line and document discounts. The unit test rounds 10% of 20.05 to 2.01, checks the remaining 18.04, deducts 1.04 and adds 2 in tax to reach 19. No changes to issuing or ledger posting.

**#40** [Migration and recovery evidence](release-0.10.md) includes the bank, transfer and PO-SD expectations, a disposable database comparison and outstanding manual acceptance cases.

**#78 · 27 December 2026** [PostgreSQL handover regression](../tests/CroLedger.IntegrationTests/HandoverTests.cs) and [boundary cases](../tests/CroLedger.UnitTests/TradeLimitsTests.cs). The earlier Edge checks below cover both languages, the alert, filing drafts and the confirmation screen. The additional unpaid invoice was checked by API and ZIP, not replayed manually in Edge.

- Two GBP 1,200 invoices. Before 1 November only GBP 200 was paid, leaving GBP 1,000 and 1,200 in the exported opening column. At 1.20 EUR per GBP, EUR 240 remains in the flat-rate period. The GBP 100 on the boundary and GBP 900 later contribute EUR 1,200 once after confirmation. Remaining customer balances are GBP 0 and 1,200. Supplier balance is EUR 400 − 90 − 10 − 120 = 180. Replay, reversal, protected profile and archive identity are asserted.
- The trigger is a separate reviewed supply of EUR 60,000.01. No filing was sent. The operator must confirm dates and applicable forms. Final KPI verification belongs to 0.11.

**#91** The calendar reads recorded payments separately from outstanding amounts. The PostgreSQL test checks EUR 50.85 less 20.85 leaves 30.00. The browser fixture checks a missing 15 March and a complete month after reload. Coverage concerns dates for one account and currency only.

**#90** New PO-SD versions freeze KPR and bank allocations. The PostgreSQL regression checks GBP 600 × 1.175 = EUR 705, differences of EUR 500 cash and EUR 295 non-cash and a subsequent reversal. No XML or schema change.

## UAT-003 · Registry previews

[Registry lookup](requirements/registry-lookup.md) reads trade extracts locally and supports opt-in authenticated Court Register lookup for Croatian partners. No owner OIB is automatically forwarded. Synthetic tests cover matching, two PDFs, duplicate warnings, invalidation, disabled access, mocked OAuth and setup, customer and supplier forms. Live Court Register credentials and real trade PDF layouts remain unverified. No schema change.

## UAT-004 · Number preview

The admin-only preview reads the business year and shares counter and suffix formatting with draft and issue. It checks collisions at read time. Issue rechecks under the existing lock. The preview does not create sequences or mappings. A non-demo administrator may also confirm the last external number for an unused series in the current open year. ManualContinuation stores the original number, suffix and UTC timestamp on the counter. Back up before upgrade. Downgrading after manual continuation loses the suffix and must not be used to resume invoicing. No historical invoices, payments or books are created. Domestic fiscal numbering is outside this change.

## O05.13 · Existing document links

Issued native GBP/EUR invoices for flat-rate periods outside VAT support partial and paid-invoice credits by existing document number, whole standalone advances and actual fee-free CSV transfer debits. Corrections retain the original link. Active links feed outstanding amounts, year review and transition cutoffs. Receipts, exchange rates and invoice PDFs stay unchanged. No document issuance, bank transfer or automatic refund tax adjustment. See [scope and sources](requirements/invoice-adjustments.md).

InvoiceAdjustments adds a zero-default balance offset, link history and unique active sources. Verify a backup before upgrade. Downgrade refuses to discard link history. [Synthetic API tests](../tests/CroLedger.IntegrationTests/InvoiceLinkTests.cs) cover retries, closed year, December to January advance, partial refund, duplicate import, correction and overpayment. The [browser scenario](../src/croledger-web/e2e/first-invoice.cjs) checks the PDF, KPR and a partial credit. No taxpayer data or portal checks.

## O05.12 · GBP payment allocation

One reviewed GBP credit supports several receipts. Only active links count. Same-day manual non-cash GBP turnover can be linked in full at the same rate and rate date. Its original evidence and KPR amount remain unchanged. New shares use cumulative EUR rounding. Incompatible totals are rejected. Surplus requires review, with no automatic advance or refund.

Before SplitBankReceipts, restore a backup on a separate database and compare active and reversed receipt IDs and values. The migration relaxes the two unique bank indexes and records confirmed requests. After allocations restore the backup for rollback, accounting for later activity separately. Synthetic rehearsal covered existing standalone receipts and a bank movement. Live data and filing were excluded.

## O05.11 · Bank review

[CSV review](requirements/bank-review.md) records superseding decisions for archived entries. Undated legacy imports need the matching CSV archive. Only evidenced, confirmed, fee-free GBP TOPUP customer credits can enter the existing match process. Fee-bearing credits remain on hold. HNB lookup is opt-in. The application date is not a determination of the tax date. No automatic postings.

## O05.10 · Statement coverage

[Coverage](requirements/statement-coverage.md) reads active CLIF openings and archived statement snapshots per account and currency. It has no posting path. Unknown periods, conflicting evidence and multiple openings require review. The strict MT940 subset supports reconciliation only.

## UAT-001 · Administrator password guidance

The setup-only hint explains the existing 14–128 character range. The disposable demo regression exercises the form at 13 and 14 characters before creating its synthetic administrator. No migration or authentication API changes.
## UAT-002 · Guided business setup

The dashboard uses the saved taxpayer and profile history to resume at the next incomplete step. A prior revision ends initial setup even if a later year still needs review. From src/croledger-web run `npm run build` then `node e2e/setup.cjs` with Playwright Chromium installed. The mobile browser test intercepts the API. It checks navigation, the existing confirmation gate and role boundaries, without testing database writes or login.

## PO-SD monthly advance for 2027

Checked 24 December 2026 against the [transition rules and limits](requirements/tax.md#po-sd-for-2025-and-2026). Synthetic full-year tests cover all seven bands in 2025 and 2026. In the Croatian Taxes screen, preview, save and XML download with EUR 1,000 paid produced the following results. All three files validated offline against the published PO-SD v3-0 XSD. No external portal validation, login or filing.

| Year | Receipts EUR | Annual tax EUR | Due EUR | Overpaid EUR | Monthly field EUR |
| --- | ---: | ---: | ---: | ---: | ---: |
| 2026 | 55,000 | 1,080 | 80 | 0 | 270 |
| 2026 | 45,000 | 900 | 0 | 100 | 150 |
| 2025 | 55,000 | 1,080 | 80 | 0 | 90 |

## O01.1 First UK invoice

Checked 24 December 2026. [Owner checklist](feature-book.md#o011-first-uk-business-invoice) · [Browser rehearsal](../src/croledger-web/e2e/first-invoice.cjs) · [Source register](compliance/sources.md)

A Croatian sole trader outside the VAT register supplies ordinary custom development to a taxable business receiving it at its UK establishment. Verify business evidence, establishment and exceptions first. Under [VAT Act Arts. 17(1), 78 and 79](https://narodne-novine.nn.hr/clanci/sluzbeni/full/2013_06_73_1451.html), the assumed place of supply is the UK, outside Croatian VAT. Use the reverse charge designation when the recipient accounts for VAT, checking [HMRC Notice 741A, sections 5–6](https://www.gov.uk/guidance/vat-place-of-supply-of-services-notice-741a) and the customer’s circumstances. The scenario is neither a consumer sale nor a domestic eInvoice transaction under [Fiscalisation Act Arts. 2 and 38](https://narodne-novine.nn.hr/clanci/sluzbeni/2025_06_89_1233.html). Reassess domestic, consumer and exceptional services separately.

Compared the earlier spreadsheet-derived layout locally with a synthetic one-page English PDF. Checked supplier, OIB, customer and business identifier, number, dates, two hourly lines, discounts, GBP total, [EUR equivalent](https://narodne-novine.nn.hr/clanci/sluzbeni/full/2022_09_113_1660.html), rate direction, date and evidence, tax note and bank reference. Local UK beneficiary, sort code and account replace generic international bank instructions. The demo has fictitious values and does not validate the owner's details.

The isolated test imported 21-1-1 and 22-1-1 without reissuing them. The next draft showed 23-1-1. Issuance on 24 December gave 23 January 2027 after 30 days. (8 + 4) × 100 = GBP 1,200 and 1,200 × 1.175 = EUR 1,410. KPR stayed unchanged. A dump restored into an empty PostgreSQL database yielded the same PDF SHA-256 as the downloaded archive. A stale number failed without consuming the counter. Retrying the issued version returned the same document. No production installation, delivery or filing was performed.

## Confirmed profile change and working register

O03A.4, checked locally on 19 December 2026. [Usage](obrti.md#transition-and-books) · [Conversion](../src/CroLedger.Infrastructure/TradeConversions.cs) · [Boundary tests](../tests/CroLedger.UnitTests/ConversionTests.cs)

- The handover scenario carries GBP 1,000 into the register. EUR 240 remains in the flat-rate assessment and EUR 1,200 belongs to the income period. A provisional EUR 120 payment reduces the EUR 300 payable to EUR 180. Replaying a request leaves both totals unchanged. An overpayment fails and a separate reversal restores the balance.
- Edge at 390 px opened the page from the handover, recorded an expense and required a separate checkbox and decision reference before confirmation. The test used an isolated synthetic database. No external filing or account connection was involved.
- The profile and opening snapshot are protected. A changed source requires reconciliation. An amended conversion, joint trade conversion, final mixed-year returns and full TO/KPI remain outside this release.

## Accountant handover

O03A.3, checked locally on 18 December 2026. [Usage](obrti.md#transition-package) · [API tests](../tests/CroLedger.IntegrationTests/HandoverTests.cs) · [Export](../src/CroLedger.Infrastructure/HandoverArchive.cs)

- The PostgreSQL test issued a GBP 1,200 invoice, collected GBP 200 before the cutoff, GBP 100 on the day and GBP 900 afterwards. The opening receivable remained GBP 1,000. The same test checked supplier credit and partial payment, formula escaping, missing evidence, duplicate and stale requests, archive checksums and byte-identical download.
- In Edge, the case opened the package editor, accepted a manual payable and produced two reviewed versions. The mobile view fit 390 px. Croatian and English download controls worked. The ZIP contained the conditional VAT draft. A subsequent GBP-only December crossing exported a draft with the boundary day separate and without a P-PDV worksheet. Earlier archived bytes were unchanged.
- Inspected all three PDF layouts using the Windows PDF renderer and checked extracted text and file hashes. Release builds, TypeScript, 86 unit tests and 15 integration tests passed. EF found no pending changes after TradeHandovers. Tests used fictitious data only. Actual filing acceptance and the accounting treatment of the boundary day remain for operator verification.

## Transition cases and deadlines

O03A.2, checked locally on 18 December 2026. [Usage](obrti.md#o03a-leaving-flat-rate-taxation) · [Schedule tests](../tests/CroLedger.UnitTests/TransitionScheduleTests.cs) · [Workflow tests](../tests/CroLedger.IntegrationTests/TransitionCaseTests.cs)

- In Edge, two supply reviews moved the domestic crossing from an F1 sale to a UBL invoice. Both links opened the corresponding archived document and the earlier F1 link remained in the history. The dashboard and calendar also linked back to an unresolved 2025 case.
- The Edge check used a synthetic GBP receipt dated 14 October, followed by acknowledgement, review, filing, receipt and decision. The proposed RPO deadline was 22 October and the proposed start of bookkeeping was 1 November. Reversing the receipt left the earlier decision available for correction. The check covered the calendar, both languages and a 390 px viewport.
- A separate registration dated 18 December proposed books from 18 December and advances from 1 January. The eighth day was 26 December with an office-day proposal of 28 December. The check also reopened a review and withdrew an incorrect registration entry.
- Release builds, TypeScript, 86 unit tests and 14 PostgreSQL integration tests passed. EF reported no pending model changes after TradeTransitionEvents. No live documents were submitted. The package is available in O03A.3. Profile transfer remains planned.

## In-year trade limits

O03A.1, checked locally on 18 December 2026 with synthetic records. [Scope and usage](obrti.md#o03a-leaving-flat-rate-taxation) · [Rules](../src/CroLedger.Domain/TradeLimits.cs) · [Boundary tests](../tests/CroLedger.UnitTests/TradeLimitsTests.cs) · [API tests](../tests/CroLedger.IntegrationTests/TurnoverMonitorTests.cs)

- The dashboard, KPR and calendar show effective receipts, a separate estimate for outstanding foreign invoices and the status of domestic VAT turnover. Review dated UBL, F1 and manual supplies explicitly. A change in the source documents or the covered date requires renewed confirmation. The panel does not submit forms or change the tax profile.
- Edge exercised KPR posting at EUR 54,000, 60,000 and 60,000.01, the dashboard, KPR and calendar in both languages at 390 px, the domestic supply editor and selection of 2025. Reversals restored the starting receipt total. Adding one manual supply to reviewed F1 and UBL documents took VAT turnover to EUR 60,000.01 while receipts stayed at EUR 390.96.
- PostgreSQL tests covered a backdated posting, reversals, excluded transfers, duplicate GBP posting, repeated Revolut matching, outstanding GBP, stale revisions, changed source documents, refunds and a change of day in Zagreb. The unit suite passed 84 cases and the integration suite passed 13. Release builds and TypeScript checks passed. EF found no pending changes after the TradeSupplyReviews migration.
- O03A.4 supports a confirmed profile revision and provisional settlement register. Synthetic HTTP coverage checks split receipts, replay, stale requests, overpayment, reversal and archive integrity. Final mixed-year filing and closing are blocked. CLIF proposals do not create KPR entries. No live accounts or portal submissions were used.

## Revolut statement archive

O05.4 adds local review, confirmation and verified downloads. [Format and boundaries](requirements/tax.md#revolut-gbp-statement) · [Synthetic integration scenario](../tests/CroLedger.IntegrationTests/RevolutArchiveTests.cs)

- The synthetic multi-currency PDF test covers equal payments, overlapping periods, an inconsistent running balance, idempotency and byte-exact archive downloads. CSV coverage includes quoted delimiters, fees, pending transactions, stable IDs, conflicts and possible overlap with PDF rows.
- Edge at 390 px exercised Croatian PDF review, a repeated upload and English CSV confirmation. KPR remained unchanged. O05.5 adds a separate confirmation step for PDF credits.

### O05.9 Revolut format checks

- Local read-only checks covered one English UTF-8 Business CSV and a Croatian text PDF. All CSV rows parsed and running balances reconciled by payment currency. The PDF summary and running balances reconciled independently. No real file was confirmed, committed or uploaded. This checks the observed layouts only, not equality of different statement periods.
- The CSV has 35 comma-separated columns, CRLF, quoted fields and blank optional cells. UTC and Zagreb completion columns contain dates without times. Payment amounts are signed with decimal points. Original currency may differ from payment currency. Opposite EXCHANGE rows share an ID and can repeat a negative fee in one currency. See the [synthetic reproduction](../tests/CroLedger.IntegrationTests/RevolutArchiveTests.cs) and [validation limits](requirements/tax.md#revolut-gbp-statement).
- [Browser regression](../src/croledger-web/e2e/revolut.cjs) on an isolated demo covered PDF before CSV and CSV before PDF, two equal credits with distinct IDs, 23:00 UTC on 31 December becoming 1 January in Zagreb, zero new rows on repeat and a rejected changed amount. The GBP register and archive stayed unchanged after rejection. Neither year's KPR changed. PostgreSQL also checks direct confirmation of a mixed batch, mismatched local dates, fee currency, running balances and replay in opposite leg order.
- O05.9 imports evidence. Review TOPUPs separately under O05.11. PDF overlap requires review. O05.10 compares balances across files.

### O05.6 Invoice preparation

The bilingual import guide copies static instructions. Edge at 390 px exercised a simulated clipboard write and permission denial, invalid totals and uncertain dates. Equivalent CLIF proposals for a spreadsheet list, form and PDF produced one saved proposal and two duplicates. Issued and historical invoices and KPR remained unchanged. External extraction quality was not tested.

### O05.7 Reconciliation

- A synthetic Edge run at 390 px linked GBP 100 on a December invoice to EUR 120 in January KPR. A second unconfirmed PDF credit was visible. Reversal showed a EUR 120 difference against the saved PO-SD. A replacement receipt brought the difference to zero while both changed IDs remained visible.
- [Historical receipt checks](../tests/CroLedger.IntegrationTests/ImportReviewTests.cs) and [PDF checks](../tests/CroLedger.IntegrationTests/RevolutArchiveTests.cs) exercise the local close. External verification and submission remain separate.

### O05.5 Revolut allocations

- Synthetic Edge check at 390 px linked a January PDF credit of GBP 100 to a December historical invoice of GBP 4,000. The test rate of 1.20 produced EUR 120 in KPR and left GBP 3,900 open. A subsequent CSV match for the same day and amount returned a conflict and left one receipt.
- PostgreSQL tests cover concurrent confirmation, partial settlement, reversal, overpayment, cutover and import reversal dependencies. The release build, Angular lint and EF model check passed alongside 90 unit and 16 integration tests.

## Historical transfer

O05.3, checked locally on 19 December 2026 with synthetic records. [Workflow and limits](requirements/o05-3-historical-import.md) · [Integration tests](../tests/CroLedger.IntegrationTests/ImportReviewTests.cs)

- The PostgreSQL scenario kept GBP 1 outstanding, carried it into the handover once, stored a GBP 5,000 opening and issued 24-1-1 after a confirmed series change. It verified original bytes, invalid evidence, concurrent retries, stale review, unused and consumed reversals, rollback and unchanged KPR. A separate closing check rejected the transfer and preserved the archived ZIP.
- Edge at 390 px covered Croatian proposal review, attachment, partial payment, application and the invoice list, then English reversal. Build, TypeScript, 90 unit tests and 15 integration tests passed. EF found no pending model changes. No real data was imported.
- Historical settlements reflect the opening position only. Full bank matching, post-cutover receipt reconciliation and tax reconstruction remain open.

## CLIF import review

O05.1 and O05.2, checked locally on 18 December 2026 with synthetic documents. [Specification and usage](requirements/clif.md) · [Reader tests](../tests/CroLedger.UnitTests/ClifTests.cs) · [API tests](../tests/CroLedger.IntegrationTests/ImportReviewTests.cs)

- The application embeds a versioned JSON schema and a two-record example. Ajv validated the schema and both examples independently. The embedded reader also checks document arithmetic, uncertain fields and proposed allocations against matching rows in the file.
- Edge exercised the administrator's Import link, schema and example downloads, a one-penny error, explicit confirmation, byte-identical download, duplicate replay, changed transfer amount, filtering, English labels and the 390 px layout. The year-close fingerprint stayed unchanged. Previewing all nine sections after the small example showed seven new records and two duplicates. Increasing the proposed GBP 3,999 allocation to GBP 4,000 blocked confirmation. A 51-transfer example exercised pagination and kept identical amounts with distinct IDs separate.
- Release builds passed for .NET and Angular, along with TypeScript checking, 78 unit tests and 12 PostgreSQL integration tests. EF found no pending model changes after the ImportProposals migration.
- Database checks cover CSRF, taxpayer mismatch, stale preview, concurrent confirmations, conflicts, overlapping files and comparison with previously imported Revolut GBP transactions. Confirmation stores the uploaded JSON and proposal identities. Existing invoices, Revolut transactions and KPR stay unchanged.
- [O05.3](requirements/o05-3-historical-import.md) now supports separately confirmed historical invoices, archived evidence and bank opening balances for trades. PDF and spreadsheet conversion, payment reconciliation and AI assistance are separate phases. The schema recognises d.o.o. for interchange. Current installations support trade and j.d.o.o. profiles. The browser test used the demo trade.

## Domestic trade invoices

Verified on 18 December 2026 with synthetic identities, local PostgreSQL and Edge. [O04 scope](obrti.md#o04-domestic-invoices-and-fiscalisation) · [Workflow](requirements/tax.md#domestic-invoices-for-trades)

- Edge exercised the year boundary outside the VAT register, intermediary XML intake, failure and retry, rejection, outbound preparation in a VAT-registered test period, XML download, separate exchange and issue evidence, and later JIR entry after a simulated connection outage. The close screen opened the invoice associated with a December KPR receipt. A failed collection report kept the 20 January 2027 deadline visible. A successful retry cleared the outstanding item.
- [API tests](../tests/CroLedger.IntegrationTests/TradeFiscalTests.cs) cover access control, route selection, evidence retries, duplicate prevention, KPR linking, numbering gaps and excess refunds. [Unit tests](../tests/CroLedger.UnitTests/CompanyOperationsTests.cs) cover the issue-year KPD edition, document references and inconsistent prices, quantities and VAT.
- Five synthetic documents passed UBL XSD and Croatian Schematron checks. CEN reported five warnings per document with no blocking errors. Four fiscalisation request bodies passed schema checks with a structural signature fixture in temporary copies. See [offline checks](compliance/fiscal-artifacts.md). The web application performs local checks on its supported subset. It does not run the full release validator on each upload.
- Release checks passed all 65 unit and 11 PostgreSQL integration tests. Angular type checking and production build passed. EF reported no pending model changes. The test close was repeated with two UBL originals and one F1 test attachment. The ZIP checksum, internal CRC checks and all three archived SHA-256 digests matched. The test year was reopened.
- External channel, intermediary and own access point are recorded choices. Exchange, signing, production receipts, conformity, direct F1 issuance and device failure recovery still require further work. The tests used no taxpayer credentials or live submissions.

## 2026 year close

Verified locally on 17 December 2026 using isolated synthetic data. [O03](obrti.md#o03-kpr-and-the-2026-close) · [User workflow and limitations](requirements/tax.md#2026-closing)

- Edge exercised the Taxes link, review, lock, ZIP download and reasoned reopen. At 390 px the page fit the viewport. An independent total short by EUR 0.01 and domestic turnover of EUR 60,000.01 produced distinct bank and VAT checks. Both pages of a 26-entry KPR PDF were inspected after rendering with Poppler. Cash and noncash each totalled EUR 130.13, combined EUR 260.26.
- With June and July suspended, the test had ten activity months and a EUR 1,412.50 base. The 50% holder's confirmed EUR 706.25 yielded EUR 84.75 before advances. The interrupted PO-SD and holder PO-SD passed local XSD v3-0 checks. The PO-SD-Z passed v1-0 from the same official schema package. The joint review locked and reopened.
- Release checks passed 61 unit tests and 10 PostgreSQL integration tests. Angular type checking and production build passed. EF reported no pending model changes. The [Revolut integration scenario](../tests/CroLedger.IntegrationTests/FlatRateTaxReportTests.cs) verifies exact bank and advance differences, the original filing and correction link, stale and concurrent close requests, refusal of reversals and new imports after locking, safe duplicate import, unchanged historical ZIP bytes and a January receipt against a December invoice. Both synthetic archives passed ZIP integrity checks. Archived invoice PDFs and PO-SD XMLs matched their recorded SHA-256 digests.
- Actual statement and PKK reconciliation, portal import and validation, any submission and assessment decisions remain taxpayer actions. Original bank and PKK files are kept outside the annual archive.

## Trade profiles and 2027 estimates

[29 December source check](requirements/tax.md#2027-verification) · [O02](https://github.com/mmihokovic/CroLedger/issues/12). The synthetic [API tests](../tests/CroLedger.IntegrationTests/FlatRateTaxReportTests.cs) check that a 2027 preview cannot be saved as a report, a missing source cannot confirm the 2026 deadline or justify the fallback contribution basis, and a proposal creates no assessed period. The official checks remain open.

Verified 17 December 2026 on synthetic data. [O01 and O02](obrti.md#o01-sole-trader-tax-profile) · [Tax sources and limitations](requirements/tax.md#trade-profiles-and-the-2027-calculation)

- The dated profile is available in Settings and Taxes. The new migration adds a revision table without rewriting old documents. The local profile requires explicit confirmation. An unconfigured demo retains the synthetic flat-rate flow. The income and profit profiles do not implement their separate books.
- The mobile-width Edge check switched between income and flat-rate treatment, verified that income hid the PO-SD form and checked the 2027 tax of EUR 3,240 on EUR 55,000 of synthetic receipts. It showed twelve expected months and proposed EUR 1,083 per complete month from a separately evidenced preceding return. Croatian and English labels were exercised. An issued PDF and a 2026 PO-SD XML remained byte-identical after changing the 2027 regime.
- Release checks passed 59 unit tests and 10 PostgreSQL integration tests. Coverage includes cent boundaries, overlapping dates, concurrent retries, stale revisions, unknown and non-flat regimes, prior-return selection, no-return evidence, partial insurance and a change to secondary activity. Angular type checking and production build passed. Compose started an isolated healthy demo. EF reported no pending model changes.
- The current schema bundle still contains PO-SD v3-0. The 2027 calculation is an estimate. Official export for that year, the annual contribution order and the transitional deadline for 2026 require verification. No live filing or private taxpayer data was used.

## DEV.10 quality and review

The public repository uses standard GitHub-hosted runners, default CodeQL analysis, Dependabot, Gitleaks, .NET SDK analyzers, Angular ESLint and the existing synthetic browser and PostgreSQL checks. The [financial review](financial-review.md) is a separate owner decision recorded against the reviewed commit. Production accounting behaviour is unchanged.

Check all current CodeQL categories on the PR, including Java for the AS4 test harness. A new default language can be detected after an earlier PR scan finishes. If that happens, refresh the PR against the active configuration and repeat the financial review for any new commit. Do not waive the missing result.

## Repository assessment

The workspace contained the implementation brief and no application code or Git metadata. The first milestone is an ordinary-invoicing vertical slice with a synthetic UK software-services customer, PostgreSQL persistence and a self-hosted web/API container.

## Milestones

- [x] **A1** Pin the build, apply the initial PostgreSQL migration, and implement administrator setup, taxpayer and customer records.
- [x] **A1** Create, edit, duplicate and issue EU and non-EU general-rule B2B service invoices. Render and store the issued A4 PDF.
- [x] **A1** Record bank receipts with operator-supplied EUR conversion evidence. Inspect and export tracked turnover.
- [x] **A1** Build and start Docker Compose with a fresh PostgreSQL instance and verify setup and invoice issuance.
- [ ] **A1** Add repeatable upgrade, PostgreSQL and Playwright regressions for the broader accounting baseline.
- [x] **A2** Record standalone receipts and reversals of erroneous postings, show the obrt KPR and use its totals in the PO-SD preview.
- [ ] **A2** Extend KPR and ordinary invoicing to multiple business units, dated refunds and the formal KPR print layout.
- [x] **B** Pin official Croatian CIUS, rule and validator artifacts and implement a UBL 2.1 mapping for ordinary domestic company invoices. [Artifact register](compliance/fiscal-artifacts.md)
- [x] **C** Demonstrate local Croatian AS4 delivery, signed receipts and duplicate handling with a synthetic UBL invoice. [Architecture decision](architecture/0001-phase4-as4.md)
- [ ] **C** Integrate direct exchange with AMS and MPS, signed fiscalisation and eReporting.
- [ ] **D** Verify operational and Azure deployment assets. Official conformity and production activation require the taxpayer.

See the [requirements register](compliance/requirements.md) and [source register](compliance/sources.md).

The [j.d.o.o. requirements](requirements/jdoo.md) and [official source register](compliance/jdoo-sources.md) define the company accounting and compliance workstream.

## Deployment baseline

The current application runs as a single-taxpayer CroLedger Community installation. It uses a local administrator setup, installation-scoped bookkeeper access, PostgreSQL and a persistent application state directory. Bring Your Own Cloud deployment validation is pending.

CroLedger Cloud is planned. The cloud requirements, proposed isolation spike, operating cost model and rollout gates are documented. Hosted identity, tenant isolation, billing, Azure deployment, Cloud export/import and the certified intermediary integration remain implementation and verification work. [Cloud requirements](requirements/cloud.md) · [Tenancy ADR](architecture/0002-cloud-tenancy.md) · [Roadmap](roadmap.md)

## Integration planning

The current application uses its own web interface for manual supplier-document and UBL intake, invoice drafts, bank matching and accounting reports. An opt-in local MCP preview reads the demo businesses, recorded turnover and open invoice totals. Exercise it with a compatible MCP client and synthetic authorisation. ChatGPT connectivity, shared Cloud scope, the common Document Inbox, optional in-app OCR/AI and direct Google grants are planned. [Integration requirements](requirements/integrations.md) · [Integration ADR](architecture/0003-chatgpt-google.md) · [Integration roadmap](roadmap.md#chatgpt-and-document-integrations)

## Croatian tax management

The obrt administrator can review daily and annual KPR, export CSV, and enter and correct standalone receipts. Linked invoice receipts appear as non-cash and their corrections restore the invoice balance. The administrator can track quarterly flat-rate assessments and PKK payment entries for 2025–2027 and copy reconciled KPR and payment totals into PO-SD for 2025 and 2026. Use the authorised ePorezna route to complete the filing and attach its PDF acknowledgement. If several filings are archived, confirm which one applies for settlement. The contributions register shows monthly or annual confirmed assessments, due dates, PKK amounts and balances by contribution. The tax calendar shows the outstanding annual difference from recorded PKK payments and the remaining confirmed credit after refunds and reallocations. Other upload forms remain in the tax roadmap. [Tax requirements and sources](requirements/tax.md) · [Tax roadmap](roadmap.md#croatian-tax-management)

## j.d.o.o. development scope

- The company profile records the court registry, bank and management particulars and capital. Use a separate Community installation for each taxpayer/OIB. The administrator can assign and revoke individual bookkeeper access.
- Enter zero or balanced opening positions with references and linked open items for receivable and payable balances. The chart provides suggested posting accounts and supports custom general accounts.
- Issued EU and non-EU service invoices post as of the service date. A confirmed accounting rate can differ from the rate recorded on the invoice. Full credits of unpaid invoices post separately. Operator-recorded domestic supplier and externally issued sales documents carry source PDF or XML and a channel reference, with a separate external fiscalisation reference when applicable.
- Import a documented CSV for one EUR bank account and allocate each line to open items or a general offset account. Matching records partial settlements and realised exchange differences. The journal and CSV trial balance report EUR balances and movements. Manual journals support linked reversals.
- **Domestic invoicing and VAT.** Prepare domestic EUR UBL 380 invoices at Croatian rates of 5%, 13% or 25% or with the small-enterprise exemption. Import supported supplier UBL, retain the original XML and its digest, and record exchange and fiscalisation references independently. Download unsigned issue, receipt, rejection and collection requests. Bank transfer collections come from allocated bank lines. Record JIR and ZKI from externally fiscalised consumer or eligible Article 39 receipts. The public procurement workflow records the buyer and order references for handoff. The monthly PDV, PDV-S and ZP workpaper covers the supported domestic transactions and general-rule EU and non-EU services. It marks sources that need review. The calculation uses operator-confirmed classifications, chargeability dates and deductions.
- **Payroll.** Administrators can maintain worker and director insurance profiles and calculate ordinary monthly wages and employer costs. The supported calculation uses supplied PK and local rate evidence. It includes the 2026 minimum contribution base for directors employed by the company and accepts a separately evidenced 2027 base. Post a balanced batch, download an individual calculation PDF and a JOPPD CSV workpaper, and record an external filing reference. A reversal preserves the original batch.
- **Annual close.** Maintain a straight-line asset register and weighted-average stock movements and counts. Check those balances against the ledger and review unposted bank lines. Map the trial balance, work through the corporate tax bridge and lock the year when posting the result. The operator supplies evidence for tax adjustments and the rate at an exact EUR 1 million of revenue through 2026. CroLedger applies the inclusive 10% limit to calendar tax years from 2027. Record the approved reserve allocation and archive the separate Fina statistical and disclosure acknowledgements. Export PD and GFI CSV workpapers.

The current scope requires an external invoice and filing route. Remaining work includes AS4, AMS and MPS, signing and official conformity, direct F1 issuance, missing-recipient reporting and structured adjustments and prepayments. The CSV workpapers give source figures for review and preparation of the applicable statutory forms. Statutory JOPPD, PDV, PD and GFI-POD upload files, broader payroll and insurance cases, year-end corrections, formal ledger signatures, and multisite or multi-account reconciliation are open. [Company requirements](requirements/jdoo.md) · [Official sources](compliance/jdoo-sources.md) · [Conformity runbook](compliance/conformity-testing.md)

## Verification on 3 December 2026

- The .NET solution and Angular production bundle built. Angular strict TypeScript checking passed.
- The Windows launcher served the Angular assets, authenticated application routes and first-run setup over loopback. PostgreSQL 18.7 applied the initial EF migration.
- An HTTP smoke test on a fresh PostgreSQL database verified administrator setup, draft edits and monthly duplication, PDF generation and stored digest, issuance retry, idempotent partial payment, GBP 600 converted to EUR 705, annual turnover and CSV export, and a linked full credit.
- Docker is unavailable on the development machine. Compose execution and Linux packaging remain unverified. The initial local NuGet transport could fetch packages but had no vulnerability data.

## Verification on 4 December 2026

- The ordinary-invoice requirements now cover general-rule cross-border B2B services. The German/EUR and UK/GBP demos exercise different VAT treatments. Current support covers EUR, GBP and USD. Invoice conversion and receipt conversion store separate rate evidence.
- The .NET release build, 22 xUnit cases, the Angular production build and strict TypeScript checking passed.
- An isolated PostgreSQL test issued and inspected German EUR, UK GBP and US USD PDFs. It checked the EU VAT IDs and reverse-charge wording, the EUR equivalent for foreign-currency invoices, missing IDs and rates, conflicting territories, separate receipt conversion, and legacy drafts and PDFs. It also checked a full credit from a legacy invoice with an operator-provided original exchange rate.
- A Playwright browser check exercised the two demo actions and edited a draft to USD with a manual invoice rate before issuance and PDF download.
- The NuGet advisory check reported zero vulnerable packages after pinning the PDF stack's PKCS dependency to 10.0.15.
- The company API release build, 29 xUnit cases, the Angular production build and strict TypeScript checking passed.
- Isolated PostgreSQL checks covered initial migrations, EUR 1 of opening capital, EU and non-EU sales, a full credit, supplier and externally issued invoice evidence, repeated CSV import, partial and split settlements, realised FX and a balanced EUR 2,211 trial balance. Bookkeeper restriction and revocation and the obrt receipt and turnover path also passed.
- Browser checks covered first-run company setup over HTTPS, opening books, uploading an XML source document, issuing an EU invoice, importing and allocating a bank line, and viewing the posting and trial balance at desktop and mobile widths. A VAT-registered fixture posted deductible input VAT and verified allocation retries with equivalent decimal formats. The company PDF was checked for the registry, bank, management, share capital and EU VAT details.
- The company operations build passed with 39 xUnit cases, the Angular production bundle and strict TypeScript checking. An isolated PostgreSQL run covered mixed-rate issue and receipt, duplicate import, rejection, external F1 evidence, EU service acquisition and ZP, and bank allocation and collection reporting. The obrt smoke test issued an ordinary non-EU invoice and recorded an idempotent EUR 705 receipt for turnover.
- The offline schema checks used synthetic data. The issue, receipt, rejection and collection bodies passed the published XSDs with a temporary structural signature fixture. The mixed-rate and exempt UBL examples passed the applicable schemas and Croatian Schematron. The CEN validator raised advisory warnings for Croatian extension fields. [Fiscal artefacts](compliance/fiscal-artifacts.md)
- The company fixture also posted an ordinary wage batch, downloaded a payslip PDF and recorded a JOPPD acknowledgement reference. It calculated depreciation and weighted-average stock values, matched the stock count, posted corporate tax and legal reserve entries, locked the financial year and archived a Fina statistical acknowledgement. Role checks covered access to payroll, authority to close the financial year and revocation of a bookkeeper.
- Browser smoke checks opened all five company operation pages and selected a matched bank receipt. A PostgreSQL restore into a separate test database reproduced the original XML hashes, the annual snapshot and the Fina acknowledgement bytes.

## Verification on 5 December 2026

- The renamed .NET solution restored from its lockfiles, built in release configuration and passed 39 tests. The renamed Angular project built and passed strict TypeScript checking.
- Docker Compose validated the default configuration and the configuration for adopting an existing demo's volumes and database settings.
- The renamed app ran against existing obrt and company databases. A synthetic company fixture accepted the prior configuration keys, preserved the archived eInvoice digest and closed year, and issued a new PDF. Browser checks verified the CroLedger name, restored language preference and renamed session cookies.
- The roadmap now includes accounting coverage for flat-rate and other small sole traders, j.d.o.o. and small d.o.o., plus optional AI assistance for eligible ChatGPT Plus users. [Requirements](compliance/requirements.md)

## Verification on 6 December 2026

- The phase4 HR eDelivery test delivered a synthetic domestic B2B invoice over loopback HTTPS and verified the signed AS4 receipts for the original delivery and the exact replay. The receiver verified the sender certificate and accepted the original SBD bytes once.
- A fresh CompanyDemo on PostgreSQL accepted the extracted UBL twice under the same AS4 reference and produced one archive entry with one exchange reference. The downloaded UBL matched the submitted bytes and digest.
- The fixture and extracted invoice matched after XML canonicalisation and passed the published Croatian UBL schema. The fixture passed the Croatian Schematron. The CEN validator reported zero errors and three advisory warnings. The .NET solution passed all 39 tests. [AS4 reproduction](../tests/as4-spike/README.md) · [Fiscal artefacts](compliance/fiscal-artifacts.md)

## Verification on 10 December 2026

- The .NET 10.0.405 SDK restored both test projects from lockfiles. The Release build completed without warnings and all 39 unit tests passed.
- The opt-in MCP test passed against two isolated PostgreSQL databases. A compatible client discovered the tools, verified the EUR 705 recorded turnover and compared company invoice balances with the app API. The test rejected missing or expired tokens, incorrect issuers and audiences, missing scope, browser cookies, unexpected origins and another business ID. It verified that revoking a local bookkeeper prevents further MCP access. [MCP preview](architecture/0003-chatgpt-google.md#local-read-only-preview)
- NuGet reported no known vulnerable dependencies in either the API or integration-test project with the Microsoft.Bcl.Cryptography 10.0.16 pin. [Security advisory](https://github.com/advisories/GHSA-jhxf-6qff-p2jg)
- Docker Compose built the app and Angular bundle, started a fresh PostgreSQL instance and reached healthy status. The smoke test completed administrator setup, issued a synthetic EU invoice and downloaded its PDF. The container used ASP.NET Core and .NET 10.0.16.

## Tax verification on 10 December 2026

- The Release build ran without warnings. All 56 unit tests and both PostgreSQL integration tests passed. Angular strict TypeScript checking passed.
- The tax integration test applied the new migration from the preceding schema, checked sign-in and antiforgery, and reconciled a synthetic GBP 600 receipt at EUR 705. It rejected a lower confirmed non-cash amount and a period omitting the receipt. The saved PO-SD returned EUR 203.40 of tax and EUR 53.40 to pay after confirmed advances. Retries kept the original report XML and PDF acknowledgement byte-for-byte.
- A fresh Compose demo passed the Croatian and English browser check at mobile width. It calculated a six-month period with a confirmed regional reduction, showed EUR 68.85 of tax and EUR 11.15 of overpayment, exported PO-SD and archived a synthetic submission acknowledgement. The downloaded XML passed Porezna's published PO-SD v3-0 schema offline. The authorised ePorezna import and business-validation check remains open. [Tax sources and format](requirements/tax.md#po-sd-for-2025-and-2026)
- The company income-tax tests covered EUR 1 million and one cent on either side under the 2027 rule. The 2026 calculation continued to require an evidenced rate at the exact boundary. [NN 142/2026, Arts. 4 and 9](https://narodne-novine.nn.hr/eli/sluzbeni/2026/142/1786)

## KPR verification on 10 December 2026

- An isolated Compose install upgraded from the previous PO-SD build with a linked GBP 600 receipt at EUR 705 and an already saved PO-SD. The receipt and the saved XML bytes survived the upgrade.
- The mobile-width browser check in Croatian and English recorded and corrected a standalone cash receipt, downloaded the KPR CSV, copied both totals to PO-SD and verified the review flag on the prior report after the KPR changed.
- The PostgreSQL integration test covered evidence-backed USD conversion, excluded receipts, duplicate references across entry paths, idempotent corrections and reuse of a reference after reversal. It verified that a linked correction restored the invoice balance and that the KPR and PO-SD used the new cash and non-cash amounts. A downgrade attempt with KPR history preserved the entries and totals. [KPR workflow](requirements/tax.md#turnover-book-in-croledger)

## Revolut GBP verification on 10 December 2026

- A fresh Compose demo at mobile browser width issued a synthetic UK invoice, imported its GBP 600 receipt and two review items, matched the receipt at a synthetic rate of EUR 1.175 per GBP and marked the invoice paid. A repeated import reported zero new and three existing rows. The KPR CSV contained one EUR 705 non-cash receipt. The downloaded PO-SD XML contained EUR 705 of non-cash receipts and passed the published Porezna v3-0 schema offline. The browser check exercised Croatian and English labels.
- The PostgreSQL test checked UTC conversion to the Croatian date, rejected a conflicting import as a unit and preserved one receipt across simultaneous match requests. It also checked the schema rollback guard. The taxpayer's CSV format, live exchange-rate evidence and authorised verification in ePorezna remain open. [Revolut GBP workflow](requirements/tax.md#revolut-gbp-statement)

## Quarterly advance verification on 12 December 2026

- A fresh Compose demo in Edge at mobile width issued the UK invoice, carried EUR 705 from its synthetic Revolut receipt into KPR, and recorded a confirmed quarterly assessment and two PKK payments of EUR 30.00 and EUR 20.85. It copied EUR 50.85 into PO-SD. The XML showed EUR 203.40 of tax and EUR 152.55 to pay and passed Porezna's published v3-0 schema offline. After correcting an entry, the report showed the payment-change notice and its archived XML bytes were preserved. The 2027 advance calendar and both interface languages were checked.
- The Release run passed 56 unit tests and four PostgreSQL integration tests. The new integration case checked migration from the preceding schema, an authority-confirmed synthetic due date, the day boundary in Zagreb, a zero assessment, partial payments, duplicate references, concurrent payment retries, stale PO-SD review and preservation of history on rollback. Angular TypeScript checking and production build passed. [Quarterly advance workflow](requirements/tax.md#quarterly-flat-rate-advances)

## GBP payment instructions and contribution verification on 12 December 2026

- The mobile browser issued and downloaded UK local GBP, SWIFT GBP and standard EUR PDFs. Text and rendered pages confirmed the selected instructions, beneficiary, leading zeros and invoice reference. The browser matched the synthetic GBP 600 receipt by the displayed reference and produced one EUR 705 KPR receipt after reimport. A synthetic Local-mode browser entered both GBP payment methods in Settings, rejected an incomplete account number and reloaded the corrected profile. A PostgreSQL integration check preserved the issued PDF after an update to the GBP bank account. [GBP payment instructions](requirements/tax.md#gbp-payment-instructions)
- The browser recorded the synthetic 2026 monthly contribution assessment of EUR 290.98 and a 2025 secondary-activity annual assessment of EUR 296.63. It displayed a partial payment and credit on separate contribution types, kept both PKK versions after correction and left the confirmed PO-SD advance reconciliation usable. The exported PO-SD passed the published v3-0 schema offline. The Release run passed 58 unit tests, five PostgreSQL integration tests, Angular TypeScript checking and Angular production build. [Flat-rate contributions](requirements/tax.md#flat-rate-contributions)

## Tax calendar verification on 12 December 2026

- A mobile-width Compose demo showed a partially paid advance due in January of the next year, an open contribution balance of EUR 59.58, a contribution awaiting PKK reconciliation and the unconfirmed 2026 PO-SD deadline. It recorded and revised the deadline, preserved the previous date and evidence, and opened the corresponding PO-SD year through the calendar link.
- The browser recorded a synthetic 2025 PO-SD filing acknowledgement. The calendar showed the filed state and EUR 152.55 to reconcile on the filing date. The XML passed the published v3-0 schema offline. The PostgreSQL test checked the date boundary in Zagreb, concurrent deadline retries, multiple archived filings and history protection on rollback. All 58 unit tests and six PostgreSQL integration tests passed. [Tax calendar](requirements/tax.md#flat-rate-tax-calendar)

## Annual PO-SD settlement verification on 12 December 2026

- The mobile-width demo in Edge took EUR 50.85 of recorded quarterly advances into a 2025 PO-SD with EUR 152.55 due. After recording filing evidence, a EUR 100.00 PKK payment left EUR 52.55 in the calendar and the second payment settled it. Duplicate references were rejected across quarterly and annual payments. A correction restored the partial balance and retained the reason. Both interface languages were checked. The archived export matched its original hash and passed Porezna's published v3-0 schema offline.
- The Release run passed 58 unit tests and seven PostgreSQL integration tests. The new integration case checked migration with an existing quarterly payment, concurrent retries, corrections, unchanged PO-SD data and quarterly totals, multiple recorded filings and payment history protection on downgrade. Angular TypeScript checking and production build passed. [Annual PO-SD settlement](requirements/tax.md#annual-po-sd-settlement)

## PKK credit verification on 13 December 2026

- The mobile-width demo in Edge took quarterly advances into a 2025 PO-SD with EUR 80.00 of credit. It confirmed the opening balance on PKK, recorded a EUR 30.00 refund and a EUR 20.00 reallocation, and displayed EUR 30.00 of remaining credit in the calendar. Duplicate references and amounts above the available balance were rejected. Corrections retained the original posting and opening balance evidence. Both interface languages were checked. The archived export retained its original hash and passed Porezna's published v3-0 schema offline.
- The Release run passed 58 unit tests and eight PostgreSQL integration tests. The new integration test applied the migration with existing advances, distinguished the filed refund amount from the confirmed PKK balance and verified that concurrent postings could only use the available credit once. It checked the preserved advance totals, KPR and archived XML, plus multiple filings and downgrade protection. Angular checks and production build passed. [Refunds and reallocations](requirements/tax.md#annual-tax-credit-refunds-and-reallocations)

## PO-SD filing review verification on 13 December 2026

- The mobile-width demo in Edge reviewed three synthetic submissions. The calendar used the selected amendment's EUR 102.55 difference and the evidenced due date. A EUR 40.00 payment left EUR 62.55. A further recorded submission prompted review again, preserved the earlier decision and accepted a new confirmation with an unset due date. The previously filed XMLs matched their original hashes and passed the published v3-0 schema offline.
- The Release run passed 58 unit tests and nine PostgreSQL integration tests. The filing review case covered concurrent retries with reordered filing IDs, changed submissions, missing or recorded due dates, payment and credit scope, original archive retention and protection of the review history on downgrade. Angular TypeScript checking and the production Compose build passed. [Reviewed PO-SD filings](requirements/tax.md#reviewed-po-sd-filings)
