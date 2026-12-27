# CroLedgerSetup 1.0

[Schema](../../src/CroLedger.Application/Imports/setup-1.0.schema.json) · [Initial example](../../src/CroLedger.Application/Imports/setup-1.0.example.json) · [Bank update](../../src/CroLedger.Application/Imports/setup-1.0.banks.json) · [Issue #113](https://github.com/mmihokovic/CroLedger/issues/113)

## Prepare and confirm

The initial dashboard offers manual entry and **Set up with AI (JSON)**. Only a signed-in local administrator can apply this import. The app supplies a prompt and downloads. It does not send documents or call an AI model. Share only necessary, redacted documents with a provider you trust. Never include sign-in codes or passwords. The sample values are fictitious.

1. Copy the guide with its empty template into ChatGPT or another assistant. Review answers and resolve conflicts before requesting plain JSON. Choose a trade extract, tax evidence and separate bank confirmations for each currency. Treat the registration number, MBO and owner OIB as different identifiers.
2. Paste the result or select a UTF-8 JSON file up to 64 KiB. Preserve leading zeros. Use strings for known fields and null or omission for missing values. Use ISO dates. In sources, map a field path such as business.name or accounts[0].iban to a source reference. Leave disputed values null and describe the conflict in sources. Confirm each value against the original.
3. Preview, correct fields, recheck, then confirm. A preview never writes. Editing the raw file allows correcting a structural error or deleting a duplicate row. Cancel discards the proposal. Tax treatment, effective dates, insurance, VAT, relief, payment recipient and numbering require operator review.
4. Use **Settings → Manage payment accounts** for later changes. Supply scope banks, the existing owner OIB and the complete replacement set for each affected currency. Review existing settings and imported sources. Omitted currencies remain unchanged. Editing an existing business identity or tax history uses the regular settings and tax profile screens.

## Contract and limits

The relaxed schema permits incomplete proposals. Server checks add cross-field and saving requirements. Unknown properties, duplicate keys, invalid versions and nested executable content cannot be applied. Strings are displayed as text, never executed. For each group, x-requiredForSave lists the fields needed before saving. Supply tax as the last period and optionally history as an array of earlier non-overlapping periods in ascending order. Each period requires an end date except the last, where ongoing=yes with to=null means still applicable. Internally the end is DateOnly.MaxValue and each reporting year is clipped separately. A prior return is entered separately. A missing flatRate VAT status defaults to outsideRegister. Verify the VAT ID separately. A missing source falls back to the regime source or operator confirmation. Activities and units accept text or arrays of text, up to 500 characters combined per field. The editor uses a space, vertical bar and space as the separator. firstNumber is the start of a new series, not continuation of a previously issued number. Use the existing continuity check to continue a series.

Each declared currency needs one active primary=yes. Where no primary is specified, the first eligible entry is proposed. Use active=no and primary=no to deactivate an alternative. Select a replacement before deactivating a default. The 64 KiB document and 240 source references bound import size. Use the existing bank list to edit without generating another JSON file. For GBP use local (six-digit sort code and eight-digit account), swift (IBAN and BIC, optional intermediary) or both. For EUR use sepa or international with IBAN and BIC. The same IBAN can occur once per currency when independently confirmed. Active instructions feed the existing invoice routes. Select the local or SWIFT route explicitly on a GBP draft. The default IBAN/BIC route uses the main account. Other bank metadata is private setup evidence, not automatically printed. The company profile still requires a Croatian account. No bank ownership, SEPA participation or registry lookup is performed by this import.

The review binds the submitted text to the current taxpayer, profile version and actor. Apply repeats validation under the installation lock. A stale proposal requires a fresh review. The normalized taxpayer, private evidence and first tax period are committed together. An identical reimport does not create another period. Historical invoices, numbering continuation, bank activity, KPR and PO-SD use separate workflows. No attachment is stored by this import. Keep originals privately. [Historical import](clif.md) uses a different contract.

## Invoicing

Terms default to 30 days when omitted. The editor proposes a date using customer terms, then business terms. An explicit date persists in the draft and must be after the issue day on issuance. Copies recalculate dates. Credit notes and historical imports retain their own rules.

A specific account takes precedence over customer preference and the currency default. Recheck the masked identifier in the editor. Changed or disabled choices require reselection. Issued documents retain their snapshot. The additional optional fields use existing JSON storage. No schema migration. Before reverting to older software, keep a backup and do not issue pending drafts with a previous version that cannot read the selection or due date.

## Verification

[Unit fixtures](../../tests/CroLedger.UnitTests/SetupImportTests.cs) · [Local API](../../tests/CroLedger.IntegrationTests/SetupImportTests.cs) · [Browser scenario](../../src/croledger-web/e2e/onboarding.cjs)

Use only a fresh disposable Local instance, a temporary HTTPS certificate on loopback port 18259, a state directory named synthetic-setup- followed by a unique suffix and an isolated PostgreSQL database for the browser scenario. It provisions the first administrator and uses fictitious data. Never point it at a personal installation. Live bank documents and provider output have not been verified.
