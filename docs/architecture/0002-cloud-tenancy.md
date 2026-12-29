# ADR 0002 — Tenant data boundaries for CroLedger Cloud

Proposed for a technical spike on 6 December 2026. The candidate for the first Cloud release is shared application compute with one logical PostgreSQL database per taxpayer and a separate control-plane database. Promotion to a release architecture requires the tests below. Community and Bring Your Own Cloud use the existing single-taxpayer application model. [Cloud requirements](../requirements/cloud.md) · [Cost model](cloud-cost-model.md)

## Current implementation

- The API selects one installation mode and PostgreSQL connection at startup. `BusinessDirectory` applies migrations and expects one installation and one taxpayer record. The three existing migration families and the business services assume that scope. Invoice numbers, supplier references and other keys have installation-local uniqueness.
- First-run setup uses a local setup-code file. The administrator and bookkeeper accounts are installation-scoped. The application stores cookie protection keys under the state directory. Compose persists database and application state in named volumes.
- Existing invoice PDFs and XML and their evidence are stored in the company database. The AS4 proof used a standalone loopback test and a separate API archive check. It informs the shared exchange adapters. [Local AS4 decision](0001-phase4-as4.md)

These are the boundaries in [API startup](../../src/CroLedger.Api/Program.cs), [session setup](../../src/CroLedger.Api/SessionEndpoints.cs), [company persistence](../../src/CroLedger.Infrastructure/CompanyPersistence.cs), [database migrations](../../src/CroLedger.Infrastructure/Migrations) and [Compose](../../compose.yaml).

## Alternatives

| Model | Isolation and failure scope | Provisioning, migration and restoration | Cost and decision |
| --- | --- | --- | --- |
| Logical database per taxpayer, shared runtime, separate control-plane database | Each taxpayer has its own database role and database. PostgreSQL server capacity and shared compute are common resources, and a failure can affect tenants on the same server or app stamp. An app identity that can access several tenant credentials is a shared trust boundary. | Keep current tenant-local keys and EF model. Provision and migrate each database from a central catalogue. Pool connections selectively. Recover one tenant by logical backup or extraction from an isolated server restore. | Start with this spike. Share resources and preserve the existing one-taxpayer schema while measuring fleet overhead. |
| Shared database with tenant partition and RLS | A tenant key is required on all owned data and relationships, with database row-level security and application authorisation. Connection scope, SQL, joins, owners, migration roles, exports and caches require care. A shared table or policy defect can affect many tenants. | Rescope existing keys, foreign keys, locks and migrations. Test non-bypass application roles, policy coverage and connection reset. Tenant-only recovery requires a proven row and document extraction and replay process. | Potentially higher density. Defer while the per-database candidate meets cost and operational targets. Revisit with measured costs and a complete migration design. |
| Dedicated application and database deployment per taxpayer | A separate runtime, network, database and identities narrow the failure scope. The operator's release and support plane remains a shared control surface. | Per-tenant deployment, monitoring, upgrade and restore. Standardise IaC to limit fleet drift. Preserve tenant-specific policy and configuration. | Reserve for customer isolation, performance or contractual requirements that justify priced dedicated capacity. Avoid a full Azure environment for every standard subscription. |

