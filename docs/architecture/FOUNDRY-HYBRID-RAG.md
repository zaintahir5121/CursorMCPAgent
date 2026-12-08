# AGONEAdvisor — Foundry, OpenAI, Hybrid RAG, MCP

This is the extension architecture for a customer advisory agent that can grow into an agentic assistant.

## Runtime path

```
Customer or MCP client
        │
        ▼
AGONEAdvisor (.NET 8 on IIS)
        │
        ├─ Domain router + session lock (Planview | Salesforce)
        ├─ Retrieval
        │     1. Azure AI Search hybrid (keyword + vector) when configured
        │     2. Local hybrid RAG fallback (always available)
        ├─ Generation
        │     1. Azure OpenAI / Foundry deployment, grounded on retrieved chunks
        │     2. Deterministic card if the model is off or the JSON is not trusted
        └─ Channel
              customer  → advice + sales handoff, no write tools
              internal  → same advice + registered agent tools
```

## What to turn on

| Capability | Config | Effect |
|------------|--------|--------|
| Local hybrid RAG | default | Works on IIS with no cloud keys |
| Azure OpenAI embeddings | `AzureOpenAI:Enabled` + embedding deployment | Vector scores in local RAG and AI Search |
| Foundry chat | same section + `ChatDeployment` | Grounded JSON recommendation |
| Azure AI Search | `AzureAiSearch:Enabled` + endpoint, key, index | One index for Planview + Salesforce with `domain` filter; `POST /api/admin/kb/sync-search` |
| Agentic reads | `Agentic:Enabled=true` | Internal channel lists Planview/Salesforce read tools |
| Agentic writes | `Agentic:AllowWriteTools=true` and channel `internal` | Draft opportunity / quote packet only |

Customer channel never runs write tools.

## MCP (same app)

Endpoint: `/mcp`

| Tool | Use |
|------|-----|
| `agone_advise` | Recommendation. Pass `channel=customer` or `internal` |
| `agone_rag_search` | Hybrid retrieval |
| `agone_list_products` | Catalog |
| `agone_kb_stats` | Index stats |
| `agone_sync_ai_search` | Push KB into Azure AI Search |

## Extension points

- `IRagRetriever` — swap or add a retriever
- `IGroundedComposer` — Foundry / OpenAI generation
- `IAgentRuntime` — register Planview and Salesforce API tools
- `IKnowledgeStore` — keep editing the KB from `/admin`

Write tools are stubs until product API credentials are added. They do not call Planview or Salesforce yet.
