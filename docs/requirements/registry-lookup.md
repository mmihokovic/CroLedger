# UAT-003 · Registry lookup

**English** · [Hrvatski](registry-lookup.hr.md)

## UAT-005 · First setup (#109)

### Direct owner lookup

The optional server connector replaces the browser extension. It is disabled by default. The [Ministry portal](https://portor.gov.hr/index.php/pretrazivanje-obrta/) documents manual search and extracts. The [open data entry](https://data.gov.hr/ckan/dataset/obrtni-registar) links an HTML page. No supported public owner API or terms permitting automated use have been verified. On 30 December 2026 the initial GET returned HTTP 200 with a rejection page and no owner form. The probe stopped before submitting any identifier. Live compatibility remains open in #109.

Only after confirming permitted use with the operator, enable `CROLEDGER_TRADE_REGISTER_ENABLED=true` in the Local Compose environment or `CroLedger:TradeRegister:Enabled` on the server and restart the app. No browser installation is needed. Demo mode, non-administrators and existing profiles cannot query the connector.

1. Open first setup for an obrt. When the option is enabled, the checked box above the owner field discloses automatic transmission of a valid OIB to the Ministry. Uncheck it **before typing** to use local documents instead.
2. Enter all eleven digits. After the checksum passes, the server reads the official form and submits the owner filter only if it recognises that form. Choose a trade by name, MBO and status. Active trades appear first. Even a single result needs selection.
3. Review the selected trade's name, seat, dates, status and NKD 2025 activities. The server verifies the owner OIB and compares the MBO, name and status with the selected row. Inactive trades are read-only.
4. **Apply to form** replaces the name and address. Add the postal code and check against the official extract before saving. Tax, VAT and banking information remain separate.

Search results and the portal's fresh session cookies are held only in a bounded server memory cache with a two-minute validity period. The browser receives a random reference and a list without internal portal IDs. Changing the owner invalidates the displayed selection. A rejected page, unexpected structure, timeout, rate limit or partial table cannot be reported as a successful empty search. Use the existing document or manual workflow if necessary.

### Local documents and simulation

**Try the offline prototype.** In first setup expand **Look up by OIB** and follow the simulation link. Choose **Two trades**, compare both results, select the active trade and choose **Use in sample form**. Fill in the missing postal code. **Simulated requests** shows the steps without personal identifiers. Changing the OIB clears the draft. Only the six example identifiers work. Nothing is sent to the register or saved to the taxpayer profile.

For an independent preview, run `npm run build:registry-preview` from `src/croledger-web` after installing the locked dependencies. Open `dist/registry-preview/CroLedger-UAT-005.html` in a browser. The file embeds all assets and needs no server, sign-in or database.

With direct lookup off, enter the owner's 11-digit OIB. After checksum validation CroLedger searches local documents. A single match fills empty name and address fields. Select the MBO for multiple trades. Compare status, activity and start date if present. These details are for review. Save the profile and confirm tax and bank details separately.

**Using an obrtnica (trade certificate).** For initial setup choose **Look up by OIB**, upload a text PDF or paste the text and select **Get details**. Check the preview and select **Apply to form**. CroLedger accepts the single-owner layout with an explicit owner OIB, MBO, registered business name and start date. The serial number and private residence are never substitutes for the owner OIB or business seat. Verify the proposed street and town from the business name suffix. Enter the postal code separately. When present between the NKD 2025 and 2007 headings, the 2025 activities are displayed for review. A certificate cannot establish current registration status. Use a current extract if the layout is unsupported or details have changed.

An administrator can place up to six current extracts or certificates (one per trade, text PDF or UTF-8 TXT, 1 MB combined) in the private `trade-register` subdirectory of `CroLedger:StatePath`. Limit access to the administrator and CroLedger. Remove copies after setup. Only an authenticated administrator can search these before the first profile save. Uploading via the form does not create that directory.

[Open data](https://data.gov.hr/ckan/dataset/obrtni-registar) points to an HTML search. A permitted direct owner OIB interface remains unconfirmed. Use the manual lookup below if needed.

### Public search check on 29 December 2026

The [ministry portal](https://portor.gov.hr/index.php/pretrazivanje-obrta/) offers a search and free extracts. Following its [search link](https://pretrazivac-obrta.gov.hr/pretraga.htm) in a browser returned an HTTP 200 rejection page with no form. No identifier was submitted. A subsequent user-provided browser trace showed a successful advanced owner search. This observation does not establish permission for automated access.

The server connector and offline simulation model these observed steps. The tests use synthetic responses. Portal defaults and the minimum table parameters still require live verification.

1. The advanced form on `/pretraga.htm` submits `vlasnikOib` to `/pretraga`. The resulting HTML provides a hidden `searchParam`.
2. The results request to `/pretraga?izvrsiDohvat` returns JSON. In each `aaData` row, zero-based position 0 holds the internal detail ID. Positions 3–5 hold the MBO, trade name and status. An incomplete page cannot establish a unique match.
3. The detail page at `/detalji.htm?id=…` uses that internal ID. Verify the owner OIB in the owner section and match the MBO, name and status to the selected row. Use only the registered seat and the NKD 2025 activities, including any primary marker. Never infer a postal code. Deregistered trades are read-only.

Before enabling direct access, obtain the operator's automation and reuse terms, endpoint and authentication requirements, supported owner identifier, limits, retention rules and examples of zero, one and several matches. Verify the MBO-to-detail mapping. Never treat a rejection page as zero matches. Do not send an owner's OIB to the Court Register as a fallback.

## Sole traders

In Settings enter the owner's OIB and expand **Dohvat po OIB-u** (lookup by OIB). Download a free extract from the [Trade Register](https://portor.gov.hr/index.php/pretrazivanje-obrta/). Upload up to six separate text PDFs totalling 1 MB or paste the text of one extract. Each must identify a single trade, a recognisable heading, MBO, name and OIB in the owner or partners section. Select the MBO when needed. Your CroLedger server processes PDFs without persistent storage or forwarding to the register.

See the [registry FAQ](https://portor.gov.hr/index.php/pitanja-i-odgovori/). Text extraction does not verify signatures, authenticity or freshness. Scans without text or unfamiliar layouts may require manual entry.

## Croatian customers and suppliers

Use the business identifier for HR customers or the OIB / partner ID in company documents and opening balances. For trades use an extract. Only selecting the Court Register and clicking **Dohvati podatke** (fetch details) sends the company OIB to the government service. Avoid sending a personal OIB. Review duplicate warnings for Croatian customers or open items. Several trades can share an OIB.

Compare the name and address. **Primijeni na obrazac** (apply to form) copies the name and available address, or just the name on forms with only a partner name. Compare MBO/MBS, status, start or incorporation date and activity separately. Correct and save the form. Verify regime, VAT registration, VAT ID, payment account and profile dates independently.

## Court Register configuration

The [access instructions](https://data.gov.hr/ckan/dataset/sudski-registar) require [registration](https://sudreg-data.gov.hr/). Check terms and potential fees first. The integration uses the [official specification](https://sudreg-data.gov.hr/api/javni/dokumentacija/open_api) v3.0.4, OAuth client credentials and `detalji_subjekta` by OIB. Privately set `CROLEDGER_SUDREG_CLIENT_ID` and `CROLEDGER_SUDREG_CLIENT_SECRET` and recreate the Compose app service. For direct hosting use `CroLedger__Sudreg__ClientId` and `CroLedger__Sudreg__ClientSecret`. Keep settings, config output, OIBs, extracts and tokens private. Disable logging of request bodies and full outgoing URLs. External lookup is disabled in demo and without configuration.

Before real use verify the extract layout and compare a known company with the official register. Development checks use synthetic PDFs and simulated responses. No database change or automatic save.
