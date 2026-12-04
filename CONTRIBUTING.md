# Contributing to CroLedger

Use the .NET SDK pinned in `global.json`, the Node.js version in `.nvmrc` and the npm version in `src/croledger-web/package.json`. Build from the repository root.

```sh
dotnet restore CroLedger.slnx --locked-mode
dotnet build CroLedger.slnx -c Release --no-restore
dotnet test --solution CroLedger.slnx -c Release --no-build
npm --prefix src/croledger-web ci
npm --prefix src/croledger-web run lint
npm --prefix src/croledger-web run build
```

Follow the [demo instructions](README.md) to exercise the application against PostgreSQL. Use fictitious records in tests, screenshots and reports. Keep code, comments, commits and technical documentation in English. Provide Croatian and English labels for user-facing changes.

For changes involving invoicing or fiscalisation rules, record the official source and the affected requirement and test. [Compliance requirements](docs/compliance/requirements.md) · [Source register](docs/compliance/sources.md)

Contributions to CroLedger are under the [project's AGPL-3.0-only license](LICENSE). Report vulnerabilities privately using the [security policy](SECURITY.md).
