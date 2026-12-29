# UAT-003 · Registry lookup

**English** · [Hrvatski](registry-lookup.hr.md)

## UAT-005 · First setup (#109)

### Browser transfer

The optional [Chrome or Edge extension](../../src/croledger-web/trade-register) connects initial administrator setup at `https://localhost:8089/settings` with the [official search page](https://pretrazivac-obrta.gov.hr/pretraga.htm). Use a browser profile where you trust the local installation. The extension is experimental. Automated tests use intercepted pages, and the live portal workflow still needs a manual check.

1. Open `chrome://extensions` or `edge://extensions`, enable developer mode and use **Load unpacked** to select `src/croledger-web/trade-register` from the checked-out project. Reload CroLedger in that browser before entering data. Disable or remove the extension after setup.
2. Enter a valid trade owner OIB and choose **Open register with my OIB**. This discloses the identifier to the portal by filling its advanced form. Check the filter and submit the search yourself. Open the required trade in the results. Keep the search and setup tabs open.
3. On the detail page choose **Review in CroLedger** within five minutes. This transfers the owner OIB, registered name, MBO, status, seat, dates and activity rows to the originating setup tab for review. Check the MBO and NKD 2025 activities. A mismatched owner, missing required data or an inactive trade prevents application.
4. **Apply to form** replaces the name and address. Add the postal code. Tax, VAT, bank settings and saving remain separate. Verify the record against an official extract before relying on it.

The extension only pairs the exact HTTPS setup origin with the search tab and its detail view. It stores tab and document routing information in browser session storage. It never submits a search or accesses browser cookies. Changing the owner cancels the transfer. If the page is rejected, the details open without an associated search tab, or the portal changes, return to setup and use an extract. Server-side automatic search remains unconnected.

### Local documents and simulation

**Try the offline prototype.** In first setup expand **Look up by OIB** and follow the simulation link. Choose **Two trades**, compare both results, select the active trade and choose **Use in sample form**. Fill in the missing postal code. **Simulated requests** shows the steps without personal identifiers. Changing the OIB clears the draft. Only the six example identifiers work. Nothing is sent to the register or saved to the taxpayer profile.

For an independent preview, run `npm run build:registry-preview` from `src/croledger-web` after installing the locked dependencies. Open `dist/registry-preview/CroLedger-UAT-005.html` in a browser. The file embeds all assets and needs no server, sign-in or database.

Enter the owner's 11-digit OIB. After checksum validation CroLedger searches local documents. A single match fills empty name and address fields. Select the MBO for multiple trades. Compare status, activity and start date if present. These details are for review. Save the profile and confirm tax and bank details separately.

**Using an obrtnica (trade certificate).** For initial setup choose **Look up by OIB**, upload a text PDF or paste the text and select **Get details**. Check the preview and select **Apply to form**. CroLedger accepts the single-owner layout with an explicit owner OIB, MBO, registered business name and start date. The serial number and private residence are never substitutes for the owner OIB or business seat. Verify the proposed street and town from the business name suffix. Enter the postal code separately. When present between the NKD 2025 and 2007 headings, the 2025 activities are displayed for review. A certificate cannot establish current registration status. Use a current extract if the layout is unsupported or details have changed.

An administrator can place up to six current extracts or certificates (one per trade, text PDF or UTF-8 TXT, 1 MB combined) in the private `trade-register` subdirectory of `CroLedger:StatePath`. Limit access to the administrator and CroLedger. Remove copies after setup. Only an authenticated administrator can search these before the first profile save. Uploading via the form does not create that directory.

[Open data](https://data.gov.hr/ckan/dataset/obrtni-registar) points to an HTML search. A permitted direct owner OIB interface remains unconfirmed. Use the manual lookup below if needed.

### Public search check on 29 December 2026

The [ministry portal](https://portor.gov.hr/index.php/pretrazivanje-obrta/) offers a search and free extracts. Following its [search link](https://pretrazivac-obrta.gov.hr/pretraga.htm) in a browser returned an HTTP 200 rejection page with no form. No identifier was submitted. A subsequent user-provided browser trace showed a successful advanced owner search. This observation does not establish permission for automated access.

The offline adapter models the following observed steps with simplified synthetic responses.

1. The advanced form on `/pretraga.htm` submits `vlasnikOib` to `/pretraga`. The resulting HTML provides a hidden `searchParam`.
2. The results request to `/pretraga?izvrsiDohvat` returns JSON. In each `aaData` row, zero-based position 0 holds the internal detail ID. Positions 3–5 hold the MBO, trade name and status. An incomplete page cannot establish a unique match.
3. The detail page at `/detalji.htm?id=…` uses that internal ID. Verify the owner OIB in the owner section and match the MBO, name and status to the selected row. Use only the registered seat and the NKD 2025 activities, including any primary marker. Never infer a postal code. Deregistered trades are read-only.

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
