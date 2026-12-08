# Azure AI Search as the AGONEAdvisor knowledge base

## One index or two?

**Use one Azure AI Search index for Planview and Salesforce.**

| Approach | Recommendation |
|----------|----------------|
| One index + `domain` filter | Preferred. Matches the live app. One sync job, one cost surface, hard isolation at query time. |
| Two indexes | Only if you later need different SKUs, different vector dimensions, or separate lifecycle/billing per product line. |

Every chunk stores `domain = planview | salesforce`. Advisor queries always filter:

```
domain eq 'planview'
```

or

```
domain eq 'salesforce'
```

That is how both knowledge bases live in one index without mixing answers.

## Index name and fields

Default index: `agone-advisor-kb` (`AGONEAdvisor:AzureAiSearch:IndexName`).

| Field | Type | Role |
|-------|------|------|
| `id` | string (key) | Chunk id |
| `productId` | string, filterable | Catalog or document product id |
| `domain` | string, filterable, facetable | `planview` or `salesforce` |
| `title` | searchable | Chunk title |
| `content` | searchable | Chunk text |
| `source` | string | Guide name or URL |
| `contentVector` | Collection(Single) | Embedding for hybrid search |

Vector profile: HNSW. Dimensions must match the embedding deployment (default 3072 for `text-embedding-3-large`).

## How to populate the index

### 1. Put content in the local KB (source of truth)

```
data/knowledge/
  planview/products.json
  planview/discovery-rules.json
  salesforce/products.json
  documents/planview/*.docx|.txt|.md
  documents/salesforce/*.txt|.md
  uploads/*.json   # optional catalog drops
```

Admin UI `/admin` or API:

- `POST /api/admin/kb/import` — catalog JSON
- `POST /api/admin/kb/documents/{domain}` — raw text
- `POST /api/admin/kb/reload` — rebuild local chunks

Header: `X-AGONE-Admin-Key`.

### 2. Turn on Azure OpenAI embeddings (recommended)

In `appsettings` or IIS environment:

```json
"AzureOpenAI": {
  "Enabled": true,
  "Endpoint": "https://<resource>.openai.azure.com/",
  "ApiKey": "<key>",
  "ChatDeployment": "gpt-4o",
  "EmbeddingDeployment": "text-embedding-3-large"
}
```

Without embeddings, keyword search still works. Hybrid keyword + vector is better.

### 3. Turn on Azure AI Search

```json
"AzureAiSearch": {
  "Enabled": true,
  "Endpoint": "https://<search>.search.windows.net",
  "ApiKey": "<admin-key>",
  "IndexName": "agone-advisor-kb",
  "VectorDimensions": 3072
}
```

### 4. Sync local KB → AI Search

```http
POST /api/admin/kb/sync-search
X-AGONE-Admin-Key: <key>
```

Or MCP tool `agone_sync_ai_search`.

What sync does:

1. Creates or updates the index schema.
2. Uploads every local chunk with `domain`, `productId`, text, and vector when available.
3. Returns `{ syncedChunks, configured }`.

After any KB import or guide update: **reload, then sync-search**.

### 5. Verify

```http
GET /api/health
GET /api/rag/search?q=AdaptiveWork&domain=planview&topK=3
GET /api/rag/search?q=Sales%20Cloud&domain=salesforce&topK=3
```

Health shows `retrieval: azure-ai-search+local-fallback` when Search is configured. Local hybrid RAG remains the offline fallback for IIS without cloud keys.

## Ops checklist

1. Edit or upload Planview / Salesforce content under `data/knowledge`.
2. `POST /api/admin/kb/reload`
3. `POST /api/admin/kb/sync-search`
4. Smoke-test one Planview and one Salesforce question with the domain chip locked.
5. Confirm citations and that Planview answers never cite Salesforce products (and the reverse).

## What not to do

- Do not scrape into a second production index “for safety” unless you have a concrete SKU reason. Filtering `domain` is enough.
- Do not invent list prices in the chatbot. Quote ranges belong in Sales / CRM, not in the public KB answer.
- Do not sync without a reload after editing JSON or documents — sync uploads the in-memory chunk set.
