# Knjiga značajki CroLedgera

**UAT-008.** [Nadogradite instalaciju](../README.hr.md#sigurnosne-kopije-i-nadogradnje) uz istu bazu i mapu stanja. Provjerite prijavu, postojeće zapise i odabir jezika.

**UAT-018–020.** Ručni unos, pregled JSON-a i Postavke dijele iste cjeline. Provjerite obrt sa samo GBP računom, pogreške, više stavki, uski zaslon i tipkovnicu. Zasebno pregledajte objašnjenja i ranije poslovanje. Promjena cjeline čuva unos bez knjiženja i pomicanja brojača.

[English](feature-book.md) · **Hrvatski**

**UAT-011 – UAT-017** U početnom postavljanju kopiraj upute s praznim predloškom u ChatGPT. Odgovori na pitanja, provjeri sažetak i zalijepi završni JSON. U pregledu klikni označeno polje za dopunu. Dodatni izvori dostupni su na zahtjev. Za djelatnosti i poslovne jedinice dodaj zasebne retke. Za otvoreno porezno razdoblje odaberi **Još traje**. Kod promjene prvo upiši završni datum starog razdoblja.

U **Postavkama** otvori **Uredi bankovne račune** za dodavanje i deaktiviranje. Odaberi zadani račun po valuti i po potrebi drugi račun za kupca. Na nacrtu provjeri primatelja, banku i datum dospijeća. [Upute](requirements/setup-import.md).

**UAT-005** [OIB vlasnika obrta](requirements/registry-lookup.hr.md) automatski provjerava lokalne izvatke i obrtnice jednog vlasnika pri prvom postavljanju. U simulaciji s dva obrta provjerite odabir aktivnog obrta, pregled odjavljenog obrta i dopunu poštanskog broja. Za prijenos odabranog obrta isprobaj [dodatak za preglednik](requirements/registry-lookup.hr.md#prijenos-iz-preglednika). Izravna pretraga s poslužitelja još nije povezana.

U Postavkama za pojedino polje otvori **Kako ispuniti?**. Prelazak između cjelina čuva unos do napuštanja stranice. Podatke obrta i postavke izdavanja spremi zajedno. Porezna razdoblja, promjene bankovnih uputa i nastavak numeracije potvrđuju se zasebno.

Nakon postavljanja otvori **Ranije poslovanje** iz Pregleda ili Postavki. Odaberi početak rada, uvoz, samo nastavak numeracije ili kasniju odluku. Za uvoz možeš neovisno označiti račune, otvorene stavke i bankovne transakcije. Unesi oznaku iz arhive, valutu i traženo razdoblje. Praznine se odnose na datume, a broj nepovezanih i spornih stavki na cijelu arhivu računa u toj valuti. Uvozi izvode prema stvarnim datumima na dokumentu. Nakon osvježavanja ponovno odaberi opseg. Potvrđeni uvozi ostaju u evidenciji.

**UAT-009** Na početnom zaslonu odaberi **Postavi uz AI (JSON)** ili ručni unos. [CroLedgerSetup 1.0](requirements/setup-import.md) preuzima obrt, razdoblje i bankovne upute. Naknadne promjene računa dostupne su u postavkama. Povijesne račune uvozi zasebno putem CLIF-a.

**UAT-010** Pri uvozu Excel računa kroz CLIF prikaži [popuste](examples/clif-discount.json) na stavci i računu. Zadrži izvornu cijenu. Nerazjašnjene razlike pregledaj prije spremanja.

**O05.14** [Probni prijenos i obnova](release-0.10.md) odvajaju provjere kroz preglednik od testova API-ja. Storno i ponovni unos iste svote moraju promijeniti identitet primitka.

**O03A.5** Usporedi otvorene stavke u izvezenom TO-KPI/Izdani.csv sa stanjem na početku dana prijelaza. Kasnije uplate zatvaraju početne stavke bez ponovnog povećanja paušalnih primitaka.

**O02.1** Na pregledu otvori mjesečnu provjeru. Odaberi godinu, mjesec, oznaku računa i valutu. Pokrivenost datumima ne potvrđuje saldo. Provjeri rješenje i uplate prema PKK-u u evidenciji svake obveze.

**O03.1** Iz spremljenog PO-SD-a otvori sastav KPR-a i izvode. Poveznice iz KPR-a vode do verzija koje uključuju primitak. Za stare verzije dostupni su samo identiteti, bez rekonstrukcije izvoda.

Ovdje zapisujemo opseg, kriterije završetka i provjeru pojedine značajke. [Plan razvoja](roadmap.md) · [Stanje implementacije](implementation-status.md)

[Paušalni obrt i obrt dohodaš](obrti.hr.md) · Pregled postojećih funkcija, otvoreni zadaci O01–O14 i kriteriji završetka.

## UAT-003 · Dohvat po OIB-u

Provjeri [unos iz registra](requirements/registry-lookup.hr.md) pri postavljanju obrta, kod kupca i na ulaznom dokumentu dobavljača. Odaberi izvor, usporedi prijedlog i primijeni ga na obrazac. Promjena OIB-a poništava prijedlog. Provjeri ručni unos, duplikat i više obrta istog vlasnika.

## UAT-004 · Pregled numeracije

Za prekogranični račun prikazati godinu, seriju, zadnji broj postojećeg brojača i prijedlog. Promjena serije ili prvog broja pokreće novi pregled bez rezervacije. Provjeriti promjenu 1 → 24, postojeći brojač, prijenos povijesnog slijeda, zauzet broj i iscrpljeni raspon. Za nastavak bez uvoza spremiti obrt, u Postavkama upisati 23-1-1 za nekorištenu seriju, provjeriti godinu i 24-1-1 pa potvrditi zasebnim gumbom. Broj 23 označava posljednji vanjski račun. Nastavak mora ostati nakon osvježavanja, a ponovljenu potvrdu treba odbiti.

## O05.13 · Odobrenja, predujmovi i povrati

Na izdanom računu otvori **Odobrenja, predujmovi i povrati**. Za već izdano odobrenje unesi broj, datum i iznos. Za predujam odaberi postojeći zasebni primitak. Za povrat odaberi odobrenje i odgovarajući odljev iz CSV izvoda. Provjeri kupca, dokument, valutu i dokaz. Nakon potvrde provjeri preostalo za naplatu i za povrat. Pogrešnu vezu ispravi uz razlog. Za povrat je potrebna [zasebna porezna provjera](requirements/invoice-adjustments.hr.md).

## O05.12 · Raspodjela GBP uplate

U Revolut prometu odaberi **Raspodijeli ili poveži**. Najprije provjeri postoji li ručni primitak. Usporedi datum, iznos, dokument i dokaz tečaja pa označi samo potvrđene veze. Za nove primitke unesi dio za svaki otvoreni račun. Provjeri ostatak prije potvrde. Neraspoređena sredstva ostaju za pregled. Storno oslobađa samo odabrani dio.

## O05.11 · Razvrstavanje bankovnih stavki

Za uvezeni Revolut CSV prikazati bruto, naknadu i neto uz dokaz i povijest odluka. Razlikovati 4.000 GBP s naknadom 1 GBP od djelomične naplate 3.999 GBP. Uparivanje i klasifikacija ne stvaraju primitke. [Postupak, ograničenja i izvori](requirements/bank-review.hr.md).

## O05.10 · Povezivanje izvoda

Na zaslonu izvoda provjeriti račun i valutu prema početnom stanju, datumima i jedinstvenom prometu. Razlika od jednog penija, praznina, preklapanje i nepoznato razdoblje moraju ostati vidljivi. [Postupak i uzorak](requirements/statement-coverage.hr.md).

## UAT-001 · Prva prijava

Prvo postavljanje objašnjava čemu služe jednokratni kod i administratorska lozinka. Za 13 znakova prikazati da nedostaje jedan znak. Uz unesen kod 14 znakova omogućuje slanje. Politika lozinki ostaje ista.
## UAT-002 · Postavljanje obrta

- Administrator na praznoj instalaciji s pregleda otvara podatke obrta. Tek spremljeni podaci omogućuju nastavak na porezni profil.
- Pri povratku na pregled bez spremljene porezne revizije vidi drugi korak. Pregled razdoblja prethodi postojećoj potvrdi. Nakon spremanja profila vodič nestaje.
- Nastavak vrijedi između spremljenih koraka. Ne spremati nedovršene obrasce u preglednik. Demo, j.d.o.o. i korisnici bez administratorske ovlasti ne vide vodič.

## Izlazak iz paušala i prijelaz na dohodaša

**O03A.1–4 dostupni lokalno · 19. prosinca 2026. · [O03A](obrti.hr.md#o03a-izlazak-iz-paušala)**

Kao vlasnik obrta želim odmah vidjeti koja je naplata ili isporuka promijenila moj porezni položaj, koliko imam vremena za prijavu i koje dokumente trebam pripremiti. Obrt nastavlja raditi pod istim OIB-om.

> **Primjer nakon dovršetka svih faza**
>
> Evidentirani primici iznose 60.100,00 EUR. Prag paušala premašen je za 100,00 EUR. Prije naplate bilo je 59.800,00 EUR. Dana 14. 10. 2026. evidentirana je naplata od 250 GBP po oglednom tečaju 1,20 EUR za GBP. Provjerite prijavu promjene u roku od osam dana. Predloženi početak vođenja knjiga je 1. 11. 2026. Status PDV-a provjerite zasebno.
>
> **Prikaži naplatu** · **Provjeri prag PDV-a** · **Pripremi prijelaz**

- Pregled, KPR i porezni kalendar upozoravaju od 90 % praga. Razlikuju dosegnut prag i prekoračenje. Zasebno prikazuju naplate, procjenu otvorenih inozemnih računa i pregled domaćih isporuka za PDV.
- Predmet povezuje uzroke promjene, izračun i izvore. Prikazuje zasebne rokove prijave promjene i P-PDV-a kada postoji osnova. Moguće je evidentirati stvarni upis u PDV, potvrđeni rok, predaju, zaprimanje, rješenje i naknadni ispravak.
- Iz predmeta se priprema verzionirani ZIP za knjigovođu. Uključuje nacrt promjene RPO-a, uvjetni nacrt P-PDV-a, dva popisa otvorenih računa i radne evidencije. Moguće je dopuniti iznose uz dokaz i spremiti nepotpuni nacrt.
- U [Prijelazu i knjigama](obrti.hr.md#prijelaz-i-knjige) moguće je privremeno pratiti naplate i izdatke, usporediti rasporede i zasebno potvrditi prijenos salda. Konačni obračun mješovite godine ostaje otvoren.

**Kriterij završetka.** Korisnik iz upozorenja može doći do izvorne stavke, preuzeti provjeren paket i potvrditi prijelaz. Ispravak izvornika pokreće novi pregled. Aplikacija samostalno ne šalje prijave niti mijenja porezni režim. [Scenariji i izvori](obrti.hr.md#o03a-izlazak-iz-paušala) · [Tehnički zahtjevi](requirements/tax.md#leaving-flat-rate-taxation)

## Domaći računi i fiskalizacija obrta

**[O04](obrti.hr.md#o04-domaći-računi-i-fiskalizacija-za-oba-obrta) · 18. prosinca 2026.**

- Za paušalni obrt i dohodaša provjeri domaću i UK uslugu, smjer, PDV status na datum događaja i prijelaz iz 2026. u 2027. Sačuvaj postojeće inozemno izdavanje.
- Omogući pripremu i prihvat domaćeg UBL-a, račune za predujam, odobrenja, KPD, poveznice među dokumentima, dokaze razmjene i fiskalizacije te eIzvještavanje o odbijanju i naplati.
- Razlikuj vanjski kanal, posrednika i vlastitu pristupnu točku. Testiraj neuspjeh i ponovljeni pokušaj bez udvostručavanja dokumenta ili naplate.
- Za F1 evidentiraj prostor, uređaj, operatera, numeraciju, izvornik, način plaćanja, JIR, ZKI, QR, povrat i naknadnu potvrdu nakon prekida veze. Samo stvarni odgovor ovlaštenog kanala dokazuje fiskalizaciju.

**Lokalna provjera 18. prosinca 2026.** U izborniku **Računi → Domaći računi i fiskalizacija** obrt može pripremiti XML, pohraniti zaprimljeni dokument i pratiti rokove i potvrde. Za F1 koristi PDF iz vanjskog sustava. Otvorene stavke vode iz završne kontrole do dokumenta. [Rezultati i ograničenja](implementation-status.md#domestic-trade-invoices) · [Testovi](../tests/CroLedger.IntegrationTests/TradeFiscalTests.cs)

## KPR i zatvaranje godine

**[O03](obrti.hr.md#o03-kpr-i-zatvaranje-2026) · 17. prosinca 2026.**

- Poveži godišnji pregled i knjige po jedinici s naplatama, stornima, izuzećima, tečajevima, računima i uvezenim prometom. Naplata u sljedećoj godini ne mijenja zaključeni KPR.
- Zasebno provjeri primitke za paušal i dokumentirani domaći promet za PDV. Prikaži razliku banke i gotovine prema KPR-u, KPR-a prema PO-SD-u i predujmova prema PKK-u u cent.
- Obradi prekide i zajedničku djelatnost. Razdvoji provjere uvoza i valjanosti u ePoreznoj od predaje. Zadrži vezu ispravka s izvornikom.
- Spriječi zaključavanje zastarjelog pregleda i nerazjašnjenih razlika. Provjeri da ponovno otvaranje traži razlog, a prethodni ZIP ostaje identičan i nakon ispravka.

**Provjera 17. prosinca 2026.** [Rezultati O03](implementation-status.md#2026-year-close). U probnom zatvaranju potvrđeni su razlika od jednog centa, upozorenje za PDV, arhiviranje te ponovno otvaranje s razlogom. Uvoz i provjera stvarnih obrazaca u ePoreznoj ostaju na poreznom obvezniku.

## Porezni profil obrta

**Implementirano i provjereno 17. prosinca 2026. · [O01](obrti.hr.md#o01-porezni-profil-obrta)**

Obrtnik za odabrano razdoblje vidi svoj način oporezivanja, pripadajuće knjige i obveze. Promjena režima čuva povijest prethodnih razdoblja.

**Kriteriji završetka**

- Pri nadogradnji sačuvaj postojeće račune, KPR i predaje. Ako nedostaje potvrda režima, prikaži što korisnik treba potvrditi prije obračuna.
- Za isti probni OIB evidentiraj paušal do 31. prosinca i dohodak od 1. siječnja. Odbij preklapanje razdoblja. Promjena PDV ID-a ne smije sama promijeniti način oporezivanja ni upis u registar PDV-a.
- U sučelju i API-ju provjeri dostupnost funkcija prema razdoblju. Za razdoblje dohodaša spriječi obračun PO-SD-a. Raniji KPR, PDF, XML i potvrda predaje ostaju dostupni i neizmijenjeni.

## Porez i doprinosi za 2027.

**Izračun i plan doprinosa provjereni 17. prosinca 2026. · [O02](obrti.hr.md#o02-paušalni-porez-i-doprinosi-za-2027)**

- Izračunaj porez prema godini primitaka. Provjeri cent ispod granice, na granici i cent iznad nje. Za istih 55.000 EUR bez olakšice godišnji porez iznosi 1.080 EUR za 2026. i 3.240 EUR za 2027. Omogući pregled bez izvoza nepotvrđenog obrasca za 2027.
- Prikaži očekivane mjesece doprinosa prema potvrđenom osiguranju. Za nepotpuni mjesec računaj dane osiguranja, za drugu djelatnost vodi zasebnu godišnju obvezu. Označi iznose koji čekaju potvrdu.
- Za 2027. koristi stvarne primitke iz primjenjivog predanog PO-SD-a za 2026. Razlikuj potvrđeno nepreuzimanje obrasca, nedostupne podatke, procjenu Porezne i više predaja bez odabira. Sačuvaj izvor prijedloga. [Izvori](requirements/tax.md#changes-published-on-9-december-2026)

## Standardni format i pregled uvoza

**O05.1 i O05.2 · 18. prosinca 2026.**

- Objaviti verzionirani CroLedger Import Format (CLIF) s JSON shemom, dokumentacijom i sintetskim primjerima. Predvidjeti paušalni obrt, dohodaša, j.d.o.o. i mali d.o.o. Podatke o izvoru zadržati uz svaki zapis.
- U aplikaciji omogućiti preuzimanje sheme i primjera te pregled JSON-a prije spremanja. Prikazati iznose po valuti, izvorne oznake dokumenata, otvorena pitanja, pogreške i duplikate. Pregled ništa ne zapisuje u poslovne knjige.
- Prvu obradu provjeriti na GBP računima i Revolut transakcijama. Odbiti pogrešan format, nelogične izračune, nepodudarne podatke istog identiteta i uvoz pogrešnog obveznika. Spremiti samo potvrđene prijedloge u zasebnu evidenciju. Ponovljena datoteka ili preklapanje ne smiju udvostručiti podatke.
- Provjeriti da ni pregled ni potvrda ne izdaju račune, ne knjiže primitke i ne mijenjaju KPR ili porezne obrasce. Prijenos u knjige slijedi u idućim koracima O05.

**Provjera 18. prosinca 2026.** [CLIF 1.0](requirements/clif.md) dostupan je u izborniku **Uvoz**. [Kraći primjer](../src/CroLedger.Application/Imports/example.json) sadrži račun na 4.000 GBP i uplatu od 3.999 GBP. [Prošireni primjer](examples/clif-complete.json) uključuje svih devet skupina i prijedlog djelomične naplate. Ponovni uvoz i dvije istodobne potvrde ne stvaraju duplikate. [Rezultati](implementation-status.md#clif-import-review)

## Uvoz postojećeg poslovanja

**O05.3 dostupno za obrte · [O05](obrti.hr.md#o05-bankovni-izvodi-naplate-i-povrati)**

1. U **Uvoz → Povijest uvoza** otvorite **Prijenos u evidenciju** uz spremljeni CLIF prijedlog. Prijedlog mora sadržavati nove račune ili početna stanja. Za uvoz koristite zasebnu skupinu za svaki datum početnog stanja.
2. Postavite prvi dan rada u CroLedgeru. Ranije izdani računi i naplate moraju imati datum prije tog dana. Početno stanje banke mora biti na taj dan. Označite stavke i priložite zajednički Excel ili pojedinačne PDF-ove do 1 MB. Ako izvornik nedostaje, unesite obrazloženje.
3. Unesite ranije naplate s iznosom u valuti računa, datumom i dokazom. Na računu od 4.000 GBP naplata od 3.999 GBP ostavlja otvoren 1 GBP. Za naplatu nakon početka rada nemojte unositi raniji datum. Uparivanje banke i rekonstrukcija KPR-a slijede u O05.5–7.
4. Provjerite seriju za tekuću godinu. Nastavak vanjskog niza poput 23-1-1 → 24-1-1 moguć je prije prvog izdavanja u toj seriji. Provjerite slijed prema internom aktu i potvrdite ga odvojeno od prijenosa.
5. Odaberite **Provjeri prijenos**, provjerite podatke i potvrdite **Primijeni prijenos**. Račune možete pregledati u **Računi → Povijesni računi**. Povijest prijenosa čuva izvornike i početne iznose. Poništenje traži razlog i dostupno je dok nema povezanih dokumenata ili iskorištene numeracije.

### Revolut izvodi

**O05.4 · lokalni uvoz za obrte**

1. U **Knjiga prometa (KPR) → Revolut izvodi** unesite stalnu oznaku računa. Različitim računima dodijelite različite oznake. Za zasebne i kombinirane izvode istog računa koristite istu oznaku.
2. Učitajte tekstualni hrvatski Revolut Business PDF s pregledom salda ili engleski UTF-8 CSV s ID-jevima. Odaberite **Pregledaj izvod**. Ograničenja su 1 MB, 100 stranica i 3.000 stavki.
3. Provjerite početni i završni saldo, prihode i izdatke po valuti. U CSV-u bez stupca salda izračunava se promet, a salda ostaju nepotvrđena. PDF koristi datume iz UTC tablice. CSV s vremenom dovršetka koristi zagrebački datum. Ako izvod ima samo datume, provjerite stupac **Date completed (Europe/Zagreb)**. Bez njega aplikacija koristi UTC datum. Posebno provjerite zadnji dan godine.
4. Filtrirajte nove stavke, duplikate i moguća preklapanja. Isti iznos istog dana u PDF-u i CSV-u nije dovoljan dokaz iste uplate. Provjerite izvornike. Neusklađeni PDF promet za isti dan zaustavlja uvoz.
5. Potvrdite pregled i odaberite **Uvezi izvod**. Arhiva čuva izvorne bajtove, SHA-256 i pregled u trenutku uvoza. Ni jedan redak time automatski ne postaje primitak.

**O05.5 · povezivanje GBP uplata**

1. U godini UTC datuma izvoda pronađite **GBP uplate iz PDF-a**. Provjerite opis, stranicu, saldo i stvarni datum primitka u Zagrebu. Možete odabrati isti ili sljedeći dan. Potvrdite da je riječ o uplati kupca i odaberite **Dodaj za povezivanje**. Uplate iz CSV-a s bankovnim ID-jem već su u popisu.
2. Odaberite **Poveži s računom**. Prvo se prikazuju podudarne reference, zatim točan otvoreni iznos i noviji računi. Provjerite kupca i datum. Uvezeni račun mora biti aktivan na dan primitka. Naplate prije početka evidencije provjerite u prijenosu.
3. Provjerite preostali iznos, unesite tečaj, datum i dokaz te potvrdite uplatu. Za 3.999 GBP na računu od 4.000 GBP ostaje otvoren 1 GBP. Veći iznos od otvorenog nije moguće povezati. Jedna uplata pokriva jedan račun.
4. Ako se PDF i CSV preklapaju, usporedite izvornike. Za još nepovezanu uplatu koristite CSV. Ako je PDF već proknjižen, nemojte knjižiti CSV ponovno. Pogrešnu vezu stornirajte u KPR-u uz obrazloženje prije ponovnog povezivanja.

**O05.7 · usklađenje za 2026.**

1. U **Zatvaranje 2026.** provjerite povezane Revolut primitke i ostale bezgotovinske primitke. Usporedite ih s neovisnim izvodom. Zbroj obuhvaća evidentirane primitke u EUR, bez storna i izuzeća.
2. Pregledajte račune, naplate i preostali dug na kraju godine. Otvorenih 1 GBP nije naplata. Za GBP priljev iz PDF-a s oznakom UTC provjerite datum, izvornik i preklapanje s CSV-om. Povežite uplatu kroz Revolut ili u kontroli objasnite izuzeće, primjerice istu uplatu iz drugog izvoda.
3. Za naplatu iz 2026. evidentiranu prije prijenosa odaberite aktivan samostalni primitak istog broja računa, datuma, iznosa i valute. Provjerite dokaz. Ako nedostaje, prvo provjerite izvorne knjige. Jedan redak KPR-a može pokrivati samo jednu takvu naplatu. Spremanje pregleda čuva vezu bez promjene iznosa.
4. Odaberite verziju PO-SD-a. Razlika je iznos na obrascu umanjen za odgovarajući iznos iz KPR-a ili evidencije predujmova. Pregledajte i stavke koje postoje samo u jednoj evidenciji. Primjerice, ako je primitak od 120 EUR storniran i zamijenjen drugim od 120 EUR, razlika je nula, a prikazuju se obje promjene. Ponovno spremite pregled nakon ispravaka.

**[Plan završetka O05](requirements/o05-zavrsetak.hr.md)**

**O05.6 · priprema računa uz ChatGPT**

1. U **Uvoz podataka** otvorite **Kako pripremiti Excel ili PDF račun uz ChatGPT?** Preuzmite shemu i kopirajte upute. Ako preglednik zabrani kopiranje, označeni tekst kopirajte ručno.
2. U vanjskoj usluzi koristite samo dopuštenu kopiju bez osjetljivih podataka. CroLedger sam ništa ne šalje. Prije uvoza lokalno vratite izvorne vrijednosti i provjerite OIB, broj, datum, kupca, stavke i ukupan iznos.
3. Učitajte UTF-8 JSON i provjerite izvore, pogreške i duplikate. Spremanje prijedloga ne izdaje račun i ne mijenja KPR. Za Revolut izvode koristite izravni uvoz.

**O05.9 · kombinirani Revolut CSV**

Kod konverzije isti ID može označavati dvije suprotne stavke različitih valuta. Učitajte kombinirani izvod ako je naknada iskazana u drugoj valuti. Aplikacija je odbija samo u valuti terećenja. Primjerice, za −10 GBP, +12 EUR i ponovljenu naknadu −0,20 EUR promet je −10 GBP i +11,80 EUR. Uvoz ne stvara primitak u KPR-u. Ako se iznos ili lokalni datum postojećeg ID-ja razlikuje, usporedite izvornike prije nastavka.

Slijedi O05.10 za početna stanja i povezivanje izvoda. Opcionalna AI obrada u aplikaciji ostaje u O05.8.

Uvezi ranije izdane račune iz Excela i PDF-a te viševalutne Revolut PDF i CSV izvode koji se mogu preklapati kroz više godina. Sačuvaj original, broj i datum izdavanja bez ponovnog izdavanja. Prije knjiženja prikaži prijedloge veza, pogreške izračuna stavki i razlike u naplati.

- U sintetskoj provjeri poveži uplatu drugog platitelja tek nakon potvrde. Zadrži zasebne istovjetne transakcije, prepoznaj preklapanje izvoda, uskladi saldo i upari konverzije bez dodatnog primitka.
- Provjeri račun iz prosinca naplaćen u siječnju, preračun prema primjenjivom tečaju i prijenos otvorene stavke. Djelomična uplata ostavlja otvorenu razliku do zasebne odluke. Ponovljeni uvoz ne mijenja knjige.
- U repozitoriju koristi samo sintetske podatke. [Provjera formata](obrti.hr.md#uzorak-za-provjeru-formata)

## PO-SD za 2026. i predujam za 2027.

U **Porezi** odaberite 2026. i izračunajte PO-SD. Kod pojedinačne djelatnosti bez olakšica VI. razred prikazuje mjesečni predujam od 150 EUR, a VII. od 270 EUR. Godišnji obračun i razlika za uplatu ili povrat ostaju prema pravilima 2026. Prije izvoza provjerite predujam s računovođom. Ranije spremljeni XML ostaje isti. Za nepredani obrazac po potrebi spremite novu verziju. Za već predani obrazac prvo provjerite treba li ispravak. [Provjere i ograničenja](requirements/tax.md#po-sd-for-2025-and-2026)

## O01.1 Prvi račun za poslovnog kupca u UK-u

1. Koristite zasebnu instalaciju u načinu `Local` s vlastitom bazom, mapom stanja i jedinstvenim lozinkama. Demo je samo za vježbu. Prije prijenosa provjerite sigurnosnu kopiju i probnu obnovu u praznoj bazi.
2. U postavkama potvrdite naziv i adresu obrta, OIB, status paušalca i odvojeno PDV status i PDV ID. Provjerite adresu, poslovni identifikator i porezni status kupca te koja poslovna jedinica prima uslugu.
3. Uvezite stare račune kao povijesne dokumente. Priložite izvornike i provjerite godinu, zadnji broj i nastavak serije prema internom aktu. Ako se serija razlikuje ili nedostaje broj, zaustavite izdavanje i provjerite evidenciju. Ne izdajte ponovno uvezene račune.
4. Odaberite GBP, engleski i lokalnu uplatu u UK-u. Usporedite primatelja, sort code i broj računa s podacima banke. Za međunarodnu uplatu zasebno provjerite IBAN i BIC.
5. Potvrdite mjesto usluge, vrstu poreznog tretmana i odgovarajuću napomenu prema [provjerenom scenariju](implementation-status.md#o011-first-uk-invoice). Provjerite opis, količinu i cijenu svake usluge, popuste, datum usluge, rok plaćanja, iznos GBP i protuvrijednost EUR te datum, smjer i dokaz tečaja. Ogledni tečaj nije tečaj za stvarni račun.
6. Na nacrtu usporedite predloženi broj i način uplate. Otvorite PDF nacrta. Broj nije rezerviran. Nakon upozorenja o promjeni ponovno učitajte nacrt i provjerite seriju. Vlasnik potvrđuje sve navedeno prije stvarnog izdavanja.
7. Izdani PDF sadrži konačni broj i referencu. Spremite izvornik i sigurnosnu kopiju. Naplatu evidentirajte tek nakon zasebne provjere primitka.

## Upute za uplatu na Revolut GBP
**Redoslijed.** Prvo upute za uplatu na GBP računu i provjera s izvodom.

Paušalni obrtnik može spremiti podatke za lokalni prijenos u GBP na britanski račun, podatke za međunarodni GBP prijenos ili oba skupa. Na nacrtu bira upute koje odgovaraju prijenosu kupca. Izdani PDF sadrži podatke o primatelju, odabrane bankovne podatke i broj računa kao referencu. Podaci za lokalnu uplatu čuvaju početne nule u sort codeu i broju računa. [Revolut Business](https://help.revolut.com/business/help/receiving-payments/with-a-bank-transfer/transferring-money-into-my-account/)

**Kriteriji završetka**

- Izradi GBP račun s lokalnim podacima, GBP račun s podacima za SWIFT i EUR račun s osnovnim podacima za uplatu. Provjeri sadržaj PDF-ova, ispravljanje nevaljanih podataka i pristup izdanom dokumentu nakon promjene postavki.
- Nakon uvoza GBP izvoda, označi račun čiji se broj točno podudara s bankovnom referencom. Nakon potvrde korisnika, valjana uplata daje jedan bezgotovinski primitak u KPR-u i pri ponovljenom uvozu.
- Provjeri iz korisničkog sučelja na sintetskim podacima. Stvarne podatke za uplatu obrtnik potvrđuje prema detaljima svojeg GBP računa.

### Provjera GBP uputa

U demo sučelju provjereni su lokalni GBP, međunarodni GBP i EUR PDF. Broj GBP računa iz PDF-a prepoznat je na izvodu, a dvostruki uvoz dao je jedan primitak u KPR-u. PostgreSQL provjera potvrdila je da promjena bankovnih podataka čuva PDF koji je već izdan. [Upute](requirements/tax.md#gbp-payment-instructions)

## Doprinosi paušalnog obrta

**Redoslijed.** Nakon GBP uputa za uplatu.

Porezni prikaz vodi mirovinsko osiguranje I. i II. stupa i zdravstveno osiguranje po razdoblju. Razlikuje mjesečne obveze kad je obrt osnova osiguranja i godišnje zaduženje za drugu djelatnost. Za 2025., 2026. i 2027. prikazuje obračunski prijedlog prema vrsti osiguranja i potvrđenoj osnovici. Za cijeli mjesec u 2025. i 2026. predlaže objavljenu mjesečnu osnovicu. Za 2027. podržava evidentiranje potvrđene osnovice iz rješenja ili PKK-a. [Zakon o doprinosima](https://narodne-novine.nn.hr/clanci/sluzbeni/2008_07_84_2716.html) · [NN 142/2026](https://narodne-novine.nn.hr/eli/sluzbeni/2026/142/1788)

**Kriteriji završetka**

- Na demo primjeru prikaži obračun za puni mjesec osiguranja po osnovi obrta i godišnji obračun za obrt kao drugu djelatnost. Pokaži učinak izbora mirovinskih stupova.
- Spremi potvrđeno zaduženje, dospijeće i dokaz. PKK usklađenje po vrsti doprinosa prikazuje uplaćeni iznos i saldo na potvrđeni datum te čuva prethodne verzije. Evidencija omogućuje evidentiranje djelomično podmirenih obveza.
- Provjeri kroz korisničko sučelje da se doprinosi prikazuju uz porezne obveze, a obračun PO-SD koristi uplate paušalnog poreza.

### Provjera doprinosa

Demo je prošao za mjesec osiguranja po osnovi obrta i godišnje zaduženje za drugu djelatnost. PKK ispravak čuvao je prethodne iznose i dokaz. Ponovni izračun PO-SD preuzeo je evidentirane predujmove paušalnog poreza. [Upute](requirements/tax.md#flat-rate-contributions)

## Porezni kalendar paušalnog obrta

Prikaži predujmove, dospijeća potvrđenih doprinosa i predaju PO-SD za odabranu poreznu godinu 2025., 2026. ili 2027. Sortiraj po datumu i uključi obveze te godine koje dospijevaju u idućoj. Poveznice otvaraju odgovarajuću evidenciju u istoj poreznoj godini.

Za predujmove prikaži kraj tromjesečja dok se zaduženje i rok ne potvrde. Kod doprinosa pokaži iznose za uplatu po odvojenim vrstama doprinosa i stanje PKK-a. Istakni kada stanje treba uskladiti. Za PO-SD omogući potvrdu datuma i izvora roka uz povijest promjena. Za izvješće za 2026. prije potvrde prikaži da rok treba provjeriti zbog prijelaza na pravilo kraja siječnja. [Porezna uprava, čl. 6. i 7.](https://porezna-uprava.gov.hr/Propisi/Propis/pravilnik-o-pausalnom-oporezivanju-samostalnih-djelatnosti-redakcijski-procisceni-tekst/5) · [NN 142/2026, čl. 13., 19. i 21.](https://narodne-novine.nn.hr/eli/sluzbeni/2026/142/1785)

**Kriteriji završetka**

- U demo sučelju prikaži jedan djelomično plaćen predujam s potvrđenim rokom, jedan doprinos s pozitivnim saldom po vrsti i jednu obvezu doprinosa čije stanje još čeka provjeru.
- Prikaži prijelazni rok PO-SD kao nepotvrđen. Omogući unos datuma i reference te zadrži stariju verziju roka nakon izmjene. Pokaži razliku između otvorenih, dospjelih i podmirenih obveza pri prelasku datuma prema hrvatskom vremenu.
- PO-SD označi kao predan iz arhivirane potvrde. Ako jedna evidentirana predaja ima razliku za uplatu, pokaži iznos iz tog obrasca i datum predaje uz status usklađenja s PKK-om. Ako je evidentirano više predaja, pokaži da iznos i rok godišnjeg usklađenja treba provjeriti.

### Provjera kalendara

Demo u pregledniku prikazao je 30,00 EUR neplaćenog predujma, rok u sljedećoj godini, pozitivni saldo doprinosa od 59,58 EUR i obvezu koja čeka PKK. Provjereni su unos i povijest roka, otvaranje PO-SD za odabranu godinu, evidentirana predaja i prikaz iznosa od 152,55 EUR iz predanog obrasca. [Upute](requirements/tax.md#flat-rate-tax-calendar)

## Podmirenje godišnje razlike PO-SD

Za jedan arhivirani PO-SD s evidentiranom predajom i pozitivnom razlikom korisnik upisuje datum, EUR iznos i referencu uplate potvrđene na Porezno-knjigovodstvenoj kartici (PKK). Kalendar iz predanog obrasca preuzima obvezu i datum predaje. Nakon prve potvrđene uplate prikazuje preostali iznos prema evidenciji. Pregled uplate čuva i obrazloženja ispravaka. Kod više evidentiranih predaja kalendar čeka potvrdu verzije za usklađenje. [Porezna uprava, čl. 6.](https://porezna-uprava.gov.hr/Propisi/Propis/pravilnik-o-pausalnom-oporezivanju-samostalnih-djelatnosti-redakcijski-procisceni-tekst/5) · [Upute za PKK](https://e-porezna.porezna-uprava.hr/Upute/G2B/Korisni%C4%8Dke%20upute%20-%20Uvid%20u%20Porezno%20knjigovodstvenu%20karticu%20%28PKK%29.pdf)

**Kriteriji završetka**

- Evidentiraj predaju sintetskog PO-SD-a s 152,55 EUR razlike i unesi 100,00 EUR prema PKK-u. U kalendaru provjeri preostalih 52,55 EUR. Uplatom preostalih 52,55 EUR prikaži stanje **Podmireno**.
- Provjeri ponovljeno slanje unosa i pokušaj unosa iste aktivne PKK reference pod drugim identifikatorom, uključujući referencu predujma. Uplata se pribraja jedanput. Ispravak čuva povijest i preračunava saldo.
- Provjeri da godišnje uplate čuvaju arhivirani obrazac i iznos evidentiranih tromjesečnih predujmova. Uz više evidentiranih predaja zadrži povijest uplata i prikaži potrebu za provjerom.

### Provjera godišnje razlike

U demu je kalendar prikazao 152,55 EUR iz predanog obrasca, preostalih 52,55 EUR nakon prve uplate i stanje **Podmireno** nakon druge. Ponovljena referenca godišnje uplate ili predujma odbijena je. Ispravak druge uplate vratio je preostalih 52,55 EUR uz vidljiv razlog. Arhivirani XML ostao je identičan i prošao provjeru prema objavljenoj shemi v3-0. [Upute](requirements/tax.md#annual-po-sd-settlement)

## Povrati i preknjiženja prema PKK-u

Uz evidentiranu predaju PO-SD-a prikaži razliku za povrat iz obrasca i omogući unos početne preplate potvrđene na PKK-u za tu obvezu. Evidentiraj datum stanja i referencu dokaza. Za knjižen povrat na račun ili preknjiženje upiši datum, EUR iznos i jedinstvenu referencu stavke PKK-a. Uz preknjiženje upiši odredišnu obvezu s PKK-a. Preostala preplata izračunava se iz potvrđenog početnog stanja i aktivnih knjiženja. Pregled u kalendaru vodi do godišnjeg usklađenja. Zahtjevi za povrat i preknjiženje podnose se u ePoreznoj. [Porezna uprava, čl. 6.](https://porezna-uprava.gov.hr/Propisi/Propis/pravilnik-o-pausalnom-oporezivanju-samostalnih-djelatnosti-redakcijski-procisceni-tekst/5) · [Upute za Obrazac Preknjiženja](https://e-porezna.porezna-uprava.hr/Upute/G2B/Korisni%C4%8Dke%20upute%20-%20Obrazac%20Preknji%C5%BEenja.pdf#page=7)

**Kriteriji završetka**

- Na sintetskom PO-SD-u s evidentiranom predajom potvrdi 80,00 EUR preplate prema PKK-u. Nakon povrata od 30,00 EUR i preknjiženja od 20,00 EUR, prikaži **30,00 EUR preostale preplate**.
- Provjeri ponovljeno slanje i dvostruku PKK referencu između povrata, preknjiženja i uplata poreza. Odbij iznos iznad raspoložive preplate. Ispravak knjiženja preračunava saldo i čuva razlog. Ispravak početnog stanja čuva dokaz i prethodnu verziju.
- Provjeri stanje u kalendaru, sačuvane iznose predujmova i arhivirani PO-SD. Kod više evidentiranih predaja prikaži povijest uz napomenu da treba provjeriti obvezu.

### Provjera povrata i preknjiženja

U pregledniku je potvrđena preplata od 80,00 EUR. Nakon povrata od 30,00 EUR i preknjiženja od 20,00 EUR kalendar je prikazao **30,00 EUR preostale preplate**. Dvostruka PKK referenca i iznos iznad preostale preplate odbijeni su. Ispravak je obnovio saldo, a povijest knjiženja i početnih stanja ostala je dostupna. Arhivirani XML zadržao je isti sadržaj i prošao objavljenu provjeru XSD v3-0. [Upute](requirements/tax.md#annual-tax-credit-refunds-and-reallocations)

## Odabir predanog PO-SD-a za usklađenje

Kad je za istu godinu evidentirano više predaja, obrtnik prema obradi u ePoreznoj ili evidenciji Porezne potvrđuje predaju koja se koristi za usklađenje s PKK-om. Potvrda čuva datum, referencu dokaza i popis pregledanih predaja. Za razliku za uplatu korisnik može unijeti potvrđeno dospijeće. Postupak ispravka i provjera njegova statusa provode se u ePoreznoj. [Opći porezni zakon, čl. 76.](https://narodne-novine.nn.hr/clanci/sluzbeni/full/2016_12_115_2519.html) · [Priručnik ePorezne](https://e-porezna.porezna-uprava.hr/Upute/G2B/ePorezna_G2B_Korisnicki_prirucnik.pdf#page=72)

**Kriteriji završetka**

- Uz sintetski izvorni PO-SD s razlikom od 152,55 EUR i ispravak s razlikom od 102,55 EUR, kalendar traži provjeru. Nakon potvrde ispravka koristi 102,55 EUR i evidentirano dospijeće. Ako rok još nije potvrđen, ostaje prazan.
- Uplata od 40,00 EUR prema PKK-u uz odabranu predaju daje 62,55 EUR preostalog iznosa. Ranija knjiženja, XML i potvrde predaje ostaju dostupni uz svoje obrasce. Ponovljeni unos potvrde daje jednu verziju.
- Dodatna evidentirana predaja traži novu potvrdu. Do tada kalendar prikazuje potrebu za provjerom i čuva prethodne odluke. Provjeri da se unos knjiženja ponovno otvara uz predaju potvrđenu na temelju aktualnog popisa.

### Provjera odabira predaje

U pregledniku je kalendar prikazao 102,55 EUR i potvrđeno dospijeće odabranog ispravka. Uplata od 40,00 EUR dala je preostali iznos od 62,55 EUR. Dodatna predaja ponovno je otvorila provjeru i ostavila prethodnu potvrdu dostupnom. Oba arhivirana XML-a zadržala su svoj sadržaj i prošla objavljenu provjeru XSD v3-0. [Upute](requirements/tax.md#reviewed-po-sd-filings)
