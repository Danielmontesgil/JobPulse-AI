# JobPulse-AI

A cloud-native **.NET 9** backend and applied-AI service that ingests software engineering job postings from public APIs (starting with the German tech market via Arbeitnow), deduplicates and persists them in **PostgreSQL**, and classifies/ranks roles using a structured **LLM pipeline** (Google Gemini).

## Tech Stack & Architecture
- **Backend:** C# / ASP.NET Core Minimal API (`.NET 9`)
- **Database:** PostgreSQL 16 (via Docker Compose) + Entity Framework Core (`Npgsql`, code-first migrations, composite `UNIQUE` index on `(Source, ExternalId)`, native `text[]` columns)
- **Background Pipeline:** `BackgroundService` + `PeriodicTimer` + `IServiceScopeFactory` + typed `HttpClient` (`IHttpClientFactory`) running periodic ingestion, regex pre-filtering, and batch AI classification
- **Applied AI Pipeline:** `IJobFilter` (`RegexTechJobFilter` with word-boundary lookarounds and 200ms ReDoS timeout to skip non-tech roles at 0 tokens) + `IJobClassifier` (`GeminiJobClassifier` with `responseMimeType: "application/json"`, header-based auth via `dotnet user-secrets`, score clamping, DB-backed idempotency, and `Microsoft.Extensions.Http.Resilience` retries/timeouts/circuit breaker)
- **Testing & CI/CD:** xUnit unit tests (offline `FakeHttpMessageHandler`, parameterized `[Theory]` regex tests, and EF Core `InMemory` batch service tests), multi-stage non-root `Dockerfile`, and GitHub Actions CI (`build`, `test`, `docker build`)

## API Endpoints

| Method | Route | Description |
| --- | --- | --- |
| `GET` | `/health` | Verifies PostgreSQL connectivity (`200 healthy` / `503 unhealthy`) |
| `GET` | `/api/info` | Service metadata and active environment |
| `POST` | `/api/jobs/ingest` | Triggers deduplicated ingestion from Arbeitnow |
| `GET` | `/api/jobs` | Lists stored jobs with optional filters (`?limit=20&englishOnly=true&minScore=70`) |
| `POST` | `/api/jobs/{id}/classify` | Classifies a single job with Gemini and persists the result (cached in DB unless `?force=true`) |
| `POST` | `/api/jobs/classify-pending` | Pre-filters pending jobs with regex (0 tokens for non-tech roles) and classifies up to `?maxAiCalls=5` matching roles via Gemini |

## Local Quick Start

### Prerequisites
- [.NET 9 SDK](https://dotnet.microsoft.com/)
- [Docker Desktop](https://www.docker.com/products/docker-desktop/)
- A free [Google AI Studio](https://aistudio.google.com/apikey) API key (for AI classification)

### 1. Start PostgreSQL
```bash
docker compose up -d
```

### 2. Configure Secrets (never committed to Git)
```bash
dotnet user-secrets set "Gemini:ApiKey" "YOUR_GEMINI_API_KEY" --project src/JobPulse.Api
```

### 3. Apply EF Core Migrations & Run
```bash
dotnet ef database update --project src/JobPulse.Api
dotnet run --project src/JobPulse.Api
```
The API listens on `http://localhost:5150` and runs periodic background ingestion, pre-filtering, and batch AI classification automatically.

### 4. Run Unit Tests & Docker Build
```bash
dotnet test JobPulse.sln --configuration Release
docker build -t jobpulse-api:local .
```

## Roadmap
- [x] **Phase 1:** ASP.NET Core 9 API + Arbeitnow Ingestion + Deduplication + PostgreSQL (`docker-compose`) + `BackgroundService`
- [x] **Phase 2:** `IJobClassifier` + Structured Gemini JSON Pipeline + Persisted Classifications & Filters + xUnit Tests
- [x] **Phase 3:** Multi-stage non-root `Dockerfile` + DB-backed `/health` + HTTP Resilience + GitHub Actions CI
- [x] **Phase 4:** AWS Deployment (Amazon ECR + Amazon RDS PostgreSQL + Amazon ECS Fargate Express Mode in `eu-central-1`)
- [x] **Phase 5:** Automated Regex Tech Pre-filter + Batch AI Classification Pipeline + EF Core InMemory Unit Tests
- [ ] **Future Extensions:** Terraform IaC, `pgvector` semantic CV matching, daily digest notifications
