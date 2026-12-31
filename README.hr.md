[English](README.md) · **Hrvatski**

# CroLedger

Računovodstvena aplikacija otvorenog koda za hrvatske obrtnike i mala trgovačka društva. CroLedger povezuje račune, naplate i porezne evidencije. Uplatu možete pratiti od bankovnog izvoda do knjige prometa (KPR) i godišnjeg izvješća za paušalni obrt (PO-SD).

**Aplikacija je u razvoju.** Trenutačni prioriteti su paušalni obrt i prijelaz na vođenje poslovnih knjiga po dohotku. U demonstraciji za j.d.o.o. možete isprobati glavnu knjigu. Planiramo proširiti podršku za ostale obrtnike i male d.o.o.

[Rječnik pojmova](docs/glossary.md) · [Vodič kroz značajke](docs/feature-book.hr.md) · [Brzi početak](#brzi-početak) · [Demo za društva](#demo-za-jdoo) · [Stanje razvoja](docs/implementation-status.md) · [Plan rada](docs/roadmap.md) · [Dnevnik promjena](CHANGELOG.md)

## Brzi početak

Pokrenite Docker i otvorite terminal u mapi repozitorija. Ovim naredbama pokrećete demonstraciju CroLedger Communityja i prikazujete jednokratni kod za prvu prijavu.

```sh
docker compose up -d --build --wait
docker compose exec app cat /var/lib/croledger/state/setup-code
```

1. Otvorite [lokalnu demonstraciju](http://127.0.0.1:8080). Pri prvoj prijavi unesite kod i odaberite administratorsku lozinku od 14 do 128 znakova. Jezik sučelja možete promijeniti pri vrhu stranice.
2. Na stranici **Pregled** odaberite **Izradi demo nacrt za EU** za usluge dizajna njemačkom kupcu u EUR ili **Izradi demo nacrt izvan EU-a** za softverske usluge britanskom kupcu u GBP.
3. Izdajte ogledni račun i preuzmite PDF na hrvatskom ili engleskom jeziku. Evidentirajte izmišljenu uplatu. Primjerice, 600 GBP po tečaju od 1,175 EUR za 1 GBP povećava promet u KPR-u za 705 EUR.

U demonstraciji koristite samo izmišljene podatke. Naredba `docker compose down` zaustavlja demonstraciju i čuva bazu podataka i stanje aplikacije.

## Od računa do poreznog izvješća

U **Poreznom profilu** za trenutačno razdoblje ostavite označeno **Vrijedi do promjene**. Pri promjeni osnove osiguranja upišite zadnji dan prethodnog razdoblja i dodajte novo od sljedećeg dana. Prije spremanja provjerite oba datuma.

U izborniku **Kupci → Uvezi kupce** učitajte datoteku CLIF 1.0 ili zalijepite JSON. Dopunite adrese, provjerite podatke i potvrdite odabrane retke. Spremljene prijedloge kupaca možete otvoriti i iz povijesti uvoza. [Upute na engleskom](docs/requirements/clif.md#customer-directory)

CroLedger podržava prekogranične usluge poslovnim kupcima prema općem pravilu o mjestu obavljanja usluge u EUR, GBP i USD. Računi u stranoj valuti prikazuju i evidentiranu protuvrijednost u eurima.

| Zadatak | Gdje početi |
| --- | --- |
| Postavljanje obrta | Provjerite [podatke iz registra po OIB-u](docs/requirements/registry-lookup.hr.md) prije primjene. Zasebno potvrdite porezni profil i bankovne podatke. |
| Uvoz postojećeg poslovanja | U izborniku **Uvoz** pregledajte [primjer CLIF 1.0](src/CroLedger.Application/Imports/example.json) i provjerite duplikate. Potvrda sprema prijedloge odvojeno od poslovnih knjiga. U povijesti uvoza zasebno pregledajte i potvrdite [prijenos računa i početnih stanja](docs/feature-book.hr.md#uvoz-postojećeg-poslovanja). |
| Naplata u GBP | U **Postavke → Upute za uplatu u GBP** unesite podatke za lokalni prijenos u Ujedinjenom Kraljevstvu ili SWIFT. Na nacrtu odaberite [način uplate](docs/feature-book.hr.md#upute-za-uplatu-na-revolut-gbp). |
| Povezivanje bankovnih uplata | U **Knjiga prometa (KPR) → Revolut izvodi** pregledajte hrvatski Revolut Business PDF ili engleski CSV i arhivirajte izvornik. Sam uvoz ne mijenja KPR. Za uplate iz PDF-a provjerite datum i odaberite **Dodaj za povezivanje**. Provjerite [predloženi račun i tečaj](docs/requirements/tax.md#revolut-gbp-statement). Uplatu možete raspodijeliti ili povezati s postojećim primitkom. |
| Provjera primitaka | KPR prikazuje povezane uplate, zasebne gotovinske i bezgotovinske primitke, dnevne i godišnje zbrojeve te povijest ispravaka. Dostupan je izvoz u CSV. Zasebno pregledajte [odobrenja, predujmove i povrate](docs/requirements/invoice-adjustments.hr.md). |
| Priprema PO-SD-a | U izborniku **Porezi** administrator može prenijeti zbrojeve iz KPR-a za [2025. ili 2026.](docs/requirements/tax.md#po-sd-for-2025-and-2026), provjeriti uplate poreza i spremiti XML. Obrazac predajte zasebno i potom priložite potvrdu o zaprimanju. |

[Format datoteke CLIF](docs/requirements/clif.md) · [JSON shema](src/CroLedger.Application/Imports/clif-1.0.schema.json) · [Pragovi i prijelaz na dohodaša](docs/obrti.hr.md#o03a-izlazak-iz-paušala)

### Usklađivanje poreznih obveza

- U [kalendaru obveza](docs/requirements/tax.md#flat-rate-tax-calendar) provjerite rokove predujmova, doprinosa i predaje PO-SD-a. Uskladite [doprinose](docs/requirements/tax.md#flat-rate-contributions) s porezno-knjigovodstvenom karticom (PKK).
- U odjeljku [**Kvartalni predujmovi**](docs/requirements/tax.md#quarterly-flat-rate-advances) unesite potvrđena zaduženja, dospijeća i uplate. U PO-SD-u odaberite **Popuni iz evidentiranih uplata** i provjerite zbroj prema PKK-u.
- U odjeljku [**Godišnja razlika**](docs/requirements/tax.md#annual-po-sd-settlement) potvrdite [mjerodavnu predaju](docs/requirements/tax.md#reviewed-po-sd-filings) prema ePoreznoj ili PKK-u. Evidentirajte uplate i preplate. Kalendar prikazuje preostali iznos nakon [povrata i preknjiženja](docs/requirements/tax.md#annual-tax-credit-refunds-and-reallocations).

## Demo za j.d.o.o.

Za odvojeni OIB društva, poslovne knjige i ogledne podatke koristite zaseban projekt Docker Compose na portu 8081. U ljusci POSIX pokrenite sljedeće naredbe.

```sh
CROLEDGER_MODE=CompanyDemo CROLEDGER_PORT=8081 docker compose -p croledger-company up -d --build --wait
docker compose -p croledger-company exec app cat /var/lib/croledger/state/setup-code
```

U PowerShellu otvorite novi prozor terminala i umjesto toga pokrenite ove naredbe.

```powershell
$env:CROLEDGER_MODE = 'CompanyDemo'
$env:CROLEDGER_PORT = '8081'
docker compose -p croledger-company up -d --build --wait
docker compose -p croledger-company exec app cat /var/lib/croledger/state/setup-code
```

1. Otvorite [demonstraciju za društva](http://127.0.0.1:8081) i dovršite postavljanje. U izborniku **Poslovne knjige** unesite referencu i otvorite knjige s 1 EUR uplaćenog kapitala.
2. Na stranici **Pregled** izdajte ogledne račune za EU i izvan EU-a. U **Otvorenim stavkama** evidentirajte ulazni račun ili račun izdan drugim putem te priložite izvorni PDF ili XML i referencu.
3. U **Bankovnim izvodima** uvezite CSV u eurima i povežite transakcije s računima ili protukontom. Koristite zaglavlje `id,date,amount,reference`, stalni identifikator za svaku transakciju, datume u formatu ISO i iznose s predznakom i decimalnom točkom. Unesite početno i završno stanje. Prvi izvod počinje sa stanjem banke pri otvaranju knjiga. Uplata od 600 EUR povećava početnih 1 EUR na 601 EUR.
4. U **Dnevniku knjiženja** provjerite knjiženja i izvezite bruto bilancu. U odjeljku **eRačuni i fiskalizacija** pripremite ili uvezite domaći UBL, evidentirajte vanjske potvrde i preuzmite nepotpisane XML zahtjeve. Evidencije PDV-a, plaća, imovine, zaliha i godišnjeg zaključka služe za provjeru i ručnu predaju putem ovlaštenih servisa.

[Zahtjevi za društva](docs/requirements/jdoo.md) · [Dostupne funkcije](docs/implementation-status.md#jdoo-development-scope)

## Načini korištenja i integracije

**CroLedger Community** instalirate na vlastitu infrastrukturu za jednog poreznog obveznika po instalaciji, bez pretplate i licencnog ključa. Sami upravljate instalacijom, nadogradnjama i sigurnosnim kopijama. Planirana je i instalacija u vlastitoj pretplati na Azure.

**CroLedger Cloud** je [planirana usluga uz pretplatu](docs/requirements/cloud.md) na Azureu. Koristit će istu aplikaciju otvorenog koda i uključivati smještaj aplikacije, održavanje, sigurnosne kopije i podršku. Svaki će porezni obveznik upravljati svojim knjigama i moći ih izvesti.

Za lokalnu demonstraciju s izmišljenim podacima dostupan je [probni MCP pristup samo za čitanje](docs/architecture/0003-chatgpt-google.md#local-read-only-preview). [Planirane integracije](docs/requirements/integrations.md) uključuju dodatak za ChatGPT, pretinac za ručno učitane dokumente i odabrane datoteke s Google Drivea i Gmaila te opcionalnu pomoć umjetne inteligencije u aplikaciji. Dostupnost ovisi o odobrenju pružatelja i ovlastima povezanog računa. Knjiženje, slanje i fiskalizacija traže izričitu potvrdu u CroLedgeru.

## Sigurnosne kopije i nadogradnje

Demonstracija je dostupna samo na lokalnom računalu. Izradite sigurnosnu kopiju baze PostgreSQL s poslovnim knjigama i izvornim dokumentima te spremišta stanja aplikacije s ključevima sesije. Izravna razmjena eRačuna i službena provjera sukladnosti još su u planu.

Prije nadogradnje zaustavite upis i zasebno provjerite obnovu obaju spremišta. Sačuvajte prethodnu verziju aplikacije i postavke za povratak. Zadržite postojeću bazu, korisnika, lozinku, mapu stanja i naziv projekta Compose. Promjena naziva može otvoriti praznu instalaciju.

- **Izravno pokretanje API-ja ili EF alata.** Preimenujte postavku veze u `ConnectionStrings__CroLedger`. Za API obvezno postavite `CroLedger__Mode` na postojeći način rada (`Local`, `Demo` ili `CompanyDemo`) i `CroLedger__StatePath` na postojeću mapu. U JSON konfiguraciji koristite odjeljak `CroLedger` i ključ `ConnectionStrings:CroLedger`. API više ne odabire način rada sam.
- **Compose.** Koristite `CROLEDGER_MODE` i `CROLEDGER_PORT`. Zadržite postojeće vrijednosti u `CROLEDGER_DB_NAME`, `CROLEDGER_DB_USER`, `CROLEDGER_DB_PASSWORD` i `CROLEDGER_CONNECTION_STRING`. Provjerite datoteku naredbom `docker compose -p POSTOJECI_PROJEKT --env-file .env.croledger config --quiet`. S istim opcijama pokrenite `up -d --build --wait`. Spremište aplikacije spaja se na `/var/lib/croledger/state`.
- **Prijenos postavki.** Aplikacija više ne čita stare nazive. Za jednostavne UTF-8 datoteke s varijablama okruženja pokrenite lokalno `node tools/migrate-env.cjs PRETHODNI_NAZIV .env .env.croledger` uz Node.js 24. Upišite prethodni naziv aplikacije. Alat kopira datoteku i mijenja samo nazive ključeva za način rada, priključak, mapu stanja i vezu s bazom. Ne prepisuje postojeće datoteke. Složene vrijednosti i sukobe provjerite ručno. Zaštitite obje datoteke i ažurirajte varijable servisa.
- **Provjera.** Prijavite se, po potrebi ponovno odaberite jezik i usporedite podatke obveznika, knjige i izvorne PDF-ove računa. Ako se neočekivano pojavi prvo postavljanje, stanite i provjerite spremišta i vezu s bazom. Po potrebi obnovite sigurnosnu kopiju uz prethodnu verziju i postavke.

[Razvoj i testiranje](CONTRIBUTING.md) · [Zahtjevi i usklađenost](docs/compliance/requirements.md) · [Provjera sukladnosti](docs/compliance/conformity-testing.md)

## Licenca

Autorska prava © 2026. suradnici projekta CroLedger. CroLedger se distribuira pod licencom AGPL-3.0-only. Za izdanja usluge CroLedger Cloud bit će dostupan odgovarajući izvorni kod verzije u uporabi.

[Izvorni kod](https://github.com/mmihokovic/CroLedger) · [Licenca](LICENSE) · [Napomene o komponentama trećih strana](THIRD-PARTY-NOTICES.md) · [Prijava sigurnosnog problema](SECURITY.md)
