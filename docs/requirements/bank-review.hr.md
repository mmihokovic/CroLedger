# O05.11 · Razvrstavanje Revolut prometa

[English](bank-review.md) · **Hrvatski**

U prikazu izvoda odaberite godinu i stavku arhiviranog CSV-a. Pregledajte račun, datum, bankovni ID, opis, iznos, naknadu i neto u prikazanoj valuti. Izvornik ostaje u arhivi. Upišite oznaku dokaza i razlog pa izričito potvrdite odluku. Za stariji izravni uvoz bez arhive potrebno je dodati odgovarajući izvorni CSV.

- **TOPUP.** Provjerite nalogodavca i vezu s računom. Vlastita nadoplata ostaje izvan povezivanja. Dokazana uplata kupca u GBP bez naknade i konverzije omogućuje zasebnu potvrdu naplate. Razvrstavanje samo po sebi ne mijenja KPR. Dokaz procjenjuje korisnik.
- **Naknada.** Priljev od 4.000 GBP s naknadom 1 GBP daje neto 3.999 GBP. Takav slučaj ostaje za dodatnu provjeru. Kod stvarne uplate 3.999 GBP bez naknade na račun od 4.000 GBP preostaje 1 GBP. Automatizirano knjiženje naknada čeka provjeru poreznog postupanja.
- **Vlastiti prijenos.** Traže se različite oznake računa, suprotni iznosi u istoj valuti i potvrda vlasništva. Za konverziju su potrebne dvije suprotne strane istog bankovnog događaja s odgovarajućim valutama i vremenom. Uparivanje radi unutar iste godine. Nedostajuća strana ostaje označena. Za razdvajanje odaberite Pregled. Povijest čuva dokaz, operatera i vrijeme. Za knjižene ili zaključane stavke izravna promjena nije dopuštena.
- **Preklapanje.** Usporedba datuma banke i bruto ili neto iznosa konzervativno zaustavlja moguću dvostruku naplatu iz PDF-a i CSV-a. Jednaki iznosi mogu zahtijevati dodatnu provjeru.

## HNB i datum primjene

[Pravilnik, izmjena članka 11. stavka 4.](https://narodne-novine.nn.hr/clanci/sluzbeni/full/2022_12_156_2546.html) za obuhvaćene inozemne primitke govori o objavi na dan isplate. [HNB API v3](https://api.hnb.hr/) koristi datum primjene. [HNB raspored objava](https://www.hnb.hr/statistika/statisticki-podaci/financijski-sektor/sredisnja-banka-hnb/devizni-tecajevi/tecajna-lista-za-klijente-hnb) isključuje neradne dane sustava TARGET.

Korisnik odabire datum primjene i provjerava odgovara li njegova lista konkretnom primitku. Datum primjene, objave i bankovne transakcije mogu se razlikovati. Za neradni dan aplikacija ne pomiče datum. Bez jednoznačnog odgovora za zatraženi datum koristi se ručni unos s dokazom. Prije stvarnog knjiženja potvrditi primjenjiv datum i postupanje za neradni dan za svoj slučaj.

Na zahtjev se HNB-u šalju samo datum i GBP. Prijedlog prikazuje izvornu kotaciju GBP za EUR i recipročnu vrijednost za jedan GBP na osam decimala. Sintetski primjer 0,800000 GBP za 1 EUR daje 1,25 EUR za GBP. Provjerite zaokruživanje prije potvrde. Prihvaćanjem se popunjavaju iznos tečaja i dokaz, a potvrda naplate sprema ih uz primitak. Naknadni dohvat nema pristup izmjeni primitka.
