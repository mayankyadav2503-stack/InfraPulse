# InfraPulse

InfraPulse helps a city deal with everyday civic problems such as potholes, broken streetlights, leaking pipes and
overflowing bins. Citizens report a problem with a photo. A municipal officer checks it, decides how urgent it is and
sends a field worker to fix it. The worker uploads before-and-after photos, and the officer reviews the work before
the complaint is closed.

Municipal staff also have their own **Operations Portal**, a separate server-rendered web app built for desk work.

## What it's built with

| Layer | Technology |
|---|---|
| Frontend | Angular 22 (standalone, zoneless, signals), TypeScript 6, Bootstrap 5, Leaflet, Chart.js |
| API | ASP.NET Core Web API on .NET 10, EF Core 10, SQL Server 2022 |
| Operations Portal | ASP.NET Core MVC / Razor (cookie auth, antiforgery, printable reports) |
| Identity | ASP.NET Core Identity, JWT access tokens (15 min) + rotating HttpOnly refresh cookies |
| Logging | Serilog (console + rolling compact-JSON files) |
| Images | SkiaSharp: content sniffing, size/pixel limits, EXIF orientation, metadata/GPS stripping |
| Tests | xUnit v3 (unit + SQL Server integration), Jasmine/Karma, Python API & portal acceptance scripts |
| Delivery | Docker, Docker Compose, GitHub Actions; AWS as reference documentation only |

## Who uses it

There are four kinds of user, and each one sees only what they need.

| Role | What they can do | What they can't do |
|---|---|---|
| Citizen | Sign up, report problems with photos, follow their own complaints, and ask for a complaint to be reopened (up to twice, within 14 days of it being resolved) | See anyone else's complaints, or which worker was sent |
| Officer | Work through their department's queue and their own "My tickets" list, phone the citizen and log the call, verify or reject complaints, set priority, transfer to another department, assign and reassign workers, review finished work, reopen complaints, decide on reopen requests, and see their department's map and analytics. They also use the Operations Portal. | Touch anything outside their department (those complaints simply return 404) |
| Field worker | Accept or decline jobs, start work, upload before/after photos, keep a work log and submit the job for review, in either the app or the Portal | See who the citizen is, or any complaint they haven't been assigned |
| Administrator | Create officer, field-worker and administrator accounts; keep an eye on every account (status, sign-ins, sessions, workload, recent activity) and sign people out everywhere, unlock accounts or reset passwords; route tickets to a handling officer from a de-identified ticket dashboard; manage roles, master data, resolution policies, the audit trail, de-identified analytics and data imports | Read any complaint: no titles, descriptions, citizen details, photos or locations (business rule BR-37) |

## Getting started

All you need is Docker Desktop with about 3 GB of free memory. Nothing else has to be installed on your machine, and
the whole stack runs comfortably on an 8 GB laptop.

```bash
cp .env.example .env          # then edit: set SQL_SA_PASSWORD, JWT_SIGNING_KEY (32+ chars), ADMIN_BOOTSTRAP_PASSWORD
docker compose up -d --build --wait
```

Once it's up, open:

| URL | What you'll find |
|---|---|
| http://localhost:8080 | The main app (nginx serves the Angular app and forwards `/api` to the API) |
| http://localhost:8080/portal | The Operations Portal for officers, field workers and administrators. Staff can jump straight to it from the app menu without signing in again. |

On the first run the system sets itself up: it applies the database migrations, creates the four roles and the
default resolution policies, creates the administrator account and loads a demo data pack
([fixtures/demo-pack.json](fixtures/demo-pack.json)) so there's something to look at straight away.

**Demo accounts.** The password for all of these is `DEMO_PASSWORD` from `.env` (`Demo-Pass-2026` by default).

| Role | Email |
|---|---|
| Citizen | `citizen1@infrapulse.example` … `citizen3@…` |
| Officer | `officer.roads@`, `officer.water@`, `officer.sanit@`, `officer.light@infrapulse.example` |
| Field worker | `worker.roads1@`, `worker.roads2@`, `worker.water1@`, `worker.sanit1@`, `worker.light1@infrapulse.example` |
| Administrator | `ADMIN_EMAIL` with `ADMIN_BOOTSTRAP_PASSWORD`. You'll be asked to change it the first time you sign in. |

To stop everything, run `docker compose stop` (your data is kept). To wipe the data as well, run
`docker compose down -v`.

## Where things stand

