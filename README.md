# InfraPulse

InfraPulse is a municipal complaint management system:

- **Citizens** report civic issues (potholes, broken street lights, garbage) with a location and photos.
- **Officers** verify, prioritise and assign the complaints.
- **Field workers** do the work and upload before and after photos.
- **Administrators** manage accounts and master data.

Municipal staff also have a separate **Operations Portal**.

Everything runs in **Docker**. You do not need to install .NET, Node.js or SQL Server on your computer.

This guide assumes you have never used Docker before. Follow the steps in order and do not skip any.

---

## Contents

1. [What you will have at the end](#1-what-you-will-have-at-the-end)
2. [System requirements](#2-system-requirements)
3. [Install the required software](#3-install-the-required-software)
4. [Download the project](#4-download-the-project)
5. [Create your settings file (.env)](#5-create-your-settings-file-env)
6. [Start InfraPulse](#6-start-infrapulse)
7. [Check that everything is running](#7-check-that-everything-is-running)
8. [First sign-in and first steps](#8-first-sign-in-and-first-steps)
9. [Everyday commands: stop, start, logs, update](#9-everyday-commands-stop-start-logs-update)
10. [Where your data lives (and how not to lose it)](#10-where-your-data-lives-and-how-not-to-lose-it)
11. [Troubleshooting](#11-troubleshooting)
12. [Optional: run the automated tests](#12-optional-run-the-automated-tests)
13. [Optional: HTTPS with a real domain](#13-optional-https-with-a-real-domain)
14. [About the project](#14-about-the-project)

---

## 1. What you will have at the end

InfraPulse running on your own computer at **http://localhost:8080**, made of four Docker containers:

| Container | What it does |
|---|---|
| `sql` | SQL Server 2022 database |
| `api` | The back end (ASP.NET Core Web API) |
| `portal` | The Operations Portal for staff, at `/portal` |
| `web` | nginx: serves the website and forwards `/api` and `/portal` to the containers above |

This local setup is **only reachable from your own computer** and uses plain HTTP. It is meant for learning,
demonstrations and testing. To put it on a network or the internet, see [section 13](#13-optional-https-with-a-real-domain).

---

## 2. System requirements

### Hardware

| Item | Minimum | Recommended |
|---|---|---|
| Processor | 64-bit, 2 cores, with hardware virtualisation | 4 cores, Intel or AMD (x86-64) |
| Memory (RAM) | 8 GB in the computer (Docker needs at least 4 GB of it) | 16 GB |
| Free disk space | 20 GB | 30 GB |

> **Why so much memory?** SQL Server alone needs 2 GB, and it refuses to start with less.

### Operating system

Use one of these:

- **Windows 10** (version 22H2) or **Windows 11**, 64-bit. Home, Pro and Education all work.
- **macOS**, one of the three most recent versions.
- **Linux** on 64-bit x86, for example Ubuntu 22.04 or 24.04.

> **Apple silicon Macs (M1, M2, M3, M4):** the SQL Server image is built for Intel/AMD processors only. It can run
> through Docker Desktop's Rosetta emulation (section 3.1), but this has **not been tested** with InfraPulse.

### Network

- You need an internet connection **during the first start**. Docker downloads several gigabytes of images and packages.
- While you use the app, the map tiles come from OpenStreetMap. Without internet everything else works, but the
  map stays grey.
- Port **8080** on your computer must be free. If another program uses it, see [section 11](#11-troubleshooting).

### Permissions

You need administrator rights (Windows), an admin account (macOS) or `sudo` (Linux) to install Docker.

---

## 3. Install the required software

You need **Docker** and **Git**. **Python** is optional and only used for the automated tests in section 12.

### 3.1 Docker

<details>
<summary><b>Windows</b>: Docker Desktop</summary>

1. Check that virtualisation is on. Open **Task Manager** (Ctrl + Shift + Esc), go to **Performance → CPU**, and look
   for **Virtualization: Enabled**. If it says *Disabled*, turn it on in your computer's BIOS/UEFI settings. The
   option is usually called "Intel VT-x", "Intel Virtualization Technology" or "AMD-V / SVM". Search the web for
   your computer model if you cannot find it.
2. Download **Docker Desktop for Windows** from <https://docs.docker.com/desktop/setup/install/windows-install/>.
3. Run the installer. When asked, keep **"Use WSL 2 instead of Hyper-V"** ticked.
4. Restart the computer when the installer asks you to.
5. Open **Docker Desktop** from the Start menu and accept the terms.
6. Wait until the bottom-left corner of the Docker Desktop window says **Engine running**.
7. If Docker Desktop says WSL needs an update, open **PowerShell** and run `wsl --update`, then restart Docker
   Desktop.

Docker Desktop is free for personal use, education and small businesses. Larger companies need a paid
subscription: see Docker's licence terms.

</details>

<details>
<summary><b>macOS</b>: Docker Desktop</summary>

1. Find out which chip your Mac has: Apple menu  → **About This Mac** → look at **Chip** (Apple M-series) or
   **Processor** (Intel).
2. Download the matching **Docker Desktop for Mac** from <https://docs.docker.com/desktop/setup/install/mac-install/>.
3. Open the downloaded `.dmg` file and drag **Docker** into **Applications**.
4. Open **Docker** from Applications and accept the terms.
5. Open Docker Desktop **Settings → Resources** and set **Memory** to at least **4 GB**. Click **Apply & restart**.
6. **Apple silicon only:** in **Settings → General**, turn on **"Use Rosetta for x86_64/amd64 emulation on Apple
   Silicon"**, then click **Apply & restart**.

</details>

<details>
<summary><b>Linux</b>: Docker Engine and the Compose plugin</summary>

1. Follow Docker's official guide for your distribution, for example Ubuntu:
   <https://docs.docker.com/engine/install/ubuntu/>. Install the packages `docker-ce`, `docker-ce-cli`,
   `containerd.io`, `docker-buildx-plugin` and `docker-compose-plugin`, exactly as the guide shows.
2. Let your user run Docker without `sudo`:
   ```bash
   sudo usermod -aG docker $USER
   ```
3. **Log out and log back in**, or restart, so the change takes effect.

</details>

**Check that Docker works.** Open a terminal: **PowerShell** on Windows, **Terminal** on macOS or Linux. Then run:

```bash
docker --version
docker compose version
docker run --rm hello-world
```

| Command | What you should see |
|---|---|
| `docker --version` | `Docker version 24` or newer |
| `docker compose version` | `Docker Compose version v2.` followed by a number |
| `docker run --rm hello-world` | A message that starts with `Hello from Docker!` |

If any of these fail, Docker is not ready: go back to the installation steps. On Windows and macOS, Docker Desktop
must be **open and running** whenever you use InfraPulse.

### 3.2 Git

Git downloads the project's code.

| System | How to install |
|---|---|
| Windows | Download from <https://git-scm.com/download/win> and run the installer. The default options are fine. |
| macOS | Run `git --version` in Terminal. If Git is missing, macOS offers to install the "command line developer tools": accept. |
| Linux (Ubuntu) | `sudo apt update && sudo apt install -y git` |

Check it: `git --version` should print a version number. On Windows, **close and reopen PowerShell** after
installing.

### 3.3 Python 3 (optional)

Python is only needed for the acceptance tests in [section 12](#12-optional-run-the-automated-tests). Skip this if
you only want to run the app.

| System | How to install | Check it with |
|---|---|---|
| Windows | Download from <https://www.python.org/downloads/>. Tick **"Add python.exe to PATH"** in the installer. | `py --version` |
| macOS | Download from <https://www.python.org/downloads/> | `python3 --version` |
| Linux | Usually already installed. If not: `sudo apt install -y python3` | `python3 --version` |

Use Python **3.10 or newer**. The scripts use only Python's standard library, so nothing else needs installing.

---

## 4. Download the project

1. Open a terminal (PowerShell on Windows).
2. Go to a folder where you keep projects, for example your home folder:
   - Windows: `cd $HOME`
   - macOS / Linux: `cd ~`

   On Windows, **avoid folders synced by OneDrive** (such as Desktop or Documents if OneDrive backs them up).
   Syncing can lock files while Docker uses them.
3. Download the code. Copy the line for your system:

   **Windows (PowerShell):**
   ```powershell
   git clone --branch chore/project-maintenance --config core.autocrlf=input https://github.com/mayankyadav2503-stack/InfraPulse.git
   ```

   **macOS / Linux:**
   ```bash
   git clone --branch chore/project-maintenance https://github.com/mayankyadav2503-stack/InfraPulse.git
   ```

   - `--branch chore/project-maintenance` selects the branch with the current version of the project. Once that
     branch is merged into `main`, you can leave `--branch …` out.
   - On Windows, `--config core.autocrlf=input` keeps Linux-style line endings in the files that go into the
     containers.
   - If GitHub asks you to sign in, the repository is private and your GitHub account needs access to it.
4. Go into the project folder. **Every command from here on is run inside this folder.**
   ```bash
   cd InfraPulse
   ```
5. Check you are in the right place:
   - Windows: `dir docker-compose.yml`
   - macOS / Linux: `ls docker-compose.yml`

   It should list the file, not report an error.

---

## 5. Create your settings file (.env)

InfraPulse reads its passwords and settings from a file called **`.env`** in the project folder. The project
includes a template, **`.env.example`**. You copy it and fill in your own values.

> `.env` contains secrets. It is ignored by Git, so it never gets uploaded. Do not share it, email it or post it.

### 5.1 Copy the template

| System | Command |
|---|---|
| Windows (PowerShell) | `Copy-Item .env.example .env` |
| macOS / Linux | `cp .env.example .env && chmod 600 .env` |

### 5.2 Generate two random secrets

Run the commands for your system. **Copy each result somewhere temporary**: you will paste them into `.env` in the
next step.

**Windows (PowerShell):**
```powershell
"Sql-" + [guid]::NewGuid().ToString("N")                                  # result 1: database password
[guid]::NewGuid().ToString("N") + [guid]::NewGuid().ToString("N")         # result 2: token signing key
```

**macOS / Linux:**
```bash
echo "Sql-$(openssl rand -hex 16)"     # result 1: database password
openssl rand -hex 32                   # result 2: token signing key
```

### 5.3 Edit `.env`

Open the file in a text editor:

| System | Command |
|---|---|
| Windows | `notepad .env` |
| macOS | `open -e .env` |
| Linux | `nano .env` (save with Ctrl + O, then Enter; exit with Ctrl + X) |

Change these lines. Leave every other line exactly as it is.

| Line | What to put | Example |
|---|---|---|
| `DOMAIN=` | `localhost` | `DOMAIN=localhost` |
| `ACME_EMAIL=` | Any email address. It is only used in HTTPS mode, but it must not be empty. | `ACME_EMAIL=admin@example.com` |
| `SQL_SA_PASSWORD=` | Result 1 from step 5.2 | `SQL_SA_PASSWORD=Sql-3f9c…` |
| `JWT_SIGNING_KEY=` | Result 2 from step 5.2 | `JWT_SIGNING_KEY=8b1e…` |
| `ADMIN_EMAIL=` | The email address you will sign in with as administrator | `ADMIN_EMAIL=admin@example.com` |
| `ADMIN_BOOTSTRAP_PASSWORD=` | A first password for that administrator (rules below) | (choose your own) |

**Rules for `ADMIN_BOOTSTRAP_PASSWORD`.** If the password breaks any of these rules, no administrator is created
and you cannot sign in. It must have:

- at least **10 characters**;
- at least one **uppercase letter**, one **lowercase letter** and one **digit**;
- at least **4 different characters**.

You must change this password the first time you sign in.

**Rules for every value:**

- No spaces around `=`.
- No quotation marks.
- Do not use the characters `$` `;` `"` `'` or `` ` `` in any password.
- **Never leave any of these six values empty**, now or later. InfraPulse refuses to start if one is empty.

Save the file and close the editor. On Windows, make sure Notepad saved it as `.env` and not `.env.txt`.

### 5.4 (Optional) Review the starter data

On its very first start, InfraPulse loads starter **departments, wards and categories** from
[`seed/master-data.json`](seed/master-data.json): 4 departments, 8 categories, and 10 Lucknow neighbourhoods as
wards. It loads this file **only once**, into an empty database. If you want different starter data, edit the file
now. Otherwise leave it as it is; an administrator can change everything later in the app.

### 5.5 Check the settings

```bash
docker compose -f docker-compose.yml -f docker-compose.http.yml config --quiet
```

- **No output** means the settings are valid.
- An error such as `required variable SQL_SA_PASSWORD is missing a value` names the line in `.env` that you still
  need to fill in.

> Do not run this command without `--quiet` in front of other people. It prints your passwords.

---

## 6. Start InfraPulse

Make sure Docker Desktop is running (Windows and macOS). Then run this **single line** from the project folder:

```bash
docker compose -f docker-compose.yml -f docker-compose.http.yml up -d --build --wait --wait-timeout 900 web
```

Each part of the command:

| Part | Meaning |
|---|---|
| `-f docker-compose.yml -f docker-compose.http.yml` | Use the main configuration plus the **local HTTP** settings: port 8080 on your computer only, and cookies that work without HTTPS |
| `up -d` | Create and start the containers in the background |
| `--build` | Build the InfraPulse images from the source code |
| `--wait --wait-timeout 900` | Wait, for up to 15 minutes, until every container reports healthy |
| `web` | Start the website and everything it needs (`sql`, `api`, `portal`). This deliberately does **not** start `caddy`, the HTTPS server, which is not needed locally. |

**The first start is slow**: usually 5–15 minutes, depending on your internet speed and computer. Docker
downloads base images, builds the back end and the website, starts SQL Server, and creates the database. Later
starts take less than a minute.

When it finishes without errors, the last lines show each container as **Healthy**. If it ends with an error, see
[section 11](#11-troubleshooting).

> **Always use the same `-f docker-compose.yml -f docker-compose.http.yml` part** in every command in this guide.
> A plain `docker compose up` starts the HTTPS configuration instead, which needs a domain name, and sign-in will
> not work on http://localhost:8080.

---

## 7. Check that everything is running

### 7.1 Container status

```bash
docker compose -f docker-compose.yml -f docker-compose.http.yml ps
```

You should see four rows (`sql`, `api`, `portal`, `web`), each with a status like `Up 2 minutes (healthy)`.
`caddy` should **not** be listed.

### 7.2 Health check

Open **http://localhost:8080/health** in your web browser. You should see:

```json
{"status":"Healthy"}
```

This shows that the website, the API and the database are all talking to each other.

### 7.3 Database set-up

```bash
docker compose -f docker-compose.yml -f docker-compose.http.yml logs api
```

Near the top you should find these three lines (with other log lines between them):

```
Database migrations applied.
Bootstrap administrator created; password change is required at first sign-in.
Starter master data loaded: 4 departments, 10 wards, 8 categories.
```

If you see `Bootstrap administrator could not be created` instead, your `ADMIN_BOOTSTRAP_PASSWORD` broke a rule
from step 5.3. [Section 11](#11-troubleshooting) explains how to fix it.

---

## 8. First sign-in and first steps

1. Open **http://localhost:8080** in your browser.
2. Sign in with your `ADMIN_EMAIL` and `ADMIN_BOOTSTRAP_PASSWORD` from `.env`.
3. The app asks you to **choose a new password** straight away. It must follow the same rules (10+ characters,
   uppercase, lowercase, digit). From now on, sign in with the new password. The bootstrap password in `.env` is
   no longer used, but **leave it in the file**.
4. Look around the administrator pages in the top menu:
   - **Master data**: departments, wards and categories.
   - **Policies**: how many hours each priority level gets to be resolved.
   - **Users**: create officer, field-worker and administrator accounts.
   - **Tickets**, **Analytics** and **Audit trail**.
5. **Create staff accounts.** Under **Users**, create at least one **Officer** and one **Field worker**, each in a
   department. The app shows a **temporary password once**. Note it down. The person must change it at first
   sign-in.
6. **Create a citizen account.** Sign out, then click **Create a citizen account** on the sign-in page. Citizens always register
   themselves; administrators cannot create citizen accounts.
7. **Try the full workflow:**
   1. As the **citizen**, open **Report an issue**. Pick a category and ward, then click a location on the map.
      The location must be **inside Lucknow**, the configured service area. Add a photo and submit.
   2. As the **officer**, open **Dashboard**. Open the complaint, **verify** it and **assign** it to the field
      worker.
   3. As the **field worker**, open **My assignments**. Accept the assignment, start the work, upload before and
      after photos, and submit for review.
   4. As the **officer**, open the complaint again and click **Approve & resolve**. The complaint becomes
      **Resolved**, and the citizen sees the whole history.
8. **Operations Portal.** Officers, field workers and administrators have an **Operations Portal** item in the
   menu. It opens http://localhost:8080/portal without asking you to sign in again.

> Administrators intentionally **cannot see complaint details** (titles, citizens, photos, locations). The system
> shows them de-identified data only. This is a privacy rule (BR-37), not a bug.

---

## 9. Everyday commands: stop, start, logs, update

Run all commands from the project folder. None of the commands in this section delete any data.

| I want to… | Command |
|---|---|
| **Stop** InfraPulse | `docker compose -f docker-compose.yml -f docker-compose.http.yml stop` |
| **Start** it again | `docker compose -f docker-compose.yml -f docker-compose.http.yml up -d --wait web` |
| See whether it is running | `docker compose -f docker-compose.yml -f docker-compose.http.yml ps` |
| See the last log lines of the API and Portal | `docker compose -f docker-compose.yml -f docker-compose.http.yml logs --tail 100 api portal` |
| Follow the logs live (press Ctrl + C to stop watching; the app keeps running) | `docker compose -f docker-compose.yml -f docker-compose.http.yml logs -f api portal` |
| Restart just the website container | `docker compose -f docker-compose.yml -f docker-compose.http.yml restart web` |

**After restarting your computer:**
- Windows and macOS: open Docker Desktop.
- All systems: run the **Start** command above. Docker may already have restarted the containers by itself, and
  running Start again is harmless.

**To update to a newer version of the code:**
```bash
git pull
docker compose -f docker-compose.yml -f docker-compose.http.yml up -d --build --wait --wait-timeout 900 web
```

Database changes are applied automatically when the API starts. Your data is kept.

---

## 10. Where your data lives (and how not to lose it)

InfraPulse stores everything in **Docker volumes**. These are storage areas that live separately from the
containers.

| Volume | What it holds |
|---|---|
| `infrapulse_stack-sqldata` | The database: all users, complaints and history |
| `infrapulse_stack-storage` | Uploaded photos, and the keys that keep users signed in |
| `infrapulse_sql-backups` | Database backup files, if you make any |
| `infrapulse_apilogs`, `infrapulse_portallogs` | Log files, kept for 7 days |
| `infrapulse_caddy-data`, `infrapulse_caddy-config` | HTTPS certificates (only used in HTTPS mode) |

To list them: `docker volume ls --filter name=infrapulse_`

| Action | Your data |
|---|---|
| `stop`, `start`, `restart` | **Kept** |
| `up … --build` (rebuild or update) | **Kept** |
| `docker compose … down` (without `-v`) | **Kept**: only the containers are removed |
| Restarting the computer | **Kept** |

> ⚠️ **These commands permanently delete the database and all photos.** Do not use them unless you really mean to
> start again from nothing:
> - `docker compose … down -v`
> - `docker volume rm …`
> - `docker volume prune`
> - `docker system prune --volumes`
> - "Clean / Purge data" or "Reset to factory defaults" in Docker Desktop's Troubleshoot menu

For backups, see the *Backups* part of [docs/deployment.md](docs/deployment.md#5-operations). The commands there
are written for Linux or macOS.

---

## 11. Troubleshooting

| Problem | Cause and fix |
|---|---|
| `docker: command not found` or `'docker' is not recognized` | Docker is not installed, or the terminal was opened before installing it. Install Docker (section 3.1), then close and reopen the terminal. |
| `Cannot connect to the Docker daemon` / `error during connect` | Docker Desktop is not running. Open it and wait for **Engine running**. On Linux: `sudo systemctl start docker`. |
| `permission denied … docker.sock` (Linux) | Your user is not in the `docker` group. Run `sudo usermod -aG docker $USER`, then log out and back in. |
| `required variable … is missing a value` | A line in `.env` is empty. Fill it in (step 5.3). |
| `Bind for 127.0.0.1:8080 failed: port is already allocated` | Another program uses port 8080. Add the line `WEB_PORT=8090` to `.env`, run the start command again, and use **http://localhost:8090** instead. |
| `dependency failed to start: container … is unhealthy`, or `--wait` times out | Usually the first database set-up took longer than expected. Run the start command again; it continues where it stopped. If it keeps failing, check the logs: `docker compose -f docker-compose.yml -f docker-compose.http.yml logs --tail 200 sql api`. |
| SQL Server log says it needs **2000 MB** of memory | Docker does not have enough memory. Windows: close other programs, or give WSL more memory. macOS: Docker Desktop **Settings → Resources → Memory**, at least 4 GB. |
| SQL Server log mentions the **password** | `SQL_SA_PASSWORD` does not meet SQL Server's rules. Use the generated value from step 5.2. **If the database was already created once**, changing this value in `.env` does not change the real database password; see [docs/deployment.md](docs/deployment.md#5-operations) (*Secrets*). |
| API log says `Bootstrap administrator could not be created` | `ADMIN_BOOTSTRAP_PASSWORD` breaks a rule (step 5.3). Fix it in `.env`, then run the start command again. The administrator is created on the next start because none exists yet. |
| API log says `Jwt:SigningKey must be configured with at least 32 bytes` | `JWT_SIGNING_KEY` is too short. Use result 2 from step 5.2. |
| Sign-in fails, or you are signed out immediately | Make sure you started with **both** `-f` files (section 6). Use **http://localhost:8080**, not https. |
| The browser changes `http://localhost:8080` into `https://…` by itself | You once opened InfraPulse in HTTPS mode on `localhost`, and the browser remembered it. Use **http://127.0.0.1:8080** instead. |
| The map is grey | The browser cannot reach OpenStreetMap. Check your internet connection. |
| A complaint is rejected because of its location | Complaints must be inside the Lucknow service area. Click a point within the city on the map. |
| `502 Bad Gateway` after updating or restarting a single container | Run `docker compose -f docker-compose.yml -f docker-compose.http.yml restart web`. |
| Very slow, or the computer runs out of disk space | Docker images and the build cache use several GB. Docker Desktop's **Images** and **Builds** pages show what can be removed. Never remove **volumes** unless you mean to delete your data (section 10). |

---

## 12. Optional: run the automated tests

These sections are for developers.

### 12.1 Acceptance tests (Python, against a running copy)

The acceptance scripts run 95 API checks and 55 Portal checks through the real website. On the first run against a
new database the API script adds one more check (the bootstrap administrator is blocked until the password is
changed), so that run reports 96. **They create test
accounts and complaints, and they change the administrator's password** to `Admin-Secure-2026`. So run them
against a **separate test copy**, never against the copy you use.

The commands below start a second, independent copy called `infrapulse-test` on port **8081**, with its own
database.

**macOS / Linux:**
```bash
WEB_PORT=8081 AUTH_PERMIT_PER_MINUTE=200 docker compose -p infrapulse-test -f docker-compose.yml -f docker-compose.http.yml up -d --build --wait --wait-timeout 900 web
ADMIN_EMAIL='<your ADMIN_EMAIL>' ADMIN_BOOTSTRAP_PASSWORD='<your ADMIN_BOOTSTRAP_PASSWORD>' python3 scripts/smoke_test.py http://127.0.0.1:8081
ADMIN_EMAIL='<your ADMIN_EMAIL>' ADMIN_BOOTSTRAP_PASSWORD='<your ADMIN_BOOTSTRAP_PASSWORD>' python3 scripts/portal_smoke_test.py http://127.0.0.1:8081/portal
docker compose -p infrapulse-test -f docker-compose.yml -f docker-compose.http.yml stop
```

**Windows (PowerShell):**
```powershell
$env:WEB_PORT = "8081"; $env:AUTH_PERMIT_PER_MINUTE = "200"
docker compose -p infrapulse-test -f docker-compose.yml -f docker-compose.http.yml up -d --build --wait --wait-timeout 900 web
$env:ADMIN_EMAIL = "<your ADMIN_EMAIL>"; $env:ADMIN_BOOTSTRAP_PASSWORD = "<your ADMIN_BOOTSTRAP_PASSWORD>"
py scripts\smoke_test.py http://127.0.0.1:8081
py scripts\portal_smoke_test.py http://127.0.0.1:8081/portal
docker compose -p infrapulse-test -f docker-compose.yml -f docker-compose.http.yml stop
Remove-Item Env:WEB_PORT, Env:AUTH_PERMIT_PER_MINUTE, Env:ADMIN_EMAIL, Env:ADMIN_BOOTSTRAP_PASSWORD
```

Each script ends with a summary of passed and failed checks. The scripts can be run again on the same test copy:
they sign in with the changed password when the bootstrap password no longer works.

### 12.2 Unit, integration and front-end tests

The helper scripts run the .NET SDK and Node.js **inside Docker**, so you do not install them yourself. They are
`bash` scripts: on Windows run them from **Git Bash** (installed with Git), not PowerShell.

```bash
# Back end: build and unit tests (56 tests)
scripts/dotnet.sh build InfraPulse.slnx
scripts/dotnet.sh test --project tests/InfraPulse.UnitTests

# Back end: integration tests against a real SQL Server (26 tests).
# This starts a development SQL Server on port 1433 (stop any other SQL Server using that port first).
docker network create infrapulse_dev
docker run -d --name infrapulse-sql --network infrapulse_dev -p 1433:1433 -e ACCEPT_EULA=Y -e 'MSSQL_SA_PASSWORD=InfraPulse_Dev_2026!' -e MSSQL_MEMORY_LIMIT_MB=1536 -v infrapulse_sqldata:/var/opt/mssql mcr.microsoft.com/mssql/server:2022-latest
INFRAPULSE_DOCKER_NETWORK=infrapulse_dev INFRAPULSE_TEST_SQL='Server=infrapulse-sql,1433;User Id=sa;Password=InfraPulse_Dev_2026!;TrustServerCertificate=True' scripts/dotnet.sh test --project tests/InfraPulse.IntegrationTests

# Front end: install packages, production build, unit tests (38 tests, headless Chromium)
scripts/node.sh npm ci
scripts/node.sh npx ng build
scripts/node.sh npx ng test --watch=false
```

- Use the `docker network create` and `docker run` lines **only once**. Later, start the development database with
  `docker start infrapulse-sql`.
- `InfraPulse_Dev_2026!` is a development-only password for this throwaway database. Never use it anywhere else.
- Keep the single quotes around the values that contain `!`, or bash will report `event not found`.

The same tests run in GitHub Actions ([.github/workflows/ci.yml](.github/workflows/ci.yml)) on every pull request
and on every push to `main` or `chore/project-maintenance`. Results and coverage are recorded in [docs/testing.md](docs/testing.md).

---

## 13. Optional: HTTPS with a real domain

The local setup above uses plain HTTP and only works on your own computer. To serve InfraPulse to other people,
the stack includes **Caddy**, which provides HTTPS with free certificates from Let's Encrypt. This needs:

- a server, with ports **80 and 443** reachable from the internet;
- a **domain name** whose DNS record points at that server;
- `DOMAIN` and `ACME_EMAIL` in `.env` set to the real domain and a real email address, and `SECURE_COOKIES=true`;
- the start command **without** the HTTP file and without `web`, so that Caddy starts too:
  `docker compose up -d --build --wait`.

It does not work on a private network without a public domain. Read [docs/deployment.md](docs/deployment.md) in
full before doing this, especially its *Known gaps* section:
- password-reset emails are not sent yet;
- a privacy notice is needed;
- the app connects to the database as `sa`;
- anyone who can reach the site can register as a citizen.

---

## 14. About the project

### Technology

| Layer | Technology |
|---|---|
| Website | Angular 22 (standalone components, signals, zoneless), TypeScript 6, Bootstrap 5, Leaflet maps, Chart.js |
| API | ASP.NET Core Web API on .NET 10, Entity Framework Core 10 |
| Operations Portal | ASP.NET Core MVC / Razor (cookie sign-in, antiforgery, printable reports) |
| Database | SQL Server 2022 (Express edition by default) |
| Sign-in | ASP.NET Core Identity; 15-minute JWT access tokens; rotating HttpOnly refresh cookies |
| Photos | SkiaSharp: re-encodes uploads and removes location metadata |
| Logging | Serilog: console output plus daily JSON files |
| Tests | xUnit v3 (unit and SQL Server integration), Jasmine/Karma, Python acceptance scripts |
| Delivery | Docker, Docker Compose, nginx, Caddy, GitHub Actions |

### Roles

| Role | Can do | Cannot do |
|---|---|---|
| Citizen | Register; report issues with photos and a map location; track own complaints; request reopening (within 14 days of resolution, at most twice) | See other citizens' complaints or who the field worker is |
| Officer | Work their department's queue; call the citizen and log the call; verify, reject, prioritise, transfer, assign, review and reopen; department map and analytics; Operations Portal | Act on other departments' complaints |
| Field worker | Accept or decline assignments; start work; before and after photos; work log; submit for review | See citizen identity or unassigned complaints |
| Administrator | Create and manage staff accounts (sign out everywhere, unlock, reset password, deactivate, change role); ticket dashboard and routing to a handling officer; master data; resolution policies; audit trail; de-identified analytics | Open any complaint's details (privacy rule BR-37) |

**Complaint lifecycle:** `Submitted → Verified → Assigned → InProgress → PendingReview → Resolved`, with
`Rejected` and `Reopened` as the other possible states.

### How a request flows

```
Browser ──► http://localhost:8080 ──► web (nginx) ──┬─ /         → Angular website (static files)
                                                     ├─ /api      → api    ──┐
                                                     └─ /portal   → portal ──┴──► sql (SQL Server)
                                                                              └──► storage volume (photos, keys)
```

The browser only ever talks to `localhost:8080`. The names `api`, `portal` and `sql` exist only inside Docker's
private network.

On its first start, the API:
1. creates the database tables;
2. creates the four roles and the default resolution policies;
3. creates the first administrator from `.env`;
4. loads the starter master data.

It never overwrites data on later starts.

### Repository layout

```
backend/
  src/InfraPulse.Domain          entities, complaint state machine, domain rules
  src/InfraPulse.Application     use-case services, DTOs, validation
  src/InfraPulse.Infrastructure  EF Core and migrations, Identity, JWT, image processing, file storage, start-up set-up
  src/InfraPulse.Api             REST API
  src/InfraPulse.Portal          MVC/Razor Operations Portal
  tests/                         unit and integration tests
frontend/                        Angular website
seed/master-data.json            starter departments, wards and categories
deploy/                          Dockerfiles, nginx and Caddy configuration
docker-compose.yml               the full stack (HTTPS mode)
docker-compose.http.yml          local HTTP settings (used together with docker-compose.yml)
.env.example                     settings template (copy to .env)
scripts/                         test scripts and the dotnet/node Docker helpers
tools/                           development image for the front-end tests
docs/                            detailed documentation
TRACEABILITY.md                  requirement and evidence mapping
```

### Further documentation

- [Architecture](docs/architecture.md): layers, lifecycle, security model, data model, every API endpoint
- [Deployment](docs/deployment.md): server deployment with HTTPS, backups, operations, known gaps
- [Testing and evidence](docs/testing.md)
- [AWS reference architecture](docs/aws-reference.md) (documentation only, not used)
- [Microservices comparison](docs/microservices-comparison.md)
- [Traceability](TRACEABILITY.md): milestones, completion by level, verification status
- [Formal acceptance checklist](docs/acceptance-checklist.md): SRS sign-off, peer review, accessibility audit, demonstration, HCL matrix
