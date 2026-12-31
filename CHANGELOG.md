# CroLedger changelog

This log starts with the current development cycle. See the [implementation status](docs/implementation-status.md) for verification details and the [roadmap](docs/roadmap.md) for planned work.

## Unreleased

### Added

- Import selected [CLIF customers](docs/requirements/clif.md#customer-directory) from a file, pasted JSON or saved proposals. Migration `ImportCustomers` adds source links to prevent duplicate customers. Back up the database before upgrading (#150).

- Replaced the browser extension with optional [direct owner lookup](docs/requirements/registry-lookup.md#direct-owner-lookup) in first Local setup. Live access remains unverified and disabled by default. Local documents and manual entry remain available. No database migration (#109).

- First setup includes a bilingual [Trade Register simulation](docs/requirements/registry-lookup.md) with six offline scenarios and an editable sample form. It uses fictional data and leaves the taxpayer profile unchanged (#109).

- First setup accepts a [single-owner trade certificate](docs/requirements/registry-lookup.md) for private local lookup or upload with review. Live owner lookup remains unverified (#109).

- Shared bilingual setup sections, field guidance and an optional review of prior invoices, open items and bank statements (#127, #128, #129). Existing trades can manage payment accounts in Settings. No migration or automatic posting.

- [Croatian–English accounting glossary](docs/glossary.md) and English editions of the sole trader guides. Croatian editions remain available from the language links (#130).

- Guided HR/EN trade setup with a copyable ChatGPT template, field review links, tax history and multiple bank accounts. Choose a payment account per customer or invoice and a future due date. Existing JSON records remain readable. No database migration (#125).

- First setup checks the trade owner OIB and fills name and address from matching local Trade Register extracts after a valid check digit (#109).

- Add a separate, reviewed setup JSON for sole traders and bank-only updates. Sole traders can use international IBANs. Company validation is unchanged (#113).

- Validate and show discounts and original line totals on imported invoices (#114).

- Verify the original PO-SD XML, filing attachment and receipt identity after a PostgreSQL restore (#40).

- Verify both unpaid and partially collected GBP invoices against the exported opening balances (#78).

- Open the monthly tax review from the dashboard, inspect payments and check statement date coverage (#91).

- Trace saved PO-SD totals to KPR entries, statement allocations and later corrections (#90).

- **UAT-003.** Preview Croatian trade extracts or optionally request company data from the Court Register. Apply selected details in setup, customer and partner forms. No credentials are needed for local extracts.

- **O05.13.** Link an existing credit note, standalone advance or CSV refund from an issued invoice for a flat-rate trade outside VAT. Open balances and linked evidence update without a second KPR entry. Invoice CSV gains adjusted and open columns. Back up before InvoiceAdjustments. Rollback is guarded after use.

- **O05.12.** Split a reviewed GBP credit across issued and imported invoices or link an existing receipt. The remaining balance stays visible. Back up and verify restore before applying SplitBankReceipts. Downgrade is blocked after allocations.

- **O05.11.** Classify archived CSV movements, pair exchanges and own transfers, and review evidenced GBP TOPUPs. Optional HNB quotes use an explicit application date. Back up before the BankDecisions migration. Downgrade is blocked once decisions exist.

- **O05.10.** Check statement coverage and balances against active imported openings. Optional inclusive dates on new Revolut archives and a limited MT940 reconciliation format. Existing archives remain readable with unknown periods. No schema change.

- **UAT-004.** Continue a cross-border sequence from a confirmed external number without importing old invoices. Back up before applying the ManualContinuation migration. Do not downgrade a database using manual numbering.

- **UAT-004.** Trade administrators can preview the next cross-border invoice number in settings. Existing sequences override the starting value. Preview does not reserve a number.

- **UAT-002.** Administrators can resume business and tax setup from the dashboard after saving business details. No migration.

- **O01.1.** Sole traders can review the proposed number and GBP payment route on a draft. If another invoice takes that number, reload and review before issuing. No migration. Existing API clients may supply `expectedNumber` alongside the draft version.

- **O05.6.** Copy Croatian or English instructions to prepare CLIF proposals from spreadsheet and PDF invoices. Review sensitive fields locally before importing. No automated upload or posting.

- **O05.7.** Reconcile pending GBP credits and prior settlements in the 2026 close. Trace imported balances and compare receipt IDs, cash, noncash and advances across saved PO-SD versions.

- **O05.5.** Confirm PDF credits, rank open GBP invoices and allocate confirmed Revolut payments to issued or imported invoices. Preserve partial balances, KPR corrections and overlap checks. Back up PostgreSQL before applying RevolutAllocations.

- **O05.4.** Preview and archive Croatian Revolut Business PDF and extended CSV statements. Check currency balances and duplicates before confirmation. [Usage](docs/feature-book.md#revolut-statements)

- **O05.3.6.** Protect historical transfers with reasoned reversals and dependency checks.

- **O05.3.5.** Apply reviewed CLIF invoices and opening balances atomically from the import history.

- **O05.3.4.** Continue a reviewed historical invoice series and guard number collisions.

- **O05.3.3.** Validate prior settlements and carry outstanding invoices into trade handovers.

- **O05.3.2.** Archive and deduplicate historical invoice evidence with verified downloads.

- **O05.3.1.** Add historical invoice storage and read-only trade invoice history.

- **Trade conversion (O03A.4).** Compare schedules, track provisional payments and carry forward reviewed balances on the same OIB. Explicit confirmation creates a protected profile revision and separates KPR from the working income register. Mixed-year final reporting remains blocked. [Usage](docs/obrti.md#transition-and-books)

- **Trade profiles and annual review.** Record dated activity periods, reconcile the 2026 books and retain the evidence for closing or reopening a year.
- **Domestic invoices for trades.** Review domestic invoice routes, prepare and archive UBL documents and record evidence of externally fiscalised consumer sales.
- **Historical import (O05.1–2).** Validate CLIF 1.0 files, inspect duplicate candidates and save import proposals separately from the books. See the [file specification](docs/requirements/clif.md).
- **Threshold monitoring (O03A.1).** The dashboard, KPR and tax calendar distinguish collected receipts, projected collections and reviewed domestic VAT turnover. Alerts start at 90% and distinguish reaching the limit from exceeding it.
- **Transition cases (O03A.2).** Review crossing-day amounts, exchange rates and sources, record VAT registration and track separate RPO and P-PDV deadlines. The case retains evidence of each filing stage and flags corrections after the underlying data changes. Open prior-year obligations remain visible on the dashboard and calendar. [Transition instructions](docs/obrti.md#o03a-leaving-flat-rate-taxation)
- **Accountant handover (O03A.3).** Prepare a draft or reviewed ZIP from the transition case. It includes Croatian PDF worksheets, separate outstanding receivables and payables, KPR evidence and a checksum manifest. [Usage](docs/obrti.md#transition-package)

### Changed

- [Migrate earlier environment keys](README.md#backups-and-upgrades) before upgrading. Direct API startup requires an explicit mode. Compose still defaults to Demo. Select the language again if needed (#112).

- **UAT-001.** First-run setup explains the one-time code and shows how many characters are missing from the administrator password. Authentication rules are unchanged.
- **PO-SD 2026.** New individual reports without relief show the 2027 monthly advance for bands VI and VII (EUR 150 and 270). Annual liability, settlement and archived XMLs are unchanged. Recalculate unfiled drafts and check the amount with an accountant before export. No migration.

- **O05.9.** Combined Revolut Business CSV exports now retain both sides of paired exchanges, count a repeated fee only in its charged currency and use the explicit Zagreb completion day for date-only exports. Ambiguous headers and conflicting dates are rejected. No migration or automatic changes to archived records. Review older date-only imports near midnight before reimporting.

- The personal annual reminder no longer shares a label with the statutory threshold. The annual closing review checks a conflicting full-year domestic supply assessment.
- Acknowledging a transition alert leaves the filing task open. Recording a filing or decision only updates local evidence. It does not submit a form or change the tax regime.

- The handover schedules include a `Primljeno` column between issue and due dates. Supplier invoices require a receipt date before the transition for a reviewed export. Older archived ZIP files keep their original layout.

### Fixed

- Setup and Settings now use **No end date** for the latest active tax period. Earlier periods show their insurance basis and a suggested last day that requires confirmation. Draft corrections leave saved history intact. No migration (#142).

- A later VAT registration no longer reopens an earlier RPO decision based on receipts. A change to the original trigger still prompts a correction review.
- Current and historical case details now link directly to the relevant domestic UBL and F1 records.

### Upgrade notes

- Back up PostgreSQL before upgrading. The development branch includes the EF Core migrations `TradeProfiles`, `TradeYearClose`, `TradeFiscalisation`, `ImportProposals`, `TradeSupplyReviews`, `TradeTransitionEvents` and `TradeHandovers`. The last three guard against downgrades that would discard saved reviews, case history or archived ZIP files.
- After upgrading, review the selected year in KPR. Existing receipts can produce a proposed case on first read. Historical operator actions require manual evidence.
