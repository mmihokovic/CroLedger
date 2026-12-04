# CroCRAP – besplatna open-source fiskalizacija i eRačuni za Hrvatsku

*Cut the CRAP. Keep the invoices.*

CroCRAP je samostalno hostirana platforma za račune i poslovne knjige malih poduzetnika. Ova razvojna verzija podržava račune za prekogranične B2B usluge prema općem pravilu, kupcima unutar i izvan područja PDV-a EU-a. PDF je dostupan na hrvatskom ili engleskom, a računi i bankovni primici u EUR, GBP ili USD. Za j.d.o.o. dostupni su dvojno knjigovodstvo, priprema i uvoz domaćih eRačuna te radne evidencije za PDV, plaće i godišnji zaključak.

CroCRAP is self-hosted invoicing software for Croatian small businesses. This development slice covers ordinary invoices for general-rule B2B services inside and outside the EU VAT territory. It supports EUR, GBP and USD invoices and receipts. Foreign-currency PDFs show the EUR equivalent from the recorded invoice exchange rate. The taxpayer runs the installation and controls its data. [Compliance requirements](docs/compliance/requirements.md) · [Implementation status](docs/implementation-status.md)

## Demo with Docker Compose

Start the demo from the repository directory with Docker running.

```sh
docker compose up -d --build --wait
docker compose exec app cat /var/lib/crocrap/state/setup-code
```

Enter the one-time setup code and choose an administrator password with at least 14 characters. On the overview, select **Create EU demo draft** for German design services in EUR or **Create non-EU demo draft** for UK software services in GBP. The language switch is at the top. Issue either draft, download the PDF and record a synthetic receipt. A demo receipt of GBP 600 at EUR 1.175 per GBP gives EUR 705. [Local demo](http://127.0.0.1:8080)

Unesite jednokratni kod i odaberite administratorsku lozinku od najmanje 14 znakova. Na pregledu odaberite **Izradi demo nacrt za EU** ili **Izradi demo nacrt izvan EU-a**. Nakon izdavanja možete preuzeti PDF i evidentirati izmišljeni bankovni primitak. [Lokalni demo](http://127.0.0.1:8080)

`docker compose down` stops the demo while retaining its PostgreSQL and application state volumes.

## j.d.o.o. demo · Demo za j.d.o.o.

Start the company demo with its own database and state volumes on port 8081.

```sh
CROCRAP_MODE=CompanyDemo CROCRAP_PORT=8081 docker compose -p crocrap-company up -d --build --wait
docker compose -p crocrap-company exec app cat /var/lib/crocrap/state/setup-code
```

In PowerShell set `$env:CROCRAP_MODE = 'CompanyDemo'` and `$env:CROCRAP_PORT = '8081'` before running the two `docker compose` commands. Open the [company demo](http://127.0.0.1:8081) and complete setup. The separate Compose project keeps the company's OIB, books and demo data isolated.

Open **Poslovne knjige**, enter a reference and open the demo books with EUR 1 of paid capital. Create and issue the EU and non-EU demo drafts from **Pregled**. In **Otvorene stavke**, record a supplier invoice or an invoice already issued through an external channel, with its source PDF or XML and reference. In **Bankovni izvodi**, import and allocate an EUR CSV to the invoices or to an offset account. Open **Dnevnik knjiženja** to review postings and export the trial balance.

The CSV header is `id,date,amount,reference`. Use one row per bank transaction, a stable bank ID, ISO dates and signed EUR amounts with a decimal point. Enter the statement's starting and ending balances. The first statement starts at the bank balance in the opening books. For example, a EUR 600 receipt for the EUR demo invoice takes a EUR 1 opening balance to EUR 601. [Company requirements](docs/requirements/jdoo.md) · [Implementation status](docs/implementation-status.md)

In the company menu, open **eInvoices and fiscalisation** to prepare or archive a domestic UBL invoice, record external evidence and download unsigned request XML. **VAT**, **Payroll**, **Assets and inventory** and **Annual close** connect the workpapers and company registers to the journal. The payroll calculation and annual report exports support review and manual filing through the authorised services. [Company scope](docs/implementation-status.md#jdoo-development-scope)

U izborniku **Poslovne knjige** otvorite **eRačuni i fiskalizacija** za pripremu ili uvoz domaćeg UBL-a, evidentiranje vanjskih potvrda i preuzimanje nepotpisanih zahtjeva. **PDV**, **Plaće**, **Imovina i zalihe** te **Godišnji zaključak** povezuju radne obračune i evidencije s dnevnikom knjiženja. Radni izvozi služe za provjeru i pripremu prijava u ovlaštenim servisima.

## Data and deployment · Podaci i instalacija

The demo listens on loopback and uses fictitious data. Back up the PostgreSQL database with the books and original documents, and the application state volume with session keys. The installation belongs to its operator. Direct exchange and official conformity remain pending. [Development and verification](CONTRIBUTING.md) · [Conformity runbook](docs/compliance/conformity-testing.md)

Demo je dostupan lokalno i koristi izmišljene podatke. Sigurnosna kopija obuhvaća PostgreSQL bazu s poslovnim knjigama i dokumentima te spremište stanja aplikacije s ključevima sesije. Instalacijom i podacima upravlja korisnik. Izravna razmjena eRačuna i službena provjera sukladnosti još su otvorene.

## License

Copyright © 2026 CroCRAP contributors. CroCRAP is distributed under AGPL-3.0-only. [License](LICENSE) · [Third-party notices](THIRD-PARTY-NOTICES.md) · [Security reporting](SECURITY.md)
