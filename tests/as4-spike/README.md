# Local Croatian AS4 verification

Run from the repository root with JDK 21 and Maven 3.9.

```sh
mvn -f tests/as4-spike/pom.xml test
```

Add `-o` once the Maven dependencies are cached. The test starts an HTTPS receiver on an ephemeral loopback port and uses certificates generated for the run. Both access points and the UBL invoice are synthetic.

The HTTPS client trusts the generated CA. A workstation HTTPS inspector that substitutes its own certificate will cause a TLS trust failure.

Find the run directory in the `DEMO AS4 evidence` line. The test writes these files under `tests/as4-spike/target/as4-proof/demo-*`.

| Evidence | Contents |
| --- | --- |
| `received-sbd.xml` | Exact received SBD XML after decompression, compared byte for byte with the sender's SBD. |
| `received-invoice.xml` | The embedded UBL invoice extracted as standalone XML for the CroLedger intake. |
| `receipt.xml`, `replay-receipt.xml` | The signed AS4 receipts for the delivery and its byte-identical replay, checked against the recipient certificate. |
| `message-id.txt` | The ID of the accepted message, referenced by both receipts. This file marks a successful run. |

## Verify the CroLedger archive

Start a fresh local CompanyDemo with an isolated database and state directory. Use the existing web test dependencies and the demo setup-code file. The script creates the synthetic administrator during first-run setup. A Compose example follows. [Company demo](../../README.md#jdoo-demo--demo-za-jdoo) · [Development dependencies](../../CONTRIBUTING.md)

```sh
npm --prefix src/croledger-web ci
CROLEDGER_MODE=CompanyDemo CROLEDGER_PORT=8195 docker compose -p croledger-as4-proof up -d --build --wait
docker compose -p croledger-as4-proof exec -T app cat /var/lib/croledger/state/setup-code > tests/as4-spike/target/demo-setup-code
node tests/as4-spike/verify-archive.mjs "tests/as4-spike/target/as4-proof/demo-NUMBER" http://127.0.0.1:8195 tests/as4-spike/target/demo-setup-code
```

Replace the example evidence path with the path printed by Maven. The script submits the extracted UBL twice to the existing company intake API with the same AS4 reference. It checks that one entry and one exchange reference exist and verifies the returned XML and digest. The result is recorded in `archive-verification.json` in the run directory.

This proof covers a local phase4-to-phase4 exchange and an explicit handoff to the existing CroLedger API. [Architecture decision](../../docs/architecture/0001-phase4-as4.md)