| Part | Status | How we know it works |
|---|---|---|
| Backend: Web API (.NET 10) | Done | 61 unit tests, 26 integration tests, 94 API checks |
| Backend: Operations Portal (MVC/Razor) | Done | 53 portal checks covering single sign-on, field work, profiles and account management |
| Database (SQL Server + EF Core) | Done | Migrations run on start-up, and integration tests run against a real SQL Server |
| Frontend (Angular 22) | Done | 38 Jasmine/Karma tests, plus a click-through of every page as each of the 4 roles |
| Docker / Docker Compose | Done | All 4 containers report healthy, and smoke tests pass on fresh volumes |
| CI (GitHub Actions) | Written, not run yet | Waiting on a GitHub repository |
| Documentation | Done | `docs/` and `TRACEABILITY.md` |
| Sign-off, peer review, HCL concept matrix | Still to do | These need people or documents from outside the codebase |

## Backend

The backend in `backend/` is split into layers, each with one job:

| Project | What's in it |
|---|---|
| **InfraPulse.Domain** | The entities (`Complaint`, `Assignment`, `ComplaintPhoto`, `ComplaintHistory`, `ReopenRequest`, `WorkLog`, `ApplicationUser`, `Department`, `Ward`, `Category`, `ResolutionPolicy`, `AuditEvent`) and the complaint **state machine**. Every rule about how a complaint moves through its life lives here. |
| **InfraPulse.Application** | The use-case services: `AuthService`, `ComplaintService` (citizens), `PhotoService`, `OfficerService`, `WorkerService`, `InsightsService` (map and analytics), `AdminService` and `LookupService`, along with DTOs, validation, the audit log and the data importer. |
| **InfraPulse.Infrastructure** | The EF Core `AppDbContext` and migrations, ASP.NET Core Identity, JWT tokens, SkiaSharp image processing, local file storage, and the start-up routine that migrates and seeds the database. |
| **InfraPulse.Api** | The REST API: JWT authentication, rate limiting on sign-in endpoints, ProblemDetails errors, security headers, Serilog, `/health`, and Swagger (in Development only). |
| **InfraPulse.Portal** | The MVC/Razor Operations Portal: complaint queue and actions, printable overdue and summary reports, the audit viewer and data import. |

**Main API endpoints**

| Area | Endpoints |
|---|---|
| Profile | `GET/PUT /api/profile` (your own account, any role) |
| Auth | `POST /api/auth/register`, `login`, `refresh`, `logout`, `change-password`, `portal-ticket`, `forgot-password`, `reset-password`; `GET /api/auth/me` |
| Citizen | `GET/POST /api/complaints`, `GET /api/complaints/{id}`, `POST /api/complaints/{id}/photos`, `POST /api/complaints/{id}/reopen-requests` |
| Officer | `/api/officer/dashboard`, `/complaints` (filter, search, `mine`, paging), `calls`, `verify`, `reject`, `priority`, `department`, `assign`, `review`, `reopen`, `reopen-requests` |
| Field worker | `/api/worker/assignments`, `accept`, `decline`, `start`, `logs`, `photos`, `submit` |
| Map / analytics | `GET /api/map/complaints`, `GET /api/analytics/summary` (what you get back depends on your role) |
| Admin | `/api/admin/users/{id}` (account monitoring), `users/{id}/sign-out-everywhere`, `users/{id}/unlock`, `/api/admin/tickets/dashboard`, `/api/admin/tickets`, `tickets/{id}/handling-officer`, `/api/admin/users`, `departments`, `wards`, `categories`, `resolution-policies`, `audit`, `fixtures/import` |

### How it works in practice

**It's set in Lucknow.** Maps open centred on Lucknow (26.8467, 80.9462), and a complaint has to fall inside the
service area (latitude 26.70–27.05, longitude 80.75–81.15). The demo data uses ten Lucknow localities as wards:
Hazratganj, Aminabad, Gomti Nagar, Charbagh, Aliganj, Indira Nagar, Alambagh, Chowk, Mahanagar and Jankipuram.

**One address for everyone.** Everything lives at http://localhost:8080. nginx serves the Angular app, the API
(`/api`) and the Operations Portal (`/portal`). You never pick a role when you sign in: every account has exactly one
role, and the app takes you to the right home page. Citizens sign themselves up; staff accounts are created by an
administrator.

Officers, field workers and administrators also see an **Operations Portal** item in the menu, which signs them in to
the Portal without asking for their password again. Behind the scenes:

1. The app asks the API for a one-time ticket (`POST /api/auth/portal-ticket`). Only staff can get one, never
   citizens, and it expires after 60 seconds.
2. The browser sends the ticket to `/portal/Account/Sso` in a form post, so it never shows up in a URL or a log.
3. The Portal accepts the ticket once, double-checks that the account is still active and has the right role, and
   starts its own session.

