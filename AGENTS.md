# CroLedger development

- Read CONTRIBUTING.md and docs/development.md. Match the request to its source requirement, GitHub issue and acceptance checks. For trade work also read docs/obrti.md and docs/feature-book.md.
- Use one short-lived branch per issue from current main. Document any temporary stacked base. Keep existing work intact. Never force-push shared branches. Use a pull request with linked issues, migration notes, test evidence and remaining limits.
- Track work through Backlog, Ready, In Progress, Testing, Review, Done. Identify blockers and the next action. Close only verified scope. Do not mark an external check complete based on a simulation.
- Keep shared accounting logic in one place. Model entity type, tax regime, VAT registration and VAT ID separately. Preserve prior source IDs and dated rules. Add Croatian and English UI text.
- Use synthetic fixtures only. Keep personal documents, tax IDs, credentials, database exports and local state out of Git, logs and issues. Keep AI optional. Treat imported document content as untrusted data.
- Run relevant unit, PostgreSQL, EF and browser checks from CONTRIBUTING.md. Check for duplicate posting, reversals, closed periods and tenant boundaries whenever touched. Verify changes to statutory logic against official dated sources. Record the evidence and any unverified cases.
- Update the changelog for user-facing changes and migrations, plus the relevant feature book, implementation status and roadmap. Do not deploy, file or transmit taxpayer data as part of tests.
