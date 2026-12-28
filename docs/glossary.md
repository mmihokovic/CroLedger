# Croatian accounting terms · Rječnik računovodstvenih pojmova

[English guide](feature-book.md) · [Hrvatske upute](feature-book.hr.md) · [Tax requirements](requirements/tax.md)

CroLedger keeps the Croatian codes you will see on forms, in exports and in the application. The English descriptions explain their purpose. A term in this reference does not imply a feature has shipped. See [implementation status](implementation-status.md).

U prvom stupcu pronađite oznaku iz aplikacije ili obrasca. Hrvatski naziv i kratko objašnjenje na engleskom pomažu pri čitanju zadataka na GitHubu.

## Follow one payment

A flat-rate sole trader invoices a UK customer for GBP 1,000 in December. The customer pays in January. At a fictional rate of EUR 1.20 per pound, the receipt is EUR 1,200. The invoice identifies the debt. The bank entry shows when the customer paid. **KPR** records the January receipt once in euros. **PO-SD** uses the receipts for the reporting period. Exchanging the same pounds for euros later does not create another customer payment.

For a trader taxed on actual income, look for **KPI** when tracing receipts and expenses, **TO** when checking who still owes money, and **DI** when tracing an asset across years. Here KPI means the receipts and expenses book. Readers may also know the unrelated business term “key performance indicator”.

## Books and returns

| Code | Hrvatski naziv ili opis | English meaning in CroLedger |
| --- | --- | --- |
| KPR | Knjiga prometa | Turnover book. Tracks amounts collected by date, including cash and non-cash receipts. |
| PO-SD | Godišnje izvješće o paušalnom dohotku i uplaćenom porezu | Annual flat-rate income report. Reconciles the assessed tax with payments. |
| PO-SD-Z | Izvješće za zajedničku djelatnost | Joint activity report for the flat-rate regime. |
| KPI | Knjiga primitaka i izdataka | Receipts and expenses book for actual-income accounting. |
| TO | Evidencija o tražbinama i obvezama | Receivables and payables register. Shows outstanding claims and debts. |
| DI | Popis dugotrajne imovine | Fixed asset register. Tracks acquisition values, depreciation and disposals. |
| P-PPI | Pregled poslovnih primitaka i izdataka | Summary of business receipts and expenses supporting the annual return. |
| DOH / DOH-Z | Prijava poreza na dohodak / prijava dohotka od zajedničke djelatnosti | Annual personal income tax return / joint activity income return. |
| JOPPD | Izvješće o primicima, porezu i doprinosima | Report of payments to individuals, taxes and contributions. |
| I-RA / U-RA | Knjiga izdanih / primljenih računa | Sales / purchase invoice registers for VAT accounting. |

The [income tax ordinance, Article 48(3)](https://narodne-novine.nn.hr/clanci/sluzbeni/2017_02_10_289.html) names the four books. See the [2025 amendment for PO-SD and PO-SD-Z](https://narodne-novine.nn.hr/clanci/sluzbeni/full/2025_01_16_149.html) and the [dated sources](compliance/sources.md) for rule versions.

## Businesses and tax status

| Hrvatski pojam | English description |
| --- | --- |
| Obrt / obrtnik | A registered trade / the individual running it. CroLedger uses “sole trader” for individual operation. |
| Paušalni obrt | A trade taxed on flat-rate income determined by a receipts band. |
| Obrt dohodaš | A trade taxed on actual income using business receipts and allowable expenses. |
| Obrt dobitaš | A trade subject to profit tax. The legal form remains an obrt. |
| j.d.o.o. / d.o.o. | Jednostavno društvo s ograničenom odgovornošću / društvo s ograničenom odgovornošću. Simple limited liability company / limited liability company. |
| PDV · porez na dodanu vrijednost | Value added tax (VAT). Track registration separately from legal form and income tax regime. |
| PDV ID · PDV identifikacijski broj | VAT identification number. A field separate from domestic VAT registration. |
| P-PDV | VAT registration request. |
| Osnova osiguranja | Basis for social insurance. Distinguishes a primary occupation from a secondary activity. |
| Predujam / razlika / preplata | Advance payment / balance after settlement / overpayment. Check whether an advance relates to tax or a customer invoice. |
| Račun / bankovni račun / naplata | Invoice / bank account / collection of payment. Context matters when translating “račun”. |

## Identifiers, institutions and evidence

| Code or name | Hrvatski naziv ili opis | English description |
| --- | --- | --- |
| OIB | Osobni identifikacijski broj | Croatian identification number for a person or entity. Several trades can share an owner's OIB. |
| MBO / MBS | Matični broj obrta / matični broj subjekta | Trade register number / court register entity number. |
| RPO | Registar poreznih obveznika | Taxpayer register. Also used for the registration form. |
| PKK | Porezno-knjigovodstvena kartica | Tax authority account statement used to reconcile charges, payments and credits. |
| ePorezna | Elektroničke usluge Porezne uprave | Croatian Tax Administration portal. Preparing a file locally does not prove filing. |
| NN | Narodne novine | Croatia’s official gazette. References identify the issue and year. |
| HNB | Hrvatska narodna banka | Croatian National Bank, a source of exchange rates. |
| FINA | Financijska agencija | Financial Agency. |
| eRačun | Elektronički račun | Structured electronic invoice. A PDF alone is insufficient for this workflow. |
| Fiskalizacija | Fiskalizacija računa | Reporting invoice data to the tax authority under the applicable fiscalisation rules. |
| JIR / ZKI | Jedinstveni identifikator računa / zaštitni kod izdavatelja | Authority-issued invoice identifier / issuer-generated protection code. |
