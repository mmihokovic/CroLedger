# CroLedger development

Track work in [CroLedger Development](https://github.com/users/mmihokovic/projects/1). The project is private to its authorised users. The [repository issues](https://github.com/mmihokovic/CroLedger/issues) and pull requests are public. Use synthetic examples throughout. Apply the [project language policy](../AGENTS.md#project-language) when turning Croatian feedback into English issues. Keep statutory identifiers and link the [Croatian accounting glossary](glossary.md).

## Requirements inventory

The baseline for the first review is [d7b9ded](https://github.com/mmihokovic/CroLedger/commit/d7b9ded). [PR 1](https://github.com/mmihokovic/CroLedger/pull/1) preserves the 13 commits that preceded adoption of this process. [Implementation status](implementation-status.md) records evidence and limitations. A completed baseline issue covers only the work enumerated there.

| Epic | Source and breakdown | Review boundary |
| --- | --- | --- |
| [E1 Trades](https://github.com/mmihokovic/CroLedger/issues/2) | [O01–O14](obrti.md), flat rate, actual income, profit and regime changes | Separate taxpayer checks and statutory verification from local implementation. Profit taxation for trades starts with a scope review. |
| [E2 Companies](https://github.com/mmihokovic/CroLedger/issues/3) | [JDOO-01–36](requirements/jdoo.md), j.d.o.o. and d.o.o. | The existing j.d.o.o. demo covers part of the target scenarios. Keep full company acceptance and d.o.o. support open. |
| [E3 Accounting](https://github.com/mmihokovic/CroLedger/issues/4) | Partners, documents, [O05](requirements/o05-zavrsetak.md), expenses, assets, payroll | Test each supported posting path and historical migration separately. |
| [E4 Tax](https://github.com/mmihokovic/CroLedger/issues/5) | [Tax](requirements/tax.md), [compliance](compliance/requirements.md), VAT, fiscalisation, JOPPD, annual returns | Keep authority access, signed exchange and verification with real data separate. |
| [E5 Integrations](https://github.com/mmihokovic/CroLedger/issues/6) | [CL-MCP, AI, DOC, GDRIVE, GMAIL, INT and MS](requirements/integrations.md) | Distinguish the existing local preview from production authorisation. |
| [E6 Platform](https://github.com/mmihokovic/CroLedger/issues/7) | [Cloud, tenancy, identity, billing, operations](requirements/cloud.md), [DEV](https://github.com/mmihokovic/CroLedger/issues/9) | Community remains usable independently. Verify backup, upgrade and restore before release. |

## Operating rules

- An epic owns feature issues. Use the original requirement code in the title. Keep smaller acceptance tasks as checkboxes. Split independent deliverables into sub-issues. Use links for dependencies across epics.
- Use one area label, applicable profile labels and separate VAT labels. Missing VAT labels mean the issue is not scoped to a particular VAT status. A profile label indicates applicability, not release readiness.
- Record priority and estimated size. Use Backlog, Ready, In Progress, Testing, Review, Blocked and Done on the [board](https://github.com/users/mmihokovic/projects/1/views/2). Update labels with the board when work moves. Mark external checks with waiting:owner. Keep business evidence private.
- Before development, confirm acceptance cases and the affected books. Start from updated main. Use feature/8-clif-conversion, fix/NUMBER-topic, docs/NUMBER-topic or chore/NUMBER-topic. A stacked PR names its base, and must be retargeted to main after the dependency lands.
- Keep main releasable. Require a PR, green CroLedger checks, CodeQL policy compliance and a separate [financial logic review](financial-review.md) on the current head. Review the diff, the evidence and any data migration before merging. Squash ordinary changes, then update the board and remove the merged topic branch. Preserve history for the initial baseline.
- Include Closes #NUMBER only for a complete deliverable. Otherwise use Refs #NUMBER. Keep incomplete external work tracked separately. Recheck status after each merge.
- After [O05.9](https://github.com/mmihokovic/CroLedger/issues/34), continue with [O05.10](https://github.com/mmihokovic/CroLedger/issues/35) in the [completion plan](requirements/o05-zavrsetak.md).
