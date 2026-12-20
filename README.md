# JobPulse-AI

A self-hosted and cloud-ready **.NET 9** backend and applied-AI service that ingests software engineering job postings from multiple public APIs, deduplicates and persists them in **PostgreSQL**, filters and ranks them against a **dynamic candidate profile extracted from a CV (PDF or text)** using a **two-stage pre-filter + LLM pipeline** (Google Gemini), and sends **Discord Webhook alerts** for high-matching roles.

Built both as a daily personal job radar for the English-speaking tech market in Germany/EU and as a hands-on backend engineering project running 24/7 on a Raspberry Pi 5 (ARM64) and AWS.

## Architecture Overview

```mermaid
flowchart LR
    Sources["Job Sources (Arbeitnow, Remotive, Himalayas, Jobicy)"] --> Ingest["JobIngestionService (SQL Dedup)"]
    CV["CV Upload (PDF in RAM / JSON)"] --> Profile["CandidateProfileService (PdfPig + SHA-256 Cache)"]
    Ingest --> PG[("PostgreSQL 16 (EF Core + Indexes + Restrict FK)")]
    Profile --> PG
    PG --> Filter["RegexTechJobFilter (Zero-Token Pre-Filter)"]
    Filter --> Gemini["GeminiJobClassifier (Structured JSON + Resilience)"]
    Gemini --> PG
    PG --> Discord["DiscordJobNotifier (Webhook Alerts)"]
    PG --> API["ASP.NET Core 9 Minimal API (X-Api-Key + Stats + Applications)"]
```

## Tech Stack & Architecture
- **Backend:** C# / ASP.NET Core Minimal API (`.NET 9`) with `JobSummaryDto` / `SourceStatsDto` projections, `AsNoTracking()` read queries, and thin endpoints delegating business logic to testable services.
- **Multi-Source Ingestion (`IJobSource`):** Pluggable source architecture registered via DI (`IEnumerable<IJobSource>`) with per-source error isolation and SQL-filtered deduplication. Currently includes **Arbeitnow**, **Remotive**, **Himalayas** (dynamic profile-driven search queries), and **Jobicy** (unified remote Europe/dev API) typed `HttpClient` implementations.
- **Dynamic Candidate Profile from CV (`CandidateProfileService`):**
  - Accepts either a **PDF upload** (`multipart/form-data`, extracted strictly in RAM via `PdfPig` with `%PDF-` magic-byte validation, 20-page / 20k-char caps, and a 2 MB `FormOptions.MemoryBufferThreshold` + `RequestSizeLimit` so raw CVs never touch disk or logs) or plain-text JSON.
  - Uses **SHA-256 content-hash deduplication (`CvHash`)** with line-ending normalization (`X-Profile-Cache: hit | miss`, `?force=true` override) so repeated uploads skip Gemini at 0 tokens while preserving manual `PUT /api/profile` tweaks.
  - Feeds both the regex pre-filter and Gemini's `system_instruction` dynamically from PostgreSQL, with a clean fallback to `appsettings.json` defaults when no profile is configured.
- **Database:** PostgreSQL 16 + Entity Framework Core (`Npgsql`, code-first migrations, composite `UNIQUE` index on `(Source, ExternalId)`, partial indexes on `ClassifiedAt IS NULL` and `NotifiedAt IS NULL`, composite index on `(MatchScore, PublishedAt)`, native `text[]` columns, `CandidateProfiles` table, `JobApplications` relational table with `Restrict` Foreign Key to `JobPostings` + `UNIQUE` `JobPostingId` + `Status` index, and persistent state tracking via `ClassifiedAt`, `FilterReason`, `ClassificationFailures`, and `NotifiedAt`).
- **Relational Application Tracking (`JobApplicationService`):** Tracks application lifecycle (`Saved`, `Applied`, `Interview`, `Offer`, `Rejected`) in PostgreSQL with a `DeleteBehavior.Restrict` Foreign Key to `JobPostings`, automatic UTC `AppliedAt` timestamps, and SQL `INNER JOIN` DTO projections verified with PostgreSQL `EXPLAIN ANALYZE` (`Bitmap Index Scan` + `PK_JobPostings` `Index Scan`).
- **Two-Stage AI Pipeline:**
  1. **Zero-token pre-filter (`RegexTechJobFilter`):** Word-boundary lookaround regex with dynamic `Keywords` + `ExcludeKeywords`, thread-safe `volatile` content-fingerprinted regex caching, 200ms ReDoS timeout, and exact `FilterReason` tracking (e.g., `"Excluded by: Werkstudent"` or `"No matching tech keyword"`).
  2. **Structured LLM classification (`GeminiJobClassifier`):** Typed `HttpClient` calling Google Gemini with dynamic `system_instruction` + `<job_posting>` delimiters (prompt-injection isolation), `responseMimeType: "application/json"`, explicit scoring rubric, score clamping, persistent max-retry limit (`ClassificationFailures < 3`), per-item persistence, and `Microsoft.Extensions.Http.Resilience` timeouts/retries/circuit breaker.
