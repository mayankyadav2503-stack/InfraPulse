# InfraPulse traceability

**Baseline reference:** SRS v0.5.2 and Architecture Decision Register v0.5.2. The project owner reports that this
baseline was approved on condition that the backend test-coverage target reads *strictly greater than 60 %*. The SRS
and ADR documents are **not stored in this repository**, so this file cannot confirm that their text carries the
corrected target; the measured backend coverage is 77.5 % lines (section 6), which meets it either way. **A formal
SRS/ADR sign-off record is still pending** (see [docs/acceptance-checklist.md](docs/acceptance-checklist.md)).

> **Status of HCL evidence.** The authoritative HCL record covers **434 concepts across 22 modules**. That concept list
> is not in this repository, so this file does **not** claim per-concept coverage. Section 4 maps the plan's subject
> areas to concrete code and test evidence as the starting point for the concept-level matrix. Every concept still needs
> an explicit status and evidence link, filled in against the official list.

## 1. Milestones → deliverables → evidence

| Milestone | Planned scope | Evidence in repository | Status |
|---|---|---|---|
| **M0** Foundation | Solution structure, environment config, CI skeleton, logging conventions; tool installs need approval | `backend/InfraPulse.slnx`, `Directory.Build.props` / `Directory.Packages.props` (central versions, analyzers), `global.json`; Docker helper scripts (`scripts/dotnet.sh`, `scripts/node.sh`) for machines with Docker; the primary development machine uses host-installed tools (.NET 10 SDK, Node, Chrome, SQL Server 2025 Developer), each installed with per-step approval (EXT-05); Serilog config in `appsettings.json`; `.github/workflows/ci.yml` | Done (formal sign-off pending) |
| **M1** Identity and access | Registration/login, 4 fixed roles, JWT + refresh lifecycle, password change/reset, secure admin bootstrap, isolation tests | `Application/Services/AuthService.cs`, `Infrastructure/Identity/*`, `Api/Program.cs` (stamp validation, rate limit, password-change gate), `DatabaseInitializer.cs` (bootstrap); tests `AuthTests` (7), `SupportTests` (token), smoke `[auth]`, `[role isolation]` | Done |
| **M2** Reporting and evidence | Submission + number generation, category/department/ward, secure upload + limits, metadata/GPS stripping, storage abstraction, starter master-data seed | `ComplaintService`, `PhotoService`, `ComplaintNumberGenerator` (SQL sequence), `SkiaImageProcessor`, `IFileStorage`/`LocalFileStorage`, `DatabaseInitializer` + `seed/master-data.json`; SPA `features/citizen/*`; tests `ImageProcessorTests` (8), `Invalid_uploads_are_rejected` | Done |
| **M3** Verification and assignment | Officer dashboard, verify/reject, priority/department, deadlines and overdue, assign/decline/reassign, pre-assignment status, concurrency | `OfficerService`, `Complaint` aggregate, `ResolutionPolicy`, `rowversion`; SPA `features/officer/*`; tests in `ComplaintLifecycleTests`, `Concurrent_assignment_requests_have_exactly_one_winner` | Done |
| **M4** Field-worker operations | Worker views, accept/decline/start, before/after uploads, work logs, submit, assignment-scoped access and privacy | `WorkerService`; SPA `features/worker/*`; lifecycle unit tests; smoke “worker view contains no citizen identity” | Done |
| **M5** Lifecycle and audit | Completion review, resolution, citizen reopen requests, officer reopening, history, audit events, invalid/duplicate/concurrent transitions | `ReviewCompletion`, `RequestReopen`, `DecideReopenRequest`, `Reopen`; `AuditLog` (34 event types); filtered unique index on pending reopen requests; tests `Full_lifecycle_from_submission_to_resolution_and_reopening`, reopen rule tests | Done |
| **M6** Maps and analytics | Map markers/popups, ward/category/status breakdowns, resolution/overdue/workload analytics, role-specific restrictions, location-precision rules | `InsightsService`; SPA `features/map`, `features/analytics` (Leaflet, Chart.js); smoke `[maps & analytics privacy]` | Done |
| **M7** Administration and Portal | Account/role admin, master data, resolution policies, MVC/Razor portal + audit viewer, printable reports, admin restrictions | `AdminService`; SPA `features/admin/*`; `InfraPulse.Portal` (Operations, Reports, Admin controllers, print CSS); `Administrator_has_no_operational_complaint_access`; `scripts/portal_smoke_test.py` | Done |
| **M8** Testing and hardening | Unit, integration, API acceptance, Jasmine/Karma, authz/privacy/image/token tests, performance/concurrency, accessibility review, **human peer review** | [docs/testing.md](docs/testing.md); unit 56, integration 26, frontend 38, API acceptance 95 (96 on a new database) and Portal acceptance 55, all re-run on the current code on 2026-12-15 (see section 5); backend line coverage 77.5 % | Automated: done. **Peer review and formal accessibility audit: pending (EXT-03)** |
| **M9** Docker, CI/CD and HCL delivery | Dockerfiles, Compose, DB connectivity, CI workflows, AWS reference docs, traceability, submission package | `deploy/*.Dockerfile`, `deploy/nginx.conf`, `deploy/Caddyfile`, `docker-compose.yml`, `docker-compose.http.yml`, `.env.example`; the Compose stack was built, started and verified **on a separate machine with Docker** after the demo-data removal and the latest application changes (reported by the developer; run logs are not stored in this repository). Docker is not installed on the primary development machine. `.github/workflows/ci.yml` passed on `main` at the baseline commit `ad6a4f2` (2026-12-06); on `chore/project-maintenance` it passed at `ee2944e` ([run 49364079669](https://github.com/mayankyadav2503-stack/InfraPulse/actions/runs/49364079669)), including the image build and the Compose smoke test on fresh volumes; [docs/aws-reference.md](docs/aws-reference.md); this file | Docker: **Complete** (verified on another system). CI: **passed on the current branch**. **HCL concept matrix pending.** |

## 2. Completion by level

| Level | Status | Basis |
|---|---|---|
| Application implementation | **Complete** | Every M1–M7 scope in section 1 is delivered and covered by automated tests |
| Engineering verification | **Complete** | All suites re-run on the current code on 2026-12-15 without Docker; Docker verified on a separate machine; GitHub Actions passed on `chore/project-maintenance` ([run 49364079669](https://github.com/mayankyadav2503-stack/InfraPulse/actions/runs/49364079669)), including the Docker image build and the Compose acceptance tests |
| Repository and documentation | **Complete on `chore/project-maintenance`** | Pushed to GitHub; **not merged into `main`**, which still holds the baseline `ad6a4f2` |
| Formal project acceptance | **Not complete** | SRS/ADR sign-off record, human peer review, WCAG 2.2 AA audit, final demonstration and the HCL 434-concept matrix are outstanding ([docs/acceptance-checklist.md](docs/acceptance-checklist.md)) |
| Production / public-use readiness | **Not ready** | Open gaps in [docs/deployment.md §7](docs/deployment.md#7-known-gaps-before-a-public-launch): no outbound email, no privacy notice or consent, `sa` database login, open registration |

## 3. Completion criteria (plan §9)

| Criterion | Evidence | Status |
|---|---|---|
| All four roles operate with SRS permissions | Role/object-level tests; browser walkthrough per role | Met (against the plan; SRS text not in repo) |
| Auth, token lifecycle, RBAC pass tests | `AuthTests`, smoke `[auth]`, frontend interceptor/guard specs | Met |
| Reporting → verification → assignment → field work end to end | `Full_lifecycle…`, smoke workflow | Met |
| Resolution, reopening, audit follow lifecycle | Lifecycle unit tests, smoke `[reopening]`, audit checks | Met |
| Maps and analytics enforce role visibility | Smoke privacy checks; `InsightsService` scoping | Met |
| MVC/Razor Operations Portal functional | `portal_smoke_test.py` 55/55 (served at `/portal`, single sign-on from the web app; officer, field-worker and administrator sections) | Met |
| Administrator complies with BR-37 | `Administrator_has_no_operational_complaint_access`; `TicketTests` (ticket dashboard is de-identified references only); smoke `[administrator (BR-37)]` and `[ticket routing + citizen call]`; portal checks | Met |
| No test or fabricated data in the product | Production seeds only master data (`seed/master-data.json`); integration-test users and complaints live in `backend/tests/InfraPulse.IntegrationTests/TestData/` and are never shipped; acceptance scripts create their own accounts on reserved `.test` domains | Met |
| Automated suites and security checks pass | [docs/testing.md](docs/testing.md); dates and environments in section 6 | Met |
| Dockerized application starts and operates | Compose stack built and run on a separate machine with Docker after the demo-data removal (reported by the developer) | **Met (verified on another system)** |
| CI/CD validated where access permits | GitHub Actions passed on `main` at the baseline `ad6a4f2` (run 47640857648). The workflow also triggers on pushes to `chore/project-maintenance` and passed there at `ee2944e` ([run 49364079669](https://github.com/mayankyadav2503-stack/InfraPulse/actions/runs/49364079669)): backend, frontend and container images with the Compose acceptance tests. No CD (deployment) stage exists by design. | **Met** (CI); no CD by design |
| Formal SRS/ADR sign-off | Approved SRS version not recorded in this repository | **Pending** |
| HCL evidence against 434 concepts | Section 4 is a subject-area map only; the official 434-concept list is not in this repository or on the development machine and is required to build the matrix | **Pending (needs the concept list)** |
| Human peer review | — | **Pending (EXT-03)** |
| Formal accessibility audit (WCAG 2.2 AA) | Accessibility measures listed in [docs/testing.md](docs/testing.md); no audit with assistive technology yet | **Pending** |
| Final demonstration | — | **Pending** |
| Ready for public use with real citizens' data | Open gaps: no outbound email, no privacy notice or consent, `sa` database login, open registration ([docs/deployment.md §7](docs/deployment.md#7-known-gaps-before-a-public-launch)) | **Not met** |

## 4. HCL subject areas → evidence (planning map, not concept-level)

| Subject area (plan §5) | Where to find evidence |
|---|---|
| C# fundamentals and modern .NET | Records, primary constructors, pattern matching (`AppExceptionHandler`), `required`/nullable reference types, source-generated logging (`[LoggerMessage]`), `async`/`CancellationToken` throughout, LINQ projections |
| Git, IDE, build and debugging | Git repository, `.gitignore`, central package management, analyzers at `latest-recommended` with 0 warnings, dockerised SDK |
| SQL and database design | EF Core model + migrations, SQL `SEQUENCE`, `rowversion`, filtered unique index, composite indexes, split queries, transactions via `SaveChanges` |
| ASP.NET Core, REST and backend | Controllers, routing constraints, ProblemDetails, middleware (security headers, password-change gate), options pattern, DI, rate limiting, health checks, MVC/Razor portal with tag helpers |
| Security, authentication and authorization | Identity, JWT, refresh rotation/reuse detection, security stamps, lockout, antiforgery, CSP, upload hardening, object-level authorization, privacy minimisation |
| Testing and logging | xUnit v3 unit + integration, `WebApplicationFactory`, Serilog structured logging, audit trail |
| SOLID and design patterns | Ports and adapters (`IFileStorage`, `IImageProcessor`, `ITokenService`), rich domain aggregate / state machine, DTO projections, strategy-like role scoping, factory (`Complaint.Create`), fluent validator |
| HTML, CSS and JavaScript | Razor views, Bootstrap layout, print stylesheet (`portal.css`), accessible markup |
| TypeScript and Angular | Standalone components, signals/`computed`/`effect`, zoneless change detection, reactive and template forms, functional interceptors and guards, lazy routes, input binding |
| Angular testing and integration | Jasmine/Karma specs with `HttpTestingController`, `TestBed`, router testing |
| Microservices concepts | [docs/microservices-comparison.md](docs/microservices-comparison.md) (the application stays a modular monolith, as planned) |
| Docker and CI/CD | Multi-stage Dockerfiles, Compose with health checks and memory limits, GitHub Actions with a SQL Server service container |
| Cloud concepts | [docs/aws-reference.md](docs/aws-reference.md) (reference only, no deployment) |
| AI-augmented development and Agile | This implementation was produced with an AI coding assistant; human peer review is still required before submission |

## 5. External dependencies (plan §8)

| ID | Item | Status |
|---|---|---|
| EXT-01 | HCL submission date | Not recorded here |
| EXT-02 | GitHub repository | Resolved: `origin` is https://github.com/mayankyadav2503-stack/InfraPulse. `main` holds the baseline `ad6a4f2`; the maintenance work is pushed to `chore/project-maintenance` and is not merged; no pull request is open (as of 2026-12-15). |
| EXT-03 | Human peer reviewer | Pending |
| EXT-04 | Visual Studio Community approval | Not needed for the Docker-only workflow |
| EXT-05 | Per-step tool-installation approval | Followed for every host install on the development machine (.NET SDK, SQL Server, Node, Chrome). Docker is intentionally not installed there (decision of 2026-12-15); Docker verification is done on another system. |
| V-01–V-10 | Technical validations (per the architecture register) | Not marked; validate against the ADR with the evidence above |

## 6. Verification status (as of 2026-12-15)

| Check | Result | Where | Code version |
|---|---|---|---|
| Backend Release build | 0 warnings, 0 errors | Development machine, natively | Current branch |
| Backend unit tests | **56/56** | Development machine | Current branch |
| Backend integration tests (real SQL Server) | **26/26**, 0 skipped | Development machine, local SQL Server 2025 | Current branch |
| Backend coverage (target > 60 %) | **77.5 %** lines, 64.1 % branches (migrations and generated code excluded) | Development machine, throw-away copy with the coverage package | Current branch |
| Frontend production build | Succeeds | Development machine | Current branch |
| Frontend tests (Karma, headless Chrome) | **38/38** | Development machine | Current branch |
| API acceptance (`scripts/smoke_test.py`) | **96/96** on a new database, then **95/95** | Development machine, native Production-mode API, dev-server proxy | Current branch |
| Portal acceptance (`scripts/portal_smoke_test.py`) | **55/55**, twice | Same | Current branch |
| NuGet / npm vulnerability audits; EF model drift | None / 0 / no pending changes | Development machine | Current branch |
| Docker image build and Compose run | **Complete** (reported by the developer; logs not stored in this repository, and adding them would strengthen the evidence) | **A separate machine with Docker**; Docker is intentionally not installed on the development machine | After the demo-data removal and the latest application changes |
| GitHub Actions CI | Passed (backend, frontend, container images) | GitHub runners, run 47640857648 | Baseline `ad6a4f2` on `main` |
| GitHub Actions CI | **Passed**: backend (build, vulnerability check, unit, integration, migrations up to date), frontend (audit, production build, tests), container images (build, Compose smoke test on fresh volumes) | GitHub runners, [run 49364079669](https://github.com/mayankyadav2503-stack/InfraPulse/actions/runs/49364079669) | `ee2944e` on `chore/project-maintenance` |
| Formal acceptance items | **Pending**: SRS/ADR sign-off record, peer review (EXT-03), WCAG 2.2 AA audit, final demonstration, HCL 434-concept matrix | — | — |

Details: [docs/testing.md](docs/testing.md). Public-use gaps: [docs/deployment.md §7](docs/deployment.md#7-known-gaps-before-a-public-launch).
