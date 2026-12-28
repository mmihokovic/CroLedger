# O05.10 · Pokrivenost izvoda

[English](statement-coverage.md) · **Hrvatski**

U pregledu izvoda unesite istu oznaku kao u početnom stanju CLIF-a i valutu. Koristite zasebnu oznaku za svaki bankovni račun. Za Revolut je to dosadašnja oznaka, npr. MAIN. Za MT940 pri uvozu unesite polje 25, a u početnom stanju i pregledu prefiks MT940: i istu oznaku, npr. MT940:TESTGBP.

Unesite oba uključiva datuma s izvoda. Za CSV se provjerava dan banke u UTC-u. Prazni datumi na Revolutu ostaju nepoznati kao i na starim arhivama. Uvoz istog sadržaja ne dopisuje datume. Izvodi s nepoznatim razdobljem sprečavaju potvrdu ukupne pokrivenosti. Provjera vrijedi za raspon priloženih izvoda, bez pretpostavke da pokrivaju cijelu godinu.

Polazište je jedno aktivno stanje na prvi dan ili početak prvog izvoda ako nema uvezenog stanja. Pregled prikazuje broj povezanih stanja. Više početnih stanja ili nepodudaranje datuma zahtijeva pregled. Razlika je zatečeni završni saldo umanjen za početni saldo i jedinstveni neto promet. Praznine i preklapanja ostaju označeni i uz razliku nula. Kod spornog preklapanja PDF-a i CSV-a zbroj se ne potvrđuje. Nepotvrđeni PDF priljevi mogu biti i među nepovezanim priljevima. Brojači se ne zbrajaju. Usklađeni saldo ne potvrđuje ispravnost KPR-a.

## MT940 · ograničeni profil

[Referentni opis polja MT940](https://gtb.bankofchina.co.id/cm_wcm/KnowledgeCentre/files/656255996_32/62e1a777ac0e3723297c4bcd3bc4d6e2/MT940_user_guide_en.pdf). Jedan UTF-8 zapis bez omotnice u datoteci .mt940, do 1 MB i 3000 transakcija. Podržani su GBP, EUR i USD, datum YYMMDD u 21. stoljeću, oznaka C ili D, decimalni zarez i dvije decimale. Ovaj profil pretpostavlja da 60F i 62F odgovaraju prvom i zadnjem uključenom danu, a datum valute u 61 je dan knjiženja. Ne koristiti za druge konvencije. Nisu podržani dodatni datum knjiženja, retci 86, nastavci zapisa i privremena stanja. Obvezna je stabilna jedinstvena bankovna referenca nakon dvije kose crte. Identitet uključuje format i račun. Nema prijenosa u Revolut uplate ni upisa u KPR.

Sintetski uzorak za 1. do 10. siječnja 2026.

```text
:20:TEST
:25:TESTGBP
:28C:1/1
:60F:C260101GBP5000,00
:61:260103C100,00NTRFTEST//A
:62F:C260110GBP5100,00
```

Sljedeći izvod od 11. do 20. siječnja počinje s 5100,00 GBP. Nakon terećenja od 50,00 GBP završava s 5050,00 GBP. Isti se rezultat očekuje obrnutim redom uvoza. Podrška je provjeravana na sintetskim datotekama.
