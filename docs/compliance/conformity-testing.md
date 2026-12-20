# Croatian fiscalisation conformity testing

The current build prepares documents, records external evidence and supports offline validation. Choose the channel and verify its scope for each taxpayer before activation. [Fiscalisation Act Arts. 58–64](https://narodne-novine.nn.hr/clanci/sluzbeni/full/2025_06_89_1233.html) · [Conformity portal procedures](https://porezna.gov.hr/fiskalizacija/api/dokumenti/105)

## Deployment and fiscal routes

- **CroLedger Community.** Keep external/manual handoff available and preserve the own-use path. The taxpayer designates an administrator and enrols through ePorezna for Article 63 conformity, covering eInvoice sending, receiving and MPS. Verify signing and fiscalisation and reporting interfaces separately for the functions enabled. [Porezna eRačun onboarding](https://porezna.gov.hr/fiskalizacija/bezgotovinski-racuni/eracun)
- **CroLedger Cloud.** For initial live integration, verify the intermediary's approved scope, contract, documented API, receiving address, fees and taxpayer grants in FiskAplikacija. Record who exchanges, signs, files, archives and reports. The taxpayer retains the responsibilities assigned by law. Test provider acceptance, revocation and failure handling, and retain separate evidence for each action. [Approved intermediary scopes](https://porezna-uprava.gov.hr/hr/popis-informacijskih-posrednika/8019) · [Cloud requirements](../requirements/cloud.md)
- **Future CroLedger-operated intermediary.** Require a separate legal and operational decision, explicit business approval, the applicable approved scope and conformity, and the Art. 61 documentation before enabling live services for others. That includes the ISO/IEC 27001 certificate, security documentation and EU operation and data commitments. [Fiscalisation Act Arts. 59–63](https://narodne-novine.nn.hr/clanci/sluzbeni/full/2025_06_89_1233.html)

## Own-use technical prerequisites

1. Obtain the applicable application certificates and test authorisations from the taxpayer. Confirm their OIB, scope, validity and endpoint, and the profile assigned by the portal. Verify the trusted issuer, AS4 TLS/CA and application certificate requirements separately from UI HTTPS. Protect private keys and provider credentials with taxpayer-scoped access. Keep demo, authorised test and production configurations separate. [Certificate rules](sources.md#managed-hosting-and-authorised-exchange)
2. Verify AS4 delivery and receipts and lookups through the relevant metadata services for the applicable exchange tests. Validate the signed requests and correlated responses for fiscalisation and eReporting tests. Pin the current profiles and validators and use synthetic, representative sales and purchase documents. [Fiscal artefacts](fiscal-artifacts.md) · [Fiscalisation and eReporting technical specification](https://porezna.gov.hr/fiskalizacija/api/dokumenti/222)

## Evidence to retain

| Portal scenario or tested operation | Evidence and expected outcome | CroLedger status |
| --- | --- | --- |
| Send an eInvoice to the test access point | AMS and MPS lookups return the designated endpoint. Successful AS4 receipt correlates to the original message ID and invoice digest. | Local HTTPS delivery and signed receipt verified. Discovery and test peer verification pending. |
| Receive an eInvoice from the test access point | Keep the portal's AS4 message ID, the verified receipt and the unchanged payload. A transport retry produces one business document. | Local receiver verified the sender and preserved the SBD payload. Replay and CroLedger archive checks passed. |
| MPS publication and removal where applicable | Keep successful responses and confirm the test identity resolves to the registered service and is removed when requested. | Pending. |
| Fiscalise the issue and the receipt of an eInvoice | Each signed request records the test authority's correlated, accepted response. Replay and technical outage scenarios preserve the result and the original document. | Outbound and inbound bodies checked against the XSD. Signing and test responses pending. |
| Report rejection, collection and supply for which no eInvoice could be issued | Retain the originating document, event evidence and the correlated accepted or rejected response for each scenario assigned by the portal. | Rejection and bank collection bodies checked against the XSD. Missing-recipient workflow and authorised testing pending. |
| Complete the portal's final tests | Archive the confirmation for the tested taxpayer, configuration, integration release and approved scope. Obtain the taxpayer's authorisation before switching endpoints or transmitting genuine documents. | Pending. |

Use the scenario descriptions and pass conditions presented by the portal for the selected scope. Record response evidence, dates and configuration identifiers. Keep credentials in protected runtime storage. [Portal procedures](https://porezna.gov.hr/fiskalizacija/api/dokumenti/105) · [Porezna test portal announcement](https://porezna.gov.hr/fiskalizacija/bezgotovinski-racuni/bezgotovinski-racuni-novosti/o/pokrenut-portal-za-testiranje)

The [local AS4 proof](../../tests/as4-spike/README.md) records the synthetic baseline for the first two scenarios.