- **Observability & Pipeline Stats:** `GET /api/jobs/stats` runs a single SQL `GROUP BY` aggregation returning per-source totals, pending, filtered-out, AI-classified, notified, permanently failed, and best score; `GET /api/jobs?filteredOnly=true` exposes exact `FilterReason` values to audit pre-filter false negatives.
- **Discord Alerts (`IJobNotifier`):** `DiscordJobNotifier` (typed `HttpClient` with strict HTTPS `discord.com/api/webhooks/` validation, 2000-char truncation, and `allowed_mentions` disabled) orchestrated by `JobNotificationService` with configurable `MinMatchScore` and `NotifiedAt` idempotency.
- **Security Hardening:** Fail-closed `ApiKeyEndpointFilter` (`X-Api-Key` header verified with `CryptographicOperations.FixedTimeEquals`) protecting all write and profile endpoints, sanitized `HttpClient`/SQL log levels, hardened `.dockerignore`, `127.0.0.1` dev Postgres binding, non-root Docker `USER app`, and least-privilege GitHub Actions CI (`permissions: contents: read`).
- **Background Worker:** Configurable `BackgroundService` (`WorkerOptions`: `Enabled`, `IntervalMinutes`, `MaxAiCallsPerRun`) using `PeriodicTimer` and `IServiceScopeFactory` to run periodic **Ingest -> Classify -> Notify** cycles.
- **Testing & CI/CD:** Dual test suites in `JobPulse.sln`: fast offline unit tests in `JobPulse.Tests` (`FakeHttpMessageHandler`, parameterized `[Theory]` regex tests, EF Core `InMemory` service tests) and real PostgreSQL 16 integration tests in `JobPulse.IntegrationTests` (`Testcontainers.PostgreSql` + `WebApplicationFactory<Program>` verifying EF Core migrations, `UNIQUE` and `Restrict` FK constraints, `GROUP BY` stats, `INNER JOIN` applications, and `NULLS LAST` score ordering); multi-stage non-root `Dockerfile`, and GitHub Actions CI (`build`, `unit tests`, `PostgreSQL integration tests`, `docker build`).

## API Endpoints

| Method | Route | Auth | Description |
| --- | --- | --- | --- |
| `GET` | `/health` | Public | Verifies PostgreSQL connectivity (`200 healthy` / `503 unhealthy`) |
| `GET` | `/api/info` | Public | Service metadata and active environment |
| `GET` | `/api/jobs` | Public | Lists lightweight `JobSummaryDto` projections (`?limit=20&englishOnly=true&minScore=60&filteredOnly=true`) |
| `GET` | `/api/jobs/stats` | Public | Per-source pipeline aggregation (`total`, `pending`, `filteredOut`, `classifiedByAi`, `notified`, `failedPermanently`, `bestScore`) |
| `POST` | `/api/jobs/ingest` | `X-Api-Key` | Triggers deduplicated ingestion across all registered `IJobSource` providers |
| `POST` | `/api/jobs/{id}/classify` | `X-Api-Key` | Classifies a single job with Gemini using the active profile (cached in DB unless `?force=true`) |
| `POST` | `/api/jobs/classify-pending` | `X-Api-Key` | Pre-filters pending jobs with regex and classifies up to `?maxAiCalls=5` matching roles via Gemini |
| `GET` | `/api/profile` | `X-Api-Key` | Returns the active `CandidateProfile` stored in PostgreSQL |
| `PUT` | `/api/profile` | `X-Api-Key` | Manually creates or updates the active `CandidateProfile` (preserves `CvHash`) |
| `POST` | `/api/profile/from-cv` | `X-Api-Key` | Extracts and saves a `CandidateProfile` from a PDF upload (`multipart/form-data`, `file`, <= 2 MB) or JSON (`{ "cvText": "..." }`); returns `X-Profile-Cache: hit \| miss` (`?force=true` to bypass SHA-256 cache) |
| `PUT` | `/api/jobs/{id}/application` | `X-Api-Key` | Creates or updates a `JobApplication` (`Saved`, `Applied`, `Interview`, `Offer`, `Rejected`) with notes and UTC `AppliedAt` |
| `GET` | `/api/applications` | `X-Api-Key` | Lists tracked applications joined (`INNER JOIN`) with `JobPostings` metadata (`?status=Applied&limit=100`) |