Azure documents shared-server resource contention and database-level isolation trade-offs. PostgreSQL table owners and `BYPASSRLS` roles need separate handling in a shared-table design. [Azure PostgreSQL multitenancy guidance](https://learn.microsoft.com/en-us/azure/architecture/guide/multitenant/service/postgresql)

## Proposed Cloud layout

```mermaid
flowchart LR
    Operator["Cloud user"] --> App["Shared web/API"]
    App --> Auth["Tenant authorisation"]
    Auth <--> Directory["Control-plane database"]
    Billing["Verified billing events"] --> Directory
    Auth --> Scope["Authorised taxpayer scope"]
    Jobs["Worker and verified provider callbacks"] --> Auth
    Scope --> Ledger["One taxpayer database"]
    Scope --> Objects["Tenant documents, exports and secrets"]
```

- **Public surface.** An operator-owned site explains Community, Cloud and terms. Cloud registration and login lead to the hosted Angular and .NET app. Separate origins or carefully scoped cookies protect the marketing site, hosted app, staging and customer-owned deployments. Choose and register the domain at the approved launch stage. Keep local Compose and loopback development usable independently.
- **Control plane.** Store human accounts, verified taxpayer identities, memberships, billing accounts, tenant directory, provisioned database references, operational audit events and release/migration state. Keep market and billing access independent of business authorisation. Managed identity and runtime roles receive only needed control-plane permissions.
- **Tenant plane.** Share .NET/Angular application replicas within a bounded deployment stamp. Put each verified tenant in a logical database on a PostgreSQL Flexible Server assigned by trusted metadata. Initially preserve document bytes in the business database. Evaluate Azure Blob Storage for versioned exports, encrypted backups and document growth. Tie Blob access and encryption references to the resolved tenant and authorised operation. Include external objects in exports and recovery manifests.
- **Worker and external integrations.** Use durable PostgreSQL jobs and an outbox with attempt history, leases, correlation IDs and idempotent handlers. Resolve tenant scope anew when loading work. Verify incoming provider callbacks before mapping the provider identity and message to one tenant. Give each taxpayer its own authorisations, provider references and secrets. Keep payment events and business exchange events on separate paths.
- **Provisioning and secrets.** Use a privileged provisioner and migrator, isolated from the web runtime. Create one database and scoped non-owner runtime role per tenant, restrict default cross-database connection access and keep routing and secret references in the control plane. Use Key Vault with managed identity, scoped by service and stamp. Check secret rotation and credential cache invalidation. Reserve elevated database credentials for controlled provisioning, migration and restoration.
- **Azure foundation.** Evaluate Azure Container Apps for web/API and jobs, PostgreSQL Flexible Server on restricted networking, Key Vault, and Storage with managed identities. Persist the ASP.NET Core data-protection key ring across app revisions and replicas, with one application scope per environment and protection under approved keys. Validate trusted proxy/HTTPS handling, cookie scopes, private database access, message and upload limits, and provider callbacks. Treat public HTTP TLS and the official AS4 TLS/CA and fiscal certificate profiles as separate decisions. [Container Apps web TLS](https://learn.microsoft.com/en-us/azure/container-apps/custom-domains-managed-certificates) · [Fiscal source register](../compliance/sources.md#managed-hosting-and-authorised-exchange)

The initial Cloud fiscal route uses an authorised external intermediary. If a separate AS4 service is later approved for any deployment, verify protocol ingress, TLS, signing, availability and recovery under the chosen runtime. A network endpoint required to accept documents must remain available. Evaluate a Linux VM and Compose where the protocol constraints require different ingress. [Fiscal channels](../compliance/conformity-testing.md)

## Tenant resolution and operations

Authenticate a person, then authorise their active membership and requested action against the tenant catalogue before selecting EF Core or any attachment, cache, audit or credential scope. The tenant selector supplies a candidate ID. The server validates it for each request and binds it for that operation, including downloads and calls from multiple tabs. A job carries an immutable tenant and operation ID and explicit service authority. Reject missing or mismatched context before an accounting data connection or outbound request is opened. Recheck revoked permissions and channel authorisations. Limit support to metadata by default and audit and expire exceptional business-data grants.

Use bounded per-database Npgsql pools with idle eviction and per-replica connection budgets. Test prepared statements and session state if using a managed pooler. Separate noisy workloads by tenant quotas, work scheduling and additional stamps when measured demand requires it. Record connection, CPU, I/O, storage, queue and backup pressure. The shared runtime and shared PostgreSQL server remain common failure and confidentiality surfaces. Monitor tenant boundary denials and privileged catalogue access without logging business content.

## Migration, rollback and restores

1. **Preserve Community.** Keep its Compose volumes, [CroLedger configuration and upgrade path](../../README.md#backups-and-upgrades) and local setup flow. Add a profile-specific persistence and identity entry point for Cloud and a separate control-plane migration history. Run versioned tenant migrations via a controlled job and track status per tenant. Canary and batch upgrades with compatible app revisions, bounded concurrency and a restore checkpoint. Pause a failing batch and keep other tenants on an allowed version. Use expand/contract migrations and a tested roll-forward or restore path for irreversible schema changes.
2. **Import.** Verify authority and OIB before onboarding an existing Community ledger. Take a consistent logical export and manifest. Import into a new scoped database with external submission disabled. Preserve document numbers, internal IDs, fiscal proofs, originals and hashes. Reconcile balances, dates, source counts and archives. Map authorised Cloud memberships separately and re-establish fiscal authorisations. Activate the new route only after verified cutover and reconcile pending external work to avoid duplicate transmission.
3. **Restore.** Start by testing daily encrypted tenant logical backups and Azure point-in-time recovery with a 14-day recovery window. Confirm backup schedules, targets and retention against operating and legal requirements. For PITR, restore the server into an isolated recovery environment. Check out only the authorised tenant's database and matching document versions. Verify the manifest, books, identities, digest and evidence before an audited routing change. Restore control-plane state separately and reconcile updates before restarting jobs. Validate no other tenant's data enters the restore or export. [Azure Flexible Server backup and PITR](https://learn.microsoft.com/en-us/azure/postgresql/backup-restore/concepts-backup-restore)
4. **Exit.** Provide a versioned export of business data and evidence and validate a Cloud-to-Community import in staging. Recreate local credentials and configuration outside the export. For a live migration, confirm how the tenant retains history and safely moves the authorised channel. Apply the approved retention and holds before deletion.

## Spike exit criteria

- Pass the Community upgrade and offline-use checks with existing migration history, PDFs, archived XML and normal business flows.
- Prove two synthetic tenants and one user with single and dual memberships through API, data, attachments, export, jobs, session switching, role revocation, support access and optional AI context. Include overlapping IDs, missing scope and denied cross-tenant read and write requests.
- Exercise repeated provisioning, failed migration recovery, scoped database access and tenant-only export and restore. Validate the cost and connections with representative 10, 100 and 1,000-tenant inventories. Measure p95 active request latency, throughput, pool/CPU/IO pressure and maintenance time as load increases.
- Record recovery measurements against proposed staging targets of at most one hour of data loss and eight hours for service recovery, with one business day for tenant extraction and verification. Confirm targets and availability terms before launch. Reassess the model if restores, fleet operations, isolation tests or margins miss the agreed thresholds. [Staged roadmap](../roadmap.md)
