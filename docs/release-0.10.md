# CroLedger 0.10 · Release candidate checklist

27 December 2026 · **Not released** · Synthetic evidence only. [Release gate #79](https://github.com/mmihokovic/CroLedger/issues/79)

## Supported workflow under test

Start with the business and dated tax profile. Confirm the next invoice number, customer, place of supply and payment instructions. Issue the GBP invoice, retain the original PDF, then review the statement and allocate payments. Reconcile KPR by payment date, check monthly obligations against PKK, and open the saved PO-SD trace before external validation. Correct posted receipts by reversal. A historical report without captured sources cannot prove old bank allocations.

## Independent expectations for migration

Fixtures are separate installations. Do not add the rows together. Amounts in the third column are independent checks of the inputs in the second.

| Scenario and evidence | Inputs | Expected result |
|---|---|---|
| [Transfer](../tests/CroLedger.IntegrationTests/ImportReviewTests.cs) | 22 Dec 2025 invoice GBP 4,000. 8 Jan 2026 receipt GBP 3,999 at 1.20 | GBP 1 open. Transfer alone adds zero to KPR. Linked receipt contributes EUR 4,798.80 once in 2026. Opening GBP 5,000 is a balance, not turnover. |
| [Statements](../src/croledger-web/e2e/revolut.cjs) | PDF and CSV in either order. 31 Dec 23:00 UTC and 1 Jan local | A in 2025, B and C in 2026. Repeat adds zero. Overlap held for review. No automatic KPR entries. |
| [Invoice](../src/croledger-web/e2e/first-invoice.cjs) | GBP 1,200 less 900 paid and 125.50 credited | GBP 174.50 open. KPR increases by EUR 1,057.50 at 1.175. Credit does not change original PDF. |
| [Allocation](../tests/CroLedger.IntegrationTests/BankSplitTests.cs) | GBP 4,000 split 2,500 and 1,500 at 1.175. Another 2,600 with 100 left | EUR 4,700 then 1,762.50 after reversing first share. Restoring it and allocating another 2,500 yields 7,637.50. Two GBP 0.03 shares add EUR 0.07 in total. Concurrent replay returns the same allocations. |
| [Correction](../tests/CroLedger.IntegrationTests/FlatRateTaxReportTests.cs) | GBP 600 at 1.175 replaced by the same amount under another ID | EUR 705 before and after. The saved ID stays original, the current ID changes, and the report signals the difference. |
| [Handover](../tests/CroLedger.IntegrationTests/HandoverTests.cs) | Two GBP 1,200 invoices, 200 before cutoff, 100 on cutoff and 900 afterwards | Opening GBP 1,000 and 1,200. Flat EUR 240 and income EUR 1,200. Replaying the conversion does not post again. |

## Recovery and evidence

- The isolated Chrome/Edge-compatible browser run used a fresh demo database. Both languages, statement order and conflicts, historical invoice transfer, issue, partial collection, credit and registry previews passed. After stopping the app, a PostgreSQL 18.7 custom dump was restored into a separate database. All 58 public tables matched by row count and sorted row digests, including 6 statement archives, 1 issued document, 5 invoice events and 2 historical invoices.
- The separate PostgreSQL report test upgrades an earlier schema and restores a custom dump inside its disposable container. The API reads the same XML, acknowledgement and saved KPR from the recovered database before the identity correction. This does not test recovery of a lost server key directory.
- [Refunds and locking](../tests/CroLedger.IntegrationTests/InvoiceLinkTests.cs), [transition evidence](implementation-status.md) and [migration requirements](requirements/o05-zavrsetak.md) complement the browser checks. A single operator run of all exceptions in both languages, including a different payer, fees, own transfer, opening balances and refund, remains unverified. Repeat final KPI checks in 0.11.

## Release blockers

- [#12](https://github.com/mmihokovic/CroLedger/issues/12) Keep 2027 estimates and manual evidence for the 2026 filing deadline. The [income tax amendment](https://narodne-novine.nn.hr/clanci/sluzbeni/2026_12_142_1785.html) and [contributions amendment](https://narodne-novine.nn.hr/clanci/sluzbeni/2026_12_142_1788.html) alone do not verify the annual bases order, portal schema and transitional deadline.
- [#14](https://github.com/mmihokovic/CroLedger/issues/14) Owner only. Reconcile the actual statement and PKK and record the result of Uvezi and Provjeri privately. No filing is authorised by this checklist.
- [#66](https://github.com/mmihokovic/CroLedger/issues/66) and [#79](https://github.com/mmihokovic/CroLedger/issues/79) Require role checks, recovery of the installation state and final review of UK, EU and domestic applicability. Live fiscalisation, eInvoice exchange and portal acceptance have not been tested.