If you open a Portal link while signed out, you're sent to the app's sign-in page and then straight back to the page
you wanted. Signing out of the app signs you out of the Portal too. The Portal still has its own sign-in page
(`/portal/Account/Login`) as a fallback.

**Everyone has a profile.** The **My profile** button in the app header, or your name in the Portal, shows your
account details (email, role, department, when you joined and when you last signed in). You can change your name and
phone number there; your email, role and department are managed by an administrator. For citizens, this phone number
is the one officers will call.

**Administrators look after accounts.** They create officer, field-worker and administrator accounts from the Users
page (in the app or the Portal). Each new account gets a temporary password that has to be changed at first sign-in.
Opening an account shows whether it's active or locked, when it last signed in, its active sessions and failed
sign-ins, how much work it's carrying (for example, open tickets for an officer or active jobs for a worker), and its
recent activity. Activity shows only the type of event and when it happened, never complaint details. From there an
administrator can sign the user out everywhere, unlock the account, reset the password, edit details, deactivate it
or change its role.

**Picking a ward moves the map.** On *Report an issue* and on the *Map* page, choosing a ward flies the map to that
part of Lucknow and outlines it. On the Map page it also zooms to fit that ward's complaints.

**Routing tickets and calling citizens.**

1. The administrator opens the **ticket dashboard** (`/admin/tickets` in the app, `/Admin/Tickets` in the Portal). It
   shows counts by status and department, each officer's workload, and a list of tickets showing only the number,
   category, ward, department, status, priority, dates, handling officer and number of calls. Nothing that could
   identify the citizen is shown.
2. The administrator routes a ticket to a **handling officer**, who has to be an active officer in that ticket's
   department.
