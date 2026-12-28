# O05.11 · Reviewing Revolut transactions

**English** · [Hrvatski](bank-review.hr.md)

Select the year and an archived CSV entry. Compare account, date, bank ID, description, amount, fee and net in the displayed currency. Supply an evidence reference and a reason, then confirm. The original remains archived. For an older direct import, add the original CSV first.

- **TOPUP.** Check the sender against the invoice. Exclude own top-ups. A documented GBP customer payment without fees or conversion can proceed to a separate receipt confirmation. Classification alone leaves KPR unchanged. The user assesses the evidence.
- **Fee.** GBP 4,000 with a GBP 1 fee nets GBP 3,999 and needs review. A fee-free payment of GBP 3,999 against a GBP 4,000 invoice leaves GBP 1 due. Automatic fee posting awaits confirmation of tax treatment.
- **Transfer.** Confirm ownership, distinct account references and opposite amounts in the same currency. For exchange, match opposite legs of one event by currency and time within the same year. Flag missing legs. Choose Review to unlink. History retains evidence, operator and time. Posted or locked entries cannot be edited directly.
- **Overlap.** A matching bank date and gross or net amount can block a duplicate PDF and CSV receipt. Equal amounts may need manual review.

## HNB exchange rate dates

The [amendment to Article 11(4)](https://narodne-novine.nn.hr/clanci/sluzbeni/full/2022_12_156_2546.html) refers to publication on the payment date for the foreign receipts it covers. [HNB API v3](https://api.hnb.hr/) uses the effective date. The [publication schedule](https://www.hnb.hr/statistika/statisticki-podaci/financijski-sektor/sredisnja-banka-hnb/devizni-tecajevi/tecajna-lista-za-klijente-hnb) excludes TARGET closing days.

Check which rate applies before posting. Publication, effective and transaction dates may differ. The app does not shift non-working days. If the selected date has no unambiguous result, enter a rate and evidence manually. Confirm the applicable date and non-working day treatment for your case.

On request only the date and GBP go to HNB. Review GBP per EUR, its reciprocal to eight decimals and rounding. A synthetic GBP 0.800000 per EUR gives EUR 1.25 per GBP. Accepting fills in rate and evidence. Confirming the receipt saves both. A later lookup cannot change that receipt.
