# CroLedger — Codex implementation brief

- **Product** CroLedger, open-source Croatian accounting, invoicing and fiscalisation for small businesses.
- **Target** Flat-rate and other small Croatian sole traders, j.d.o.o. and small d.o.o.
- **Architecture** CroLedger Community runs one taxpayer per installation. The planned CroLedger Cloud service shares managed infrastructure and isolates each taxpayer's accounting scope.
- **Licence** AGPL-3.0-only for the shared accounting application.
- **Repository and .NET namespace** `CroLedger`.
- **Container image** `croledger`.
- **Public title** CroLedger – eRačuni, fiskalizacija i poslovne knjige.
- **Brief date** 3 December 2026.
- **Cloud planning baseline** 6 December 2026. [Cloud requirements](docs/requirements/cloud.md) · [Roadmap](docs/roadmap.md)

## 1. Your task

Act as the senior engineer responsible for implementing this product. Build a maintainable, working application, not simply a design document or a collection of UI mock-ups. Start by inspecting the repository, its existing instructions and conventions. If it is empty, initialise the project. Preserve unrelated work and keep changes small enough to review.

Use English for code, identifiers, comments, commits and technical documentation. The application must default to Croatian, with English localisation available. Implement the work in the phases below, beginning with a working vertical slice. Maintain a running implementation checklist and record design decisions, verified requirements and unresolved blockers. Do not silently downgrade requirements or claim that unfinished functionality works.

CroLedger Community is customer-operated and usable without a subscription, licence key, hosted identity, mandatory telemetry or a CroLedger Cloud connection. The Compose default and upgrades keep the existing taxpayer-owned database and document state. Bringing Community to the taxpayer's own Azure subscription is an optional deployment route.

CroLedger Cloud is an optional paid managed Azure service built from the same public source. The operator provides hosting, upgrades, backups, availability and contracted support. Each customer controls and can export their business data. Keep each legal taxpayer and OIB in its own accounting boundary, with separate human accounts, memberships and billing accounts in Cloud. Offer hosted users free Corresponding Source for the actual deployed release, including applicable modifications and build instructions. [Cloud tenancy decision](docs/architecture/0002-cloud-tenancy.md) · [Licence](LICENSE)

Use CroLedger consistently in the UI, documentation, .NET identifiers and GitHub repository title. Use `croledger` for container images and lowercase resource-name prefixes. Verify naming availability before provisioning resources and comply with each Azure resource's naming rules. The [requirements register](docs/compliance/requirements.md) tracks accounting coverage, ChatGPT access and optional document and AI integrations.

## 2. Product boundaries and compliance

CroLedger Community may support the taxpayer's own access point after the applicable conformity process. CroLedger Cloud's initial live fiscal route is planned through a certified intermediary with verified scope, contracts and taxpayer authorisations. Keep manual and external handoffs available. Tie official status to the applicable production approvals and documented acceptance evidence. [Conformity runbook](docs/compliance/conformity-testing.md)

Treat the current Croatian law and official Tax Administration specifications as the source of truth. Verify the following requirements before implementing them:

- From 1 January 2026, taxpayers outside the VAT register are subject to receipt and receipt-fiscalisation obligations for qualifying domestic eInvoices.
- From 1 January 2027, they are also subject to issuance and issuance-fiscalisation requirements for qualifying domestic eInvoices.
- Support ordinary cross-border invoices for general-rule B2B services supplied to receiving establishments in other EU VAT territories and outside the EU VAT territory. Confirm the transaction's Croatian VAT scope, the receiving establishment, and the applicable tax treatment. UK software services paid in GBP are a demo scenario. The invoice currency is independent of eligibility for the domestic eInvoice workflow.
- For qualifying EU reverse-charge services, record the supplier's assigned Croatian VAT ID separately from VAT-register status, require the recipient's EU VAT ID, and print the reverse-charge wording. For services outside the EU VAT territory, confirm the applicable local treatment and invoice wording. Keep VAT and ZP reporting separate from Croatian eInvoice exchange and eReporting.
- Domestic B2B eInvoice exchange, fiscalisation of eInvoices and eReporting are separate operations. Their statuses, errors and completion must be tracked separately.
- B2C fiscalisation (F1) is a different regime. Do not offer B2C fiscalisation in the initial release or silently use an F2 workflow for consumer receipts. Show an explicit unsupported-flow message and add F1 only as a separately specified feature later.
- A self-operated access point is subject to Article 63 of the Fiscalisation Act, including conformity testing. Do not assume one installation's approval automatically extends to every fork or deployment. Document the onboarding/test process and verify the exact per-taxpayer requirements against the latest official guidance.
- Verify the legal role from the activities performed for taxpayers. A CroLedger-operated commercial intermediary is a future decision requiring explicit business approval, the applicable certificates, documentation and conformity under Arts. 59–63. Scope each authorised identity, certificate and token to its taxpayer and operation.

