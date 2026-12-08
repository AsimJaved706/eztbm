# EZTBM Copilot — API Documentation

Every API this system calls, the actual URL, and why it exists. Two categories: the **external** API (Anthropic, called directly over REST — no SDK) and the **internal** API (`EZTBM.Copilot.AiService`'s own endpoints, called only by `EZTBM.Copilot.Web`, never by the browser).

---

## Base URLs

| Environment | Web (public) | AiService (internal only) |
|---|---|---|
| Production | `https://eztbm.diligenttechnologies.co` | `http://localhost:5272` (not internet-exposed — only the Web app on the same host can reach it) |
| Local dev | `http://localhost:5222` | `http://localhost:5272` |

The browser only ever talks to the Web base URL. AiService has no public DNS entry, no port forwarded through Nginx, and every `/api/*` route on it requires the internal `X-Api-Key` header.

---

## 1. External API — Anthropic (Claude)

**`POST https://api.anthropic.com/v1/messages`**

- **Why:** This is the actual AI reasoning step — Claude decides what to answer and which of the 6 approved tools to call. Called directly via raw `HttpClient`, not the Anthropic SDK (the SDK requires a far newer .NET than this app's `.NET Core 2.0` target supports — client-requested change).
- **Auth:** `x-api-key` header (the user's own Anthropic key, stored encrypted in the `AppSettings` DB table, entered via `/Settings`) + `anthropic-version: 2023-06-01` header.
- **Called from:** `src/EZTBM.Copilot.AiService/Llm/AnthropicLlmClient.cs`.
- **Request body:** `model`, `max_tokens`, `system` (the built system prompt), `messages` (conversation history + tool results), `tools` (the 6 tool definitions with JSON schemas, now including `get_budget_summary`), optionally `cache_control` on the last tool def for prompt caching.
- **Response:** `content` (text and/or `tool_use` blocks), `stop_reason`, `usage` (token counts incl. cache read/write).
- **Retry policy:** up to 3 attempts total, backoff 500ms/1500ms, only on HTTP 429 or 5xx. A 401/400 fails immediately (not retried) — confirmed live in production logs as a real `401 invalid x-api-key` response when testing with a placeholder key.

This is the **only** external third-party API this system calls.

---

## 2. Internal API — EZTBM.Copilot.AiService

All routes below are prefixed with the AiService base URL and require the `X-Api-Key` header (checked by `Auth/ApiKeyMiddleware.cs`) except `/health`. Every endpoint also re-derives the caller's real permissions from the database using `requestingUserId` — nothing is trusted from the request itself.

### Chat

**`POST /api/chat`**
- **Why:** The core conversation endpoint — the Web app calls this every time a user sends a message. Runs the full 8-step orchestration (load scope → build prompt → call Claude → run any tool calls → validate the answer → log everything → return).
- **Body:** `{ userId, conversationId?, message }`
- **Response:** `{ conversationId, requestId, answer, aiCalls, inputTokens, cachedTokens, outputTokens, costUsd, durationMs }`

### Conversations

**`GET /api/conversations?userId=`**
- **Why:** Populates the chat sidebar's conversation list for the logged-in user.

**`GET /api/conversations/{id}/messages?userId=`**
- **Why:** Loads a past conversation's message history when a user clicks into it. 403s if the conversation doesn't belong to that user.

### Lookups (used by the Login page)

**`GET /api/companies`**
- **Why:** Populates the Login page's company dropdown. No access control needed — this is public reference data (company names only).

**`GET /api/users?companyId=`**
- **Why:** Populates the cascading user dropdown once a company is picked (this PoC's login is a company+user picker, no password).

### Logs

**`GET /api/logs?requestingUserId=&requestId=&conversationId=&page=&fromDate=&toDate=`**
- **Why:** Backs the `/Log` page — the full step-by-step trail of a request (prompt built, tool called, authorization result, final answer). Non-admins see only their own rows; CIO/TBM Admin see their whole company's.

**`GET /api/logs/export?...`**
- **Why:** Same data, unpaged (capped at 5,000 rows), for the "Export to Excel" button.

**`GET /api/apicalllogs?requestingUserId=&requestId=&conversationId=&page=&fromDate=&toDate=`**
- **Why:** Backs the `/ApiLog` page — the raw network-hop level view (actual payloads sent to/from Claude and between Web/AiService). Added because the client specifically asked to see this data without needing direct database access.

**`GET /api/apicalllogs/export?...`**
- **Why:** Same, unpaged, for its own Excel export.

### Admin — Users

**`GET /api/admin/users?companyId=&requestingUserId=`**
- **Why:** Lists users for the `/Users` admin screen. CIO/TBM Admin only, own company only.

**`GET /api/admin/reference-data?companyId=&requestingUserId=`**
- **Why:** Supplies the cost center/service/business-unit checklists for the user create/edit form.

**`POST /api/admin/users`**
- **Why:** Creates a new user + role + scope assignment, replacing the old one-time-only spreadsheet import as the way to add users.
- **Body:** `{ requestingUserId, companyId, name, roles[], costCenterIds[], serviceIds[], businessUnitIds[] }`

**`PUT /api/admin/users/{id}`**
- **Why:** Edits an existing user's name/role/scope.

**`POST /api/admin/users/{id}/active`**
- **Why:** Activates/deactivates a user (soft delete — a hard delete isn't possible once a user has conversation history, so this is the "remove a user" action). Deactivated users disappear from the Login dropdown immediately.

### Admin — Settings

**`GET /api/admin/settings?requestingUserId=`**
- **Why:** Reads the current Anthropic API key status (masked, never the real value) and model name for the `/Settings` page. Deliberately **not** company-scoped — there's one shared Anthropic account for this whole deployment, so any CIO/TBM Admin from any company can view/update it.

**`PUT /api/admin/settings`**
- **Why:** Sets or updates the Anthropic API key (encrypted at rest via ASP.NET Core Data Protection) and/or the model name, live, without a redeploy.
- **Body:** `{ requestingUserId, apiKey?, model? }` — omitting a field leaves it unchanged.

### Admin — Usage

**`GET /api/admin/usage?companyId=&requestingUserId=&days=&fromDate=&toDate=`**
- **Why:** Backs the `/Usage` dashboard — AI calls, tokens, and cost for a company, totals + by-user + by-day. Company-scoped (unlike Settings) — an admin only sees their own company's spend.

### Health

**`GET /health`**
- **Why:** Lets monitoring/load-balancer checks confirm the service is up without needing an API key. Exempt from both the API-key check and the rate limiter.

---

## Why no other external APIs

The brief's scope deliberately excludes anything beyond Claude + the client's own SQL Server data — no third-party finance/ERP integrations, no vendor lookups against external services, no payment or identity providers. Vendor/account/cost-center data all comes from the one-time spreadsheet import into this system's own database.
