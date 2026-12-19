# CroLedger – eRačuni, fiskalizacija i poslovne knjige

CroLedger se razvija kao cjelovito računovodstveno rješenje otvorenog koda za hrvatske paušalne i druge male obrtnike te za j.d.o.o. i mali d.o.o. Razvojna verzija pokriva prekogranične B2B usluge u EUR, GBP i USD te poslovne knjige j.d.o.o.-a s pripremom i uvozom domaćih eRačuna i radnim evidencijama PDV-a, plaća i godišnjeg zaključka. PDF računa dostupan je na hrvatskom ili engleskom.

CroLedger is an open-source accounting project for Croatian flat-rate and other small sole traders, as well as small limited liability companies including j.d.o.o. and d.o.o. The current build covers general-rule cross-border B2B services, receipts in EUR, GBP and USD, and a j.d.o.o. ledger with domestic eInvoice preparation and intake. Foreign-currency invoices show the recorded EUR equivalent. VAT, payroll and annual close workpapers support review. [Product and compliance requirements](docs/compliance/requirements.md) · [Implementation status](docs/implementation-status.md)

[Dnevnik promjena / Changelog](CHANGELOG.md) · [Pragovi i prijelaz na dohodaša](docs/obrti.md#o03a-izlazak-iz-paušala)

**Uvoz podataka** · U izborniku **Uvoz** preuzmite [primjer CLIF 1.0](src/CroLedger.Application/Imports/example.json), pregledajte JSON i provjerite duplikate. Potvrda sprema prijedloge odvojeno od poslovnih knjiga. Za obrt je u povijesti uvoza dostupan zaseban [prijenos računa i početnih stanja](docs/feature-book.md#uvoz-postojećeg-poslovanja).

**Import** · Preview historical data, check duplicates and store proposals for later review. [File specification](docs/requirements/clif.md) · [JSON Schema](src/CroLedger.Application/Imports/clif-1.0.schema.json)

## CroLedger Community and CroLedger Cloud · Načini korištenja

**CroLedger Community** runs on your own infrastructure with one taxpayer per installation, free of subscription and licence-key requirements. You manage deployment, upgrades and backups. Deploying Community in your own Azure subscription is a planned Bring Your Own Cloud option.

**CroLedger Cloud** is a planned optional paid Azure service operated by CroLedger. The same AGPL-3.0-only accounting application powers both offerings. A Cloud subscription will cover hosting, maintenance, backups and support under its terms. Each taxpayer will control their own books and be able to export them. [Cloud requirements](docs/requirements/cloud.md) · [Roadmap](docs/roadmap.md)

**CroLedger Community** instalirate na vlastitu infrastrukturu, s jednim poreznim obveznikom po instalaciji, bez pretplate i licencnog ključa. Vi upravljate instalacijom, nadogradnjama i sigurnosnim kopijama. Planirana je i instalacija Communityja u vlastitoj Azure pretplati.

**CroLedger Cloud** planirana je opcionalna usluga uz pretplatu kojom CroLedger upravlja u Azureu. Obje ponude koriste istu računovodstvenu aplikaciju otvorenog koda pod licencom AGPL-3.0-only. Pretplata će pokrivati hosting, održavanje, sigurnosne kopije i podršku prema uvjetima usluge. Svaki porezni obveznik upravljat će vlastitim knjigama i moći ih izvesti. [Zahtjevi za Cloud](docs/requirements/cloud.md) · [Plan rada](docs/roadmap.md)

## Planned integrations · Planirane integracije

The roadmap includes a CroLedger plugin for supported ChatGPT conversations, a Document Inbox for selected uploads and permitted Google Drive and Gmail evidence, and separate optional in-app AI. Read results and reversible drafts come from CroLedger's accounting services. Sensitive actions require review in CroLedger. Availability depends on provider approval, the host and the connected account. [Integration requirements](docs/requirements/integrations.md)

Plan uključuje CroLedger plugin za podržane ChatGPT razgovore, ulaznu poštu dokumenata za odabrane datoteke iz Google Drivea, Gmaila ili ručnog uvoza te zasebnu opcionalnu AI pomoć. Nacrti i prijedlozi koriste pravila CroLedgera, a knjiženje, slanje i fiskalizacija traže izričitu potvrdu u aplikaciji. Dostupnost ovisi o podršci i odobrenjima pružatelja te povezanom računu. [Zahtjevi za integracije](docs/requirements/integrations.md)

An opt-in read-only MCP preview is available for synthetic local demos. Lokalni demo podržava probni MCP pristup za čitanje prometa i otvorenih računa. [MCP preview and test](docs/architecture/0003-chatgpt-google.md#local-read-only-preview)

## CroLedger Community quick start · Brzi početak

Start the demo from the repository directory with Docker running. Pokrenite demo iz direktorija repozitorija dok je Docker pokrenut.

```sh
docker compose up -d --build --wait
docker compose exec app cat /var/lib/croledger/state/setup-code
```

Enter the one-time setup code and choose an administrator password with at least 14 characters. On the overview, select **Create EU demo draft** for German design services in EUR or **Create non-EU demo draft** for UK software services in GBP. The language switch is at the top. Issue either draft, download the PDF and record a synthetic receipt. A demo receipt of GBP 600 at EUR 1.175 per GBP gives EUR 705. [Local demo](http://127.0.0.1:8080)

Unesite jednokratni kod i odaberite administratorsku lozinku od najmanje 14 znakova. Na pregledu odaberite **Izradi demo nacrt za EU** ili **Izradi demo nacrt izvan EU-a**. Nakon izdavanja možete preuzeti PDF i evidentirati izmišljeni bankovni primitak. [Lokalni demo](http://127.0.0.1:8080)

Open **Turnover book (KPR) / Knjiga prometa (KPR)** to review linked bank payments and record standalone cash or non-cash receipts. The book shows daily and annual totals, keeps corrections and exports its entries as CSV. Under **Taxes / Porezi**, the administrator can copy the KPR totals into a PO-SD calculation for 2025 or 2026, review them and enter confirmed tax payments. Save the XML and attach the external acknowledgement after submission. [PO-SD workflow](docs/requirements/tax.md#po-sd-for-2025-and-2026)

U **Knjiga prometa (KPR) → Revolut izvodi** pregledajte hrvatski Revolut Business PDF ili engleski CSV. Potvrdite promet i arhivirajte izvornik. Sam uvoz ne mijenja KPR. Za GBP uplatu iz PDF-a provjerite datum i odaberite **Dodaj za povezivanje**. Za prihvatljive uplate iz PDF-a ili CSV-a odaberite izdani ili uvezeni račun i potvrdite tečaj primitka. [Uvoz i povezivanje Revolut izvoda](docs/requirements/tax.md#revolut-gbp-statement)

U **Postavke → Upute za uplatu u GBP** unesite podatke za lokalni UK prijenos ili SWIFT. Na GBP nacrtu odaberite način uplate. Pri uvozu izvoda CroLedger ističe otvoreni račun čiji se broj podudara s referencom. [Knjiga značajki](docs/feature-book.md#upute-za-uplatu-na-revolut-gbp)

U **Porezi → Doprinosi** možete pregledati prijedlog obračuna, unijeti potvrđeno zaduženje i uskladiti uplaćene iznose prema PKK-u. [Evidencija doprinosa](docs/requirements/tax.md#flat-rate-contributions)

U **Porezi → Kalendar obveza** možete pregledati rokove predujmova, doprinosa i predaje PO-SD za odabranu poreznu godinu te otvoriti odgovarajuću evidenciju. [Porezni kalendar](docs/requirements/tax.md#flat-rate-tax-calendar)

U **Porezi → Godišnja razlika** evidentirajte uplate i preplate potvrđene na PKK-u uz predani PO-SD. Kalendar prikazuje preostalu godišnju obvezu ili preplatu nakon knjiženih povrata i preknjiženja. [Podmirenje godišnje razlike](docs/requirements/tax.md#annual-po-sd-settlement) · [Povrati i preknjiženja](docs/requirements/tax.md#annual-tax-credit-refunds-and-reallocations)

Kad postoji više predaja PO-SD-a za istu godinu, u **Godišnjoj razlici** potvrdite predaju koja se primjenjuje za usklađenje prema ePoreznoj ili PKK-u. [Pregled predanih verzija](docs/requirements/tax.md#reviewed-po-sd-filings)

U **Porezi → Kvartalni predujmovi** upišite potvrđeno zaduženje, dospijeće i pojedinačne uplate prema PKK-u. U obračunu PO-SD odaberite **Popuni iz evidentiranih uplata** i provjerite zbroj prema porezno-knjigovodstvenoj kartici. [Kvartalni predujmovi](docs/requirements/tax.md#quarterly-flat-rate-advances)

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

The Community demo listens on loopback and uses fictitious data. Back up the PostgreSQL database with the books and original documents, and the application state volume with session keys. Direct exchange and official conformity remain pending. [Development and verification](CONTRIBUTING.md) · [Conformity runbook](docs/compliance/conformity-testing.md)

Community demo dostupan je lokalno i koristi izmišljene podatke. Sigurnosna kopija obuhvaća PostgreSQL bazu s poslovnim knjigama i dokumentima te spremište stanja aplikacije s ključevima sesije. Izravna razmjena eRačuna i službena provjera sukladnosti još su otvorene.

### Upgrading an existing installation

Point `ConnectionStrings__CroLedger` and `CroLedger__StatePath` at the existing database and state directory. The old configuration keys are accepted during the upgrade. Sign in again after switching to CroLedger. Issued PDFs remain available from the archive with their original bytes.

To reuse the volumes of a Compose demo created under the previous name, use the existing Compose project name with `docker compose -p`. Set `CROLEDGER_DB_NAME`, `CROLEDGER_DB_USER` and `CROLEDGER_DB_PASSWORD` to the values in that installation and set `CROLEDGER_CONNECTION_STRING` to its matching connection string. For the original default demo, the project, database and user were all `crocrap`, with the password `crocrap-demo-fixture`. Use the same startup command and point any setup-code lookup at `/var/lib/croledger/state/setup-code`.

## License

Copyright © 2026 CroLedger contributors. CroLedger is distributed under AGPL-3.0-only. Cloud releases will offer Corresponding Source for the version in use. [Public source](https://github.com/mmihokovic/CroLedger) · [License](LICENSE) · [Third-party notices](THIRD-PARTY-NOTICES.md) · [Security reporting](SECURITY.md)