Implement invoice eligibility using the verified legal criteria, not merely the currency or customer country. If the required facts are ambiguous, request the missing classification information and block automatic external submission. Keep tax categories and legally sensitive wording configurable and validated. Never present unverified tax conclusions as tax advice.

## 3. Mandatory research and source control

Before writing the real F2 adapter, read the current official versions of these sources:

| Source | Purpose |
| --- | --- |
| [Fiscalisation Act, NN 89/2025](https://narodne-novine.nn.hr/clanci/sluzbeni/full/2025_06_89_1233.html) | Articles 2, 38–53, 58–64, commencement and transitional provisions; check any later amendments |
| [Tax Administration — eRačun](https://porezna.gov.hr/fiskalizacija/bezgotovinski-racuni/eracun) | Current UBL 2.1, Croatian CIUS/extensions, validator, examples, AS4, AMS, MPS, identifier list, business processes and conformity portal procedures |
| [Tax Administration — fiscalisation and eReporting](https://porezna.gov.hr/fiskalizacija/bezgotovinski-racuni/fiskalizacija-bezgotovinskih-racuna) | Current schemas, message samples, signing requirements and implementation specification |
| [Official conformity-testing procedures](https://porezna.gov.hr/fiskalizacija/api/dokumenti/105) | Own-use access point and intermediary testing processes |
| [Official KPD classification](https://web.dzs.hr/) | Official product and service classification, its applicable version and distribution terms |
| [Azure Developer CLI](https://learn.microsoft.com/azure/developer/azure-developer-cli/) | Reproducible Azure deployment |

As of this brief, the official site lists a fiscalisation/eReporting technical specification dated 26 November 2026 and a business-process description dated 19 October 2026. Fetch the latest versions at implementation time rather than freezing these dates blindly.

Create `docs/compliance/requirements.md` and `docs/compliance/sources.md`. Record document titles, revision dates, stable source URLs, relevant section references and each requirement's corresponding implementation/test. Preserve checksums of schema and validator versions where practical. Do not redistribute third-party documentation, schemas, validators or code unless their licence or terms permit it; otherwise document acquisition instructions or use an authorised download step.

Never invent service endpoints, XML namespaces, legal deadlines, KPD codes, signature rules or request/response fields. If a necessary source is unavailable, state the blocker and implement only clearly labelled abstractions and synthetic fixtures until the real specification can be verified.

## 4. Engineering stack

- Angular 22, TypeScript (strict mode), Angular Material for an accessible, practical user interface; use a compatible current Node.js LTS version.
- ASP.NET Core / .NET 10 LTS, EF Core, PostgreSQL, OpenAPI.
- Use a modular monolith with a background worker. Keep Community deployments self-contained and use managed infrastructure selectively for Cloud.
- Container-first distribution, Dockerfiles, Docker Compose, GitHub Actions, versioned container images, and Bicep plus Azure Developer CLI configuration.
- Unit and integration testing: xUnit, EF/PostgreSQL integration tests (prefer Testcontainers when supported), Angular unit tests and Playwright end-to-end tests.
- Pin compatible dependency and toolchain versions, use lockfiles, audit licences and dependencies. Prefer actively maintained libraries with compatible open-source licences. Verify .NET and Angular ecosystem compatibility before scaffolding.
- Use `decimal`/fixed-precision numeric types for money. Never use floating point for amounts or exchange rates. Store UTC timestamps with appropriately represented Croatian business dates; format money, dates and numbers using explicit locale settings.

Suggested repository structure (adapt to existing conventions):

```text
croledger/
  src/
    CroLedger.Domain/
    CroLedger.Application/
    CroLedger.Infrastructure/
    CroLedger.Api/
    CroLedger.Worker/
    croledger-web/
  tests/
    CroLedger.UnitTests/
    CroLedger.IntegrationTests/
    CroLedger.ContractTests/
    e2e/
  infra/
    azure/
  docs/
    architecture/
    compliance/
  .github/workflows/
  compose.yaml
  azure.yaml
  .env.example
  README.md
  LICENSE
  SECURITY.md
  CONTRIBUTING.md
```

Keep the domain independent of Azure, EF persistence and the Tax Administration's transport implementation. Define sensible application interfaces for invoice exchange, fiscalisation, eReporting, certificates, document storage and exchange-rate data. Prefer simple, explicit application services over unnecessary CQRS, generic repositories, message brokers or framework abstractions.

## 5. Phase A — Foundation and ordinary invoicing (first useful release)

This phase must work without any Tax Administration credentials. Complete it as an end-to-end slice, including migrations, tests and a deployable container.

### Data and configuration

- One taxpayer per Community installation and per Cloud accounting boundary. Record business name, OIB, address, VAT status, contact details, IBAN/SWIFT information, preferred invoice series, currency, language and payment terms.
- Contacts/customers: country, address, taxpayer/business identifiers where applicable, invoice language, currency and payment terms. Do not conflate an EU VAT identifier with the Croatian OIB.
- Products/services: description, quantity/unit, price, optional KPD code, tax category and exemption/reverse-charge details when applicable.
- Invoices: draft, issued, cancelled/credited and payment states. Invoice identifiers and versions must be persistent, collision-safe, auditable and configurable according to verified legal requirements.

### Features

- Create, edit, duplicate and preview a draft; finalise an invoice; create the appropriate credit/correction document without destructively modifying an issued record.
- Itemised invoices with tax, discounts, rounding and totals; validated mandatory fields, configurable legal notes and verified calculation rules.
- Download a consistent, printable A4 PDF in Croatian or English with bank transfer instructions. Show the total in EUR and retain any agreed foreign currency. Record the operator-verified invoice conversion rate, date and source separately from the receipt conversion. Do not invent fiscal identifiers or claim a PDF is a structured eInvoice.
- Store the immutable issued document, original currency and timestamps. Support customer and invoice search, filters, pagination, CSV export and invoice-paid/partially-paid tracking.
- Dashboard showing outstanding amounts and basic payment history. Provide a monthly repeat-invoice draft action; no automatic sending by default.
- KPR (Knjiga prometa) and annual flat-rate turnover tracking, based on actual correctly classified receipts and independently verified rules. Support entering receipts in GBP, recording the applicable conversion rate and EUR value, and exporting auditable data. Treat thresholds as year-specific configuration and verify the legally applicable exchange-rate source and date rule before automating it. Add HNB rate retrieval only once the official feed and rules have been verified; provide a manual override with a reason. Do not auto-file PO-SD.
- Provide demos using fictitious data. A German business/EUR/reverse-charge demo and a UK business/GBP/software-services demo must work without F2 submission.

## 6. Phase B — Croatian eInvoice format and validation

- Build the UBL 2.1 mapping from the official Croatian CIUS and national extensions. Validate both schema structure and applicable semantic/business rules using verified official rules and examples.
- Add controlled KPD selection and validation, verified identifiers, invoice/correction types, tax categories, amounts, payment instructions and any required Croatian extensions.
- Preserve original XML, validation results, specification version and the association with the underlying invoice. PDF is optional human-readable rendering; XML is the actual structured eInvoice.
- Test valid positive and negative fixtures, rounding discrepancies, missing mandatory fields, wrong code lists, corrections, multiple currencies and duplicate documents. A valid but non-fiscalised XML must never be shown as fiscalised.

## 7. Phase C — Access point, fiscalisation and eReporting

Prove interoperability early with a small technical spike, independently of the polished UI. Investigate maintained standard AS4/ebMS components (including compatible open-source gateways) and verify that the Croatian AS4 profile can actually be supported. Record the chosen component, licence, interoperability evidence and rationale in an ADR. Do not write cryptographic primitives or a general-purpose AS4 stack from scratch unless existing components demonstrably fail the official requirements and a carefully reviewed alternative is justified.

### Direct mode (self-operated access point)

- Implement AMS lookup and required registration/onboarding procedures exactly as documented; implement the taxpayer's MPS capabilities required by the official profile.
- Implement outbound and inbound AS4 delivery, standard acknowledgement and error handling, certificate trust, signature verification, recipient resolution, structured invoice validation and deduplication.
- Implement fiscalisation of issued and received eInvoices and eReporting of payment, rejection and the legally permitted cases where an eInvoice could not be issued. Keep those actions distinct from transport acknowledgement. Verify deadlines and scheduling rules rather than assuming them.
- Implement durable background processing with a PostgreSQL-backed transactional outbox or equivalent. Persist correlation IDs, attempt counters, next retry times, terminal failures and audit events. Retrying must not produce duplicate submission or invoice numbers. Handle partial failures and restarts safely; reconcile uncertain remote outcomes instead of blindly resending.
- Preserve original messages, responses and evidence according to legally verified retention requirements, provide document export and support manual reconciliation. Incoming documents must have a receive workflow, validation status, action history and an explicit rejection confirmation when applicable.
- Retain observable states such as draft, validated, exchange queued/sent/acknowledged, receipt received, fiscalisation pending/succeeded/failed, and reporting pending/succeeded/failed. Final state names and transitions must follow the actual specification. Distinguish application errors, transport errors and official acceptance or rejection.

### External intermediary and manual channels

Share channel interfaces across deployment profiles. For Cloud's initial commercial route, verify the intermediary's scope on the official list, taxpayer authorisations, API, test access, contract and fees. Record responsibility and evidence for each exchange, signature, submission, archive and reporting action. Preserve manual export and evidence intake when integration is unavailable. [Managed exchange sources](docs/compliance/sources.md#managed-hosting-and-authorised-exchange)

### Environment isolation

Support `demo`, `test` and `production` configurations. Demo is fully offline and simulated. Test uses only the official authorised test environment with the taxpayer's explicitly supplied test credentials. Production transport must be disabled by default and require explicit configuration and operator confirmation after onboarding/conformity requirements have been completed. Do not transmit genuine invoices, provision paid cloud resources, alter ePorezna registration, apply for conformity, use production credentials or enable production access without explicit user authorisation. Clearly label simulated results in every screen, export and log that could otherwise be mistaken for an official result.

Create a separate `docs/compliance/conformity-testing.md` runbook mapped to the official portal scenarios, including certificate prerequisites, access point setup, expected results, evidence, and prerequisites requiring action by the taxpayer. Official approval is a manual external milestone: report it as pending until obtained.

## 8. Phase D — Security, deployment and operational readiness

### Security and data ownership

- Require authentication and authorisation for the business UI/API; the externally reachable AS4/MPS interfaces must be separate or explicitly restricted to their protocol requirements. Verify ingress/transport trust against the official profile.
- Never store secrets in Git, embed certificate passwords in source, expose private keys to browsers or include full sensitive invoice payloads in operational logs. Use a developer-only test certificate for local fixtures. Use secure server-side certificate storage with restricted access, rotation runbooks and expiration notifications. Provide an Azure Key Vault integration using managed identity where practical; do not assume the signing library can use a non-exportable key without verification.
- Use HTTPS, appropriate authentication, anti-CSRF and XSS protections, secure sessions, least-privilege service/database accounts, safe XML parsing with DTD/external entity resolution disabled, request-size limits and safe document uploads. External protocol endpoints must reject malformed, unauthorised or unverifiable messages safely.
- Implement backup/restore and export of invoices and relevant application data, test restoration, and document retention, secure deletion and operating responsibilities. Do not enable external telemetry by default.

### Local self-hosting

The supported installation should be as simple as:

```bash
docker compose up -d
```

Provide a usable Compose configuration with PostgreSQL and any required gateway/worker components, volume persistence, health checks, automatic restart behaviour and an initial administrator setup flow. Document how to use HTTPS and a stable public endpoint when enabling direct inbound exchange. No real credentials or paid services are required for demo mode.

### Bring Your Own Cloud

Support deployment into the taxpayer's own Azure subscription and chosen EU region. Provide `azure.yaml`, modular Bicep and a minimal deployment guide. Aim for:

```bash
azd auth login
azd up
```

Offer a documented architecture based on Azure Container Apps (API/web, worker and any gateway services as appropriate), Azure Database for PostgreSQL, durable document storage, Key Vault and managed identity. Use stable HTTPS addresses and persistent storage for all business data. Keep receiving services available when direct exchange is enabled; configure suitable replica limits, do not rely on scale-to-zero for a component that must accept invoices without unexpected availability gaps, and verify AS4/MPS ingress, TLS, trust, size/time limits and certificate handling through interoperability tests before recommending production use. Provide a Linux VM plus Docker Compose as the fallback when the chosen gateway or transport requirements do not fit Container Apps.

Provide a low-cost deployment profile and identify ongoing resource charges before deployment. Build and validate the Bicep templates and record any outstanding Azure verification. Use GitHub Actions for builds, tests, image publishing and optional user-triggered deployments. The taxpayer owns and manages its Bring Your Own Cloud deployment. Obtain approval before creating billable resources.

### Managed Azure service

Follow the separate Cloud workstream for authenticated onboarding, verified taxpayer memberships, scoped data and credentials, subscription billing, backup and exit, and reusable deployment automation. Test the tenant database model first with synthetic data. Gate production on validated costs, security, lawful processing, the authorised fiscal route and explicit operator approval. [Cloud requirements](docs/requirements/cloud.md) · [Tenancy ADR](docs/architecture/0002-cloud-tenancy.md) · [Staged roadmap](docs/roadmap.md)

### ChatGPT and document integrations

Plan an authenticated, versioned MCP adapter for access from ChatGPT. Start with tenant-scoped reads and reversible drafts using existing application services. Keep in-app AI and direct Google OAuth as separate optional grants. Use a provider-neutral Document Inbox with authorised originals, provenance, explicit unknowns and CroLedger review. Verify actual Google file handoff, data handling and provider approval before live use. Reserve consequential actions for explicit authorisation in CroLedger and preserve independent manual workflows. [Integration requirements](docs/requirements/integrations.md) · [Integration ADR](docs/architecture/0003-chatgpt-google.md) · [Integration roadmap](docs/roadmap.md#chatgpt-and-document-integrations)

## 9. UX and release requirements

Make the application feel like a modern small-business tool, not an enterprise accounting package. Prefer a simple navigation: dashboard, invoices, eInvoices, customers, services, receipts/KPR, settings and diagnostics. Minimise mandatory typing, emphasise invoice status and actionable errors, include accessible keyboard navigation and a meaningful empty-state experience. All external submissions must be explicit or visibly configured.

The README must explain in Croatian and English the supported accounting and invoicing scope, outstanding capabilities, conformity requirements, quick start, deployment options, backups and the data ownership model. Use the public title and a searchable description covering Croatian small-business accounting, eInvoices and fiscalisation. Include screenshots from demo data once the UI works. Describe conformity only after it has been obtained.

Release under AGPL-3.0-only, with correct copyright and third-party notices. Do not copy proprietary MER code, GUI assets or APIs. Add vulnerability disclosure instructions, reproducible build instructions and contributor guidance. Make a clear distinction between official requirements, this project's interpretation, and deferred functionality. Describe CroLedger Cloud as planned until it completes its launch gates.

## 10. Definition of done and execution protocol

For every milestone, run and record the available builds, linters and tests. At minimum verify:

- A clean checkout builds and starts in demo mode with Docker Compose; database migrations succeed.
- A user can issue synthetic EU and non-EU business service invoices, download their PDFs, record payment and inspect receipt/turnover calculations. Verify both VAT IDs and the wording on the EU reverse-charge PDF and both currency totals on the UK/GBP PDF.
- A qualifying domestic draft generates XML validated against the pinned Croatian rules when the F2 formatting phase is implemented.
- Simulated transfer and fiscalisation results cannot be confused with real ones. Retries, duplicate inbound messages, process restarts, invalid signatures and failed validations have tests covering expected safe outcomes.
- The real protocol adapters are tested against official fixtures and, once authorised, official test services. Keep a test matrix for remaining conformity items.
- Azure deployment assets validate, persistent data survives restart, and documentation describes production activation and any still-unverified assumptions.
- No commits contain real credentials or personal data, and no secret-bearing logs or unsafe sample configurations are included.

Use the [implementation status](docs/implementation-status.md) as the current baseline. Continue the Community and shared accounting phases alongside the separately gated Cloud workstream, splitting large changes into reviewable slices and recording verification. Where an external dependency, legal interpretation, credential, service agreement or user decision blocks real implementation, record the blocker and implement independently testable work where appropriate.

The expected outcome is a real, reproducible open-source application with an ordinary-invoicing release first and a demonstrably implemented and officially testable F2 capability next. **Production certification, live transmission and paid Azure deployment are not part of unattended implementation.**
