# O05.10 · Statement coverage

**English** · [Hrvatski](statement-coverage.hr.md)

Use the currency and unique account reference from the CLIF opening balance. Keep the existing Revolut reference, for example MAIN. For MT940 enter field 25 at import and prefix it with MT940: in the opening balance and review, for example MT940:TESTGBP.

Enter both inclusive statement dates. CSV checks use the bank day in UTC. Missing Revolut dates and legacy archives have unknown coverage. Importing the same content again cannot fill dates. Unknown periods prevent confirmation. Coverage applies only to the supplied range, with no assumption of a full year.

Start with one active balance on day one, or the first statement opening if none was imported. Review the linked count, multiple openings and mismatched dates. Subtract the opening balance and unique net movements from the observed closing balance. Zero difference does not clear gaps or overlaps. A disputed PDF/CSV overlap prevents total confirmation. Unconfirmed PDF inflows can also count as unmatched. Do not add these counts. Check KPR separately.

## Limited MT940 profile

[MT940 field reference](https://gtb.bankofchina.co.id/cm_wcm/KnowledgeCentre/files/656255996_32/62e1a777ac0e3723297c4bcd3bc4d6e2/MT940_user_guide_en.pdf). Supply one unenveloped UTF-8 message per .mt940 file, up to 1 MB and 3,000 transactions. Use GBP, EUR or USD, 21st-century YYMMDD dates, C or D and a decimal comma with two places. Fields 60F and 62F must be the first and last included day. The field 61 value date must be the booking day. Exclude other conventions, extra booking dates, field 86, continuations and interim balances. Require a unique stable bank reference after the double slash. Identity includes format and account. This route creates neither Revolut payments nor KPR entries.

Synthetic example for 1–10 January 2026

```text
:20:TEST
:25:TESTGBP
:28C:1/1
:60F:C260101GBP5000,00
:61:260103C100,00NTRFTEST//A
:62F:C260110GBP5100,00
```

The 11–20 January statement opens at GBP 5,100.00. A GBP 50.00 debit leaves GBP 5,050.00. Importing in reverse order should give the same result. Verification used synthetic files.
