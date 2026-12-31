# CroLedger Import Format 1.0

### Optional discounts in CLIF 1.0

[Example with both levels](../examples/clif-discount.json). Use a positive discountAmount in document currency, a discountPercent from 0 to 100, or both for a single reduction. When both are present the amounts must agree. Keep the original quantity and unitPrice. Round each product and each percentage reduction to two places, half away from zero. lineTotal and the original line-level total both mean the amount after the line discount. If supplied they must match. Apply the document reduction to the sum of discounted lines, then add the stated tax. A document discount needs lines. Never infer a different date from a filename or adjust an inconsistent price. Discrepancies stay in preview for review and cannot be transferred as receivables. An Excel source alone suffices.

[JSON Schema](../../src/CroLedger.Application/Imports/clif-1.0.schema.json) · [Minimal workflow example](../../src/CroLedger.Application/Imports/example.json) · [All nine sections](../examples/clif-complete.json) · [Trade roadmap](../obrti.md#o05-statements-collections-and-refunds)

## Scope and workflow

CLIF is the interchange format for historical records. An exporter or a person can prepare it from a spreadsheet, a PDF or another application. O05.1 defines the contract. O05.2 stores reviewed proposals separately from the taxpayer's books. A proposal has no accounting, issuance or payment effect. The app does not contact a bank, ChatGPT, a tax portal or any URL in the file.

1. Sign in as administrator and open **Import**. Download the example and schema. In the demo trade, use the synthetic example unchanged. In a real installation use the active taxpayer's details and verified business data.
2. Select the JSON file and choose **Preview file**. Inspect the taxpayer, counts, totals by section and currency, individual source references, and **All fields** for each record. Array indexes in error paths start at zero. Fix problems in the source or conversion, then preview again.
3. Review any conflicts against the existing evidence. Any error blocks the entire confirmation. A review alone writes nothing. Confirm only when the new proposals are correct.
4. **Import history** lists the submission time, actor, SHA-256, new and skipped counts. Its download contains the byte-exact submitted JSON, including any skipped rows. Keep original statements and invoices separately. The JSON references them by name and location. It does not contain those files.

The example shows a December GBP 4,000 invoice and a January GBP 3,999 incoming transfer. The richer example proposes a partial payment. These are independent records. The review does not write off the difference, decide the tax year, book a receipt or generate a new invoice.

## O05.6 · Preparing an invoice with ChatGPT

In **Import**, expand the Excel/PDF guide. Download the schema, copy the instructions and attach only an authorised, redacted copy of the invoice in your chosen external service. CroLedger copies static text only. If clipboard access is denied, use the selected text. Do not copy real data into public support channels. Restore redacted values locally and check each required field against the original before preview.

Use the same synthetic sale for these three manual extraction cases. The trade has the demo OIB from the example. Invoice SYN-23 was issued on 22 December 2025 to Example UK Ltd in GB. The only line is Software development, 20 units at GBP 200.00. The invoice total is GBP 4,000.00.

| Layout | Location | Review check |
| --- | --- | --- |
| list.xlsx | Sales!A2:J2 | Read the row under invoice, date, customer, country, currency, description, quantity, unit price, tax and total headers. |
| form.xlsx | Invoice!A1:F22 | Read the header and customer block, item row and bottom total. Ignore the repeated subtotal. |
| invoice.pdf | Page 1, row 8 | Read the line once. Preserve the invoice date separately from any payment date. |

Expected CLIF is the [minimal example](../../src/CroLedger.Application/Imports/example.json) with only business and invoice data under the format and version header. Omit transactions and vary sourceFile and sourceLocation as above. The [browser regression](../../src/croledger-web/e2e/demo.cjs) tests these expected outputs, both language variants, manual copying, a one-cent error, an ambiguous date and duplicate proposals. This does not test a live AI model or parse original spreadsheets or PDFs. Use the dedicated Revolut path for supported bank statements.

## Transfer after proposal review

In a trade installation open **Import history → Transfer to register**. The [O05.3 workflow](o05-3-historical-import.md) applies only newly accepted invoice and opening balance rows. Attach separate originals or record a missing-source reason. A historical settlement reduces the opening receivable only. Do not treat it as a bank match or a posted cash receipt. The submitted JSON and proposal identities remain immutable.

## File contract

- One UTF-8 JSON object, optional UTF-8 BOM, up to 1,000,000 bytes, 1,000 top-level records in total and 100 lines per document. No comments, repeated keys, undeclared properties, nulls or empty sections. Omit unknown optional fields. Use exact field names and preserve identifiers, including leading zeroes.
- Use `"format": "CroLedger"`, `"version": "1.0"`, `business` and at least one array below. The schema targets JSON Schema draft 2020-12. Unsupported versions are rejected. Only the embedded schema is used at runtime. All references are local.
- `business` requires `oib` (11 digits as text) and `form` (`obrt`, `jdoo`, `doo`). Optional fields are `name` and, for trades, `regime` (`flatRate` or `income`). The regime is descriptive. It cannot change a confirmed tax timeline. Only the currently supported installation forms `obrt` and `jdoo` can confirm records. The schema reserves `doo` for the future company profile. The installation checks the OIB and legal form. Never use the demo OIB in production.
- Every record needs a `sourceFile` basename. Add `sourceLocation` for the sheet and cells or the page and row. Keep the original evidence. Never fabricate missing amounts, IDs, dates or rates. If extraction is uncertain, list the affected names in `uncertainFields`. The app blocks confirmation until the operator verifies them and removes the flag. Missing mandatory fields also block confirmation.
- Use decimal strings with a period and no separators or exponents. Money supports up to 13 integer digits and two fractional digits, quantities and unit prices up to six fractional digits, and exchange rates up to eight. Use ISO-style uppercase two-letter country and three-letter currency codes. The schema checks their shape. Dates use `YYYY-MM-DD` from 2000 to 2099. Use the calendar date in Zagreb for completed bank transactions.
- String fields are plain data. Trim surrounding whitespace, omit control characters and never include credentials. Identifiers are case-sensitive. Normalise GUID bank IDs to the canonical hyphenated representation.

## Customer directory

Administrators can open **Customers → Import customers** to upload or paste a CLIF file. Download the example, replace the synthetic issuer OIB and legal form, and keep the same customer `id` across exports. Use a distinct identifier for each source record. A name on an invoice alone does not provide a customer record. The optional ChatGPT instructions are plain text. Review what you choose to share externally.

The whole file must pass CLIF checks. Only the `customers` section can enter the directory from this page. To use proposals already saved by the general importer, open **Import history → Import customers** on the batch. The customer page never applies invoice, balance or receipt proposals.

1. Review names, addresses, country and identifiers. Currency, language and payment terms start from the taxpayer profile. Check the proposed business identifier against the source. Set customer type, tax establishment and VAT ID only when known.
2. Complete missing fields and select the rows to add. Similar names in the same country or matching identifiers require review. Existing contacts are never overwritten. Skip a potential duplicate and verify the existing record in Customers.
3. Choose **Check selected customers**, review the selection and confirm. Changing the selection or editing a row requires a new check. If another user has imported the same customer, repeat the preview.

The direct import keeps the source identity, fingerprint, source reference, actor and time for each imported customer. Keep your original file. The general import archive remains independent. Back up before applying the additive `ImportCustomers` migration. Reverting the migration drops the source links, so restore a matching backup before retrying an import.

## Sections and identities

All sections are optional individually. The table omits the common provenance fields. See the schema for optional fields, allowed values and size limits.

| Section | Required business fields | Identity within this taxpayer |
| --- | --- | --- |
| `customers`, `suppliers` | id, name, country | Section and stable source ID |
| `invoices` | number, issueDate, customer, country, currency, total, lines | Issue year and number |
| `expenses` | number, issueDate, supplier, supplierId, currency, total | Supplier ID, issue year and number |
| `transactions` | bank, account, transactionId, date, currency, amount, fee, type | Bank namespace and stable transaction ID |
| `payments` | bank, transactionId, invoiceNumber, invoiceIssueDate, currency, amount | Transaction plus invoice year and number |
| `exchangeRates` | date, currency, eurPerUnit, provider | Provider, date and currency |
| `openingBalances` | account, date, currency, amount | Account, date and currency |
| `taxRecords` | id, form, from, to, amount, currency | Stable record ID, distinct for corrections |

### Amounts and links

Each invoice line requires `description`, positive `quantity` and nonnegative `unitPrice`. An optional line `total` is the net line amount. Round each product to cents, midpoint away from zero, then sum and add optional document `tax` (default zero) to obtain the positive gross `total`. Expenses use the same check when lines are provided. Resolve discounts and credits outside this positive invoice profile. A due date cannot precede issue.

Use the lowercase bank namespace `revolut` for Revolut. Other bank namespaces must identify an ID space with unique transaction IDs. Preserve provider IDs across overlapping exports. Each transaction has a signed nonzero gross amount, a separate nonnegative fee in the same currency and a type of `transfer`, `exchange`, `internal`, `refund`, `fee` or `other`. An independently booked fee is a negative fee transaction with zero separate fee. Do not count the same fee twice. Files lacking a stable transaction ID need reconciliation before conversion.

A payment is a proposed allocation. The current review checks explicitly supplied links against matching rows in this package, including currency, invoice date, positive incoming transfer and cumulative limits after deduplication. Use a single allocation per invoice and transaction pair. Standalone references, previously staged allocations, real account balances, counterparty matching, fee treatment, refunds, FX evidence and posting eligibility require a later reconciliation step. The review never infers a link from equal amounts.

### Replays and audit

Within a file and across saved proposals, the same identity and equivalent financial data count as a duplicate. Property order, decimal trailing zeros, GUID spelling and source locations do not change the comparison. Text and line order matter. A changed record with the same identity blocks confirmation. Distinct bank transaction IDs remain distinct even when amounts match. The review also checks existing issued invoices, electronic sales, archived domestic sales and the existing Revolut GBP register using their available shared fields. Other books require their own downstream reconciliation.

Confirmation repeats validation and duplicate checks inside the installation lock. A changed preview with new records must be reviewed again. A replay with no new rows creates no batch. The database binds each new identity to its batch, section and zero-based position. The active taxpayer identity becomes fixed once proposals exist. There is no overwrite or deletion workflow for saved proposals in O05.2.

## Local API

Administrator session required. POST requests require the normal CSRF header. The API accepts a file object containing `name` and base64 `content`, so duplicate keys and original file bytes survive transport.

| Method and path | Purpose |
| --- | --- |
| GET `/api/imports/schema`, `/api/imports/example` | Download the embedded contract and synthetic example |
| POST `/api/imports/preview` | Submit the file object. Inspect rows, issues, totals, SHA-256 and review token |
| POST `/api/imports/confirm` | Send the unchanged `file`, returned `review` and explicit `confirmed: true` |
| GET `/api/imports/history?page=1` | Read the newest 20 batches, then request subsequent pages |
| GET `/api/imports/{id}/original` | Download the saved JSON after integrity verification |

[Reader tests](../../tests/CroLedger.UnitTests/ClifTests.cs) · [PostgreSQL and API tests](../../tests/CroLedger.IntegrationTests/ImportReviewTests.cs)
