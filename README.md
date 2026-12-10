# JobPulse-AI

A self-hosted and cloud-ready **.NET 9** backend and applied-AI service that ingests software engineering job postings from multiple public APIs, deduplicates and persists them in **PostgreSQL**, filters and ranks them using a **two-stage pre-filter + LLM pipeline** (Google Gemini), and sends **Discord Webhook alerts** for high-matching roles.

Built both as a daily personal job radar for the English-speaking tech market in Germany/EU and as a hands-on backend engineering project running 24/7 on a Raspberry Pi 5 (ARM64) and AWS.

## Tech Stack & Architecture
- **Backend:** C# / ASP.NET Core Minimal API (`.NET 9`) with `JobSummaryDto` projections and `AsNoTracking()` read queries.
- **Multi-Source Ingestion (`IJobSource`):** Pluggable source architecture registered via DI (`IEnumerable<IJobSource>`) with per-source error isolation and SQL-filtered deduplication. Currently includes **Arbeitnow**, **Remotive**, and **Himalayas** (targeted Germany remote queries for `C#`, `.NET`, `Unity`) typed `HttpClient` implementations.
- **Database:** PostgreSQL 16 + Entity Framework Core (`Npgsql`, code-first migrations, composite `UNIQUE` index on `(Source, ExternalId)`, partial indexes on `ClassifiedAt IS NULL` and `NotifiedAt IS NULL`, composite index on `(MatchScore, PublishedAt)`, native `text[]` columns, and persistent state tracking via `ClassifiedAt`, `ClassificationFailures`, and `NotifiedAt`).
- **Two-Stage AI Pipeline:**
  1. **Zero-token pre-filter (`RegexTechJobFilter`):** Word-boundary lookaround regex with `Keywords` + `ExcludeKeywords` (filtering out German-only/unrelated postings at 0 LLM tokens, cutting ~90–95% of noise) and 200ms ReDoS timeout.
  2. **Structured LLM classification (`GeminiJobClassifier`):** Typed `HttpClient` calling Google Gemini with `system_instruction` + `<job_posting>` delimiters (prompt-injection isolation), `responseMimeType: "application/json"`, explicit scoring rubric, score clamping, persistent max-retry limit (`ClassificationFailures < 3`), per-item persistence, and `Microsoft.Extensions.Http.Resilience` timeouts/retries/circuit breaker.
- **Discord Alerts (`IJobNotifier`):** `DiscordJobNotifier` (typed `HttpClient` with strict HTTPS `discord.com/api/webhooks/` validation, 2000-char truncation, and `allowed_mentions` disabled) orchestrated by `JobNotificationService` with configurable `MinMatchScore` and `NotifiedAt` idempotency.
- **Security Hardening:** Fail-closed `ApiKeyEndpointFilter` (`X-Api-Key` header verified with `CryptographicOperations.FixedTimeEquals`) protecting all `POST` write endpoints, sanitized `HttpClient`/SQL log levels, hardened `.dockerignore`, `127.0.0.1` dev Postgres binding, non-root Docker `USER app`, and least-privilege GitHub Actions CI (`permissions: contents: read`).
- **Background Worker:** Configurable `BackgroundService` (`WorkerOptions`: `Enabled`, `IntervalMinutes`, `MaxAiCallsPerRun`) using `PeriodicTimer` and `IServiceScopeFactory` to run periodic **Ingest -> Classify -> Notify** cycles.
- **Testing & CI/CD:** 25 offline xUnit unit tests (`FakeHttpMessageHandler`, parameterized `[Theory]` regex tests, EF Core `InMemory` service tests), multi-stage non-root `Dockerfile`, and GitHub Actions CI (`build`, `test`, `docker build`).

## API Endpoints

| Method | Route | Auth | Description |
| --- | --- | --- | --- |
| `GET` | `/health` | Public | Verifies PostgreSQL connectivity (`200 healthy` / `503 unhealthy`) |
| `GET` | `/api/info` | Public | Service metadata and active environment |
| `GET` | `/api/jobs` | Public | Lists lightweight `JobSummaryDto` projections with optional filters (`?limit=20&englishOnly=true&minScore=60`) |
| `POST` | `/api/jobs/ingest` | `X-Api-Key` | Triggers deduplicated ingestion across all registered `IJobSource` providers |
| `POST` | `/api/jobs/{id}/classify` | `X-Api-Key` | Classifies a single job with Gemini and persists the result (cached in DB unless `?force=true`) |
| `POST` | `/api/jobs/classify-pending` | `X-Api-Key` | Pre-filters pending jobs with regex and classifies up to `?maxAiCalls=5` matching roles via Gemini |