## Local Development Quick Start

### Prerequisites
- [.NET 9 SDK](https://dotnet.microsoft.com/)
- [Docker Desktop](https://www.docker.com/products/docker-desktop/)
- A free [Google AI Studio](https://aistudio.google.com/apikey) API key (for AI classification & CV extraction)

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
The API listens on `http://localhost:5150`. In `Development`, the background worker is disabled by default (`Worker:Enabled = false` in `appsettings.Development.json`) so you can trigger endpoints manually (passing `-H "X-Api-Key: YOUR_LOCAL_ADMIN_KEY"` on protected routes).

### 4. Bootstrap Your Dynamic Profile from a PDF CV
```bash
curl -i -X POST "http://localhost:5150/api/profile/from-cv" \
  -H "X-Api-Key: YOUR_LOCAL_ADMIN_KEY" \
  -F "file=@/path/to/your-cv.pdf"
```
Uploading the same CV again returns `X-Profile-Cache: hit` in milliseconds with 0 Gemini tokens spent. You can fine-tune extracted keywords or seniority anytime via `PUT /api/profile`.

### 5. Run Tests & Docker Build
```bash
# Fast offline unit tests (no Docker required)
dotnet test tests/JobPulse.Tests/JobPulse.Tests.csproj --configuration Release

# Real PostgreSQL 16 integration tests (requires Docker running)
dotnet test tests/JobPulse.IntegrationTests/JobPulse.IntegrationTests.csproj --configuration Release

# Production container build
docker build -t jobpulse-api:local .
```

## Self-Hosted 24/7 Deployment (Raspberry Pi / Linux Docker)

The repository includes `docker-compose.pi.yml` and `.env.example` for 24/7 self-hosting (tested natively on Raspberry Pi 5 / ARM64):
- PostgreSQL runs on Docker's internal network only (port `5432` is not exposed) with a `pg_isready` healthcheck.
- The API waits for `service_healthy`, automatically applies EF Core migrations on startup (`ApplyMigrationsOnStartup=true`), and runs the background worker every 2 hours by default.
- Leaving `ADMIN_API_KEY` empty in `.env` keeps all protected endpoints fail-closed (`401 Unauthorized`) while the background worker runs normally.

```bash
cp .env.example .env
# Edit .env with your PostgreSQL password, Gemini API key, Discord webhook URL, and ADMIN_API_KEY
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
- [x] **Phase 8:** Observability & Filter Transparency (`FilterReason`, `GET /api/jobs/stats` SQL `GROUP BY`, `?filteredOnly=true`, expanded unit test coverage)
- [x] **Phase 9:** Dynamic Candidate Profile from CV (`CandidateProfile` in PostgreSQL, in-memory `PdfPig` PDF extraction, SHA-256 `CvHash` deduplication with `X-Profile-Cache`, dynamic regex pre-filter, Gemini prompt, and `HimalayasClient` search queries)
- [x] **Phase 10:** Relational `JobApplication` tracking (`Restrict` Foreign Key + `INNER JOIN` + `EXPLAIN ANALYZE` index verification) and `JobicyClient` as fourth `IJobSource` provider
- [x] **Phase 11:** Real PostgreSQL 16 integration test suite (`Testcontainers.PostgreSql` + `WebApplicationFactory<Program>`) in `JobPulse.IntegrationTests`, split CI workflow, and PostgreSQL `NULLS LAST` score ordering fix
