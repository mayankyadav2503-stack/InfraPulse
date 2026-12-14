# Deploying InfraPulse

InfraPulse runs as one Docker Compose stack on a single Linux server. Caddy serves it over HTTPS at one domain, with
certificates from Let's Encrypt that renew automatically. A fresh install starts with no complaints and no users
except one bootstrap administrator. It also loads the starter master data from
[seed/master-data.json](../seed/master-data.json): departments, wards and categories.

```
Internet ──443/80──► caddy (TLS, HSTS) ──► web (nginx) ──/──────► Angular app (static files)
                                                       ├─/api────► api (ASP.NET Core) ──┐
                                                       └─/portal─► portal (MVC/Razor) ──┼─► sql (SQL Server)
                                                                                         └─► storage volume (photos, keys)
```

Only Caddy publishes ports. SQL Server, the API, the Portal and nginx are reachable only inside the Compose network.

## 1. Server requirements

| Item | Minimum |
|---|---|
| OS | 64-bit Linux, e.g. Ubuntu Server 24.04 LTS |
| CPU and memory | 2 vCPU, 4 GB RAM (SQL Server is capped at 1.5 GB; the whole stack uses about 1.2 GB) |
| Disk | 30 GB, plus room for photos and backups |
| Software | Docker Engine 24+ with the Compose plugin |
| Network | A domain name whose DNS A/AAAA record points at the server; inbound TCP 80 and 443 (and UDP 443) open; everything else closed |

Firewall example (Ubuntu): `ufw allow OpenSSH && ufw allow 80/tcp && ufw allow 443 && ufw enable`.

## 2. Decide these before the first start

The first start writes the master data and the first administrator into the database. Settle these first:

1. **Departments, wards and categories.** Edit [seed/master-data.json](../seed/master-data.json). The bundled file has
   4 departments, 8 categories and 10 Lucknow localities as wards. Replace the wards with the municipality's official
   ward list (code, name, approximate centroid). Each category names the department code it is sent to. The seed
   loads only when all three tables are empty. After that, administrators change master data in the app
   (Admin → Master data). Set `SEED_MASTER_DATA=false` to start empty and enter everything in the app.
2. **Service area.** Complaints must fall inside a bounding box, which is Lucknow by default (lat 26.70–27.05, lng
   80.75–81.15). For another city, set these on both the `api` and `portal` services:
   `ServiceArea__MinLatitude`, `ServiceArea__MaxLatitude`, `ServiceArea__MinLongitude`, `ServiceArea__MaxLongitude`,
   `ServiceArea__CenterLatitude`, `ServiceArea__CenterLongitude`. Also change `DEFAULT_CENTER` in
   `frontend/src/app/shared/map-view.ts`, which sets where the map opens.
3. **SQL Server edition.** The default, `MSSQL_PID=Express`, is free for production but limits each database to
   10 GB. Set the edition or product key you are licensed for if you need more. Developer edition is not licensed
   for production.

## 3. Install

```bash
git clone <repository-url> infrapulse && cd infrapulse
cp .env.example .env && chmod 600 .env
openssl rand -base64 48      # paste as JWT_SIGNING_KEY
openssl rand -base64 24      # use in SQL_SA_PASSWORD (add a symbol if it has none)
nano .env                    # set DOMAIN, ACME_EMAIL, SQL_SA_PASSWORD, JWT_SIGNING_KEY, ADMIN_EMAIL, ADMIN_BOOTSTRAP_PASSWORD
docker compose up -d --build --wait
```

On the first start, the API waits for SQL Server, applies the EF Core migrations and creates the four roles and the
default resolution policies. It then creates the administrator from `ADMIN_EMAIL` / `ADMIN_BOOTSTRAP_PASSWORD` and
loads the master-data seed. Check it:

```bash
docker compose ps                                   # all services "healthy"
docker compose logs api | grep -E "migrations|administrator|master data"
curl -fsS https://$DOMAIN/health                    # {"status":"Healthy"}
```

## 4. First sign-in

1. Open `https://<DOMAIN>` and sign in as `ADMIN_EMAIL` with the bootstrap password. The app requires a new password
   straight away.
2. Check **Master data** (departments, wards, categories) and **Policies** (deadline hours per priority).
3. Under **Users**, create the officer and field-worker accounts, each with a department. Every account gets a
   one-time password that the person must change at first sign-in.
4. Citizens register themselves from the sign-in page.

After the first start, `ADMIN_BOOTSTRAP_PASSWORD` is no longer used, but it must keep a non-empty value: Compose
refuses to start when a required variable is missing or empty. You can replace it with any other strong value.

## 5. Operations

**Logs.** `docker compose logs -f api portal` shows recent output. Container logs rotate at 10 MB × 5 files. The API
and Portal also write daily compact-JSON files to the `apilogs` and `portallogs` volumes, kept for 7 days.

**Updates.** `git pull && docker compose up -d --build --wait`. Database migrations apply automatically when the API
starts. Take a backup first.