## Local Development Quick Start

### Prerequisites
- [.NET 9 SDK](https://dotnet.microsoft.com/)
- [Docker Desktop](https://www.docker.com/products/docker-desktop/)
- A free [Google AI Studio](https://aistudio.google.com/apikey) API key (for AI classification)

### 1. Start PostgreSQL
```bash
docker compose up -d
```
PostgreSQL binds strictly to `127.0.0.1:5432` for local development.

### 2. Configure Secrets (never committed to Git)
```bash
dotnet user-secrets set "Gemini:ApiKey" "YOUR_GEMINI_API_KEY" --project src/JobPulse.Api
dotnet user-secrets set "Notifier:WebhookUrl" "YOUR_DISCORD_WEBHOOK_URL" --project src/JobPulse.Api
dotnet user-secrets set "Security:AdminApiKey" "YOUR_LOCAL_ADMIN_KEY" --project src/JobPulse.Api
```

### 3. Apply EF Core Migrations & Run
```bash
dotnet ef database update --project src/JobPulse.Api
dotnet run --project src/JobPulse.Api
```
The API listens on `http://localhost:5150`. In `Development`, the background worker is disabled by default (`Worker:Enabled = false` in `appsettings.Development.json`) so you can trigger endpoints manually (passing `-H "X-Api-Key: YOUR_LOCAL_ADMIN_KEY"` on `POST` routes).

### 4. Run Unit Tests & Docker Build
```bash
dotnet test JobPulse.sln --configuration Release
docker build -t jobpulse-api:local .
```

## Self-Hosted 24/7 Deployment (Raspberry Pi / Linux Docker)

The repository includes `docker-compose.pi.yml` and `.env.example` for 24/7 self-hosting (tested natively on Raspberry Pi 5 / ARM64):
- PostgreSQL runs on Docker's internal network only (port `5432` is not exposed) with a `pg_isready` healthcheck.
- The API waits for `service_healthy`, automatically applies EF Core migrations on startup (`ApplyMigrationsOnStartup=true`), and runs the background worker every 2 hours by default.
- Leaving `ADMIN_API_KEY` empty in `.env` keeps all `POST` endpoints fail-closed (`401 Unauthorized`) while the background worker runs normally.

```bash
cp .env.example .env
# Edit .env with your PostgreSQL password, Gemini API key, Discord webhook URL, and optional ADMIN_API_KEY
chmod 600 .env
docker compose -f docker-compose.pi.yml up -d --build
```

## Roadmap
- [x] **Phase 1:** ASP.NET Core 9 API + Arbeitnow Ingestion + Deduplication + PostgreSQL (`docker-compose`) + `BackgroundService`
- [x] **Phase 2:** `IJobClassifier` + Structured Gemini JSON Pipeline + Persisted Classifications & Filters + xUnit Tests
- [x] **Phase 3:** Multi-stage non-root `Dockerfile` + DB-backed `/health` + HTTP Resilience + GitHub Actions CI
- [x] **Phase 4:** AWS Deployment (Amazon ECR + Amazon RDS PostgreSQL + Amazon ECS Fargate in `eu-central-1`)
- [x] **Phase 5:** Regex Tech Pre-filter (`Keywords` + `ExcludeKeywords`) + Batch AI Pipeline + Persistent Retry Limit (`ClassificationFailures`)
- [x] **Phase 6:** Multi-source `IJobSource` Architecture (Arbeitnow + Remotive + Himalayas) + Discord Webhook Alerts (`NotifiedAt`) + 24/7 Raspberry Pi 5 Deployment
- [x] **Phase 7:** Security & DB Hardening (`X-Api-Key` Endpoint Filter, Discord/Prompt-Injection Hardening, PostgreSQL Partial/Composite Indexes, SQL-Filtered Dedup, `JobSummaryDto`)
- [ ] **Future Extensions:** `/api/jobs/stats` summary endpoint, additional unit/integration tests, Terraform IaC
