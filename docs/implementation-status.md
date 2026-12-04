# CroLedger implementation status

## Repository assessment

The workspace contained the implementation brief and no application code or Git metadata. The first milestone is an ordinary-invoicing vertical slice with a synthetic UK software-services customer, PostgreSQL persistence and a self-hosted web/API container.

## Milestones

- [x] **A1** Pin the build, apply the initial PostgreSQL migration, and implement administrator setup, taxpayer and customer records.
- [x] **A1** Create, edit, duplicate and issue EU and non-EU general-rule B2B service invoices. Render and store the issued A4 PDF.
- [x] **A1** Record bank receipts with operator-supplied EUR conversion evidence. Inspect and export tracked turnover.
- [ ] **A1** Verify a Docker Compose build and start. Extend the xUnit coverage with PostgreSQL integration and Playwright tests in the repository.
- [ ] **A2** Close remaining ordinary-invoicing coverage, including independent receipts, accounting corrections and validated KPR coverage.
- [x] **B** Pin official Croatian CIUS, rule and validator artifacts and implement a UBL 2.1 mapping for ordinary domestic company invoices. [Artifact register](compliance/fiscal-artifacts.md)
- [ ] **C** Run an offline AS4 interoperability spike, then add direct exchange, fiscalisation and eReporting.
- [ ] **D** Verify operational and Azure deployment assets. Official conformity and production activation require the taxpayer.

See the [requirements register](compliance/requirements.md) and [source register](compliance/sources.md).

The [j.d.o.o. requirements](requirements/jdoo.md) and [official source register](compliance/jdoo-sources.md) define the company accounting and compliance workstream.

## j.d.o.o. development scope

- The company profile records the court registry, bank and management particulars and capital. Use a separate installation for each OIB. The administrator can assign and revoke individual bookkeeper access.
- Enter zero or balanced opening positions with references and linked open items for receivable and payable balances. The chart provides suggested posting accounts and supports custom general accounts.
- Issued EU and non-EU service invoices post as of the service date. A confirmed accounting rate can differ from the rate recorded on the invoice. Full credits of unpaid invoices post separately. Operator-recorded domestic supplier and externally issued sales documents carry source PDF or XML and a channel reference, with a separate external fiscalisation reference when applicable.
- Import a documented CSV for one EUR bank account and allocate each line to open items or a general offset account. Matching records partial settlements and realised exchange differences. The journal and CSV trial balance report EUR balances and movements. Manual journals support linked reversals.
- **Domestic invoicing and VAT.** Prepare domestic EUR UBL 380 invoices at Croatian rates of 5%, 13% or 25% or with the small-enterprise exemption. Import supported supplier UBL, retain the original XML and its digest, and record exchange and fiscalisation references independently. Download unsigned issue, receipt, rejection and collection requests. Bank transfer collections come from allocated bank lines. Record JIR and ZKI from externally fiscalised consumer or eligible Article 39 receipts. The public procurement workflow records the buyer and order references for handoff. The monthly PDV, PDV-S and ZP workpaper covers the supported domestic transactions and general-rule EU and non-EU services. It marks sources that need review. The calculation uses operator-confirmed classifications, chargeability dates and deductions.
- **Payroll.** Administrators can maintain worker and director insurance profiles and calculate ordinary monthly wages and employer costs. The supported calculation uses supplied PK and local rate evidence. It includes the 2026 minimum contribution base for directors employed by the company and accepts a separately evidenced 2027 base. Post a balanced batch, download an individual calculation PDF and a JOPPD CSV workpaper, and record an external filing reference. A reversal preserves the original batch.
- **Annual close.** Maintain a straight-line asset register and weighted-average stock movements and counts. Check those balances against the ledger and review unposted bank lines. Map the trial balance, work through the corporate tax bridge and lock the year when posting the result. The operator supplies evidence for the tax adjustments and the rate at an exact EUR 1 million of revenue. Record the approved reserve allocation and archive the separate Fina statistical and disclosure acknowledgements. Export PD and GFI CSV workpapers.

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
