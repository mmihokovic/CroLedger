# CroLedger requirements

## Accounting coverage

CroLedger aims to support the complete accounting workflow for Croatian small businesses. Select the legal form and applicable tax profile explicitly when opening books. Keep one taxpayer per installation.

| ID | Requirement |
| --- | --- |
| CL-01 | Support flat-rate sole traders with invoices, receipts, KPR, domestic fiscalisation where applicable and the evidence and exports needed for their obligations. |
| CL-02 | Support other small sole traders with income and expense records, bank and cash reconciliation, VAT and reporting appropriate to their actual tax basis and registrations. Version obligations and books by effective period. |
| CL-03 | Support j.d.o.o. and small d.o.o. with double-entry books from opening balances through annual close, including invoicing, fiscalisation, bank, VAT, payroll, assets, inventory, corporate tax and statutory reporting. Apply the appropriate capital and reserve rules for each company form. [Company workstream](../requirements/jdoo.md) |

## Optional AI assistance

| ID | Requirement |
| --- | --- |
| CL-AI-01 | Provide an optional in-app assistant for eligible ChatGPT Plus users. Use the official Sign in with ChatGPT integration to check availability for the connected account and to obtain separate consent to use its ChatGPT allowance. Confirm the integration's review, eligibility and limits for the self-hosted web app before release. [OpenAI sign-in guide](https://developers.openai.com/cookbook/articles/sign-in-with-chatgpt) · [ChatGPT plan usage in participating apps](https://help.openai.com/en/articles/20001542-using-your-chatgpt-plan-in-other-apps-and-sites) |
| CL-AI-02 | Help users navigate workflows, understand workpapers and draft text for review. Send only context the user elects to share and can access in CroLedger. Keep accounting calculations and statutory operations in the regular application workflows, with operator confirmation for any proposed posting or submission. |
| CL-AI-03 | Show the assistant's connection and usage status and allow the user to disconnect it. The accounting workflows must remain usable without AI. Exercise eligible, ineligible, declined, revoked and exhausted allowance cases before release. Standard API usage has separate billing. [OpenAI billing documentation](https://help.openai.com/en/articles/9039756-managing-billing-for-chatgpt-and-the-api-platform) |

The assistant is planned. The [implementation status](../implementation-status.md) records available accounting features.

## Compliance

Reviewed on 4 December 2026. See the [source register](sources.md) for official publications and sections.

| Requirement | First slice | Verification |
| --- | --- | --- |
| The domestic eInvoice definition depends on the parties' Croatian establishment and the transaction's Croatian VAT scope, including exemptions. | Porezna allows ordinary invoice exchange on EU and wider markets. The ordinary issuance gate requires a confirmed general-rule B2B service, a receiving establishment outside Croatia, confirmed outside scope of Croatian VAT and an issuer outside the VAT register. | `InvoiceEligibility.Classify` and the API issuance gate. |
| Taxpayers outside the VAT register receive and fiscalise qualifying domestic eInvoices from 1 January 2026 and issue and fiscalise qualifying domestic eInvoices from 1 January 2027. | Domestic structured documents and service adapters are pending phases B and C. | Validate official fixtures and conformity scenarios in phases B and C. |
| Consumer invoices have a separate fiscalisation regime. | The issuance gate rejects consumer drafts with an F1-specific message. | `CrossBorderInvoices` tests the consumer classification. |
| VAT Act Arts. 17, 77–79 and 90.h apply to the supported cross-border cases. | EU reverse-charge issuance checks both VAT IDs and prints the mandatory wording. Croatian VAT ID assignment is recorded separately from VAT-register status. Outside the EU VAT territory the operator selects the confirmed treatment, identifies the buyer and supplies transaction wording. | EU and non-EU cases in `CrossBorderInvoices` and the ordinary PDF workflow. |
| VAT Act Art. 81 and VAT Regulation Art. 157(4) require a EUR total. | GBP and USD can be the agreed invoice currency. The PDF also records a EUR equivalent computed from the operator's invoice rate, effective date and source. | Invoice issuance, PDF and credit workflows. |
| KPR tracks amounts actually received. | Record linked bank receipts and calculate year-specific tracked turnover from the receipts the operator includes. Record manual conversion evidence with the original amount, rate, effective date and EUR value. | Independent receipts, complete KPR coverage and automated rate acquisition are pending. |
| Direct exchange, issuance and receipt fiscalisation, and eReporting require separate processing and evidence. Direct access points require Article 63 conformity testing. | Phase C and the taxpayer's conformity testing remain pending. | Map the official portal scenarios and record separate test evidence before activation. |

Year and series determine the prototype's internal ordinary invoice numbering. This convention has been chosen for the first slice. Confirm the taxpayer's numbering and document requirements before using the software for business records.

## Cross-border services

The relevant place of supply is generally the business establishment that receives the service, including a qualifying fixed establishment. The billing address and invoice currency are separate. The operator confirms the application of VAT Act Art. 17(1) and the territory and treatment for each invoice. For atypical VAT territories that share a country code, review the actual VAT territory before issuance. Goods, special place-of-supply rules, supplier-charged foreign VAT and consumer cases require separate workflows.

For EU reverse charge, the supplier records its assigned Croatian VAT ID in Settings and the recipient's EU VAT ID in Customers. CroLedger checks local format and the VAT prefix for the receiving jurisdiction. The operator verifies IDs and active status through VIES. VAT Act Art. 78(4) sets an issuance deadline of the 15th day of the month following the taxable event for Art. 196 services. The date the invoice is actually issued is retained even if issuance is late.

Croatian VAT returns and the EU recapitulative statement (ZP) are distinct from F2 eReporting. The applicable obligations for the EU reverse-charge case come from VAT Act Arts. 85 and 88. Filing and automated deadline tracking are pending. For supplies outside the EU VAT territory the operator confirms the applicable treatment in the destination and whether to print reverse charge. CroLedger's scope covers invoices without supplier-charged VAT.

The recorded invoice conversion establishes the PDF's EUR total. The applicable method and date must be verified by the operator. Receipt conversion for tracked turnover uses the separate rate evidence recorded with each receipt. Existing issued documents retain their stored bytes. Reconfirm open drafts created before the cross-border fields were added. When fully crediting a legacy foreign-currency invoice that lacks a recorded EUR total, enter the applicable original invoice rate, date and source.