3. The officer finds it under **My tickets**, opens it, taps **Call** (a `tel:` link to the citizen's phone) and then
   **logs the call** with an outcome (Answered, No answer, Busy, Wrong number or Callback requested) and any private
   notes.
4. The citizen sees a "Calls from the municipality" section with just the date and outcome of each call. They never
   see the notes or the officer's name, and the audit trail records the outcome but not the notes either.
5. Only the handling officer can see the phone number and log calls. If nobody has been assigned the ticket, any
   officer in the department can. The ticket is released if it moves to another department, or if the officer is
   deactivated or moved elsewhere.

**The life of a complaint:** `Submitted → Verified → Assigned → InProgress → PendingReview → Resolved → (Reopened)`.
A complaint can also be `Rejected`. Workers can turn down a job, and officers can send finished work back if it
isn't good enough.

**Keeping things secure**

- Access tokens last 15 minutes and are only ever held in memory. Refresh cookies are HttpOnly, change on every use,
  and reusing an old one is caught.
- Changing your password, changing your role or being deactivated signs you out straight away.
- Five failed sign-ins in a row lock the account for 15 minutes.
- Every request checks not just your role but whether you're allowed to see that particular record.
- Uploaded photos are re-encoded, which strips out any location data hidden in them.
- Administrators can't open complaints at all (BR-37).

## Database

The data lives in **SQL Server 2022** and is accessed through **Entity Framework Core 10**. Migrations are code-first
and live in `backend/src/InfraPulse.Infrastructure/Persistence/Migrations`.

| Table | What it holds |
|---|---|
| `AspNetUsers`, `AspNetRoles`, `AspNetUserRoles` | User accounts (with FullName, DepartmentId, IsActive and MustChangePassword added) and the 4 roles |
| `RefreshTokens` | Hashed refresh tokens, grouped into rotation families |
| `Departments`, `Wards`, `Categories` | Master data: which department handles which category, and each ward's centre point for the map |
| `ResolutionPolicies` | How many hours each priority has to be resolved in (Critical 24, High 72, Medium 168, Low 336) |
| `Complaints` | The main record: number, citizen, category, ward, department, location, status, priority, due and resolved dates, `RowVersion` |
| `Assignments`, `WorkLogs` | Jobs given to field workers and their progress notes |
| `ComplaintPhotos` | Details of report, before and after photos (the image files themselves sit in the storage volume) |
| `ComplaintHistory` | Every status change, in order |
| `ReopenRequests` | Citizens' requests to reopen a complaint and the officer's decision |
| `PortalTickets` | Hashed one-time sign-in tickets for the Operations Portal (valid for 60 seconds) |
| `CitizenCalls` | Calls the handling officer made to the citizen: outcome, private notes and time (`Complaints.HandlingOfficerId` records who the ticket is routed to) |
| `AuditEvents` | A trail of security and workflow events, stored as identifiers only |

A few details worth knowing:

- Complaint numbers (like `IP-2026-000123`) come from a SQL `SEQUENCE`.
- `rowversion` handles the case where two officers act on the same complaint at once: the first one wins and the
  second gets a clear conflict message.
- A filtered unique index makes sure a complaint can only have one pending reopen request at a time.
- On start-up the API applies migrations, creates the roles and policies, creates the first administrator and loads
  the demo data.

## Frontend

The **Angular 22** app in `frontend/` uses standalone components, signals and zoneless change detection. It's styled
with **Bootstrap 5**, uses **Leaflet** for maps and **Chart.js** for charts.

| Area | Pages |
|---|---|
| Auth | Sign in, register, forgot/reset password, change password |
| Citizen | My complaints, report an issue (pick the spot on a map and upload photos), complaint detail (timeline, photos, reopen request) |
| Officer | Dashboard (stats and a filterable queue), complaint detail (verify, reject, priority, transfer, assign, review, reopen), reopen requests |
| Field worker | My assignments, assignment detail (accept/decline, start, before/after photos, work log, submit) |
| Shared | Map (markers depend on your role), analytics (5 charts) |
| Administrator | Users, master data, resolution policies, audit trail |

`core/` contains the auth service, the HTTP interceptor that refreshes tokens automatically, route guards and the API
clients. `shared/` contains reusable pieces: badges, the timeline, the map, charts and the secure image component.

## Working on the code

You don't need the .NET SDK or Node installed locally. Two helper scripts run them inside containers, and build
output and `node_modules` are kept in Docker volumes instead of cluttering the source tree.

```bash
# SQL Server for development (port 1433)
docker network create infrapulse_dev
docker run -d --name infrapulse-sql --network infrapulse_dev -p 1433:1433 -e ACCEPT_EULA=Y \
  -e MSSQL_SA_PASSWORD='InfraPulse_Dev_2026!' -e MSSQL_MEMORY_LIMIT_MB=1536 -v infrapulse_sqldata:/var/opt/mssql \
  mcr.microsoft.com/mssql/server:2022-latest

# Backend
scripts/dotnet.sh build InfraPulse.slnx
scripts/dotnet.sh test --project tests/InfraPulse.UnitTests
INFRAPULSE_DOCKER_NETWORK=infrapulse_dev \
INFRAPULSE_TEST_SQL="Server=infrapulse-sql,1433;User Id=sa;Password=InfraPulse_Dev_2026!;TrustServerCertificate=True" \
  scripts/dotnet.sh test --project tests/InfraPulse.IntegrationTests

# Frontend
scripts/node.sh npm ci
scripts/node.sh npx ng build
scripts/node.sh npx ng test --watch=false
INFRAPULSE_NODE_PORTS="-p 4200:4200" INFRAPULSE_DOCKER_NETWORK=infrapulse_dev API_PROXY_TARGET=http://infrapulse-api-dev:8080 \
  scripts/node.sh npx ng serve --host 0.0.0.0     # proxy target is read from API_PROXY_TARGET

# Acceptance scripts (against a running stack)
python scripts/smoke_test.py http://localhost:8080          # 94 API checks
python scripts/portal_smoke_test.py http://localhost:8080/portal   # 53 portal checks (first run on fresh volumes)
```

If your `ADMIN_BOOTSTRAP_PASSWORD` or `DEMO_PASSWORD` differ from the development defaults, set them before running
the smoke scripts. Heads up: `smoke_test.py` changes the administrator password to `Admin-Secure-2026`.

## Repository layout

```
backend/
  src/InfraPulse.Domain          entities, complaint state machine, domain rules
  src/InfraPulse.Application     use-case services, DTOs, validation, data importer, IAppDbContext port
  src/InfraPulse.Infrastructure  EF Core + migrations, Identity, JWT, SkiaSharp, file storage, seeding
  src/InfraPulse.Api             REST API host (JWT, rate limiting, ProblemDetails, Serilog)
  src/InfraPulse.Portal          MVC/Razor Operations Portal host
  tests/                         xUnit v3 unit and SQL Server integration tests
frontend/                        Angular 22 SPA (core/, shared/, features/<role>/)
fixtures/demo-pack.json          demo data pack
deploy/                          Dockerfiles and nginx config
docs/                            architecture, testing evidence, AWS reference, microservices comparison
scripts/                         dockerised dotnet/node wrappers, acceptance scripts
TRACEABILITY.md                  milestone, requirement and HCL evidence mapping
```

## Further reading

- [Architecture](docs/architecture.md): layers, lifecycle, security model, data model
- [Testing and evidence](docs/testing.md)
- [AWS reference architecture and deployment](docs/aws-reference.md) (documentation only)
- [Microservices comparison](docs/microservices-comparison.md)
- [Traceability](TRACEABILITY.md)
