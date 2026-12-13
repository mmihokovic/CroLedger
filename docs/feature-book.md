# Knjiga značajki CroLedgera

Ovdje zapisujemo opseg, kriterije završetka i provjeru pojedine značajke. [Plan razvoja](roadmap.md) · [Stanje implementacije](implementation-status.md)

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
