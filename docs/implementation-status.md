# CroCRAP implementation status

## Repository assessment

The workspace contained the implementation brief and no application code or Git metadata. The first milestone is an ordinary-invoicing vertical slice with a synthetic UK software-services customer, PostgreSQL persistence and a self-hosted web/API container.

## Milestones

- [x] **A1** Pin the build, apply the initial PostgreSQL migration, and implement administrator setup, taxpayer and customer records.
- [x] **A1** Create, edit, duplicate and issue EU and non-EU general-rule B2B service invoices. Render and store the issued A4 PDF.
- [x] **A1** Record bank receipts with operator-supplied EUR conversion evidence. Inspect and export tracked turnover.
- [ ] **A1** Verify a Docker Compose build and start. Extend the xUnit coverage with PostgreSQL integration and Playwright tests in the repository.
- [ ] **A2** Close remaining ordinary-invoicing coverage, including independent receipts, accounting corrections and validated KPR coverage.
- [ ] **B** Pin official Croatian CIUS, rule and validator artifacts and implement UBL 2.1 mapping.
- [ ] **C** Run an offline AS4 interoperability spike, then add direct exchange, fiscalisation and eReporting.
- [ ] **D** Verify operational and Azure deployment assets. Official conformity and production activation require the taxpayer.

See the [requirements register](compliance/requirements.md) and [source register](compliance/sources.md).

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
