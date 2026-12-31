**English** · [Hrvatski](README.hr.md)

# CroLedger

Open-source accounting software for Croatian sole traders and small companies. CroLedger connects invoices, bank receipts and tax records so you can trace a payment from a bank statement to the turnover book (KPR) and the annual flat-rate tax return (PO-SD).

**In development.** The current focus is on flat-rate sole traders and the transition to income-based bookkeeping. The company demo includes a general ledger for a Croatian simple limited liability company (j.d.o.o.). Broader support for other sole traders and small d.o.o. companies is planned.

[Croatian accounting glossary](docs/glossary.md) · [Quick start](#quick-start) · [Company demo](#jdoo-demo) · [Implementation status](docs/implementation-status.md) · [Roadmap](docs/roadmap.md) · [Changelog](CHANGELOG.md)

## Quick start

Start Docker, open a terminal in the repository directory and run these commands to start the CroLedger Community demo and display the one-time setup code.

```sh
docker compose up -d --build --wait
docker compose exec app cat /var/lib/croledger/state/setup-code
```

1. Open the [local demo](http://127.0.0.1:8080). On first use, enter the code and choose an administrator password of 14–128 characters. Use the language switch at the top to change the interface language.
2. On **Overview**, select **Create EU demo draft** for design services to a German customer in EUR or **Create non-EU demo draft** for software services to a UK customer in GBP.
3. Issue a sample invoice and download its PDF in English or Croatian. Record a fictitious receipt. For example, GBP 600 at EUR 1.175 per GBP adds EUR 705 to the KPR.

Use fictitious data only. Run `docker compose down` to stop the demo while keeping the database and application state.

## From invoice to tax return

In **Tax profile**, leave **No end date** checked for the current period. If your insurance basis changes, enter the last day on the previous basis and add a period starting the next day. Check both dates before saving.

**Customers → Import customers** accepts a CLIF 1.0 file or pasted JSON. Check the [customer import guide](docs/requirements/clif.md#customer-directory), fill in missing addresses and confirm the selected rows. You can also resume saved customer proposals from Import history.

CroLedger supports cross-border B2B services under the general place-of-supply rule in EUR, GBP and USD. Foreign-currency invoices show the recorded EUR equivalent.

| Task | Where to start |
| --- | --- |
| Set up a business | Review [registry details by OIB](docs/requirements/registry-lookup.md) before applying them. Confirm your tax profile and bank details separately. |
| Import existing records | In **Import**, preview the [CLIF 1.0 example](src/CroLedger.Application/Imports/example.json) and check duplicates. Confirmation saves proposals separately from the books. Review and approve the [transfer of invoices and opening balances](docs/feature-book.md#import-an-existing-business) in the import history. |
| Receive GBP payments | In **Settings → GBP payment details**, enter instructions for a UK local transfer or SWIFT. Choose the [payment route](docs/feature-book.md#revolut-gbp-payment-instructions) on the draft. |
| Match bank transactions | In **Turnover book (KPR) → Revolut statements**, review a Croatian Revolut Business PDF or English CSV and archive the original. Import alone leaves KPR unchanged. For PDF receipts, check the date and select **Add for matching**. Review the [suggested invoice and exchange rate](docs/requirements/tax.md#revolut-gbp-statement). You can split a credit or link an existing receipt. |
| Review receipts | KPR includes linked payments and standalone cash and non-cash receipts, daily and annual totals, correction history and CSV export. Review [credit notes, advances and refunds](docs/requirements/invoice-adjustments.md) separately. |
| Prepare PO-SD | In **Taxes**, administrators can copy KPR totals for [2025 or 2026](docs/requirements/tax.md#po-sd-for-2025-and-2026), review confirmed tax payments and save XML. File separately and attach the acknowledgement afterwards. |

[CLIF file format](docs/requirements/clif.md) · [JSON Schema](src/CroLedger.Application/Imports/clif-1.0.schema.json) · [Thresholds and leaving flat-rate taxation](docs/obrti.md#o03a-leaving-flat-rate-taxation)

### Tax reconciliation

- Use the [tax calendar](docs/requirements/tax.md#flat-rate-tax-calendar) to check deadlines for advances, contributions and PO-SD. Compare [contributions](docs/requirements/tax.md#flat-rate-contributions) with the tax authority’s account statement (PKK).
- In [**Quarterly advances**](docs/requirements/tax.md#quarterly-flat-rate-advances), enter confirmed charges, due dates and payments. Select **Use recorded tax payments** in PO-SD and verify the sum against the PKK.
- In [**Annual difference**](docs/requirements/tax.md#annual-po-sd-settlement), confirm the [applicable filing](docs/requirements/tax.md#reviewed-po-sd-filings) against ePorezna or the PKK. Record payments and credits. The calendar reflects [refunds and reallocations](docs/requirements/tax.md#annual-tax-credit-refunds-and-reallocations).

## j.d.o.o. demo

Use a separate Compose project on port 8081 to isolate the company’s OIB, books and demo data. In a POSIX shell, run the following commands.

```sh
CROLEDGER_MODE=CompanyDemo CROLEDGER_PORT=8081 docker compose -p croledger-company up -d --build --wait
docker compose -p croledger-company exec app cat /var/lib/croledger/state/setup-code
```

In PowerShell, use a new terminal window and run this equivalent sequence.

```powershell
$env:CROLEDGER_MODE = 'CompanyDemo'
$env:CROLEDGER_PORT = '8081'
docker compose -p croledger-company up -d --build --wait
docker compose -p croledger-company exec app cat /var/lib/croledger/state/setup-code
```

1. Open the [company demo](http://127.0.0.1:8081) and complete setup. In **Company books**, enter a reference and open the books with EUR 1 of paid capital.
2. Issue the EU and non-EU drafts from **Overview**. In **Open items**, record a supplier invoice or an externally issued invoice with the source PDF or XML and its reference.
3. In **Bank statements**, import a EUR CSV and allocate transactions to invoices or an offset account. Use the header `id,date,amount,reference`, one stable ID per transaction, ISO dates and signed EUR amounts with a decimal point. Enter opening and closing balances. The first statement starts at the opening bank balance. A EUR 600 receipt takes EUR 1 to EUR 601.
4. Review postings in **Journal** and export the trial balance. **eInvoices and fiscalisation** supports domestic UBL preparation and import, external acknowledgements and unsigned XML requests. The VAT, payroll, assets, inventory and annual close records support review and manual filing through authorised services.

[Company requirements](docs/requirements/jdoo.md) · [Implemented features](docs/implementation-status.md#jdoo-development-scope)

## Hosting and integrations

**CroLedger Community** runs on your own infrastructure with one taxpayer per installation, without a subscription or licence key. You manage deployment, upgrades and backups. Deployment in your own Azure subscription is planned.

**CroLedger Cloud** is a [planned subscription service](docs/requirements/cloud.md) on Azure. It will use the same open-source application and include hosting, maintenance, backups and support. Each taxpayer will control and be able to export their books.

A [read-only MCP preview](docs/architecture/0003-chatgpt-google.md#local-read-only-preview) is available for synthetic local demos. [Planned integrations](docs/requirements/integrations.md) include a ChatGPT plugin, a document inbox for selected uploads and authorised Google Drive and Gmail files, and optional in-app AI. Availability depends on provider approval and account access. Posting, sending and fiscalisation require explicit confirmation in CroLedger.

## Backups and upgrades

The demo listens on the local loopback interface. Back up both the PostgreSQL database containing books and original documents and the application state volume containing session keys. Direct eInvoice exchange and official conformity testing are still pending.

Before upgrading, stop writes and test a restore of both volumes separately. Keep the previous image and settings for rollback. Use the existing database, role, credentials, state directory and Compose project. Changing their names can open an empty installation.

- **Direct API or EF tools.** Rename the database setting to `ConnectionStrings__CroLedger`. For the API, explicitly set `CroLedger__Mode` to the existing mode (`Local`, `Demo` or `CompanyDemo`) and `CroLedger__StatePath` to the existing directory. For JSON configuration use the `CroLedger` section and `ConnectionStrings:CroLedger`. The API no longer guesses the mode.
- **Compose.** Use `CROLEDGER_MODE` and `CROLEDGER_PORT`. Preserve the database values in `CROLEDGER_DB_NAME`, `CROLEDGER_DB_USER`, `CROLEDGER_DB_PASSWORD` and `CROLEDGER_CONNECTION_STRING`. Use `docker compose -p EXISTING_PROJECT --env-file .env.croledger config --quiet` to check the file. Use the same options with `up -d --build --wait`. The app volume mounts at `/var/lib/croledger/state`.
- **Earlier settings.** The previous names are no longer read. For simple UTF-8 environment files run `node tools/migrate-env.cjs PREVIOUS_NAME .env .env.croledger` locally with Node.js 24. Substitute the previous application name. The tool copies the file and renames only the mode, port, state path and connection keys. It never replaces a file. Review complex values and conflicts manually. Protect both files as secrets and update the service environment too.
- **Check the result.** Sign in, select your language again if needed, and compare the taxpayer, books and original issued PDFs. If first-time setup appears unexpectedly, stop and check the mounts and connection before continuing. Restore the backup with the previous image and settings if needed.

[Development and testing](CONTRIBUTING.md) · [Product and compliance requirements](docs/compliance/requirements.md) · [Conformity testing](docs/compliance/conformity-testing.md)

## License

Copyright © 2026 CroLedger contributors. CroLedger is distributed under AGPL-3.0-only. Cloud releases will offer the Corresponding Source for the version in use.

[Source code](https://github.com/mmihokovic/CroLedger) · [License](LICENSE) · [Third-party notices](THIRD-PARTY-NOTICES.md) · [Report a security issue](SECURITY.md)
