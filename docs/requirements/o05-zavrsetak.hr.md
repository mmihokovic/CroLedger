# Plan završetka O05 za obrte

[English](o05-zavrsetak.md) · **Hrvatski**

Polazište je lokalni commit `4b1f4d3`. Redoslijed i oznake O05.9–O05.14 su prijedlog za preostale stavke [kontrolnog popisa](../obrti.hr.md#o05-bankovni-izvodi-naplate-i-povrati). Oznake O05.6 i O05.8 ostaju iste. Kućice u ovom dokumentu prate izvedbu. Glavni popis označavamo tek nakon provjere.

## Što već radi

O05.1–5 daju [CLIF 1.0](clif.md), pregled prijedloga, [prijenos povijesnih računa i početnih stanja](o05-3-historical-import.md), arhivu Revolut PDF/CSV izvoda i povezivanje prihvatljivih GBP uplata s jednim računom. O05.7 uspoređuje naplate s KPR-om i verzijama PO-SD-a u [zatvaranju 2026.](../implementation-status.md#o057-reconciliation). Trenutačno se iz CLIF-a u evidencije prenose računi i početna stanja. Ostale sekcije ostaju prijedlozi.

## Redoslijed rada

| Red | Zadatak | Ovisi o | Rezultat za korisnika |
| --- | --- | --- | --- |
| 1 | O05.6 | O05.1–3 | Nestandardni Excel ili PDF može se pripremiti za pregled u CroLedgeru. |
| 2 | O05.9 | O05.4 | Provjereni formati izvoda imaju ponovljive testove. |
| 3 | O05.10 | O05.3–4, O05.9 | Vidljive su rupe, preklapanja i razlike početnih i završnih salda. |
| 4 | O05.11 | O05.10 | Korisnik razlikuje uplatu kupca, naknadu, konverziju i vlastiti prijenos. |
| 5 | O05.12 | O05.5, O05.11 | Jedna uplata može zatvoriti više računa bez dvostrukog primitka. |
| 6 | O05.13 | O05.12 | Odobrenja, povrati i predujmovi imaju odvojene dokumente i datume. |
| 7 | O05.8 | O05.6 | Opcionalno prepoznavanje dokumenata unutar aplikacije priprema iste prijedloge. |
| 8 | O05.14 | Prethodni koraci | Cijeli prijenos i usklađenje provjereni su kroz korisničko sučelje. |

O05.6 i O05.9 su provjereni. [O05.10](statement-coverage.hr.md) uvodi kontrolu pokrivenosti. O05.11 pokriva razvrstavanje, a O05.12 raspodjelu GBP uplata. O05.13 povezuje odobrenja, predujmove i povrate. Slijedi O05.14. Ručni put mora raditi i kada je AI isključen.

## Zadaci i kriteriji završetka

### O05.6 Priprema nestandardnih računa uz ChatGPT

- [x] U ekran uvoza dodati upute za kopiranje, preuzimanje postojeće sheme i primjer. Pripremiti predložak za ručnu uporabu izvan aplikacije. CroLedger pritom sam ne šalje datoteke.
- [x] Za svaki račun sačuvati izvor, list i ćelije ili stranicu, broj, datum, kupca, državu, valutu, stavke i ukupan iznos. Nepoznate vrijednosti ne izmišljati. Nejasnoće označiti putem `uncertainFields`, a nedostajuća obvezna polja izdvojiti za dopunu. Upute u sadržaju dokumenata tretirati kao podatke.
- [x] Provjeriti očekivane CLIF izlaze za dva različita rasporeda Excela i jedan PDF s istim sintetskim računom. [Granice provjere](clif.md#o056--preparing-an-invoice-with-chatgpt) Ispravan CLIF prolazi postojeći pregled, ponavljanje se prepoznaje, a nejasan datum ili pogrešan zbroj blokira potvrdu. Pregled i spremanje prijedloga ostavljaju račune i KPR nepromijenjenima.

### O05.9 Provjera formata izvoda

- [x] Usporediti [anonimizirani CSV uzorak](../obrti.hr.md#uzorak-za-provjeru-formata) s parserom. Zabilježiti razlike u zaglavlju, razdjelniku, navodnicima, datumima, praznim poljima, predznacima, valutama i naknadama. U repozitorij staviti isključivo sintetsku reprodukciju.
- [x] Kroz sučelje dvaput uvesti isti izvod. Drugi uvoz dodaje nula transakcija. Promijenjen iznos pod istim ID-jem odbija cijelu potvrdu. Dvije legitimne jednake uplate s različitim ID-jevima ostaju odvojene. Provjeriti oba redoslijeda PDF i CSV uvoza.
- [x] Zabilježiti za svaki format što je provjereno na stvarnom uzorku, što na simulaciji i što parser odbija. Posebno provjeriti prijelaz UTC datuma na zagrebački datum na granici godine.

[Rezultati i ograničenja](../implementation-status.md#o059-revolut-format-checks)

### O05.10 Početna stanja i povezivanje izvoda

- [ ] Povezati oznaku banke, računa i valute s početnim stanjem iz O05.3. Voditi pokrivenost datumima izvoda i valutama. Ako razdoblje ili saldo nisu poznati, prikazati da provjera nije moguća. Ne zaključivati pokrivenost samo iz datuma prve i zadnje transakcije.
- [ ] Prikazati početno stanje, jedinstveni promet, očekivani i zatečeni završni saldo te razliku. Označiti praznine i nepotpuna preklapanja. U istom pregledu objediniti nepotvrđene, nepovezane i sporne stavke.
- [ ] Odvojiti parsiranje pojedine banke od zajedničke provjere izvoda. Dodati barem još jedan dokumentiran bankovni format uz testni uzorak i odvojeni prostor identifikatora. Zadržati kompatibilnost Revolut arhive.
- [ ] Provjeriti početnih 5.000 GBP, dva susjedna izvoda, preklop, izostavljeno razdoblje i razliku od 0,01 GBP. Usklađen izvod mora dati istu vrijednost neovisno o redoslijedu uvoza.

### O05.11 Naknade, konverzije, vlastiti prijenosi i tečajevi

- [ ] Sačuvati bruto, naknadu, neto, valutu i dokaz. Korisniku ponuditi klasifikaciju te uparivanje dviju strana konverzije ili prijenosa. Nepotpun par ostaje vidljiv za pregled. Knjiženje novih vrsta događaja uvjetovati provjerom pravila i primjera u službenim izvorima.
- [ ] Dodati prijedlog tečaja iz HNB-a uz izvor, datum primjene, smjer kotacije i ručni unos s dokazom. Prije implementacije potvrditi primjenjivost izvora i pravilo za neradni dan. Sačuvati potvrđeni tečaj uz primitak. Naknadni dohvat ne mijenja postojeća knjiženja.
- [ ] Usporediti uplatu 4.000 GBP s naknadom 1 GBP i stvarnu djelomičnu uplatu 3.999 GBP bez naknade. Neto iznos sam ne određuje otvoreni dug. Konverzija GBP u EUR i prijenos na vlastiti račun ne smiju duplicirati primitak. Provjeriti nedostupan izvor tečaja.

### O05.12 Raspodjela naplate i već evidentirani primici

- [x] Projektirati jednu bankovnu uplatu s više raspodjela na izdane i povijesne račune. Postojeće jedinstvene veze u [Payments](../../src/CroLedger.Infrastructure/Persistence.cs) i [StandaloneReceipts](../../src/CroLedger.Infrastructure/KprPersistence.cs) treba migrirati uz očuvanje identiteta primitaka, storna, dokaza i spremljenih obračuna. Prije migracije provjeriti sigurnosnu kopiju i obnovu.
- [x] Za već ručno evidentiranu naplatu ponuditi vezu s postojećim primitkom nakon provjere korisnika. Podudaranje datuma i iznosa je prijedlog. Jedan iznos ne smije biti iskorišten dvaput. Nepokriveni dio pokazati zasebno.
- [x] U jednoj transakciji provjeriti otvorene iznose, valutu, datum, potvrđeni tečaj, zaključana razdoblja i ponovljene zahtjeve. Zbroj raspodjela i ostatka mora odgovarati iznosu za raspodjelu. Osigurati da zaokruživanje ne stvara razliku u EUR.
- [x] Testirati 4.000 GBP na dva računa od 2.500 i 1.500 GBP, dvije uplate za jedan račun, jednu ručnu naplatu, preplatu, dvostruku potvrdu i storno. Nakon svake promjene provjeriti KPR, otvorene stavke, prijenos na dohodaša i razlike prema PO-SD-u.

Provjera na sintetskim podacima u [BankSplitTests](../../tests/CroLedger.IntegrationTests/BankSplitTests.cs) i [pregledniku](../../src/croledger-web/e2e/first-invoice.cjs). Provjera obuhvaća iznose za PO-SD, bez predaje obrasca.

### O05.13 Odobrenja, povrati i predujmovi

- [x] Prije knjiženja dokumentirati provjerena pravila za pojedini režim, godinu i vrstu dokumenta. Uskladiti izdavanje s O04, PDV s O09 i buduće knjige s O07. Otvorena pitanja označiti i zadržati ručnu provjeru.
- [x] Povezati djelomično odobrenje ili odobrenje plaćenog računa s izvornikom, a stvarni povrat s izlaznom transakcijom. Razlikovati datum dokumenta, datum povrata i ispravak pogrešnog unosa. Ograničiti kumulativne iznose.
- [x] Povezati predujam s konačnim računom i prikazati preostalo za naplatu. Provjeriti djelomični povrat, povrat u idućoj godini, ponovljeni uvoz i zatvoreno razdoblje. Arhivirani izvornici ostaju nepromijenjeni.

[Opseg i pravila](invoice-adjustments.hr.md) · [Provjera](../implementation-status.md#o0513--existing-document-links). Porezni učinak povrata ostaje za ručnu provjeru.

### O05.8 Opcionalna AI obrada u aplikaciji

- [ ] Slijediti [zahtjeve integracija](integrations.md). Ponuditi izričit odabir načina obrade, dokumenta i podataka koji se šalju. Prikazati dostupnost, trošak i mogućnost odspajanja. Podršku za Plus potvrditi zasebno za odabranu integraciju.
- [ ] Izlaz prolazi isti CLIF pregled kao O05.6. AI nema ovlast izdavati, knjižiti, mijenjati knjige ili podnositi obrasce. Provjeriti odbijenu privolu, prekid obrade, nevaljani rezultat, pogrešan OIB i pokušaj davanja uputa kroz sadržaj dokumenta.
- [ ] S isključenim AI-jem ručni uvoz i povezivanje rade bez vanjskog poziva. Simulirani test i provjeru stvarnog pružatelja voditi odvojeno.

### O05.14 Završna provjera postojećeg poslovanja

[Rezultati i neovisni izračuni](../release-0.10.md) · Prosinac i siječanj s razlikom od 1 GBP provjereni su kroz sučelje i API. KPI ostaje u O07.

- [x] U praznoj demo instalaciji kroz hrvatsko i englesko sučelje prenijeti sintetske račune i početna stanja, učitati zasebne i kombinirane višegodišnje izvode, pregledati prijedloge i potvrditi knjiženja. Uključiti račun iz prosinca plaćen u siječnju, neplaćen račun, uplatu drugog platitelja, razliku od 1 GBP, prijenos, naknadu i povrat.
- [x] Usporediti stvarni rezultat s unaprijed pripremljenom neovisnom tablicom očekivanih salda, otvorenih iznosa i KPR-a. Za podržanu 2026. usporediti PO-SD i identitete primitaka prije i poslije storna i zamjene istim iznosom. Ponoviti uvoz bez novih knjiženja.
- [x] Provjeriti prijelaz između režima, zaključanu godinu, istodobnu potvrdu, nedostajuće dokaze te povrat iz sigurnosne kopije. Nakon O07 ponoviti provjeru za KPI i rezultat evidentirati uz O07.
- [x] Pokrenuti jedinične i PostgreSQL integracijske testove, provjeru EF modela, Angular build i lint te provjeru kroz preglednik. Ažurirati knjigu značajki, kontrolni popis, rezultate provjere i changelog. Posebno navesti sve neprovjerene vanjske korake.

## Kada označiti završetak

Bankovni postupak može se zasebno provjeriti kroz O05.14 s isključenim AI-jem. Cijeli O05 označiti dovršenim kada su provjerene i sve preostale stavke glavnog popisa, uključujući O05.6 i O05.8. Korisničku provjeru stvarnih podataka i ePorezne pratiti u O03. Ovaj plan ne obuhvaća predaju, pristup stvarnim računima ni slanje dokumenata vanjskim uslugama.
