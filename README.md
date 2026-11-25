# JobPulse-AI

A cloud-native **.NET** backend and applied-AI platform that ingests software engineering job postings from public APIs, deduplicates and stores them in **PostgreSQL**, and enriches/ranks opportunities using a structured **LLM evaluation pipeline**.

## Architecture (Work in Progress)
- **Backend:** C# / ASP.NET Core (.NET 8+)
- **Database:** PostgreSQL + Entity Framework Core
- **AI Pipeline:** Structured JSON extraction & skill-gap analysis via LLM APIs + automated evals
- **Infrastructure:** Docker, GitHub Actions CI/CD, AWS

## Roadmap
- [ ] **Phase 1:** ASP.NET Core API + Public Job Feed Ingestion + PostgreSQL (`docker-compose`)
- [ ] **Phase 2:** Structured LLM Classification Pipeline + xUnit Tests & Evals
- [ ] **Phase 3:** Multi-stage `Dockerfile` + Health Checks + GitHub Actions CI/CD
- [ ] **Phase 4:** AWS Deployment (+ optional Terraform / `pgvector` / Daily Digest)
