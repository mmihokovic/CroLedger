# Paušalni obrt i obrt dohodaš

[English](obrti.md) · **Hrvatski**

[Knjiga značajki](feature-book.hr.md) · [Plan razvoja](roadmap.md#croatian-tax-management) · [Porezni zahtjevi](requirements/tax.md) · [Rezultati provjera](implementation-status.md)

**Polazište od 17. prosinca 2026.** Pregled lokalne verzije `409a8d0`. Za paušalni obrt radi osnovni put od inozemnog računa do pripreme PO-SD-a. Dohodaš može koristiti dio funkcija za račune i naplate. Još nema svojih knjiga ni obračuna dohotka.

**Stanje 20. prosinca 2026.** O01 je implementiran. O02 omogućuje procjenu poreza i doprinosa. Otvorene službene provjere navedene su uz O02. O03 ima završnu kontrolu 2026. i arhivu. O04 podržava lokalnu pripremu i evidenciju. Rad s ovlaštenim kanalom čeka provjeru. O05.1 i O05.2 omogućuju pregled i spremanje prijedloga uvoza. O05.3 omogućuje [prijenos povijesnih računa i početnih stanja](feature-book.hr.md#uvoz-postojećeg-poslovanja). O05.4 omogućuje pregled i arhivu Revolut PDF i CSV izvoda. O05.5 povezuje GBP uplate s izdanim i povijesnim računima. O05.7 uspoređuje naplate s KPR-om i odabranim PO-SD-om za 2026.

**Upozorenja, predmet i rokovi su dostupni.** [O03A · Izlazak iz paušala](#o03a-izlazak-iz-paušala) povezuje O01, O03 i knjige dohodaša. Dokumentacija je dostupna u O03A.3. O03A.4 omogućuje zasebnu potvrdu prijenosa i radnu evidenciju. Prijenos stavki treba koristiti isti postupak kao povijesni uvoz.

## Kako pratimo napredak

Svaka faza ima oznaku O01–O14. Prije razvoja upiši odabranu značajku i primjere provjere u knjigu značajki. Nakon provjere označi dovršene stavke s `[x]` te uz njih dodaj datum i poveznicu na test ili zapis provjere. Ako je potreban pristup poreznog obveznika, vodi tu provjeru zasebno. Procjene u nastavku ostaju snimka početnog stanja.

## Početna procjena

| Područje | Paušalni obrt | Obrt dohodaš |
| --- | ---: | ---: |
| Postavke poslovnog subjekta | 75 % | 40 % |
| Kupci i izdavanje računa | 80 % | 60 % |
| Inozemno poslovanje | 80 % | 55 % |
| Revolut GBP i bankovni izvodi | 65 % | 30 % |
| Evidencija primitaka | 90 % | 35 % |
| Evidencija izdataka | Izvan procjene | 0 % |
| Zakonske poslovne knjige | 85 % | 10 % |
| Obračun poreza | 75 % | 0 % |
| Doprinosi | 70 % | 10 % |
| Godišnje porezne prijave | 75 % | 0 % |
| PDV i povezani obrasci | 15 % | 10 % |
| Fiskalizacija i eRačuni | 10 % | 10 % |
| Integracija s ePoreznom | 15 % | 5 % |
| **Ukupna okvirna procjena** | **60–65 %** | **20–25 %** |

Za uži scenarij UK B2B usluga i GBP naplate procjena je oko 80 %. Postoci su subjektivna procjena opsega iz početnog izvještaja. Pokrivenost testovima i zakonska usklađenost provjeravaju se zasebno.

## Što je radilo u početnoj verziji

| Područje | Provjereni opseg i ograničenja |
| --- | --- |
| Računi | Kupci, podržane prekogranične B2B usluge u EU i izvan EU za obrt izvan sustava PDV-a, EUR/GBP/USD, protuvrijednost u EUR, PDF i arhiva. Lokalni UK podaci ili SWIFT na GBP računu. Puno odobrenje za nenaplaćeni račun. |
| Naplate | Djelomične naplate, tečaj s datumom i dokazom, uvoz engleskog Revolut Business CSV-a, prijedlog prema referenci i zaštita od duplikata. Izravno povezivanje pokriva ulazni GBP transfer bez naknade i razlike u ukupnom iznosu. |
| KPR | Povezani i samostalni primici, gotovinski i bezgotovinski iznosi, obrazložena izuzeća, ispravak pogrešnog knjiženja u izvornom razdoblju, dnevni zbrojevi, ručno zadani prag i CSV za jednu jedinicu. |
| PO-SD | Jedno neprekinuto razdoblje samostalne djelatnosti za 2025. i 2026., zbrojevi iz KPR-a, olakšice uz dokaz, predujmovi, razlika, nepotpisani XML, arhiva verzija i ručno dodana PDF potvrda predaje. |
| Obveze | Kvartalni predujmovi, evidencija doprinosa i kalendar za 2025.–2027. Kalendar prikazuje unesena razdoblja doprinosa. Za 2027. osnovicu potvrđuje korisnik. |
| Usklađenje | Evidencija uplata prema porezno-knjigovodstvenoj kartici (PKK), godišnja doplata, potvrđena preplata, povrati i preknjiženja, odabir primjenjive predaje između više verzija. |
| Sučelje | Hrvatski i engleski. [Izbornik](../src/croledger-web/src/app/app.ts) administratoru obrta nudi paušalne poreze bez zasebnog izbora načina oporezivanja. |

Na dan pregleda prošlo je 58 jediničnih i 9 PostgreSQL integracijskih testova te provjera TypeScripta. [Integracijski testovi](../tests/CroLedger.IntegrationTests/FlatRateTaxReportTests.cs) i [zapis provjera u pregledniku](implementation-status.md#revolut-gbp-verification-on-10-december-2026) pokrivaju sintetski primjer. Ponovljeni uvoz uplate od 600 GBP uz probni tečaj 1,175 EUR/GBP daje jedan primitak od 705 EUR u KPR-u i PO-SD-u. XML je prošao lokalnu provjeru prema XSD v3-0. Provjere na stvarnom izvodu, PKK-u i u ePoreznoj ostaju otvorene.

## Kritični prioriteti

### O01 Porezni profil obrta

- [x] [O01.1 · Probno izdavanje prvog GBP računa](feature-book.hr.md#o011-prvi-račun-za-poslovnog-kupca-u-uk-u). Vlasnik posebno provjerava stvarne podatke.

- [x] Razdvojiti pravni oblik, način oporezivanja (paušal, dohodak, dobit), PDV status i PDV ID. Voditi datume primjene, dokaz promjene i podatke iz RPO-a.
- [x] Obuhvatiti djelatnosti, poslovne jedinice, glavnu ili drugu osnovu osiguranja, samostalnu ili zajedničku djelatnost, prebivalište i olakšice.
- [x] Evidentirati početak, mirovanje, nastavak, sezonska razdoblja i prestanak rada. Omogućiti ručnu promjenu režima po razdobljima. Priprema prijelaznih stavki ostaje u O03A.
- [x] Pri nadogradnji očuvati izdane dokumente, knjige i predaje. Za nepoznat režim zatražiti potvrdu prije novog obračuna.

**Provjera 17. prosinca 2026.** [Rezultati](implementation-status.md#trade-profiles-and-2027-estimates). Za isti OIB zatvoriti paušalno razdoblje i otvoriti razdoblje dohodaša. Provjeriti obje strane prijelaza u sučelju i API-ju. Raniji PDF i XML ostaju identični. [Trenutni model](../src/CroLedger.Application/Contracts.cs) · [Pristup knjigama](../src/CroLedger.Infrastructure/BusinessDirectory.cs)

### O02 Paušalni porez i doprinosi za 2027.

- [x] Verzije razreda, osnovica i obračuna vezati uz godinu. Provjeriti dva najviša razreda.
- [ ] Potvrditi primjenjivost obrasca i sheme za 2027., godišnju naredbu o osnovicama i prijelazni rok za izvješće za 2026. Do tada koristiti procjene za 2027. i ručnu potvrdu prijelaznog roka s dokazom.
- [x] Za primjenjive slučajeve koristiti primitke iz prethodnog PO-SD-a i službenu godišnju osnovicu. Pokriti slučaj bez prethodnog obrasca, nepotpune mjesece, promjenu osiguranja i drugu djelatnost.
- [x] Generirati očekivana mjesečna zaduženja i upozoriti na razdoblja bez potvrđenog iznosa.

**Provjera 17. prosinca 2026.** [Rezultati](implementation-status.md#trade-profiles-and-2027-estimates). Testirati cent ispod granice, na granici i cent iznad nje. Ponoviti obračun 2026. sa starim pravilima. Zabilježiti izvor za svaku aktiviranu verziju. [Obračun](../src/CroLedger.Domain/FlatRateTax.cs) · [Doprinosi](../src/CroLedger.Domain/FlatRateContributionRules.cs) · [Izmjene poreza](https://narodne-novine.nn.hr/eli/sluzbeni/2026/142/1785) · [Izmjene doprinosa](https://narodne-novine.nn.hr/eli/sluzbeni/2026/142/1788)

### O03 KPR i zatvaranje 2026.

- [x] [Mjesečni predujam za 2027.](feature-book.hr.md#po-sd-za-2026-i-predujam-za-2027) za pojedinačni obrt bez olakšica. Provjera prihvata u ePoreznoj ostaje otvorena.

**17. prosinca 2026.** [Provjera O03](implementation-status.md#2026-year-close) · [Upute i ograničenja](requirements/tax.md#2026-closing). Usporedba s bankom, PKK-om i domaćim prometom koristi ručno potvrđene iznose. Za zajednički obrt pokriven je nositelj jedne djelatnosti s potvrđenom raspodjelom. Mješoviti režimi i obustava cijele godine zahtijevaju dodatnu provjeru.

- [x] Izraditi propisani ispis i PDF KPR-a po poslovnoj jedinici gdje je potrebno te zajednički godišnji pregled.
- [x] U završnoj kontroli 2026. usporediti KPR i zasebno uneseni domaći promet s pragovima te prikazati upozorenje i predloženi početak knjiga. Za praćenje tijekom godine vidi O03A.1. Predmet i rokovi dostupni su u O03A.2. Dokumentacija je dostupna u O03A.3.
- [x] U završnoj kontroli prikazati izdane i naplaćene račune, nepovezane transakcije, gotovinu, tečajeve, izuzeća i nedostajuće dokaze. Svaku razliku povezati s izvornom stavkom.
- [x] Uskladiti banku, KPR, PO-SD, predujmove i PKK. Pokriti prekide, zajedničku djelatnost, PO-SD-Z i pripremu ispravka povezanog s izvornikom.
- [x] Zaključati godinu, evidentirati razlog ponovnog otvaranja i izvesti godišnji ZIP s izvornim dokumentima, knjigama, XML-ovima i potvrdama.
- [ ] **Provjera poreznog obveznika.** Usporediti stvarne iznose s izvodom i PKK-om. U ePoreznoj provesti „Uvezi” i „Provjeri” te zasebno evidentirati ishod. Predaja zahtijeva zasebnu odluku.

**Provjera.** Izostavljena uplata ili izmijenjen predujam označavaju točnu razliku. Nakon usklađenja objašnjiv je svaki iznos obrasca. Ispravak čuva staru arhivu. [Pravilnik za paušal](https://porezna-uprava.gov.hr/Propisi/Propis/pravilnik-o-pausalnom-oporezivanju-samostalnih-djelatnosti-redakcijski-procisceni-tekst/5)

### O03A Izlazak iz paušala

**O03A.1–3 dostupni lokalno od 18. prosinca 2026.** [Knjiga značajki](feature-book.hr.md#izlazak-iz-paušala-i-prijelaz-na-dohodaša) · [Tehnički zahtjevi](requirements/tax.md#leaving-flat-rate-taxation). Ovaj postupak mijenja način oporezivanja postojećeg obrta. Vlasnik zadržava OIB, numeraciju, poslovnu dokumentaciju i povijest.

**Kako provjeriti pragove.** Kao administrator otvorite Pregled, KPR ili porezni kalendar. U KPR-u i kalendaru odaberite godinu. „Primici za paušal” obuhvaćaju evidentirane naplate. Razvijte „Izvori i izračun” za detalje. Mogući učinak naplate svih otvorenih inozemnih računa prikazan je odvojeno za tekuću godinu. Tečaj s računa služi samo procjeni.

Pod „Domaći promet za PDV” odaberite „Provjeri domaće isporuke”. Provjerite predložene izlazne UBL i F1 dokumente, dopunite ostale isporuke, provjerite datum i iznos bez PDV-a te obrazložite izuzeća i umanjenja. Navedite dokaz i potvrdite obuhvat, uključujući slučaj bez domaćih isporuka. Novi dan ili promjena izvora traži novu potvrdu. Upozorenja su unutar aplikacije. Pregled ne mijenja profil i ništa ne predaje.

**Kako voditi predmet.** U upozorenju odaberite „Otvori predmet i dokaze”. Za svaku obvezu posebno provjerite datum promjene, osmi dan i predloženi rok. Ako ste u registar obveznika PDV-a ušli neovisno o domaćem prometu, odaberite „Evidentiraj upis u PDV” i navedite datum upisa te dokaz. Samo dodijeljen PDV identifikacijski broj nije upis u registar.

- Oznaka „pročitano” ne zatvara obvezu. Potvrdite rok uz dokaz. Za svaku stvarnu predaju, zaprimanje i rješenje upišite datum i oznaku dokumenta. Pogrešne podatke ispravite novim zapisom. Raniji podaci ostaju u povijesti.
- Prekoračenje domaćeg prometa pokreće provjeru P-PDV-a od dana prelaska. Za prestanak uvjeta zbog PDV-a provjerite datum upisa. Ako se prijedlog razlikuje od službenih podataka, evidentirajte stvarni upis i provjerite rok. Rješenje Porezne uprave ima zaseban očekivani datum.
- Aplikacija pretpostavlja da ispostava ne radi subotom, nedjeljom i državnim blagdanima. Dani unutar roka se broje. Pomak zadnjeg dana provjerite za konkretnu ispostavu. [ZUP, čl. 80. i 81.](https://narodne-novine.nn.hr/clanci/sluzbeni/2009_04_47_1065.html) · [Blagdani](https://narodne-novine.nn.hr/clanci/sluzbeni/full/2019_11_110_2212.html)
- Odaberite broj računa u predmetu ili povijesti kako biste otvorili povezani račun. Za ručno unesenu isporuku dostupni su oznaka dokumenta, iznos i bilješka.
- Naknadni upis u PDV s datumom nakon prestanka uvjeta zbog primitaka ne poništava ranije potvrđeni RPO. Ako novi dokaz pomakne prestanak uvjeta na raniji datum, provjerite ispravak prijave. Storno ne briše ranije potvrde. U zaključanoj godini predmet je dostupan za čitanje. Pregled i kalendar podsjećaju na preostale obveze iz prethodne godine.

#### Što već postoji i gdje postupak staje

| Dio aplikacije | Postojeće ponašanje | Potrebna promjena |
| --- | --- | --- |
| [KPR](../src/CroLedger.Infrastructure/KprReceipts.cs) i [ručni prag](../src/CroLedger.Infrastructure/ReceiptService.cs) | KPR objedinjuje povezane i samostalne primitke, tečajeve, izuzeća i storna. Korisnik može zadati osobni prag. | Zakonski prag radi neovisno o osobnom. Upozorenje vodi na predmet i dokaze. Izvoz je dostupan u O03A.3. |
| [Zatvaranje](../src/CroLedger.Infrastructure/TradeClosing.cs) i [prikaz](../src/croledger-web/src/app/year-close.html) | Pregled 2026. upozorava od 90 %, nalazi prvi dan iznad 60.000 EUR i procjenjuje početak knjiga. Za PDV korisnik upisuje ukupni domaći promet i datum. | Predmet tijekom godine koristi datirane stavke. Ukupni iznos bez datiranih isporuka ne dokazuje točan dan prelaska praga PDV-a. |
| [Profil obrta](../src/CroLedger.Domain/TradeProfile.cs) | Postoje verzije i datumi razdoblja. Profil odbija kombinaciju paušala i upisa u PDV. Godišnji obračun odbija kombinaciju paušala i dohotka po knjigama. | Odvojiti datume promjena. Omogućiti obrazloženo prijelazno razdoblje i zasebnu obradu dijelova iste godine. |
| [Paušalni obračun](../src/CroLedger.Domain/FlatRateTax.cs) i [PO-SD](../src/CroLedger.Infrastructure/FlatRateTaxReports.cs) | Iznos iznad granice i preračun na godinu iznad raspona daju različite pogreške. Izvješće trenutačno provjerava cijeli godišnji KPR. | Pokazati zašto je obračun zaustavljen, izdvojiti potvrđeno paušalno razdoblje i sačuvati stvarne iznose. |
| [Kalendar](../src/CroLedger.Infrastructure/FlatRateTaxCalendar.cs), O05–O10 | Postoje rokovi PO-SD-a, predujmova i doprinosa te pregled prijedloga uvoza. Nedostaju potpune evidencije dobavljača i knjige dohodaša. | Rokovi prijelaza dostupni su uz pragove. Otvorene stavke mogu se dopuniti u O03A.3. Prijedlozi CLIF-a ne ulaze u ostvarene iznose. |

#### Pravila za odluku

1. **Paušal.** Za 2026. promatrati stvarno ostvarene poslovne primitke u EUR, uključujući naplate iz inozemstva. Točno 60.000,00 EUR znači da je prag dosegnut. Iznos 60.000,01 EUR znači da je premašen. Usporedbu raditi u centima. Preračun primitaka na 12 mjeseci služi za određivanje razreda i sam po sebi ne dokazuje stvarno prekoračenje. [Zakon o porezu na dohodak, čl. 82.](https://narodne-novine.nn.hr/clanci/sluzbeni/full/2016_12_115_2525.html) · [Pravilnik, čl. 3. i 7.](https://porezna-uprava.gov.hr/Propisi/Propis/pravilnik-o-pausalnom-oporezivanju-samostalnih-djelatnosti-redakcijski-procisceni-tekst/5)
2. **PDV.** Zasebno zbrajati relevantne isporuke u tuzemstvu prema pravilima čl. 90. Kod potvrđene B2B usluge po općem pravilu za poslovnu jedinicu primatelja u UK naplata ulazi u primitke, a sama usluga ne ulazi u hrvatski prag PDV-a. Provjeriti primatelja, mjesto i eventualnu iznimku. London, GBP i PDV identifikacijski broj sami ne određuju status. Ako podaci nedostaju, prikazati „PDV treba provjeriti”. [Zakon o PDV-u, čl. 17.](https://narodne-novine.nn.hr/clanci/sluzbeni/full/2013_06_73_1451.html) · [Čl. 90.](https://narodne-novine.nn.hr/clanci/sluzbeni/full/2024_12_152_2508.html)
3. **Datum prijelaza.** Kad prestanu uvjeti, u pravilu predložiti vođenje knjiga od prvoga dana sljedećeg mjeseca. U zadnjem mjesecu poreznog razdoblja primjenjuje se posebnost od prvoga dana prestanka uvjeta. Tada obveza plaćanja predujma po rješenju počinje prvog dana idućeg poreznog razdoblja. Zasebno potvrditi datum prestanka uvjeta, početak knjiga, početak PDV-a i početak predujmova. [Zakon, izmjene čl. 82. st. 10.](https://narodne-novine.nn.hr/clanci/sluzbeni/full/2024_12_152_2505.html) · [Pravilnik, čl. 4. st. 8.–10.](https://porezna-uprava.gov.hr/Propisi/Propis/pravilnik-o-pausalnom-oporezivanju-samostalnih-djelatnosti-redakcijski-procisceni-tekst/5)
4. **Rokovi.** Za prijavu prestanka uvjeta predvidjeti osam dana od promjene. Ako je prijeđen i hrvatski prag PDV-a, za taj slučaj voditi zaseban rok od osam dana od prelaska praga i upis od sljedećeg dana. Rokove računati od poslovnog događaja čak i ako je izvod uvezen naknadno. Evidentirati osnovu, provjeru neradnih dana i dokaz predaje. Predviđeni rok izdavanja rješenja Porezne uprave odvojiti od rokova korisnika. [Pravilnik, čl. 9. st. 3.](https://porezna-uprava.gov.hr/Propisi/Propis/pravilnik-o-pausalnom-oporezivanju-samostalnih-djelatnosti-redakcijski-procisceni-tekst/5) · [Pravilnik o PDV-u, čl. 186. st. 1. i 5.](https://narodne-novine.nn.hr/clanci/sluzbeni/2025_01_16_152.html)

#### Redoslijed izrade

- [x] **O03A.1 · Pravodobno upozorenje.** Na pregledu, u KPR-u i u poreznom kalendaru prikazati oba pokazatelja, iznos do praga, pokrivenost izvora i datum zadnje provjere. Početno upozorenje na 90 % je postavka proizvoda. Prikazati posebno dosegnut prag, prekoračenje i mogući učinak očekivanih naplata. Nakon knjiženja, storna, ispravka tečaja ili naknadnog uvoza preračunati pogođenu godinu. Ponovni uvoz ne šalje novu istovjetnu obavijest.
- [x] **O03A.2 · Predmet i rokovi.** Iz upozorenja otvoriti pregled s iznosom prije i poslije promjene, datumom, viškom, izvorom, tečajem i povezanim dokumentima. Ako postoji samo dnevni zbroj, prikazati sve relevantne stavke tog dana. Omogućiti evidentiranje upisa u PDV kao zasebnog razloga prestanka uvjeta i kad su primici ispod praga. Razlikovati pregledano, predano, zaprimljeno i potvrđeno rješenjem. Zakašnjeli uvoz odmah označiti kao mogući propušteni rok.
- [x] **O03A.3 · Dokumentacija.** Pripremiti paket opisan u nastavku. Omogućiti ručnu dopunu otvorenih obveza dok O06 nije spreman. Ako nema potpunog izvora, tražiti potvrdu potpunosti ili izričitu izjavu da stavki nema. Nepotpun paket označiti kao nacrt. Nedostatak priloga ne smije sakriti rok za prijavu.
- [x] **O03A.4 · Promjena profila i knjiga.** Nakon pregleda dokaza prikazati stari i novi raspored, odvojiti obračune i pripremiti prijenos otvorenih stavki na isti OIB. Do potvrde omogućiti privremenu evidenciju od predloženog datuma. Čekanje rješenja ne smije zaustaviti evidentiranje stvarnih događaja. Primjenu potvrditi zasebno. O04 koristi potvrđeni datum PDV-a.
- [ ] **Nastavak O05.5–7 i O06–O11.** Uskladiti povijesni uvoz, konačne knjige, doprinose, predujmove, mješovitu godišnju prijavu i zaključavanje.

#### Prijelaz i knjige

1. Iz predmeta ili paketa otvorite **Prijelaz i knjige**. Usporedite razdoblja i zasebno provjerite datume PDV-a, početka knjiga i predujmova. Privremena evidencija ne mijenja profil. Do primjene KPR još prikazuje izvorne uplate.
2. Primici od početka knjiga preuzimaju se iz evidencije uplata. Za ručno dodano potraživanje odaberite postojeću nepovezanu uplatu. Za izdatak odaberite obvezu ili izdatak bez početne stavke, datum, iznos, tečaj ako treba, jedinstvenu referencu i dokaz. Pogrešan izdatak stornirajte s novom referencom i razlogom.
3. Evidentirajte rješenje za RPO i stvarni upis u PDV ako je primjenjiv. Nakon promjene predmeta pregledajte i ponovno spremite paket. Provjerite početne iznose i uplate na dan prijelaza. Upišite oznaku dokaza, označite potvrdu i odaberite **Primijeni prijelaz**.
4. Od potvrđenog dana uplate pripadaju radnoj evidenciji. Početni saldo nije novi primitak ni izdatak. Primjerice, ako je od računa od 1.200 GBP prije prijelaza naplaćeno 200 GBP, prenosi se 1.000 GBP. Naplate od 100 i 900 GBP zatvaraju potraživanje. Svaka ulazi u promet po vlastitom tečaju.
5. U slučaju naknadne promjene izvora usporedite izvorni paket s novim stanjem. Potvrđena godina zaštićena je od prepisivanja. Za zajednički obrt, ispravak potvrđenog rasporeda i konačnu predaju mješovite godine potrebna je dodatna obrada. Radna evidencija ne utvrđuje poreznu priznatost izdatka.

#### Paket za prijelaz

U KPR-u, na pregledu ili u poreznom kalendaru otvorite **Prijelaz na poslovne knjige → Pripremi dokumentaciju**. Podaci se pripremaju na početku predloženog dana vođenja knjiga. Provjerite službeni datum prije uporabe. Posebno je prikazan promet na sam dan prijelaza, uključujući graničnu naplatu ako je tog dana prijeđen prag.

1. Provjerite izdane i primljene račune. CroLedger učitava izdane inozemne račune i arhivirane UBL dokumente. Obuhvaća ranije godine, podmirenja povezana s računom do razgraničenja i povezana odobrenja. Zasebno provjerite F1, predujmove, nepovezane naplate, plaćanja dobavljačima i račune izvan sustava.
2. Dodajte preostale račune ili dopunite postojeći račun ukupnim podmirenjima i odobrenjima u valuti računa. Uz svaku dopunu upišite dokaz. Za ulazni račun provjerite i datum primitka. Ako je račun primljen na dan prijelaza ili kasnije, ne ulazi u početni popis. Dok datum primitka nije poznat, ručna stavka može ostati u nacrtu. Saldo nula izostavlja se iz oba popisa. Ova provjera ne knjiži uplate.
3. Navedite ispostavu, izvore, imovinu za DI i napomene za PO-SD i DOH. Ako stavki nema, to izričito navedite. Potvrdite svaki popis i razgraničenje. Dok podaci nisu potpuni, koristite **Spremi nacrt**. Rokovi ostaju vidljivi u predmetu. Budući početak knjiga, otvorena provjera roka ili nepotpun pregled PDV-a dopuštaju samo nacrt.
4. Odaberite **Preuzmi ZIP** uz željenu verziju. Paket sadrži radne PDF-ove, CSV evidencije te JSON s izvorima i kontrolnim zbrojevima. Ručne napomene i dokazi su reference. Izvorne račune, izvode i potvrde čuvajte zasebno. Nakon promjene izvora provjerite prenesene ručne retke i ponovno unesite dopune automatskih iznosa. Ranije verzije ostaju neizmijenjene.

**Pregledano** označava korisničku provjeru. PDF-ovi nisu službeni obrasci za učitavanje. Za obveze i stvarnu predaju provjerite upute u nastavku.

| Dokument | Sadržaj i namjena |
| --- | --- |
| Nacrt prijave prestanka uvjeta za paušal | Obveznik, nadležna ispostava, razlog, datumi, iznosi i popis dokaza za promjenu podataka u RPO-u. Provjeriti aktualnu uslugu i priloge u [ePoreznoj](https://e-porezna.porezna-uprava.hr/Upute/G2B/Korisni%C4%8Dke%20upute%20-%20Zahtjev%20za%20izmjenom%20podataka%20u%20registru%20poreznih%20obveznika.pdf). Ne označavati prestanak rada obrta. |
| Dva zasebna popisa na datum promjene | Izdani i nenaplaćeni računi te primljeni i neplaćeni računi prema [čl. 10. st. 3.–4.](https://porezna-uprava.gov.hr/Propisi/Propis/pravilnik-o-pausalnom-oporezivanju-samostalnih-djelatnosti-redakcijski-procisceni-tekst/5). Za svaki prikazati broj, partnera, datume, valutu, izvornu vrijednost, djelomična podmirenja, odobrenja, otvoreni iznos i dokaz. Čuvati popise i kada se ne prilažu samoj prijavi. |
| Nacrt P-PDV ako postoji osnova | Prikaz domaćih isporuka, datum prelaska, osnova i predloženi datum upisa. [Upute za P-PDV](https://e-porezna.porezna-uprava.hr/Upute/G2B/Korisni%C4%8Dke%20upute%20-%20Obrazac%20P-PDV.pdf). |
| Radni obračun i dokazi | KPR do razgraničenja, izvodi, dokazi tečaja, izuzeća, predujmovi i PKK. Za PO-SD provjeriti razdoblje, primjenjivi obrazac, razred i rok. Ne ograničavati stvarni zbroj na 60.000 EUR. Ako iznos izlazi iz podržanih razreda, sačuvati radni pregled i tražiti potvrdu obračuna prije konačnog izvoza. |
| Predaja podataka knjigovođi | Sažetak, otvorene stavke za TO i KPI, imovina za DI, predujmovi, doprinosi, nacrt obveza za DOH i prateće evidencije. PDF za čitanje, CSV za prijenos i ZIP s popisom izvora, kontrolnim zbrojevima i verzijom. Odvojiti interne radne dokumente od obrazaca za predaju. |

**Otvoreno za službenu provjeru.** Potvrditi postupak prijave konkretnog razloga u ePoreznoj, postupanje s primitkom koji prelazi prag u zadnjem mjesecu, obračun iznad najvišeg razreda i rok PO-SD-a za prijelaz 2026./2027. Rok prijave promjene ne preslikavati na PO-SD. Sačuvati zasebnu potvrdu roka prema godini, osobito zbog [izmjena od 1. siječnja 2027.](https://narodne-novine.nn.hr/clanci/sluzbeni/full/2026_12_142_1785.html).

#### Obvezni sintetski scenariji

| Događaj | Očekivani rezultat |
| --- | --- |
| 59.999,99 → 60.000,00 → 60.000,01 EUR | Preostaje cent, prag dosegnut, zatim jedan predmet zbog prekoračenja za cent. Osobni prag ne mijenja rezultat. |
| UK uplata 14. listopada iz primjera u knjizi značajki | Predložen početak knjiga 1. studenoga. Samo ta uplata ne otvara P-PDV. |
| Domaća isporuka 14. listopada prelazi prag PDV-a, naplata kasni | Provjera upisa u PDV od 15. listopada i knjiga od 1. studenoga. Prodajni dokumenti između tih datuma koriste primjenjivi PDV status. |
| Potvrđen prestanak uvjeta 18. prosinca 2026. | Predložene knjige od 18. prosinca i predujmovi po rješenju od 1. siječnja 2027. Prije izvoza provjeriti knjiženje granične stavke. |
| UK račun iz prosinca, naplata u siječnju | U prosincu je otvorena tražbina. Naplata mijenja samo odgovarajuću evidenciju u siječnju. Nema drugog prihoda zbog konverzije ili prijenosa na vlastiti račun. |
| Djelomično naplaćen račun i djelomično plaćeni dobavljač | U oba popisa prenijeti samo otvorene ostatke. Naknadne uplate zatvaraju odgovarajuće stavke jednom. |
| Zakašnjela uplata, dvostruki uvoz, storno, zaključana godina i već predana prijava | Vratiti stvarni datum, sačuvati trag i rokove, ponovno procijeniti predmet, zatražiti ispravak po potrebi. Ne prepisivati povijest. |

### O04 Domaći računi i fiskalizacija za oba obrta

- [x] Za domaći B2B odrediti postupak po datumu i PDV statusu. Izvan registra PDV-a evidentirati zaprimanje i fiskalizaciju zaprimanja od 2026. te pripremiti izdavanje i evidentirati fiskalizaciju izdavanja od 2027.
- [x] Lokalno obraditi podržani UBL u EUR, KPD po godini, odobrenje, predujam i konačni račun. Zabilježiti kanal, izvornik, status, pokušaje i dokaze. Pripremiti nepotpisane poruke za fiskalizaciju, odbijanje i naplatu uz odabir primitka iz KPR-a.
- [x] Arhivirati vanjski F1 račun, oznake prostora, uređaja i operatera te dokaz prijave i internog akta. Provjeriti slijed brojeva, JIR, ZKI, sadržaj QR-a, povrat i naknadni JIR nakon prekida veze.
- [ ] Provjeriti ovlašteni kanal, stvarnu razmjenu i potpisane odgovore za oba smjera te eIzvještavanje. Provjeriti posrednika ili vlastitu pristupnu točku prema odabranom načinu rada.
- [ ] Za izravni F1 dodati prijavu prostora, izradu i potpisivanje poruke, generiranje ZKI-a i QR-a, ispis, dohvat JIR-a i oporavak nakon kvara uređaja.

**Provjera 18. prosinca 2026.** [Integracijski test](../tests/CroLedger.IntegrationTests/TradeFiscalTests.cs) i [lokalne provjere](implementation-status.md#domestic-trade-invoices) pokrivaju prijelaz godine, domaću i UK uslugu, oba smjera, odbijanje i ponovni pokušaj bez duplikata. Za stvarnu fiskalizaciju potreban je ovlašteni kanal. [Porezna uprava](https://porezna.gov.hr/fiskalizacija/bezgotovinski-racuni/eracun) · [Zakon o fiskalizaciji](https://narodne-novine.nn.hr/clanci/sluzbeni/full/2025_06_89_1233.html)

## Visoki prioriteti

### O05 Bankovni izvodi, naplate i povrati

[Plan završetka O05](requirements/o05-zavrsetak.hr.md) povezuje preostale stavke s redoslijedom izvedbe i provjerama. Slijedi O05.10 za početna stanja i povezivanje izvoda.

- [x] O05.1 · Definirati [CLIF 1.0](requirements/clif.md), verzioniranu JSON shemu i primjere svih devet skupina podataka. [Provjera formata 18. prosinca 2026.](../tests/CroLedger.UnitTests/ClifTests.cs)
- [x] O05.2 · Omogućiti pregled i potvrdu prijedloga, provjere iznosa, preklapanja i duplikata te preuzimanje spremljenog JSON-a bez knjiženja. [Integracijska provjera 18. prosinca 2026.](../tests/CroLedger.IntegrationTests/ImportReviewTests.cs)
- [x] O05.3 · Prenijeti pregledane povijesne račune i početna stanja u odgovarajuće evidencije uz izvornike i zasebnu potvrdu. Zadržati izvorni broj i datum bez novog izdavanja.
- [x] O05.4 · Pregled i arhiva hrvatskog Revolut Business PDF-a i proširenog engleskog CSV-a. Provjeriti salda kad su dostupna, ponovni uvoz i preklapanja. [Upute](feature-book.hr.md#revolut-izvodi)
- [x] O05.5 · Povezati GBP uplate s povijesnim računima i PDF stavkama.
- [x] O05.6 · Upute za pripremu CLIF-a uz ChatGPT. [Provjera očekivanih prijedloga kroz sučelje 20. prosinca 2026.](../src/croledger-web/e2e/demo.cjs)
- [x] O05.7 · Uskladiti bankovne uplate, naplate povijesnih računa, KPR i spremljeni PO-SD. [Provjera 20. prosinca 2026.](implementation-status.md#o057-reconciliation)
- [ ] O05.8 · Dodati opcionalnu AI obradu.

- [ ] [Uvoz postojećeg poslovanja](feature-book.hr.md#uvoz-postojećeg-poslovanja) iz ranijih računa i višegodišnjih izvoda uz potvrdu predloženih knjiženja.
- [x] [O05.9](implementation-status.md#o059-revolut-format-checks) · Usporediti anonimizirani uzorak s [formatom uvoza](requirements/tax.md#revolut-gbp-statement). Zabilježiti razlike u stupcima, datumima, valutama, predznacima i naknadama. Napraviti potpuno sintetski test istog formata.
- [x] Arhivirati Revolut izvod uz kontrolni zbroj i provjeriti salda po računu i valuti gdje ih izvod sadrži.
- [ ] Uskladiti početna stanja s O05.3, povezati susjedne izvode i proširiti podršku na druge banke.
- [ ] Razdvojiti bruto uplatu, naknadu, neto iznos, konverziju GBP u EUR i prijenose između vlastitih računa. Evidentirati tečaj, datum i izvor te ponuditi dohvat primjenjivog tečaja HNB-a.
- [ ] Rasporediti jednu uplatu na više računa, prikazati nepovezane stavke i spriječiti dvostruko knjiženje ručno evidentirane naplate.
- [ ] Podržati djelomična odobrenja, odobrenja naplaćenih računa, stvarne povrate s vlastitim datumom, predujmove i konačne račune.

**Provjera.** Uvesti isti sintetski CSV dvaput kroz sučelje. Drugi uvoz dodaje nula transakcija. Promijenjen iznos pod istim ID-jem odbija se bez djelomičnog spremanja. Naknada i vlastiti prijenos ne stvaraju dodatni primitak. Uskladiti saldo, otvorene račune, KPR i PO-SD te, nakon O07, KPI. [Postojeći uvoz](../src/CroLedger.Infrastructure/RevolutStatements.cs)

#### Uzorak za provjeru formata

Dovoljno je zaglavlje i 5–10 redaka iz kopije Revolut CSV-a. Korisni su uplata kupca, naknada, konverzija, prijenos i povrat ako postoje. Zadržati originalne nazive i redoslijed stupaca, razdjelnik, navodnike, prazna polja, oblik datuma, valuta i iznosa. Ako se zaglavlje razlikuje od očekivanoga, ostaviti ga takvim.

Zamijeniti imena, adrese, identifikatore, podatke računa, slobodan tekst i reference izmišljenim vrijednostima. Isti ID ili referencu zamijeniti jednako na svim mjestima. Iznosi mogu biti izmišljeni uz očuvane predznake i odnose iznosa. Za analizu formata nije potreban puni izvod ni pristup računu. U javni repozitorij idu samo sintetski primjeri. Izvorni izvod i dostavljeni uzorak ostaju izvan repozitorija.

### O06 Dobavljači i izdaci

- [ ] Registar dobavljača, unos ulaznog računa, originalni PDF ili XML, uvoz eRačuna, dospijeća i djelomična plaćanja povezana s bankom.
- [ ] Razvrstati domaće i inozemne troškove, uključujući SaaS, putne naloge, dnevnice, vozila i reprezentaciju. Odvojiti poslovni i privatni dio te porezno priznate, djelomično priznate i nepriznate iznose.

**Provjera.** Dvije djelomične uplate zatvaraju jednu obvezu. Za svaku se vidi datum, pripadajući dio izdatka i dokument.

### O07 Knjige dohodaša

- [ ] U Knjigu primitaka i izdataka (KPI) prenijeti naplaćene izlazne i plaćene ulazne račune prema načelu blagajne. Pokriti banku, gotovinu, primitke i izdatke u naravi, PDV, korekcije i amortizaciju.
- [ ] Voditi evidenciju tražbina i obveza (TO) s otvorenim iznosima. Provjeriti kada je potrebna zasebna TO ili KPR i primijeniti odgovarajuće iznimke.
- [ ] Prikazati mjesečne i godišnje zbrojeve, omogućiti propisani ispis i izvoz knjiga.

**Provjera.** Za prosinački račun s naplatama u prosincu i siječnju provjeriti godišnje zbrojeve KPI-a i otvorenu tražbinu na kraju prosinca. Ponoviti za obvezu prema dobavljaču. [Zakon o porezu na dohodak](https://narodne-novine.nn.hr/clanci/sluzbeni/full/2016_12_115_2525.html) · [Pravilnik](https://narodne-novine.nn.hr/clanci/sluzbeni/2017_02_10_289.html)

### O08 Dugotrajna imovina

- [ ] Podržati nabavu, aktiviranje, klasifikaciju, stope po razdoblju, obračun amortizacije i prijenos u KPI.
- [ ] Obuhvatiti prodaju, rashodovanje, izuzimanje, obrazac DI i prijenos u sljedeću godinu.

**Provjera.** Za jedno sredstvo pratiti vrijednost od nabave kroz dvije godine do otuđenja. Usporediti DI i KPI. [Postojeći modul za društva](../src/CroLedger.Infrastructure/CompanyAssets.cs)

### O09 PDV za oba režima

- [ ] Odvojiti datume PDV registracije i PDV ID-a. Evidentirati provjeru VIES-a i sačuvati rezultat.
- [ ] Razlikovati domaće, EU i ostale inozemne isporuke i nabave, primljene usluge, prijenos porezne obveze, pretporez i korekcije.
- [ ] Omogućiti potrebne ulazne i izlazne evidencije, uključujući U-RA i I-RA gdje su primjenjive, pripremu i provjeru PDV, PDV-S i ZP te usklađenje obveze ili povrata.

**Provjera.** Odvojeno provjeriti uslugu britanskom kupcu, uslugu poslovnom kupcu u EU i primljenu inozemnu pretplatu. Svako polje obrasca mora voditi do izvorne stavke. [Porezni zahtjevi](requirements/tax.md#tax-profiles-and-work-still-needed)

### O10 Dohodak i doprinosi

- [ ] Iz KPI-a izračunati poslovni dohodak uz porezna povećanja, umanjenja i prenesene gubitke.
- [ ] Evidentirati osobni odbitak, uzdržavane članove, druge relevantne dohotke, prebivalište, nižu i višu lokalnu stopu s datumom primjene.
- [ ] Obračunati doprinose dohodaša, mjesečne predujmove i godišnju razliku te usporediti knjiženja s PKK-om.

**Provjera.** Usporediti s neovisnim obračunom za dva mjesta prebivališta, prijelaz stope, gubitak i djelomično podmirene predujmove.

### O11 Godišnja prijava dohodaša

- [ ] Izraditi P-PPI i DOH s potrebnim prilozima, DI i DOH-Z za primjenjive slučajeve. Omogućiti pregled, podržani XML, validaciju, evidenciju predaje, ispravak i arhivu.
- [ ] Uskladiti knjige, zaključiti godinu, prenijeti otvorene stavke i utvrditi predujmove sljedećeg razdoblja.

**Provjera.** Od primitka i izdatka pratiti iznose preko KPI-a i P-PPI do DOH-a. Zasebno provjeriti uvoz na ovlaštenom kanalu. [Katalog ePorezne](https://porezna-uprava.gov.hr/UserDocsImages/arhiva/bi/Documents/ePorezna%20-%20Katalog%20Usluga.pdf#page=13)

## Daljnje proširenje

### O12 ePorezna, PKK i plaćanja

- [ ] Uvoz PKK-a, povezivanje s bankom i obvezama, kamate, dodatna zaduženja, povrati i preknjiženja po obvezi. Pripremiti naloge i HUB3 barkod prema potvrđenim podacima.
- [ ] Kalendar i podsjetnici prema profilu, uključujući neradne dane i prijelazna pravila. Odvojiti predaju, prihvat, odbijanje, zaduženje i plaćanje.
- [ ] Provjeriti dostupnost ovlaštenih usluga, dodjelu i opoziv ovlasti te obradu nepoznatog ishoda prije ponovnog slanja.

**Provjera.** Jednu bankovnu uplatu i odgovarajuće knjiženje na PKK-u prikazati kao jedno podmirenje. Simulirati prekid nakon slanja bez druge predaje.

### O13 Zaposlenici i posebne obveze

- [ ] Prema profilu poslodavca uključiti prijave, plaće, doprinose i JOPPD. Utvrditi primjenjivost komorskog doprinosa, oslobođenja, turističke članarine i ostalih obveza po djelatnosti.

**Provjera.** Usporediti kalendar obrta bez zaposlenih s obrtom koji zapošljava radnika i ima dodatnu obvezu po djelatnosti.

### O14 Pomoćnik i automatizacija

- [ ] Povezati prijedloge obrade dokumenata s [planom integracija](requirements/integrations.md). Prikazati izvor i zatražiti korisnikovu potvrdu prije promjene knjiga.

**Provjera.** Odbijeni prijedlog ne mijenja knjige. Nakon opoziva ovlasti pomoćnik više nema pristup dokumentima.

## Uvjeti za izdavanje svake faze

- [ ] Provjeriti primjenjiva pravila i izvore za razdoblje, prava korisnika i ograničeni pristup knjigovođe.
- [ ] Izvesti ponovljive provjere kroz korisničko sučelje na hrvatskom i engleskom te kroz API na sintetskim podacima.
- [ ] Provjeriti nadogradnju, sigurnosnu kopiju i obnovu. Usporediti knjige, izvorne PDF i XML datoteke, priloge, potvrde i povijest promjena.
- [ ] Uz objavu zabilježiti podržane scenarije, otvorena ograničenja i provjere koje još treba provesti ovlašteni korisnik.
