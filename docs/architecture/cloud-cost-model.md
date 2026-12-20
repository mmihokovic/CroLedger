# CroLedger Cloud cost model

Planning estimate dated 6 December 2026. Amounts are EUR per month excluding VAT unless stated. Prices are public retail inputs for scenario modelling. Refresh the quote after selecting the services, subscription, availability and contracts. [Cloud requirements](../requirements/cloud.md) · [Tenancy ADR](0002-cloud-tenancy.md)

## Assumptions

- West Europe, pay-as-you-go, 730 hours per month. One business subscription per taxpayer, with 80% flat-rate sole traders at EUR 9.99 and 20% companies at EUR 24.99. These internal net price hypotheses assume every modeled tenant pays the monthly price for the full month. Charges before VAT average EUR 12.99 per tenant.
- Application and worker use Container Apps Consumption. Model one web replica with 0.5 vCPU/1 GiB and 10% active at 10 tenants, one with 1 vCPU/2 GiB and 20% active at 100, and two with 1 vCPU/2 GiB each and 40% active at 1,000. Jobs use respectively 0.25, 0.5 and 1 vCPU with 2 GiB per vCPU for 30, 100 and 300 active hours. Monthly HTTP requests are 50,000, 500,000 and 5 million. The model conservatively charges all measured quantities at paid rates. [Container Apps billing and grants](https://azure.microsoft.com/en-us/pricing/details/container-apps/)
- Flexible Server uses one Burstable B2s at 10 tenants, one General Purpose D2ds v5 at 100, and two D4ds v5 business servers plus a B2s control-plane server at 1,000. Control-plane and tenant databases have separate roles and logical databases even where they share the server. Model 32, 128 and 544 GB of primary storage and charge an additional 50% of that amount at the locally redundant backup meter. Start with a proposed 14-day PITR window. These are single-zone compute estimates. Price out the approved availability, backup and recovery design before launch. [Flexible Server compute tiers](https://learn.microsoft.com/en-us/azure/postgresql/compute-storage/concepts-compute) · [Backup billing and restore](https://learn.microsoft.com/en-us/azure/postgresql/backup-restore/concepts-backup-restore)
- Allow 0.5 GB per tenant of Blob Hot LRS storage for exports and additional backup objects, including retained versions within the priced footprint. Model 300 writes, 1,200 reads, 1 GB of internet egress, 80 Key Vault operations and four service emails per tenant per month. Treat email as a EUR 0.01-per-message allowance pending a quote and data-location review. Model 5, 15 and 50 GB of log ingestion respectively, with 30 days of operational analytics logs. Restricted audit and business records use separate storage and the applicable retention. Reprice long retention, audit growth and a separate storage or network requirement before activation.
- Registry, DNS, Key Vault and web UI HTTPS are budgeted separately. Model one Basic registry, one DNS zone and EUR 24/year as a domain registration and renewal allowance. A qualifying Container Apps managed web certificate has no certificate fee. DNS, certificate renewal and operational access remain the operator's responsibility. Scope the estimates to web TLS. Determine fiscal application certificates, AS4 TLS/CA and provider authentication independently. [Managed web certificates](https://learn.microsoft.com/en-us/azure/container-apps/custom-domains-managed-certificates) · [Fiscal certificate sources](../compliance/sources.md#managed-hosting-and-authorised-exchange)
- Include a EUR 25/40/100 reserve for synthetic staging, identity evaluation and isolated restore drills. Include EUR 30/hour of operator time, with 4/6/15 hours of fixed monthly platform work plus 6 minutes per sole trader and 12 minutes per company for support. Measure support demand and price contractual on-call coverage. Optional AI usage is zero in the base plans. A separate operator-paid allowance of EUR 1 per active user per month, if approved, reduces margin by the corresponding amount.

The Azure EUR unit prices were checked with the [Azure Retail Prices API](https://learn.microsoft.com/en-us/rest/api/cost-management/retail-prices/azure-retail-prices), using `armRegionName=westeurope` and consumption meters. The units below describe the rates used to reproduce the estimate. Use billed metrics and a new retail or negotiated quote for launch.

Price CroLedger-hosted extraction and direct Google connectors separately before offering them. Measure provider usage and actual OCR minutes or pages per document, storage and transfer, scheduled job volumes, Google verification and assessment, and additional support. Ordinary ChatGPT conversations and CroLedger's separately configured provider calls use distinct usage paths. [Integration requirements](../requirements/integrations.md)

| Meter | Unit rates used |
| --- | --- |
| Container Apps | EUR 0.000031 per active vCPU second, EUR 0.000004 per idle vCPU second and per GiB second, EUR 0.510460 per million requests |
| PostgreSQL | EUR 0.072558/hour B2s, EUR 0.193246/hour D2ds v5, EUR 0.386491/hour D4ds v5. Storage EUR 0.124789/GB-month and excess LRS backup EUR 0.093888/GB-month |
| Storage and egress | EUR 0.017866/GB-month Hot LRS, EUR 0.049223 per 10,000 writes and EUR 0.003920 per 10,000 reads. Use EUR 0.079304/GB for standard internet egress in the paid tier |
| Monitoring and shared services | EUR 2.725491 per GB Analytics Logs ingestion, EUR 0.151862/day Basic registry, EUR 0.455768/month first DNS zone, EUR 0.027346 per 10,000 Key Vault standard operations |

## Monthly scenarios

| EUR/month | 10 tenants | 100 tenants | 1,000 tenants |
| --- | ---: | ---: | ---: |
| App, jobs and requests | 20.39 | 53.00 | 164.51 |
| PostgreSQL compute | 52.97 | 141.07 | 617.24 |
| PostgreSQL primary storage | 3.99 | 15.97 | 67.89 |
| PostgreSQL excess backup | 1.50 | 6.01 | 25.54 |
| Blob storage and operations | 0.11 | 1.09 | 10.88 |
| Internet egress | 0.79 | 7.93 | 79.30 |
| Monitoring and logs | 13.63 | 40.88 | 136.27 |
| Registry, DNS and Key Vault | 5.01 | 5.03 | 5.23 |
| **Production Azure subtotal** | **98.40** | **270.99** | **1,106.87** |
| Staging, identity and restore reserve | 25.00 | 40.00 | 100.00 |
| Domain allowance and managed web TLS | 2.00 | 2.00 | 2.00 |
| Transactional email allowance | 0.40 | 4.00 | 40.00 |
| Payments and billing fees | 5.36 | 53.58 | 535.78 |
| Platform operations and incident preparation | 120.00 | 180.00 | 450.00 |
| Tenant support time | 36.00 | 360.00 | 3,600.00 |
| **Modeled operator costs** | **287.16** | **910.57** | **5,834.65** |
| **Subscription revenue** | **129.90** | **1,299.00** | **12,990.00** |
| **Surplus after modeled costs** | **−157.26** | **388.43** | **7,155.35** |

Totals use the unrounded inputs. Production Azure cost per tenant is about EUR 9.84, 2.71 and 1.11 respectively. Scaling from 10 to 100 adds about EUR 173/month in production Azure, and from 100 to 1,000 adds about EUR 836/month. Reprice high availability, private endpoints or fixed outbound IPs where required, identity by active users, retained data and extended support after staging measurements. Product development, sales, refunds, disputes and general business overhead are outside the surplus calculation.

## Payments, intermediary and margin

Stripe is a sandbox candidate for the operator's subscription billing. The model uses a standard EEA card at 1.5% plus EUR 0.25 and pay-as-you-go Billing at 0.7%. A single monthly charge at the hypothetical net price gives about EUR 0.47 or EUR 0.80 in combined fees. Recalculate on the charged amount and payment mix, with the correct VAT, cross-border, refund and dispute terms. Verify the contracting entity, full terms and CroLedger's own service invoice and tax process. [Stripe Croatia charges](https://stripe.com/en-hr/pricing) · [Stripe Croatia Billing](https://stripe.com/en-hr/billing/pricing) · [Stripe Croatia terms](https://stripe.com/en-hr/legal/ssa)

Assume customers contract separately for the intermediary in the base case, subject to legal and commercial validation. For sensitivity, Fina appears on the Tax Administration's list. The individual tariff shows EUR 0.93/month per service certificate and EUR 0.30 per sent invoice. At 5 and 30 monthly invoices this illustrates EUR 2.43 and EUR 9.93 per tenant, or a mix-weighted EUR 3.93. Across the scenarios that is EUR 39.30, 393 and 3,930/month in external eInvoice costs before certificate issuance, archival and other contract charges. Fina lists EUR 39.82 for a five-year application certificate when required for its service, about EUR 0.66 per tenant-month, and one-time PKI registration where applicable. This example prices an external route. Verify actual service and API scope, certificate needs, current approvals and terms with the selected provider. [Official list](https://porezna-uprava.gov.hr/hr/popis-informacijskih-posrednika/8019) · [Fina tariff](https://www.fina.hr/digitalizacija-poslovanja/e-racun/cjenik-fina-e-racuna)

After payment fees, support time and approximately EUR 0.13 of per-tenant variable storage, egress, Key Vault and email, the monthly contribution is **EUR 6.39 (64%)** for a sole trader and **EUR 18.06 (72%)** for a company. The weighted contribution is EUR 8.72. Dividing the pilot, middle and larger fixed cost reserves of about EUR 244.50, 483.95 and 1,568.46 by the weighted contribution gives break-even at **29, 56 and 180 paying tenants** within those capacity envelopes. Verify whether the smaller envelope can support its break-even population before relying on it. If the operator absorbs the illustrative EUR 3.93 intermediary cost, those thresholds become 52, 101 and 328 before certificates and archives. If the proposed prices were tax-inclusive at an illustrative 25%, contribution would drop to about EUR 4.39 and EUR 13.06. Confirm the operator's actual tax treatment before pricing.

## Pilot controls and launch decision

Propose EUR 150/month as the pilot Azure production and staging ceiling for owner approval. Set actual and forecast alerts at 50%, 80% and 100% and assign an operator to review them. Azure budgets alert on spend and consumption continues. Bound replicas, job concurrency and log ingestion, measure database and storage pressure per stamp and use plan quotas and a bounded trial. Keep existing documents and exit exports available under the approved retention and offboarding rules. Revisit the ceiling, unit economics and availability before scaling beyond the pilot. [Azure budget behaviour](https://learn.microsoft.com/en-us/azure/cost-management-billing/costs/tutorial-acm-create-budgets)

Price a dedicated deployment when contractual isolation, recovery or a tenant's measured workload needs it. Compare incremental runtime, database, network, backup and support with that tenant's contracted contribution. Confirm the capacity, price and responsibilities together. Commercial launch requires actual staging and provider costs, a forecast at the agreed mix and recorded approval of pricing and spend. [Launch gate](../roadmap.md#croledger-cloud)
