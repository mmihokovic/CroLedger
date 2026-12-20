# ADR 0001 — Croatian AS4 exchange

Accepted for the local prototype on 6 December 2026.

## Decision

Use phase4 4.9.3 and its HR eDelivery profile for the AS4 gateway prototype. It is an Apache-2.0 Java implementation of ebMS 3.0 and AS4 with a Croatian sender and P-Mode. The pinned release runs in a standalone Maven test. Plan the gateway as a separate process alongside the .NET application, with CroLedger responsible for the business document and its accounting records. [phase4 release](https://github.com/phax/phase4/releases/tag/phase4-parent-pom-4.9.3) · [HR eDelivery profile](https://github.com/phax/phase4/wiki/Profile-HR-eDelivery)

The Tax Administration publishes sample Domibus configurations. Domibus remains a candidate for an independent interoperability check. The built-in Croatian sender and P-Mode make phase4 suitable for exercising the wire exchange with minimal local configuration. [Croatian AS4 specification v1.4](https://porezna.gov.hr/fiskalizacija/api/dokumenti/140) · [Pinned phase4 P-Mode](https://github.com/phax/phase4/blob/phase4-parent-pom-4.9.3/phase4-profile-hredelivery/src/main/java/com/helger/phase4/profile/hredelivery/HREDeliveryPMode.java)

## Local verification

The test uses the Croatian v1.4 P-Mode appendices for a SOAP 1.2 one-way push over HTTPS. It sends a gzip-compressed Standard Business Document containing a domestic UBL 2.1 invoice with the Croatian CIUS and extension identifiers. The service is `urn:fdc:eracun.hr:poacc:en16931:any`, with type `cenbii-procid-ubl` and the Croatian UBL invoice action. WS-Security signs using RSA-SHA256 with SHA-256 digests. TLS provides confidentiality. The receipt is synchronous and carries signed non-repudiation information. [Croatian AS4 specification, sections 5.6 and 6](https://porezna.gov.hr/fiskalizacija/api/dokumenti/140)

Both access points use phase4, loopback HTTPS and ephemeral certificates issued by an in-memory test CA. The sender receives the endpoint and recipient certificate directly. The receiver verifies the sender and preserves the exact received SBD XML. The test replays the same MIME message, verifies both receipts against the recipient certificate and checks the receipt reference and digests. It sets `phase4.incoming.duplicate.returnerror=false` so phase4 acknowledges the repeated message while invoking the archive callback once.

The separate CompanyDemo check imports the extracted UBL twice with the same AS4 reference. The API returns one archive ID and one exchange reference. The downloaded XML matches the extracted UBL byte for byte and by SHA-256 digest. The SBD remains the original transport artefact. [Reproduction and evidence](../../tests/as4-spike/README.md)

## Follow-up

Build durable inbox and outbox handling around the gateway and preserve the receipt alongside the transport artefact and archive reference. Integrate AMS and MPS for recipient discovery. Verify the approved certificate policy, retry cadence and duplicate retention with an authorised test peer. The pinned phase4 P-Mode currently sets a 3,000,000 ms retry interval. Appendix 1 of the published profile gives 3,000 ms, and the Domibus examples specify their own retry configuration. This proof uses a controlled manual replay. Official interoperability, signed fiscalisation and eReporting require their own verification. [Pinned phase4 P-Mode](https://github.com/phax/phase4/blob/phase4-parent-pom-4.9.3/phase4-profile-hredelivery/src/main/java/com/helger/phase4/profile/hredelivery/HREDeliveryPMode.java) · [Conformity runbook](../compliance/conformity-testing.md)

Continue the own-use access point pathway for CroLedger Community under the taxpayer's applicable conformity tests. The initial CroLedger Cloud live route is planned through a certified intermediary. Reuse document, job and evidence handling across the channels and resolve credentials for each authorised taxpayer. [Cloud requirements](../requirements/cloud.md) · [Roadmap](../roadmap.md)
