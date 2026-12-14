# Testing strategy and evidence

Testing ran continuously from M1 onward. This page records the suites, what they cover and the latest local results.
Commands can run in Docker through the helper scripts (see the README) or with locally installed tools.

## Verification summary

| Check | Where | When | Result |
|---|---|---|---|
| Backend build, unit and integration tests; frontend production build and tests; dependency audits; EF model drift | Primary development machine, natively (no Docker) | 2026-12-15, current `chore/project-maintenance` code | Build 0 warnings / 0 errors; unit **56/56**; integration **26/26** (0 skipped); frontend **38/38**; production build succeeds; no vulnerable NuGet packages; `npm audit` 0 vulnerabilities; no pending model changes |
| API and Portal acceptance scripts | Primary development machine, natively: API and Portal in Production mode on a new, empty database, Angular dev-server proxy as the single address (as on 2026-12-12) | 2026-12-15, current code | Run 1 on the new database: API **96/96** (95 checks plus the bootstrap-gate check), Portal **55/55**. Run 2: API **95/95**, Portal **55/55**. Start-up log: migrations applied, bootstrap administrator created, master data 4/10/8 |
| Backend code coverage (SRS target: strictly greater than 60 %) | Primary development machine, in a throw-away copy of the current commit with `Microsoft.Testing.Extensions.CodeCoverage` added (the package is not part of the repository) | 2026-12-15, current code | Unit + integration merged, excluding EF migrations and compiler-generated files: **77.5 % lines** (1 759 / 2 269), **64.1 % branches**. Including migrations: 88.8 % lines. The Portal assembly is exercised by the Portal acceptance script, not by .NET tests, so it is not in this figure |
| API and Portal acceptance scripts (historical) | Primary development machine, natively | 2026-12-12, after the demo-data removal | API 95/95 and Portal 55/55, three consecutive runs |
| Docker Compose stack (build, start, verification) | **A separate machine with Docker** (Docker is not installed on the primary development machine) | After the demo-data removal and the latest application changes | **Complete**, as reported by the developer. Run logs are not stored in this repository |
| GitHub Actions CI (backend, frontend, container images with acceptance scripts) | GitHub-hosted runners | 2026-12-06, `main` at `ad6a4f2` (the pre-maintenance baseline), run 47640857648 | All three jobs **passed** |
| GitHub Actions CI on the maintenance branch | GitHub-hosted runners | 2026-12-15, `chore/project-maintenance` at `ee2944e`, [run 49364079669](https://github.com/mayankyadav2503-stack/InfraPulse/actions/runs/49364079669) | All three jobs **passed**: backend (build, vulnerable-package check, unit, integration on SQL Server, migrations up to date), frontend (`npm audit`, production build, Karma tests), container images (image build, Compose smoke test with both acceptance scripts on fresh volumes) |

Formatting: the CI workflow does not enforce a code formatter. `dotnet format --verify-no-changes` reports whitespace
line-wrapping findings in two integration-test files, and Prettier was never applied to the frontend (50 files differ
from its default style). Both predate the maintenance work.

## Results of 2026-12-12 (after removing the demo data)

Run natively on a Windows laptop (.NET 10 SDK, Node, Chrome, SQL Server 2025 Developer with Windows sign-in), because
Docker was not installed on that machine. The API and Portal ran with `ASPNETCORE_ENVIRONMENT=Production` against a
newly created, empty database, and the Angular dev-server proxy stood in for nginx (one address for app, `/api` and
`/portal`).

| Suite | Tool | Result |
|---|---|---|
| Backend unit | xUnit v3 (Microsoft Testing Platform) | **56 / 56 passed** |
| Backend integration (real SQL Server, per-run throw-away database, starter seed + test-only data) | xUnit v3 + `WebApplicationFactory` | **26 / 26 passed, 0 skipped** |
| Frontend unit/component | Jasmine + Karma, headless Chrome | **38 / 38 passed** |
| Fresh start-up (Production mode) | API start-up on an empty database | 1 user (bootstrap admin), 0 complaints, 4 departments, 10 wards, 8 categories, 4 policies; Swagger returns 404 |
| API acceptance | `scripts/smoke_test.py` (creates its own accounts) | **95 / 95 checks passed** (the first run also verified that the bootstrap admin is blocked until the password changes) |
| Operations Portal acceptance (through the single-address proxy) | `scripts/portal_smoke_test.py` | **55 / 55 checks passed**, including single sign-on, ticket replay, the field-work flow and account management. Both acceptance scripts were run **three times in a row** against the same database to confirm they can be repeated |
| Backend build | `dotnet build` | 0 warnings, 0 errors (`AnalysisLevel=latest-recommended`) |
| Frontend production build | `ng build --configuration production` | Succeeds |
| Dependency audit | `dotnet list package --vulnerable --include-transitive`, `npm audit --omit=dev` | No known vulnerabilities (after upgrading to .NET packages 10.0.16) |
| EF model drift | `dotnet ef migrations has-pending-model-changes` | No pending changes |

The Docker images and Compose stack were verified afterwards on a separate machine with Docker (see the summary
above). To repeat that check: `docker compose -f docker-compose.yml -f docker-compose.http.yml up -d --build --wait web`,
then both acceptance scripts (see the README, section 12).

The same checks run in GitHub Actions ([.github/workflows/ci.yml](../.github/workflows/ci.yml)) on pull requests and
on pushes to `main` and `chore/project-maintenance`.

## How backend coverage was measured

```bash
# in a throw-away copy: add Microsoft.Testing.Extensions.CodeCoverage to both test projects, then
dotnet test --project tests/InfraPulse.UnitTests -c Release --coverage --coverage-output-format cobertura --coverage-output unit.cobertura.xml
dotnet test --project tests/InfraPulse.IntegrationTests -c Release --coverage --coverage-output-format cobertura --coverage-output integration.cobertura.xml
# merge both reports per line (maximum hits) and report line and branch rates
```

The package is not added to the repository, so CI does not measure or gate coverage. Adding it (and a CI gate that
fails when line coverage is 60 % or less) is a one-line change per test project, left for the project owner to approve.

## Coverage by test category (plan §6)

| Category | Evidence |
|---|---|
| **Unit**: business rules, lifecycle, validation | `ComplaintLifecycleTests` (23): every transition, duplicate actions, decline restoring the pre-assignment status (including after reopening), reassignment cancelling the previous assignment, the After photo required for submission, the return-for-rework note, the reopen window/owner/duplicate/limit rules, department change only before assignment, priority changes recomputing the due date, overdue calculation, ordered history. `SupportTests` (11): complaint-number format, validator, the starter master-data seed (every category routes to a seeded department, unique codes, ward centroids inside the service area), JWT claims, refresh-token hashing, short-key refusal, storage path traversal. |
| **Integration**: API, EF Core, SQL Server, storage, transactions | `WorkflowTests`, `AuthTests`, `TicketTests`, `AccountTests`, `PortalSsoTests` run the real API in-process against SQL Server: migrations and the starter master-data seed, then test-only users and complaints from `TestData/test-pack.json`, per run. |
| **API acceptance**: end-to-end workflows | `smoke_test.py`: register → submit with photo → verify → assign → accept → start → before/after → submit → return → resubmit → approve → citizen reopen request → officer decision → reopened; plus negative cases. |
| **Frontend**: components, services, forms, routing | `auth.service.spec` (in-memory token, shared refresh, restore failure), `auth.interceptor.spec` (bearer only on `/api`, refresh-and-retry, sign-out on failed refresh, no refresh after a failed login, password-change redirect), `guards.spec`, `errors.spec`, `ui.spec` (badge component), `login.spec` (validation, navigation, open-redirect protection, error display), `register.spec` (password policy mirrors the server), `new-complaint.spec` (photo pre-validation), `admin-users.spec` (temporary passwords satisfy the policy), `app.spec` (role navigation; no complaint screens for administrators). |
| **Authorization and privacy** | `Roles_cannot_reach_other_roles_endpoints`; `Object_level_access_is_enforced_across_citizens_departments_and_workers` (cross-citizen, cross-department 404, unassigned worker); `Administrator_has_no_operational_complaint_access` (BR-37); `TicketTests` (admin ticket list has no title, description, citizen, phone or location; routing only to an active officer of the same department; only the handling officer sees the phone and logs calls; the citizen sees the outcome but not the notes; calls are audited without notes; deactivating the officer releases the ticket); smoke checks that citizen map markers have no ID/title and are coarsened, citizen views never include worker names, worker views never include citizen identity, admin analytics have no workload/names, and the audit trail has no complaint content. |
| **Security**: auth, tokens, input, images, errors | Lockout after 5 failures; weak passwords and duplicates rejected; HttpOnly refresh cookie; refresh rotation and reuse detection; password change revokes existing access tokens immediately (security stamp); bootstrap admin gated until password change; forgot-password does not reveal account existence; `ImageProcessorTests` (EXIF/GPS stripped, orientation applied, downscaling, content sniffing beats a spoofed extension, BMP refused, dimension bomb refused before decoding, byte limit enforced even when `Content-Length` lies); `Invalid_uploads_are_rejected`; ProblemDetails with no stack traces; Swagger returns 404 in production (checked on the Production-mode start-up above). |
| **Concurrency** | `Concurrent_assignment_requests_have_exactly_one_winner` (two parallel assigns with the same `rowVersion`: one 204, one 409); a stale `rowVersion` returns `concurrency_conflict`; duplicate verify and duplicate reopen request are rejected (unit tests and the smoke 409 check); the filtered unique index allows one pending reopen request per complaint. |
| **Performance and reliability** | Image processing bounded by byte, pixel and dimension limits before decode; queue and map endpoints paged or capped; container health checks; the API retries database migration at start-up until SQL is ready. A memory footprint of about 1.1 GB for the whole stack (SQL ~835 MB, API ~180 MB, Portal ~90 MB, nginx ~7 MB) was measured on an earlier version of the Compose stack; it has not been re-measured with the current layout. |
| **Manual review** | Browser walkthrough screenshots per role. *Human peer review and a formal accessibility audit are still pending (EXT-03).* |

## Accessibility measures implemented (review pending)

- Skip link, landmark `nav`/`main`/`footer`, one `h1` per page, labelled form controls, `aria-label` on maps and charts.
- Visible focus outline (`:focus-visible`), `prefers-reduced-motion` respected, colour plus text for every status (badges are never colour-only).
- Bootstrap's form validation states with explanatory text.

A WCAG 2.2 AA audit with assistive technology has **not** been performed yet.

## How to reproduce

```bash
scripts/dotnet.sh test --project tests/InfraPulse.UnitTests
INFRAPULSE_DOCKER_NETWORK=infrapulse_dev INFRAPULSE_TEST_SQL="Server=infrapulse-sql,1433;User Id=sa;Password=…;TrustServerCertificate=True" \
  scripts/dotnet.sh test --project tests/InfraPulse.IntegrationTests
scripts/node.sh npx ng test --watch=false
docker compose -f docker-compose.yml -f docker-compose.http.yml up -d --build --wait web   # test stack, HTTP on :8080
ADMIN_EMAIL=… ADMIN_BOOTSTRAP_PASSWORD=… python scripts/smoke_test.py http://localhost:8080
ADMIN_EMAIL=… ADMIN_BOOTSTRAP_PASSWORD=… python scripts/portal_smoke_test.py http://localhost:8080/portal
```
