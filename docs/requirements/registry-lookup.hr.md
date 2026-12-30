# UAT-003 · Podaci iz registara

[English](registry-lookup.md) · **Hrvatski**

## UAT-005 · Prvo postavljanje obrta (#109)

### Izravni dohvat po OIB-u

Dodatak za preglednik uklonjen je iz projekta. Izravni dohvat s poslužitelja zadano je isključen. [Službeni pretraživač](https://portor.gov.hr/index.php/pretrazivanje-obrta/) omogućuje ručnu pretragu i preuzimanje izvadaka. Prilikom provjere 30. prosinca 2026. portal je odbio otvaranje obrasca prije slanja OIB-a. Još treba potvrditi uvjete za automatski pristup i provjeriti stvarni dohvat.

Nakon što s upraviteljem registra provjerite dopušteni način pristupa, za instalaciju Local postavite `CROLEDGER_TRADE_REGISTER_ENABLED=true` u postavkama za Docker Compose i ponovno pokrenite aplikaciju. Dohvat je dostupan administratoru pri prvom postavljanju obrta.

1. Kad je dohvat uključen, iznad polja za OIB prikazat će se označena opcija za automatsku pretragu. Ako želite koristiti samo lokalne dokumente, isključite opciju **prije unosa OIB-a**.
2. Upišite OIB vlasnika. Nakon provjere kontrolne znamenke CroLedger otvara službeni obrazac i šalje OIB samo ako prepozna obrazac. Odaberite obrt prema nazivu, MBO-u i statusu. Aktivni obrti prikazuju se prvi.
3. Pregledajte sjedište, datume i djelatnosti NKD 2025. Podaci moraju odgovarati vlasniku i odabranom obrtu. Neaktivni obrt možete samo pregledati.
4. Odabirom **Primijeni na obrazac** zamijenit ćete naziv i adresu. Dopunite poštanski broj i provjerite podatke prema izvatku. Spremanje, porezni profil, status PDV-a i bankovni podaci ostaju zasebni.

Rezultati vrijede dvije minute. Promjena OIB-a poništava prikazani odabir. Ako pretraga istekne, ponovite je. Ako registar odbije pristup ili podaci nisu potpuni, učitajte izvadak ili nastavite ručno.

### Lokalni dokumenti i simulacija

**Isprobajte simulaciju.** Pri prvom postavljanju otvorite **Dohvat po OIB-u** i odaberite poveznicu za simulaciju. Odaberite **Dva obrta**, usporedite rezultate i odaberite obrt sa stanjem **U radu**. Kliknite **Primijeni na probni obrazac** pa dopišite poštanski broj. Odjavljeni obrt možete samo pregledati. Pod **Simulirani pozivi** možete pratiti korake do detalja. Promjena OIB-a briše probni unos. Dostupno je šest izmišljenih primjera. Simulacija ne kontaktira registar i ne sprema podatke u profil.

Kad je izravni dohvat isključen, u polje **OIB vlasnika obrta** unesite 11 znamenki. Nakon provjere kontrolne znamenke CroLedger automatski traži vlasnika u lokalnim dokumentima. Jedan pogodak popunjava prazna polja naziva i adrese. Za više obrta odaberite MBO. Provjerite prikazano stanje, djelatnost i datum početka ako ih izvadak sadrži. Ti podaci služe za pregled. Spremanje profila i potvrda poreznih i bankovnih podataka ostaju zasebni.

**Postavljanje iz obrtnice.** Pri prvom postavljanju otvorite **Dohvat po OIB-u**, učitajte PDF s tekstom ili zalijepite tekst pa odaberite **Dohvati podatke**. Provjerite prikaz i odaberite **Primijeni na obrazac**. Podržana je obrtnica jednog vlasnika s posebno označenim OIB-om vlasnika, MBO-om, tvrtkom i datumom početka rada. Provjerite ulicu i mjesto prepoznate iz tvrtke pa dopišite poštanski broj. Ako su djelatnosti navedene između naslova NKD 2025. i 2007., za pregled se prikazuju one iz 2025. Za provjeru trenutačnog statusa upotrijebite aktualni izvadak. Porezni profil i račun za uplatu potvrđuju se zasebno.

Administrator može unaprijed staviti do šest izvadaka ili obrtnica (PDF s tekstom ili UTF-8 TXT, zajedno do 1 MB) u privatnu podmapu `trade-register` unutar `CroLedger:StatePath` na poslužitelju. Jedan aktualni dokument po obrtu. Pristup ograničite na administratora i CroLedger. Nakon postavljanja uklonite kopije. Pretraga je dostupna samo prijavljenom administratoru prije prvog spremanja profila. Učitavanje kroz obrazac ne stvara tu mapu.

[Otvoreni podaci](https://data.gov.hr/ckan/dataset/obrtni-registar) upućuju na HTML pretraživač. Izravan dohvat po OIB-u ostaje otvoren do potvrde dopuštenog sučelja. Bez lokalnih izvadaka upotrijebite postupak u nastavku.

## Obrt

U Postavkama upišite OIB vlasnika i otvorite **Dohvat po OIB-u**. Na [Portalu Obrtnog registra](https://portor.gov.hr/index.php/pretrazivanje-obrta/) besplatno preuzmite izvadak. Učitajte do šest zasebnih tekstualnih PDF-ova ukupne veličine do 1 MB ili zalijepite tekst jednog izvatka. Potreban je prepoznatljiv naslov, MBO, naziv i OIB u dijelu o vlasniku ili ortacima. Za više obrta odaberite odgovarajući MBO. PDF se obrađuje u pozadini na vašem CroLedger poslužitelju, bez trajne pohrane i bez slanja registru.

Javno podržan API za pretragu po OIB-u vlasnika i uvjete takvog pristupa nismo potvrdili. Provjerite [objašnjenje OIB-a i izvadaka](https://portor.gov.hr/index.php/pitanja-i-odgovori/). Čitanje teksta ne provjerava autentičnost, potpis ni ažurnost dokumenta. Skenovi bez teksta i drugi rasporedi mogu zahtijevati ručni unos. U jednom dokumentu očekuje se jedan obrt.

## Hrvatski kupci i dobavljači

U Kupcima za državu HR upišite OIB u polje poslovnog identifikatora. U dokumentima i početnim stanjima društva koristite polje OIB-a ili identifikatora partnera. Odaberite odgovarajući registar. Za obrt se koristi izvadak. Samo odabirom Sudskog registra i klikom na **Dohvati podatke** šaljete OIB društva državnom servisu. Izbjegavajte slanje osobnog OIB-a u Sudski registar. Upozorenje na isti OIB među hrvatskim kupcima ili u otvorenim stavkama služi kao pomoć pri provjeri. Isti OIB može obuhvaćati više obrta.

Pregledajte naziv, adresu i ostale dostupne podatke. **Primijeni na obrazac** mijenja naziv i dostupnu adresu. Na dokumentima i početnim stanjima gdje postoji samo naziv partnera prenosi se samo naziv. MBO/MBS, status, početak rada ili osnivanje i djelatnost prikazuju se za usporedbu. Ispravite podatke i zasebno spremite obrazac. Porezni režim, PDV, PDV-ID, račun za plaćanje i datumi profila ostaju za zasebnu provjeru.

## Postavljanje Sudskog registra

[Upute za pristup](https://data.gov.hr/ckan/dataset/sudski-registar) zahtijevaju [registraciju](https://sudreg-data.gov.hr/). Prije uključivanja provjerite aktualne uvjete i eventualne naknade. Integracija koristi [službenu specifikaciju](https://sudreg-data.gov.hr/api/javni/dokumentacija/open_api) v3.0.4, OAuth client credentials i detalji_subjekta po OIB-u. U Compose okruženju privatno postavite `CROLEDGER_SUDREG_CLIENT_ID` i `CROLEDGER_SUDREG_CLIENT_SECRET` te ponovno stvorite servis app. Za izravno pokretanje poslužitelja koristite `CroLedger__Sudreg__ClientId` i `CroLedger__Sudreg__ClientSecret`. Ne objavljujte postavke, ispis konfiguracije, OIB, izvatke ni tokene. U demonstraciji i bez postavki vanjski je poziv isključen. Ne uključujte bilježenje tijela zahtjeva ili punih izlaznih URL-ova.

Prije stvarne uporabe provjerite izvadak u rasporedu koji koristite i usporedite dohvat za poznato društvo sa službenim izvorom. Razvojne provjere koriste sintetske PDF-ove i simulirani odgovor registra. Nema izmjene baze podataka ni automatskog spremanja.
