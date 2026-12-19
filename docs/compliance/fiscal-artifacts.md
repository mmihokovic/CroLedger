# Fiscal artefacts used for offline checks

These are the files used for the 4 December 2026 UBL and fiscalisation verification and the 6 December 2026 AS4 proof. Compare the SHA-256 digest of each download before use. Review publication updates before adopting a new release, including changes to KPD 2025 that take effect on 1 January 2027. The operator selects the applicable KPD code. The [embedded list](../../src/CroLedger.Application/Kpd.txt) contains the six-digit entries in [NN 151/2024](https://narodne-novine.nn.hr/clanci/sluzbeni/full/2024_12_151_2491.html) and the [2027 changes in NN 119/2026](https://narodne-novine.nn.hr/clanci/sluzbeni/full/2026_10_119_1423.html). Each row stores the code and inclusive supported years. The 2026 edition has 3,359 codes. Removing 17 and adding 12 gives 3,354 for 2027. Verify a new edition before extending the year range. Code membership alone cannot establish that the classification fits a product. [Porezna eRačun documentation](https://porezna.gov.hr/fiskalizacija/bezgotovinski-racuni/eracun) · [Porezna fiscalisation documentation](https://porezna.gov.hr/fiskalizacija/bezgotovinski-racuni/fiskalizacija-bezgotovinskih-racuna)

| Download | SHA-256 |
| --- | --- |
| [Croatian CIUS and extension specification](https://porezna.gov.hr/fiskalizacija/api/dokumenti/196) | `FE4600C79FF097B3786AFBEFAD5E45CAF3A2678D7A80DD2B054EB2766D559118` |
| [Croatian UBL Schematron](https://porezna.gov.hr/fiskalizacija/api/dokumenti/197) | `D6250B00B1CD385C835E3DD4C3ABC71A683E9B890F04F41C0AE1E04F3C3E790C` |
| [Croatian UBL 2.1 XSD](https://porezna.gov.hr/fiskalizacija/api/dokumenti/198) | `549CED211D2B463DB0E5821ED9E604580140AA1870EE8636D207206D872C8388` |
| [Croatian UBL invoice examples](https://porezna.gov.hr/fiskalizacija/api/dokumenti/158) | `4EE27E233B8F803E900029C8617D5A2D78F47D262C4E25A9980E424BE2B28695` |
| [Croatian AS4 profile v1.4](https://porezna.gov.hr/fiskalizacija/api/dokumenti/140) | `D8F463D20BC4ACF741CCEEB1D05B3A109267F568D0C11E99FA014E44AE51D718` |
| [Fiscalisation WSDL and schema](https://porezna.gov.hr/fiskalizacija/api/dokumenti/175) | `7CA59FF821069ACEE929FC53F9872670206B831D034F70C27960CB1D2346EEBD` |
| [Fiscalisation examples](https://porezna.gov.hr/fiskalizacija/api/dokumenti/109) | `4423457D4F6072E1480BCEFA6571626F7D5EEFAAF4665640840B5D89A3BA037C` |
| [eReporting WSDL and schema](https://porezna.gov.hr/fiskalizacija/api/dokumenti/187) | `A559B9EF7DC413ADA4B81CC6CE56030F1EFC1E0ABF8E7F2712D834080AE79103` |
| [eReporting examples](https://porezna.gov.hr/fiskalizacija/api/dokumenti/110) | `195C64F5178B012AEA5E5F449A17F396F5F68458DAE447AB2740486DFF2DA799` |
| [Fiscalisation and eReporting technical specification](https://porezna.gov.hr/fiskalizacija/api/dokumenti/222) | `184FB6F30567DD443312E4CD526A63A33762D433D642ECC0F9FE8A76D1422667` |
| [Business processes](https://porezna.gov.hr/fiskalizacija/api/dokumenti/209) | `E6B3282C97F2099FE07B97E35B5FF905992E4DF791E8818418D2CBDBAD858D81` |
| [CEN EN 16931 UBL validation release 1.3.17](https://github.com/ConnectingEurope/eInvoicing-EN16931/releases/download/validation-1.3.17/en16931-ubl-1.3.17.zip) | `BF02A0E3F6CBE692A4A28E70BE7BDCADED5612B4169B543E13D6CB4F33C29E92` |

## Trade verification on 18 December 2026

The trade fixtures covered invoice 380, advance 386, final 380 with a prepaid amount, credit note 381 and an inbound invoice. Use the matching Invoice or CreditNote 2.1 schema. All five passed XSD and Croatian Schematron. Each had five advisory findings with the CEN 1.3.17 stylesheet and zero blocking errors. Four issuance payloads passed the structural request check below. These checks cover selected examples only.

## Checks

- Validate the XML against `UBL-Invoice-2.1.xsd` with its local common schemas, XML Signature schema and Croatian extension schema. Compile the Croatian `HR-CIUS-EXT-EN16931-UBL.sch` with an XSLT 2.0 Schematron compiler and preserve relative code list imports. Apply both the resulting stylesheet and the CEN release stylesheet. The mixed-rate and small-enterprise demos had zero Croatian Schematron failures and zero CEN errors. CEN reported advisory warnings for Croatian issue time, seller contact and the line tax category name, plus the Croatian extension and line exemption reason in the small-enterprise case.
- Check the four unsigned request bodies against the relevant XSD. The XSD requires a `ds:Signature` node, so the offline check appended a structural signature fixture to a temporary copy. Actual signing, service business-rule checks and acceptance belong to authorised integration. [Conformity runbook](conformity-testing.md)
- Archive inbound originals received through the operator's authorised channel. The application checks the supported UBL profile, parties, totals and document identity locally. It uses the externally recorded references for exchange and fiscalisation evidence. The offline validators run during release verification, separately from the web application.
