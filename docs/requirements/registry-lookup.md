# UAT-003 · Podaci iz registara

## Obrt

U Postavkama upišite OIB vlasnika i otvorite **Dohvat po OIB-u**. Na [Portalu Obrtnog registra](https://portor.gov.hr/index.php/pretrazivanje-obrta/) besplatno preuzmite izvadak. Učitajte do šest zasebnih tekstualnih PDF-ova ukupne veličine do 1 MB ili zalijepite tekst jednog izvatka. Potreban je prepoznatljiv naslov, MBO, naziv i OIB u dijelu o vlasniku ili ortacima. Za više obrta odaberite odgovarajući MBO. PDF se obrađuje u pozadini na vašem CroLedger poslužitelju, bez trajne pohrane i bez slanja registru.

Javno podržan API za pretragu po OIB-u vlasnika i uvjete takvog pristupa nismo potvrdili. Provjerite [objašnjenje OIB-a i izvadaka](https://portor.gov.hr/index.php/pitanja-i-odgovori/). Čitanje teksta ne provjerava autentičnost, potpis ni ažurnost dokumenta. Skenovi bez teksta i drugi rasporedi mogu zahtijevati ručni unos. U jednom dokumentu očekuje se jedan obrt.

## Hrvatski kupci i dobavljači

U Kupcima za državu HR upišite OIB u polje poslovnog identifikatora. U dokumentima i početnim stanjima društva koristite polje OIB-a ili identifikatora partnera. Odaberite odgovarajući registar. Za obrt se koristi izvadak. Samo odabirom Sudskog registra i klikom na **Dohvati podatke** šaljete OIB društva državnom servisu. Izbjegavajte slanje osobnog OIB-a u Sudski registar. Upozorenje na isti OIB među hrvatskim kupcima ili u otvorenim stavkama služi kao pomoć pri provjeri. Isti OIB može obuhvaćati više obrta.

Pregledajte naziv, adresu i ostale dostupne podatke. **Primijeni na obrazac** mijenja naziv i dostupnu adresu. Na dokumentima i početnim stanjima gdje postoji samo naziv partnera prenosi se samo naziv. MBO/MBS, status, početak rada ili osnivanje i djelatnost prikazuju se za usporedbu. Ispravite podatke i zasebno spremite obrazac. Porezni režim, PDV, PDV-ID, račun za plaćanje i datumi profila ostaju za zasebnu provjeru.

## Postavljanje Sudskog registra

[Upute za pristup](https://data.gov.hr/ckan/dataset/sudski-registar) zahtijevaju [registraciju](https://sudreg-data.gov.hr/). Prije uključivanja provjerite aktualne uvjete i eventualne naknade. Integracija koristi [službenu specifikaciju](https://sudreg-data.gov.hr/api/javni/dokumentacija/open_api) v3.0.4, OAuth client credentials i detalji_subjekta po OIB-u. U Compose okruženju privatno postavite `CROLEDGER_SUDREG_CLIENT_ID` i `CROLEDGER_SUDREG_CLIENT_SECRET` te ponovno stvorite servis app. Za izravno pokretanje poslužitelja koristite `CroLedger__Sudreg__ClientId` i `CroLedger__Sudreg__ClientSecret`. Ne objavljujte postavke, ispis konfiguracije, OIB, izvatke ni tokene. U demonstraciji i bez postavki vanjski je poziv isključen. Ne uključujte bilježenje tijela zahtjeva ili punih izlaznih URL-ova.

Prije stvarne uporabe provjerite izvadak u rasporedu koji koristite i usporedite dohvat za poznato društvo sa službenim izvorom. Razvojne provjere koriste sintetske PDF-ove i simulirani odgovor registra. Nema izmjene baze podataka ni automatskog spremanja.
