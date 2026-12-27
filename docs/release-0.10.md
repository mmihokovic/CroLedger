# CroLedger 0.10 · Release candidate checklist

27 December 2026 · **Not released** · Synthetic evidence only. [Release gate #79](https://github.com/mmihokovic/CroLedger/issues/79)

## Supported workflow under test

Start with the business and dated tax profile. Confirm the next invoice number, customer, place of supply and payment instructions. Issue the GBP invoice, retain the original PDF, then review the statement and allocate payments. Reconcile KPR by payment date, check monthly obligations against PKK, and open the saved PO-SD trace before external validation. Correct posted receipts by reversal. A historical report without captured sources cannot prove old bank allocations.

## Invoice scope and external evidence

These are application routes in synthetic tests, not confirmation of a taxpayer’s VAT status. Verify the dated profile, service type, receiving establishment and any exceptions before issuing. A VAT identifier and registration for domestic VAT are separate facts.

| Profile | Tested behavior | Operator checks |
|---|---|---|
| UK business receiving a general-rule service in the UK | [Non-EU route](../tests/CroLedger.UnitTests/CrossBorderInvoices.cs) with local or SWIFT GBP instructions. The EU identifier pair is not required by this route. | Keep evidence of business status and establishment, contract, treatment, invoice PDF and exchange evidence. Check any UK obligations separately. |
| EU business receiving a qualifying service in the EU | EU reverse charge requires both identifiers. A mismatched territory goes to review. | Confirm VAT ID registration, retain dated [VIES](https://ec.europa.eu/taxation_customs/vies/) evidence and review PDV and ZP reporting externally. |
| Domestic business outside the VAT register | [Fiscal tests](../tests/CroLedger.IntegrationTests/TradeFiscalTests.cs) distinguish 2026 incoming electronic and outgoing ordinary invoices from 2027 electronic issuance. Domestic routing uses the profile and transaction date. | Verify partner status, applicable exceptions and channel. Preserve the structured file, delivery, fiscalisation and rejection or collection evidence. |
| Domestic consumer | Separate consumer fiscalisation path. No EU VAT ID check substitutes for fiscalisation. | Verify location, numbering, certificate, response and actual fiscal receipt externally. No live certificate or production gateway was used. |

Review references: [VAT Act, especially Articles 17 and 77](https://narodne-novine.nn.hr/clanci/sluzbeni/2013_06_73_1451.html) and the [Tax Administration guide](https://porezna-uprava.gov.hr/UserDocsImages/Regulativa/Vodici/Vodic_Fiskalizacija%202.0.pdf). Recheck amendments for the actual date. The local tax routes require the administrator. [Company users](../src/CroLedger.Infrastructure/CompanyAccess.cs) cannot be provisioned for a sole trader. Do not share administrator credentials. The [read-only integration test](../tests/CroLedger.IntegrationTests/ReadOnlyMcpTests.cs) covers separate company permissions, not delegated sole-trader access.

## Independent expectations for migration

Fixtures are separate installations. Do not add the rows together. Amounts in the third column are independent checks of the inputs in the second.

| Scenario and evidence | Inputs | Expected result |
|---|---|---|
| [Transfer](../tests/CroLedger.IntegrationTests/ImportReviewTests.cs) | 22 Dec 2025 invoice GBP 4,000. 8 Jan 2026 receipt GBP 3,999 at 1.20 | GBP 1 open. Transfer alone adds zero to KPR. Linked receipt contributes EUR 4,798.80 once in 2026. Opening GBP 5,000 is a balance, not turnover. |
| [Statements](../src/croledger-web/e2e/revolut.cjs) | PDF and CSV in either order. 31 Dec 23:00 UTC and 1 Jan local | A in 2025, B and C in 2026. Repeat adds zero. Overlap held for review. No automatic KPR entries. |
| [Invoice](../src/croledger-web/e2e/first-invoice.cjs) | GBP 1,200 less 900 paid and 125.50 credited | GBP 174.50 open. KPR increases by EUR 1,057.50 at 1.175. A second GBP 200 credit creates GBP 25.50 due to the customer. A matching refund clears it. KPR and the original PDF stay unchanged. A separate GBP 4,000 receipt with a GBP 1 fee has no allocation action. |
| [Allocation](../tests/CroLedger.IntegrationTests/BankSplitTests.cs) | GBP 4,000 split 2,500 and 1,500 at 1.175. Another 2,600 with 100 left | EUR 4,700 then 1,762.50 after reversing first share. Restoring it and allocating another 2,500 yields 7,637.50. Two GBP 0.03 shares add EUR 0.07 in total. Concurrent replay returns the same allocations. |
| [Correction](../tests/CroLedger.IntegrationTests/FlatRateTaxReportTests.cs) | GBP 600 at 1.175 replaced by the same amount under another ID | EUR 705 before and after. The saved ID stays original, the current ID changes, and the report signals the difference. |
| [Handover](../tests/CroLedger.IntegrationTests/HandoverTests.cs) | Two GBP 1,200 invoices, 200 before cutoff, 100 on cutoff and 900 afterwards | Opening GBP 1,000 and 1,200. Flat EUR 240 and income EUR 1,200. Replaying the conversion does not post again. |

## Recovery and evidence

- The isolated Chrome/Edge-compatible browser run used a fresh demo database. Both languages, statement order and conflicts, historical invoice transfer, issue, partial collection, credit and registry previews passed. After stopping the app, a PostgreSQL 18.7 custom dump was restored into a separate database. All 58 public tables matched by row count and sorted row digests, including 6 statement archives, 1 issued document, 7 invoice events and 3 historical invoices.
- The separate PostgreSQL report test upgrades an earlier schema and restores a custom dump inside its disposable container. The API reads the same XML, acknowledgement and saved KPR from the recovered database before the identity correction. A separate server-state directory receives a copy of the demo data protection keys. A synthetic protected value must open on the restored host. Lost keys are not recoverable by restoring the database alone.
- [Refunds and locking](../tests/CroLedger.IntegrationTests/InvoiceLinkTests.cs), [transition evidence](implementation-status.md) and [migration requirements](requirements/o05-zavrsetak.md) complement the browser checks. The bilingual browser run included the GBP 5,000 opening balance, own transfer, third-party credit, fee hold and refund. The browser also verified the GBP 1 shortfall after the December-to-January settlement. The API independently checked the linked KPR amount. A live operator run was not performed. Repeat final KPI checks in 0.11.

## Release blockers

- [#12](https://github.com/mmihokovic/CroLedger/issues/12) Keep 2027 estimates and manual evidence for the 2026 filing deadline. The [income tax amendment](https://narodne-novine.nn.hr/clanci/sluzbeni/2026_12_142_1785.html) and [contributions amendment](https://narodne-novine.nn.hr/clanci/sluzbeni/2026_12_142_1788.html) alone do not verify the annual bases order, portal schema and transitional deadline.
- [#14](https://github.com/mmihokovic/CroLedger/issues/14) Owner only. Reconcile the actual statement and PKK and record the result of Uvezi and Provjeri privately. No filing is authorised by this checklist.
- [#66](https://github.com/mmihokovic/CroLedger/issues/66) and [#79](https://github.com/mmihokovic/CroLedger/issues/79) Review the profile limits above before deployment. Repeat backup checks for the target installation and its access controls. Live fiscalisation, eInvoice exchange and portal acceptance have not been tested.
