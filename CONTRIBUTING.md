# Contributing to CroCRAP

Use the .NET SDK pinned in `global.json`, the Node.js version in `.nvmrc` and the npm version in `src/crocrap-web/package.json`. Build from the repository root.

```sh
dotnet restore CroCrap.slnx --locked-mode
dotnet build CroCrap.slnx -c Release --no-restore
dotnet test --solution CroCrap.slnx -c Release --no-build
npm --prefix src/crocrap-web ci
npm --prefix src/crocrap-web run lint
npm --prefix src/crocrap-web run build
```

Follow the [demo instructions](README.md) to exercise the application against PostgreSQL. Use fictitious records in tests, screenshots and reports. Keep code, comments, commits and technical documentation in English. Provide Croatian and English labels for user-facing changes.

For changes involving invoicing or fiscalisation rules, record the official source and the affected requirement and test. [Compliance requirements](docs/compliance/requirements.md) · [Source register](docs/compliance/sources.md)

Contributions to CroCRAP are under the [project's AGPL-3.0-only license](LICENSE). Report vulnerabilities privately using the [security policy](SECURITY.md).
