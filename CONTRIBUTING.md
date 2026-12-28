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

For user-visible changes, migrations or changes to tax calculations, add a short entry under [Unreleased](CHANGELOG.md#unreleased). Describe the effect and any upgrade steps. At release, move those entries under the version and release date. Keep future plans in the roadmap and test results in the implementation status.

Follow the [demo instructions](README.md) to exercise the application against PostgreSQL. Use fictitious records in tests, screenshots and reports. Follow the [project language policy](AGENTS.md#project-language). Write issues, comments, project updates, commits, PRs and technical documentation in English. Keep Croatian statutory codes and explain them using the [glossary](docs/glossary.md). Provide Croatian and English labels for user-facing changes.

Run the integration checks separately with Docker running. They create disposable PostgreSQL containers for the MCP demo and the PO-SD workflow. [MCP preview configuration](docs/architecture/0003-chatgpt-google.md#local-read-only-preview) · [PO-SD requirements and schema](docs/requirements/tax.md#po-sd-for-2025-and-2026)

```sh
dotnet restore tests/CroLedger.IntegrationTests/CroLedger.IntegrationTests.csproj --locked-mode
dotnet test --project tests/CroLedger.IntegrationTests/CroLedger.IntegrationTests.csproj -c Release --no-restore
```

For changes involving invoicing or fiscalisation rules, record the official source and the affected requirement and test. [Compliance requirements](docs/compliance/requirements.md) · [Source register](docs/compliance/sources.md)

Contributions to CroLedger are under the [project's AGPL-3.0-only license](LICENSE). Report vulnerabilities privately using the [security policy](SECURITY.md).

## Quality checks

The pinned .NET 10 SDK runs its built-in analyzers. CI treats warnings as errors for the solution. Angular lint runs both TypeScript and ESLint on TypeScript and template files. Run the review policy tests with `node --test .github/review/policy.test.cjs`. Dependabot checks for security fixes and groups routine version updates monthly. Its PRs follow the same review process as other changes.

Use GitHub's default CodeQL setup for the public repository. Keep standard GitHub-hosted Linux runners. Reassess costs and disable dependent automation before changing repository visibility or runner class. No paid review provider, AI model or deployment is configured by these workflows.

## Financial review

Follow the [financial review procedure](docs/financial-review.md) for every PR. The owner records the decision in a separate PR conversation comment for the current commit. Contributors should provide synthetic evidence and respond to findings. No paid subscription or second maintainer is required.

## Pull request workflow

Follow [the development guide](docs/development.md) and [repository instructions](AGENTS.md). Use one linked issue per focused change and the PR template. The verification workflow checks the changed Git range for secrets, restores locked dependencies, builds, validates the EF model, runs unit and PostgreSQL integration tests, and checks Angular and a disposable browser demo. The two exact Gitleaks fingerprints are Java method and record declarations in the local AS4 test harness. Review new findings individually.

For the browser smoke test, use the isolated database and loopback ports in [.github/workflows/verify.yml](.github/workflows/verify.yml). Never point the first-run setup test at a populated installation. The workflow does not deploy or file documents.
