# CroLedger – eRačuni, fiskalizacija i poslovne knjige

CroLedger se razvija kao cjelovito računovodstveno rješenje otvorenog koda za hrvatske paušalne i druge male obrtnike te za j.d.o.o. i mali d.o.o. Poduzetnik samostalno hostira instalaciju i upravlja svojim podacima. Razvojna verzija pokriva prekogranične B2B usluge u EUR, GBP i USD te poslovne knjige j.d.o.o.-a s pripremom i uvozom domaćih eRačuna i radnim evidencijama PDV-a, plaća i godišnjeg zaključka. PDF računa dostupan je na hrvatskom ili engleskom.

CroLedger is an open-source, self-hosted accounting project for Croatian flat-rate and other small sole traders, as well as small limited liability companies including j.d.o.o. and d.o.o. The current build covers general-rule cross-border B2B services, receipts in EUR, GBP and USD, and a j.d.o.o. ledger with domestic eInvoice preparation and intake. Foreign-currency invoices show the recorded EUR equivalent. VAT, payroll and annual close workpapers support review. The roadmap includes optional in-app AI assistance for eligible ChatGPT Plus users. [Product and compliance requirements](docs/compliance/requirements.md) · [Implementation status](docs/implementation-status.md)

## Demo with Docker Compose

Start the demo from the repository directory with Docker running.

```sh
docker compose up -d --build --wait
docker compose exec app cat /var/lib/croledger/state/setup-code
```

Enter the one-time setup code and choose an administrator password with at least 14 characters. On the overview, select **Create EU demo draft** for German design services in EUR or **Create non-EU demo draft** for UK software services in GBP. The language switch is at the top. Issue either draft, download the PDF and record a synthetic receipt. A demo receipt of GBP 600 at EUR 1.175 per GBP gives EUR 705. [Local demo](http://127.0.0.1:8080)

Unesite jednokratni kod i odaberite administratorsku lozinku od najmanje 14 znakova. Na pregledu odaberite **Izradi demo nacrt za EU** ili **Izradi demo nacrt izvan EU-a**. Nakon izdavanja možete preuzeti PDF i evidentirati izmišljeni bankovni primitak. [Lokalni demo](http://127.0.0.1:8080)

`docker compose down` stops the demo while retaining its PostgreSQL and application state volumes.

## j.d.o.o. demo · Demo za j.d.o.o.

Start the company demo with its own database and state volumes on port 8081.

```sh
CROLEDGER_MODE=CompanyDemo CROLEDGER_PORT=8081 docker compose -p croledger-company up -d --build --wait
docker compose -p croledger-company exec app cat /var/lib/croledger/state/setup-code
```

In PowerShell set `$env:CROLEDGER_MODE = 'CompanyDemo'` and `$env:CROLEDGER_PORT = '8081'` before running the two `docker compose` commands. Open the [company demo](http://127.0.0.1:8081) and complete setup. The separate Compose project keeps the company's OIB, books and demo data isolated.

Open **Poslovne knjige**, enter a reference and open the demo books with EUR 1 of paid capital. Create and issue the EU and non-EU demo drafts from **Pregled**. In **Otvorene stavke**, record a supplier invoice or an invoice already issued through an external channel, with its source PDF or XML and reference. In **Bankovni izvodi**, import and allocate an EUR CSV to the invoices or to an offset account. Open **Dnevnik knjiženja** to review postings and export the trial balance.

The CSV header is `id,date,amount,reference`. Use one row per bank transaction, a stable bank ID, ISO dates and signed EUR amounts with a decimal point. Enter the statement's starting and ending balances. The first statement starts at the bank balance in the opening books. For example, a EUR 600 receipt for the EUR demo invoice takes a EUR 1 opening balance to EUR 601. [Company requirements](docs/requirements/jdoo.md) · [Implementation status](docs/implementation-status.md)

In the company menu, open **eInvoices and fiscalisation** to prepare or archive a domestic UBL invoice, record external evidence and download unsigned request XML. **VAT**, **Payroll**, **Assets and inventory** and **Annual close** connect the workpapers and company registers to the journal. The payroll calculation and annual report exports support review and manual filing through the authorised services. [Company scope](docs/implementation-status.md#jdoo-development-scope)

U izborniku **Poslovne knjige** otvorite **eRačuni i fiskalizacija** za pripremu ili uvoz domaćeg UBL-a, evidentiranje vanjskih potvrda i preuzimanje nepotpisanih zahtjeva. **PDV**, **Plaće**, **Imovina i zalihe** te **Godišnji zaključak** povezuju radne obračune i evidencije s dnevnikom knjiženja. Radni izvozi služe za provjeru i pripremu prijava u ovlaštenim servisima.

## Data and deployment · Podaci i instalacija

The demo listens on loopback and uses fictitious data. Back up the PostgreSQL database with the books and original documents, and the application state volume with session keys. The installation belongs to its operator. Direct exchange and official conformity remain pending. [Development and verification](CONTRIBUTING.md) · [Conformity runbook](docs/compliance/conformity-testing.md)

Demo je dostupan lokalno i koristi izmišljene podatke. Sigurnosna kopija obuhvaća PostgreSQL bazu s poslovnim knjigama i dokumentima te spremište stanja aplikacije s ključevima sesije. Instalacijom i podacima upravlja korisnik. Izravna razmjena eRačuna i službena provjera sukladnosti još su otvorene.

### Upgrading an existing installation

Point `ConnectionStrings__CroLedger` and `CroLedger__StatePath` at the existing database and state directory. The old configuration keys are accepted during the upgrade. Sign in again after switching to CroLedger. Issued PDFs remain available from the archive with their original bytes.

To reuse the volumes of a Compose demo created under the previous name, use the existing Compose project name with `docker compose -p`. Set `CROLEDGER_DB_NAME`, `CROLEDGER_DB_USER` and `CROLEDGER_DB_PASSWORD` to the values in that installation and set `CROLEDGER_CONNECTION_STRING` to its matching connection string. For the original default demo, the project, database and user were all `crocrap`, with the password `crocrap-demo-fixture`. Use the same startup command and point any setup-code lookup at `/var/lib/croledger/state/setup-code`.

## License

Copyright © 2026 CroLedger contributors. CroLedger is distributed under AGPL-3.0-only. [License](LICENSE) · [Third-party notices](THIRD-PARTY-NOTICES.md) · [Security reporting](SECURITY.md)
