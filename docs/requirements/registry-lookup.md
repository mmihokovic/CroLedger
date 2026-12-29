# UAT-003 · Registry lookup

**English** · [Hrvatski](registry-lookup.hr.md)

## UAT-005 · First setup (#109)

Enter the owner's 11-digit OIB. After checksum validation CroLedger searches local documents. A single match fills empty name and address fields. Select the MBO for multiple trades. Compare status, activity and start date if present. These details are for review. Save the profile and confirm tax and bank details separately.

**Using an obrtnica (trade certificate).** For initial setup choose **Look up by OIB**, upload a text PDF or paste the text and select **Get details**. Check the preview and select **Apply to form**. CroLedger accepts the single-owner layout with an explicit owner OIB, MBO, registered business name and start date. The serial number and private residence are never substitutes for the owner OIB or business seat. Verify the proposed street and town from the business name suffix. Enter the postal code separately. When present between the NKD 2025 and 2007 headings, the 2025 activities are displayed for review. A certificate cannot establish current registration status. Use a current extract if the layout is unsupported or details have changed.

An administrator can place up to six current extracts or certificates (one per trade, text PDF or UTF-8 TXT, 1 MB combined) in the private `trade-register` subdirectory of `CroLedger:StatePath`. Limit access to the administrator and CroLedger. Remove copies after setup. Only an authenticated administrator can search these before the first profile save. Uploading via the form does not create that directory.

[Open data](https://data.gov.hr/ckan/dataset/obrtni-registar) points to an HTML search. A permitted direct owner OIB interface remains unconfirmed. Use the manual lookup below if needed.

### Public search check on 29 December 2026

The [ministry portal](https://portor.gov.hr/index.php/pretrazivanje-obrta/) offers a search and free extracts. Following its [search link](https://pretrazivac-obrta.gov.hr/pretraga.htm) in a browser returned an HTTP 200 rejection page with no form. No identifier was submitted. This cannot establish whether the normal search supports owner OIB, which fields it submits or how a detail response links to an MBO. The catalogue licence alone does not establish an automated query interface.

Before adding a network client, obtain the operator's automation and reuse terms, endpoint and authentication requirements, supported owner identifier, limits, retention rules and examples of zero, one and several matches. Verify the MBO-to-detail mapping. Never treat a rejection page as zero matches. Do not send an owner's OIB to the Court Register as a fallback.

## Sole traders

In Settings enter the owner's OIB and expand **Dohvat po OIB-u** (lookup by OIB). Download a free extract from the [Trade Register](https://portor.gov.hr/index.php/pretrazivanje-obrta/). Upload up to six separate text PDFs totalling 1 MB or paste the text of one extract. Each must identify a single trade, a recognisable heading, MBO, name and OIB in the owner or partners section. Select the MBO when needed. Your CroLedger server processes PDFs without persistent storage or forwarding to the register.

See the [registry FAQ](https://portor.gov.hr/index.php/pitanja-i-odgovori/). Text extraction does not verify signatures, authenticity or freshness. Scans without text or unfamiliar layouts may require manual entry.

## Croatian customers and suppliers

Use the business identifier for HR customers or the OIB / partner ID in company documents and opening balances. For trades use an extract. Only selecting the Court Register and clicking **Dohvati podatke** (fetch details) sends the company OIB to the government service. Avoid sending a personal OIB. Review duplicate warnings for Croatian customers or open items. Several trades can share an OIB.

Compare the name and address. **Primijeni na obrazac** (apply to form) copies the name and available address, or just the name on forms with only a partner name. Compare MBO/MBS, status, start or incorporation date and activity separately. Correct and save the form. Verify regime, VAT registration, VAT ID, payment account and profile dates independently.

## Court Register configuration

The [access instructions](https://data.gov.hr/ckan/dataset/sudski-registar) require [registration](https://sudreg-data.gov.hr/). Check terms and potential fees first. The integration uses the [official specification](https://sudreg-data.gov.hr/api/javni/dokumentacija/open_api) v3.0.4, OAuth client credentials and `detalji_subjekta` by OIB. Privately set `CROLEDGER_SUDREG_CLIENT_ID` and `CROLEDGER_SUDREG_CLIENT_SECRET` and recreate the Compose app service. For direct hosting use `CroLedger__Sudreg__ClientId` and `CroLedger__Sudreg__ClientSecret`. Keep settings, config output, OIBs, extracts and tokens private. Disable logging of request bodies and full outgoing URLs. External lookup is disabled in demo and without configuration.

Before real use verify the extract layout and compare a known company with the official register. Development checks use synthetic PDFs and simulated responses. No database change or automatic save.