**Backups.** Back up both the database and the storage volume, which holds photos and the key ring that protects
cookies:

```bash
# Database -> sql-backups volume -> host
docker compose exec sql /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P "$SQL_SA_PASSWORD" -C \
  -Q "BACKUP DATABASE InfraPulse TO DISK = N'/var/opt/mssql/backup/infrapulse.bak' WITH INIT, COMPRESSION"
docker compose cp sql:/var/opt/mssql/backup/infrapulse.bak ./infrapulse-$(date +%F).bak

# Photos and keys
docker run --rm -v infrapulse_stack-storage:/data -v "$PWD":/out alpine tar czf /out/storage-$(date +%F).tgz -C /data .
```

(`$SQL_SA_PASSWORD` must be exported in the shell, e.g. `set -a; . ./.env; set +a`.) Copy the files off the server
and schedule this with cron. Express edition cannot run SQL Agent jobs, so the schedule has to live on the host.
Test a restore regularly with `RESTORE DATABASE ... FROM DISK = ...` on a scratch server.

**Secrets.**
- Changing `JWT_SIGNING_KEY` invalidates all current access tokens. Refresh tokens are random values stored in
  the database, not JWTs, so browsers fetch a new access token silently and users stay signed in. To force
  everyone out, use **Sign out everywhere** per account, or revoke the `RefreshTokens` rows.
- Changing `SQL_SA_PASSWORD` on an existing volume does not change the database password. Change it in SQL Server
  first, then in `.env`.

**Stopping.** `docker compose stop` keeps all data. `docker compose down -v` **deletes the database and photos**.

## 6. Testing a stack before going live

Run the acceptance scripts against a staging copy, never against a live site with real citizens. They create
accounts and complaints.

```bash
docker compose -f docker-compose.yml -f docker-compose.http.yml up -d --build --wait web   # HTTP on 127.0.0.1:8080, no Caddy
ADMIN_EMAIL=... ADMIN_BOOTSTRAP_PASSWORD=... python3 scripts/smoke_test.py http://localhost:8080
ADMIN_EMAIL=... ADMIN_BOOTSTRAP_PASSWORD=... python3 scripts/portal_smoke_test.py http://localhost:8080/portal
```

The first script replaces the bootstrap password with `ADMIN_PASSWORD` (default `Admin-Secure-2026`). Set
`AUTH_PERMIT_PER_MINUTE=200` on a staging stack, or the scripts will pause at the sign-in rate limit.

## 7. Known gaps before a public launch

These are not solved by the current code and need decisions by the operator. Until they are closed, InfraPulse is
suitable for demonstrations, testing and a controlled pilot, **not** for public use with real citizens' data.

| Gap | What is implemented today | What is missing / needed |
|---|---|---|
| No outbound email | "Forgot password" creates a reset token and records an audit event, but the token is only written to the log in Development, and nothing is sent in other environments. The page tells the user that emails are not sent yet. An administrator can set a temporary password for **any** account, citizens included (Users → account → Reset password); the user must change it at the next sign-in. | Implement `INotificationSender` with an SMTP server or email provider (needs an account and credentials), and deliver the temporary password from an administrator reset through a trusted channel. |
| Privacy notice and consent | Data minimisation is built in: photo location metadata is removed, the public map is coarsened, workers never see citizen identity, administrators see de-identified data only (BR-37), and the audit trail stores identifiers, not complaint content. | A privacy notice and consent text shown at registration, a retention policy, and a way to handle deletion and access requests. There is no account-deletion or data-export feature. These must meet India's Digital Personal Data Protection Act, 2023, and need legal review. |
| Database login | The connection string in `docker-compose.yml` (`x-dotnet-env`) uses `User Id=sa`. SQL Server is not published outside the Compose network. | Create a dedicated SQL login with only the rights the app needs (`db_owner` on `InfraPulse` while migrations run on start-up), then change the connection string in `docker-compose.yml` to use it. |
| Open registration | Anyone who can reach the site can register as a citizen. Sign-in, registration and password-reset requests are rate-limited per client IP. | Decide whether self-registration is acceptable for the deployment; add verification (for example email or phone confirmation) if needed. |
| Forwarded headers | The API and Portal accept `X-Forwarded-For`/`-Proto` from any sender. Behind Caddy this is safe: by default Caddy ignores these headers when a client sends them and sets its own values (no `trusted_proxies` is configured), and nginx passes Caddy's values on. When nginx is reached directly (the local HTTP override), a client can set its own IP for rate limiting and audit records. | Keep nginx unpublished in production (the default), or trust forwarded headers only from the proxy's address. |
| Single server | One Docker host. | No failover; downtime during updates and host maintenance. Acceptable for a pilot; see [aws-reference.md](aws-reference.md) for a managed, multi-AZ layout. |
| Monitoring | Docker health checks only. | External uptime checks on `/health`, disk and backup alerts. |
