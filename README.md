# EZTBM Copilot — Setup Guide

> Accurate as of the **.NET Core 2.0** production build.

## Contents

1. [Prerequisites](#1-prerequisites)
2. [Local Development Setup](#2-local-development-setup)
3. [Production Deployment](#3-production-deployment)
4. [Verifying a Deployment Actually Worked](#4-verifying-a-deployment-actually-worked)
5. [The 2 Secrets, Summarized](#5-the-2-secrets-summarized)

---

## 1. Prerequisites

- **.NET Core 2.0 SDK** (`netcoreapp2.0`)
  > **Note:** this SDK is end-of-life and Microsoft has removed it from official download mirrors.
  > If you're setting this up fresh and can't obtain the 2.0 SDK, that's a known constraint —
  > this project was migrated **from .NET 10 to .NET Core 2.0** specifically to match the client's
  > legacy stack requirement, not the other way around.
- **SQL Server** — LocalDB for local dev, or a real SQL Server instance for production (the live
  deployment runs SQL Server in a Docker container).
- **An Anthropic API key** — required for the live chat path to actually call Claude.
- **For production:** a Linux server (the real deployment is Ubuntu 18.04 on AWS EC2), Docker,
  and nginx as a reverse proxy with SSL.

---

## 2. Local Development Setup

### Step 1 — Build everything

```bash
dotnet build eztbm.slnx
```

Builds 4 projects: **Web**, **AiService**, **DataImport**, **AiService.Tests**. Expect 0 errors —
only EOL-framework warnings, since `netcoreapp2.0` is out of support.

### Step 2 — Create the database and run the schema (in order)

```bash
sqlcmd -S "(localdb)\MSSQLLocalDB" -Q "CREATE DATABASE EZTBM_Copilot"
sqlcmd -S "(localdb)\MSSQLLocalDB" -d EZTBM_Copilot -i db\000_run_all.sql
```

This runs all 8 numbered scripts in order:

| Script | Purpose |
|---|---|
| `001_schema_business.sql` | Companies, Users, CostCenters, Accounts, Vendors, ServiceCatalog, BusinessUnits, Actuals, Budget |
| `002_schema_scope_junctions.sql` | UserCostCenterScope, UserServiceScope, UserBusinessUnitScope |
| `003_schema_app.sql` | Conversations, Messages, AiRequestLog |
| `004_users_admin.sql` | `Users.IsActive` (soft-delete flag for the admin screen) |
| `005_app_settings.sql` | AppSettings table (encrypted Anthropic key, model name) |
| `006_api_call_log.sql` | ApiCallLog table (raw HTTP-call-level audit trail) |
| `007_actuals_owner_user.sql` | `Actuals.OwnerUserId` (record-level permission override) |
| `008_budget_owner_user.sql` | `Budget.OwnerUserId` (same override, extended to Budget) |

To wipe and start over: run `db\099_reset.sql` first, then `000_run_all.sql` again.

### Step 3 — Load the sample data (one-time only)

```bash
dotnet run --project src\EZTBM.Copilot.DataImport
```

Reads `db\seed\PoC Data - v2.xlsx` by default; both the file path and connection string can be
overridden with the `--file` / `--connection` flags.

> ⚠️ Safe to re-run against a **fresh** database only — re-running it against a database where the
> admin Users screen has already been used will silently overwrite admin-made changes.

### Step 4 — Configure secrets (never commit these)

**a. Shared inter-service key** (must match on both projects):

```bash
dotnet user-secrets set "AiService:ApiKey" "<any-value>"  --project src\EZTBM.Copilot.AiService
dotnet user-secrets set "AiService:ApiKey" "<same-value>" --project src\EZTBM.Copilot.Web
```

**b. Anthropic API key** (AiService only):

```bash
dotnet user-secrets set ANTHROPIC_API_KEY "sk-ant-..." --project src\EZTBM.Copilot.AiService
```

> Once the app is running, a CIO/TBM Admin can **also** set/rotate this key live through the
> `/Settings` page in the browser — it's stored encrypted in the AppSettings table and takes
> priority over the user-secrets value if both are set.

### Step 5 — Run both apps

Start **AiService first** — Web calls it on every page, including the login dropdowns.

```bash
dotnet run --project src\EZTBM.Copilot.AiService   # http://localhost:5272
dotnet run --project src\EZTBM.Copilot.Web         # http://localhost:5222 / https://localhost:7090
```

Browse to the Web app URL — it opens the Login page.

### Step 6 — Run the tests

```bash
dotnet test eztbm.slnx
```

117/117 passing, all against a real LocalDB fixture (not mocked SQL).

---

## 3. Production Deployment

*The real process used on the live server.*

The live deployment runs both apps as self-contained `linux-x64` Docker containers on a single
Ubuntu 18.04 EC2 instance, with SQL Server also running in its own container, and nginx as the
public-facing reverse proxy with SSL.

### Step 1 — Publish both apps as self-contained linux-x64 builds

```bash
dotnet publish src\EZTBM.Copilot.AiService\EZTBM.Copilot.AiService.csproj -c Release -r linux-x64 --self-contained true
dotnet publish src\EZTBM.Copilot.Web\EZTBM.Copilot.Web.csproj -c Release -r linux-x64 --self-contained true
```

Output lands in each project's `bin\Release\netcoreapp2.0\linux-x64\publish\` folder.

### Step 2 — Transfer the published output to the server

Via scp/rsync over SSH, using the server's current key pair:

```bash
tar -czf aiservice_publish.tar.gz -C <publish folder> .
tar -czf web_publish.tar.gz -C <publish folder> .
scp -i <key.pem> aiservice_publish.tar.gz web_publish.tar.gz ubuntu@<server>:~/
```

### Step 3 — Extract and sync into the live app directories

Exclude the files that must survive a redeploy (`SystemPrompt.txt`, and `appsettings.json` with live config):

```bash
tar -xzf ~/aiservice_publish.tar.gz -C /tmp/aiservice_new
tar -xzf ~/web_publish.tar.gz -C /tmp/web_new
sudo rsync -a --delete --exclude "Config/SystemPrompt.txt" --exclude "appsettings*.json" /tmp/aiservice_new/ /opt/eztbm/aiservice/
sudo rsync -a --delete --exclude "appsettings*.json" /tmp/web_new/ /opt/eztbm/web/
sudo chown -R ubuntu:ubuntu /opt/eztbm/aiservice /opt/eztbm/web
```

### Step 4 — Restore the executable bit (critical, easy to miss)

Files published from a Windows machine lose their `+x` flag when copied to Linux, which makes the
Docker container fail to start with **"permission denied"** on first restart:

```bash
sudo chmod +x /opt/eztbm/aiservice/EZTBM.Copilot.AiService
sudo chmod +x /opt/eztbm/web/EZTBM.Copilot.Web
```

### Step 5 — Restart both systemd-managed services

```bash
sudo systemctl restart eztbm-aiservice eztbm-web
sudo systemctl is-active eztbm-aiservice eztbm-web   # should both print "active"
```

If either shows `activating` repeatedly or fails, check the logs:

```bash
sudo journalctl -u eztbm-aiservice -n 30 --no-pager
sudo journalctl -u eztbm-web -n 30 --no-pager
```

### Step 6 — System-prompt-only changes

If **only** `Config/SystemPrompt.txt` changed, no rebuild/republish is needed — it's read once at
AiService startup, so just copy it and restart:

```bash
scp -i <key.pem> SystemPrompt.txt ubuntu@<server>:/opt/eztbm/aiservice/Config/SystemPrompt.txt
sudo systemctl restart eztbm-aiservice
```

### Step 7 — Persistent data

Survives every redeploy (bind-mounted, not inside the container image):

| Location | Contents |
|---|---|
| `/opt/eztbm/aiservice-keys`, `/opt/eztbm/web-keys` | ASP.NET Core Data Protection key rings |
| SQL Server's own Docker volume | The actual database |

---

## 4. Verifying a Deployment Actually Worked

Don't just trust `systemctl is-active` — confirm the real behavior changed:

1. Hit the real public URL and log in as a real user.
2. Send a message that exercises whatever you just changed.
3. Check `/Log?requestId=<id>` to see the real step-by-step trail for that exact request.
4. If it's a data/logic change, query the database directly to independently confirm the numbers
   match what the app is showing — don't take the app's own output as proof of itself.

---

## 5. The 2 Secrets, Summarized

| Secret | Used by | Purpose |
|---|---|---|
| `AiService:ApiKey` | Web **and** AiService | Proves a request to AiService's `/api/*` endpoints really came from the Web app and not a random caller on the internet. |
| `ANTHROPIC_API_KEY` | AiService | AiService's own key to call Claude. Settable via user-secrets (local dev) **or** live via the `/Settings` admin page (production) — the database value wins if set. |
