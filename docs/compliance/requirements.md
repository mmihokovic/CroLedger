# CroLedger requirements

## Accounting coverage

CroLedger aims to support the complete accounting workflow for Croatian small businesses. Select the legal form and applicable tax profile explicitly when opening books. Keep one legal taxpayer and OIB per accounting boundary.

| ID | Requirement |
| --- | --- |
| CL-01 | Support flat-rate sole traders with invoices, receipts, KPR, domestic fiscalisation where applicable and the evidence and exports needed for their obligations. |
| CL-02 | Support other small sole traders with income and expense records, bank and cash reconciliation, VAT and reporting appropriate to their actual tax basis and registrations. Version obligations and books by effective period. |
| CL-03 | Support j.d.o.o. and small d.o.o. with double-entry books from opening balances through annual close, including invoicing, fiscalisation, bank, VAT, payroll, assets, inventory, corporate tax and statutory reporting. Apply the appropriate capital and reserve rules for each company form. [Company workstream](../requirements/jdoo.md) |

## Tax management

Track obligations from effective-dated tax profiles through ledger reconciliation, reviewed calculations, form preparation, external acknowledgement and settlement. The tax workstream specifies the PO-SD, VAT, sole-trader income, company and payroll tracks. [Tax requirements](../requirements/tax.md) · [Tax roadmap](../roadmap.md#croatian-tax-management)

## Deployment profiles

CroLedger Community is the same AGPL-3.0-only application deployed independently, with one taxpayer per installation. The customer manages authentication, upgrades and data without a subscription. Running Community in the taxpayer's own Azure subscription is a planned Bring Your Own Cloud option. CroLedger Cloud is a planned operator-managed service with paid hosting, maintenance and support. Each legal taxpayer has independent books, credentials and authorisations on the shared platform. [Cloud requirements](../requirements/cloud.md) · [Roadmap](../roadmap.md)

## ChatGPT and document integrations

Plan authorised CroLedger tools in the normal ChatGPT conversation, starting with scoped reads, supported reports and reversible drafts. Add a common Document Inbox for selected uploads and permitted Google Drive and Gmail evidence. Keep originals and provenance separate from extracted facts and proposals. Require CroLedger review for consequential actions. The integration register contains stable requirements, the deferred Microsoft 365 backlog and acceptance tests. [Integration requirements](../requirements/integrations.md) · [Integration roadmap](../roadmap.md#chatgpt-and-document-integrations)

## Optional AI assistance

The in-app assistant and document extraction use a separate provider grant and billing model from ChatGPT access to CroLedger's MCP tools.

| ID | Requirement |
| --- | --- |
| CL-AI-01 | Plan an optional in-app assistant for eligible ChatGPT Plus users. Use official Sign in with ChatGPT where supported for the deployment. Confirm app participation, account eligibility, limits and separate consent to use the connected person's allowance for Community and Cloud. Keep connected accounts individual and standard API billing separate. [OpenAI sign-in guide](https://developers.openai.com/cookbook/articles/sign-in-with-chatgpt) · [ChatGPT plan usage in participating apps](https://help.openai.com/en/articles/20001542-using-your-chatgpt-plan-in-other-apps-and-sites) |
| CL-AI-02 | Help users navigate workflows, understand workpapers, extract selected document facts and draft proposals for review. Send minimal context authorised by the user and isolate AI tokens and history by user and tenant. Use deterministic CroLedger rules for validation and calculations. Confirm any proposed posting or submission in the authenticated application. |
| CL-AI-03 | Show connection and usage status, separate charges and disconnect controls. Keep the full manual workflow available. Exercise eligible, ineligible, declined, revoked and exhausted allowance cases. Require separate consent before switching to a paid provider path. [OpenAI billing documentation](https://help.openai.com/en/articles/9039756-managing-billing-for-chatgpt-and-the-api-platform) |

The assistant is planned. CL-AI-04 and CL-AI-05 cover configured API and local provider paths, processing terms and budget controls. [Integration requirements](../requirements/integrations.md#in-app-ai-and-document-inbox) · [Implementation status](../implementation-status.md)

## Compliance

Reviewed on 4 December 2026. See the [source register](sources.md) for official publications and sections.

| Requirement | First slice | Verification |
| --- | --- | --- |
| The domestic eInvoice definition depends on the parties' Croatian establishment and the transaction's Croatian VAT scope, including exemptions. | Porezna allows ordinary invoice exchange on EU and wider markets. The ordinary issuance gate requires a confirmed general-rule B2B service, a receiving establishment outside Croatia, confirmed outside scope of Croatian VAT and an issuer outside the VAT register. | `InvoiceEligibility.Classify` and the API issuance gate. |
| Taxpayers outside the VAT register receive and fiscalise qualifying domestic eInvoices from 1 January 2026 and issue and fiscalise qualifying domestic eInvoices from 1 January 2027. | Domestic trade routing uses the confirmed period at issue or receipt. Both trade and company workflows support local UBL preparation and archiving. Live service adapters remain in phase C. | Pinned UBL fixtures and validators, plus applicable authorised channel tests. |
| Consumer invoices have a separate fiscalisation regime. | The ordinary issuance gate rejects consumer drafts. Trades archive externally issued F1 PDFs, verify identifiers and numbering and track reconnection evidence. | `CrossBorderInvoices` and `TradeFiscalRoutesDocumentsReceiptsAndRetries`. Live F1 remains open. |
| VAT Act Arts. 17, 77–79 and 90.h apply to the supported cross-border cases. | EU reverse-charge issuance checks both VAT IDs and prints the mandatory wording. Croatian VAT ID assignment is recorded separately from VAT-register status. Outside the EU VAT territory the operator selects the confirmed treatment, identifies the buyer and supplies transaction wording. | EU and non-EU cases in `CrossBorderInvoices` and the ordinary PDF workflow. |
| VAT Act Art. 81 and VAT Regulation Art. 157(4) require a EUR total. | GBP and USD can be the agreed invoice currency. The PDF also records a EUR equivalent computed from the operator's invoice rate, effective date and source. | Invoice issuance, PDF and credit workflows. |
| KPR tracks amounts actually received. | Use linked bank receipts and standalone cash or non-cash receipts with source references and EUR conversion evidence. The turnover book aggregates included records by receipt date and retains dated evidence of posting corrections. | Verify daily and annual totals, linked invoice balances, duplicate prevention, KPR CSV and PO-SD reconciliation. Extend to separate books for multiple business units and separately classified refund cases. [KPR workflow](../requirements/tax.md#turnover-book-in-croledger) |
| Direct exchange, issuance and receipt fiscalisation, and eReporting require separate processing and evidence. Community's own-use access point requires the applicable Article 63 conformity. Initial Cloud live integration requires a verified certified intermediary and taxpayer grants. | Local AS4 proof and manual evidence workflows are available. Live services and official conformity remain pending. | Verify approved scopes, credentials, contracts and separate channel evidence before activation. [Conformity runbook](conformity-testing.md) |

Year and series determine the prototype's internal ordinary invoice numbering. This convention has been chosen for the first slice. Confirm the taxpayer's numbering and document requirements before using the software for business records.

## Cross-border services

The relevant place of supply is generally the business establishment that receives the service, including a qualifying fixed establishment. The billing address and invoice currency are separate. The operator confirms the application of VAT Act Art. 17(1) and the territory and treatment for each invoice. For atypical VAT territories that share a country code, review the actual VAT territory before issuance. Goods, special place-of-supply rules, supplier-charged foreign VAT and consumer cases require separate workflows.

For EU reverse charge, the supplier records its assigned Croatian VAT ID in Settings and the recipient's EU VAT ID in Customers. CroLedger checks local format and the VAT prefix for the receiving jurisdiction. The operator verifies IDs and active status through VIES. VAT Act Art. 78(4) sets an issuance deadline of the 15th day of the month following the taxable event for Art. 196 services. The date the invoice is actually issued is retained even if issuance is late.

Croatian VAT returns and the EU recapitulative statement (ZP) are distinct from F2 eReporting. The applicable obligations for the EU reverse-charge case come from VAT Act Arts. 85 and 88. Filing and automated deadline tracking are pending. For supplies outside the EU VAT territory the operator confirms the applicable treatment in the destination and whether to print reverse charge. CroLedger's scope covers invoices without supplier-charged VAT.

The recorded invoice conversion establishes the PDF's EUR total. The applicable method and date must be verified by the operator. Receipt conversion for tracked turnover uses the separate rate evidence recorded with each receipt. Existing issued documents retain their stored bytes. Reconfirm open drafts created before the cross-border fields were added. When fully crediting a legacy foreign-currency invoice that lacks a recorded EUR total, enter the applicable original invoice rate, date and source.
