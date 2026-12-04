# Croatian fiscalisation conformity testing

Applies to a taxpayer evaluating CroLedger for an access point for its own use. The current build prepares documents, records external evidence and supports offline validation. Production activation for a self-operated access point is pending. [Fiscalisation Act Art. 63](https://narodne-novine.nn.hr/clanci/sluzbeni/full/2025_06_89_1233.html) · [Conformity portal procedures](https://porezna.gov.hr/fiskalizacija/api/dokumenti/89)

## Taxpayer and technical prerequisites

1. Select the exchange and fiscalisation route for the installation. For an intermediary, verify its approved scope, the receiving address and the taxpayer's authorisations in FiskAplikacija. For a self-operated access point, designate the taxpayer's administrator and enrol through ePorezna for the applicable own-use tests. [Porezna eRačun onboarding](https://porezna.gov.hr/fiskalizacija/bezgotovinski-racuni/eracun)
2. Obtain the applicable application certificates and relevant test authorisations from the taxpayer. Confirm the certificate chain, OIB, validity, endpoints and the profile assigned by the portal. Keep private keys in the access point's protected runtime configuration. Use synthetic invoices and keep test and production configurations separate. [Porezna technical specifications and operational procedures](https://porezna.gov.hr/fiskalizacija/bezgotovinski-racuni/eracun)
3. Before authorised tests, implement and verify AS4 delivery and receipts, lookups through the relevant metadata services, and signed fiscal requests and response validation. Pin the applicable Croatian profile and validator releases and run the offline suite on representative sales and purchase documents. [Fiscal artefacts](fiscal-artifacts.md) · [Fiscalisation and eReporting technical specification](https://porezna.gov.hr/fiskalizacija/api/dokumenti/222)

## Evidence to retain

| Portal scenario or tested operation | Evidence and expected outcome | CroLedger status |
| --- | --- | --- |
| Send an eInvoice to the test access point | AMS and MPS lookups return the designated endpoint. Successful AS4 receipt correlates to the original message ID and invoice digest. | UBL prepared and archived locally. Transport pending. |
| Receive an eInvoice from the test access point | Keep the portal's AS4 message ID, the verified receipt and the unchanged payload. A transport retry produces one business document. | Local archive and duplicate checks exercised. AS4 receipt pending. |
| MPS publication and removal where applicable | Keep successful responses and confirm the test identity resolves to the registered service and is removed when requested. | Pending. |
| Fiscalise the issue and the receipt of an eInvoice | Each signed request records the test authority's correlated, accepted response. Replay and technical outage scenarios preserve the result and the original document. | Outbound and inbound bodies checked against the XSD. Signing and test responses pending. |
| Report rejection, collection and supply for which no eInvoice could be issued | Retain the originating document, event evidence and the correlated accepted or rejected response for each scenario assigned by the portal. | Rejection and bank collection bodies checked against the XSD. Missing-recipient workflow and authorised testing pending. |
| Complete the portal's final tests | Archive the confirmation for the tested taxpayer, configuration, integration release and approved scope. Obtain the taxpayer's authorisation before switching endpoints or transmitting genuine documents. | Pending. |

Use the scenario descriptions and pass conditions presented by the portal for the selected scope. Keep response evidence, dates and configuration identifiers without exporting credentials. [Portal procedures](https://porezna.gov.hr/fiskalizacija/api/dokumenti/89) · [Porezna test portal announcement](https://porezna.gov.hr/fiskalizacija/bezgotovinski-racuni/bezgotovinski-racuni-novosti/o/pokrenut-portal-za-testiranje)
