# ADR 0003 — ChatGPT access and document integrations

Proposed for feasibility testing on 6 December 2026. Start with a read-only MCP adapter to CroLedger, then add draft and review operations and a shared Document Inbox. Evaluate ChatGPT receipt of guided file selections before adding independent Google OAuth connectors. Keep in-app AI optional and separately authorised. [Integration requirements](../requirements/integrations.md) · [Roadmap](../roadmap.md#chatgpt-and-document-integrations)

## Current application boundaries

- The Community API uses installation-scoped cookie authentication, administrator setup and bookkeeper access. Cloud tenant membership and a server-resolved business scope are planned. An MCP endpoint requires OAuth and per-operation authorisation in addition to the existing session and deployment design. [API startup](../../src/CroLedger.Api/Program.cs) · [Session endpoints](../../src/CroLedger.Api/SessionEndpoints.cs) · [Cloud tenancy ADR](0002-cloud-tenancy.md)
- Reuse ordinary draft and issued PDF services, annual receipt summaries, company balances, journal, deterministic bank CSV matching and VAT workpapers. The UBL flow validates supported supplier documents and archives the XML and digest. Company documents and issued PDFs already have scoped business records. These workflows are inputs to the integration. A common Inbox, extraction and review queue, delegated OAuth grants and MCP tools are planned. [Business endpoints](../../src/CroLedger.Api/BusinessEndpoints.cs) · [Company endpoints](../../src/CroLedger.Api/CompanyEndpoints.cs) · [Fiscal endpoints](../../src/CroLedger.Api/FiscalEndpoints.cs)

## Data flow

```mermaid
flowchart LR
    Chat["ChatGPT with CroLedger connection"] --> MCP["Scoped MCP tools"]
    MCP --> Auth["CroLedger principal and tenant check"]
    Web["Authenticated CroLedger web app"] --> Auth
    Auth --> Domain["Existing reads, drafts and reports"]
    Auth --> Inbox["Tenant Document Inbox"]
    Auth --> Selected["Verified selected-file reference"]
    Selected --> Inbox
    Auth --> Connector["Authorised connector operation"]
    Google["Separate approved Drive or Gmail grant"] --> Connector
    Connector --> Inbox
    Inbox --> Extract["Deterministic parser or consented OCR/AI"]
    Extract --> Draft["Facts and review proposals"]
    Draft --> Review["Authenticated review and exact-action approval"]
    Domain --> Review
    Review --> Writes["Authorised CroLedger service or destination"]
```

## Authentication and provider decisions

| Boundary | Ownership and behaviour |
| --- | --- |
| ChatGPT to CroLedger | The taxpayer or Cloud operator controls the endpoint and its compatible identity provider. Use the MCP OAuth resource metadata and authorisation-server discovery, binding tokens to the intended resource. Verify current membership, role, action and tenant per call. Keep browser cookies and antiforgery on their existing web path. OAuth grants confer neither platform operations access nor access to Google or AI provider credentials. |
| Provider AI in CroLedger | The user grants documented plan usage separately when eligible and the app is supported. Consider the OpenAI API with approved administrator-owned credentials and explicit billing. Include local OCR and manual review paths. Use actual provider retention/processing controls and constrain inputs by purpose and tenant. |
| Drive and Gmail from ChatGPT | The user authorises ChatGPT's individual app connections. CroLedger can accept a supported, selected file reference and validated bytes in the authorised request. Confirm source metadata, host behaviour and terms with synthetic data. The grant remains with the ChatGPT host. |
| Direct Drive and Gmail | CroLedger uses independent, incremental grants, each linked to the authorising principal, provider account, tenant and purpose. Prefer Picker and `drive.file` for explicitly selected input/output items. Keep refresh credentials in protected server-side storage. Supply a short-lived access token to the official Picker client only where required. Gmail read and native draft capabilities require scope and policy verification. Prefer CroLedger-local draft and download handoff until native writes are approved. |

Use the maintained MCP C# SDK in the .NET stack and keep the application services as the common accounting entry point. Verify a compatible OAuth provider, advertised protocol revision and host interoperability before public release. In Cloud, use operator-controlled stable HTTPS. Community can use its own authorised endpoint or a supported secure private tunnel after the relevant integration checks. Keep private test endpoints and production publisher configuration isolated. [MCP C# SDK](https://github.com/modelcontextprotocol/csharp-sdk) · [OpenAI OAuth requirements](https://developers.openai.com/plugins/build/auth)

## Local read-only preview

The Community preview uses the official MCP C# SDK 2.4.1 and ASP.NET Core JWT bearer validation. Enable it explicitly on a synthetic `Demo` or `CompanyDemo` instance. It accepts loopback connections at the configured MCP resource. Tool contract version 0.1.0 exposes `list_my_businesses`, `get_turnover` and `get_open_invoice_totals`. Results carry a demo marker. Turnover shows recorded receipts in EUR and the operator's recorded threshold, when present. The difference is the recorded threshold minus recorded turnover. Company open balances come from the ledger's open items. [SDK release](https://github.com/modelcontextprotocol/csharp-sdk/releases/tag/v2.4.1)

Use an HTTPS test issuer that advertises signing keys through OpenID Connect discovery. Issue signed OAuth access tokens of type `at+jwt` with the exact resource URI as their audience, the `croledger.read` scope and the authorising person's subject. Complete the ordinary setup for the selected demo. The operator maps the issuer subject to the local administrator or a bookkeeper's immutable user ID. The server checks active access on each request. Configure a different business ID and resource for each developer installation.

```json
{
  "CroLedger": {
    "Mcp": {
      "Enabled": true,
      "Resource": "http://127.0.0.1:8188/mcp",
      "Authority": "https://issuer.example.invalid",
      "BusinessId": "c1aa63ac-6c77-4349-a226-17ef96790cc8",
      "Users": [{ "Subject": "example-owner-subject", "UserId": "admin" }]
    }
  }
}
```

Replace the example issuer, subject and ID with test values and bind the app to the same loopback authority as the resource. Use an authorised MCP client pointed to `/mcp`. The client can discover the issuer and scope at `/.well-known/oauth-protected-resource/mcp`. Disable the preview or remove the grant and restart to remove configured access. Revoking a bookkeeper in CroLedger takes effect on the next request.

The [local integration test](../../tests/CroLedger.IntegrationTests/ReadOnlyMcpTests.cs) uses a synthetic signing key and two isolated PostgreSQL databases. It exercises token validation, the protected resource metadata and tool results with an MCP client. Live OAuth authorisation and ChatGPT connectivity, shared Cloud tenant selection and public review are separate acceptance steps. [MCP authorisation specification](https://modelcontextprotocol.io/specification/2026-07-28/basic/authorization)

## Evidence and approval

Validate provider file references within the selected operation. Limit retrieval to the supported authenticated file flow, approved destinations, short lifetimes, download limits and conservative redirect handling. If references cannot be verified, offer a CroLedger upload. The Inbox retains authorised bytes and immutable provenance separately from extracted facts, AI proposals and accounting classifications. A native Workspace export records its source and exported representation. Apply tenant-local deduplication and authorised retry before persisting a second record. Re-run existing validation on reviewed inputs at commit time.

The initial adapter returns bounded reads, proposals and authorised drafts. For issue, posting, reconciliations, correction, export to a third party, mail or fiscal work, move to authenticated CroLedger review. Generate a short-lived approval for the real actor, tenant, exact operation, current version or digest, and destination. Claim approval once and record the result or a reconciliable uncertain outcome. Treat application-level confirmation as mandatory even if the ChatGPT host presents its own prompt. Preserve original bytes and historical audit evidence when a document is corrected. Use ordinary channels for requesting rights, disclosure or deletion of integration data; revoke credentials and stop jobs without conflating revocation with statutory evidence retention.

## Feasibility limits and public review

- **ChatGPT.** Verify read and draft tools on the actual plan, host, region and workspace. Keep the first published surface to data permitted by current plugin policy. Use opaque CroLedger IDs, minimal projections and authenticated review links. Government identifiers such as OIB, restricted payloads and private financial files containing them belong in CroLedger's own upload and review surface. The public plugin collects permitted data only. Keep subscription sales and checkout in CroLedger's web service. [Plugin guidelines](https://developers.openai.com/plugins/plugin-guidelines) · [Remote MCP review](https://developers.openai.com/plugins/deploy/app-review)
- **Original-file handoff.** A search result or extracted text supports a proposal awaiting evidence. The review status shows which authorised original bytes CroLedger actually has. Demonstrate a Drive image and a Gmail PDF attachment in a supported host, including the missing-byte case and duplicate across the two sources. Use approved direct connectors or manual upload for workflows the host cannot transfer. [File parameters](https://developers.openai.com/plugins/reference) · [Google app data handling in ChatGPT](https://help.openai.com/en/articles/10408842-google-app-data-controls-faq)
- **Google and AI terms.** Confirm the documented use case, scope verification and any security assessment for the actual connector, especially Gmail restricted data. Verify retention of Google-derived document originals as accounting evidence and any external AI transfer with provider terms and user consent. Keep a manual upload route for material whose retention or external processing cannot be approved. The operator owns Cloud credentials, budget limits and subprocessors. Require equivalent configuration and appropriate ownership in Community. [Integration source register](../compliance/sources.md#chatgpt-and-google-integrations)

Acceptance requires tenant isolation on every tool and provider grant, deterministic equality with the existing accounting outputs, safe handling of stale approvals and duplicate jobs, and a working manual Inbox. Test data, review accounts and outbound actions remain synthetic until the relevant release gates are satisfied.
