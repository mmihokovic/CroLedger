# CroCRAP – besplatna open-source fiskalizacija i eRačuni za Hrvatsku

*Cut the CRAP. Keep the invoices.*

CroCRAP je samostalno hostirana platforma za račune i evidenciju uplata malih poduzetnika. Ova razvojna verzija podržava izdavanje računa za prekogranične B2B usluge prema općem pravilu, kupcima unutar i izvan područja PDV-a EU-a. PDF je dostupan na hrvatskom ili engleskom, a računi i bankovni primici u EUR, GBP ili USD. Razmjena eRačuna, fiskalizacija i eIzvještavanje su u planu.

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

## Data and deployment · Podaci i instalacija

The demo listens on loopback and uses fictitious data. For backups, include the PostgreSQL database, which contains issued PDFs and receipt records, and the application state volume, which holds session keys. The installation belongs to its operator. Direct eInvoice exchange and official conformity testing are later milestones. [Development and verification](CONTRIBUTING.md) · [Implementation status](docs/implementation-status.md)

Demo je dostupan lokalno i koristi izmišljene podatke. Sigurnosna kopija obuhvaća PostgreSQL bazu s dokumentima i evidencijom primitaka te spremište stanja aplikacije s ključevima sesije. Instalacijom i podacima upravlja korisnik. Izravna razmjena eRačuna i službena provjera sukladnosti predviđene su u sljedećim fazama.

## License

Copyright © 2026 CroCRAP contributors. CroCRAP is distributed under AGPL-3.0-only. [License](LICENSE) · [Third-party notices](THIRD-PARTY-NOTICES.md) · [Security reporting](SECURITY.md)
