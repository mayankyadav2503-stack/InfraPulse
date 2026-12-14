"""Shared setup for the InfraPulse smoke scripts.

A fresh deployment has no users except the bootstrap administrator, so the smoke scripts create their own accounts
through the real API, exactly as people would: the administrator creates staff accounts (each with a one-time
password that is changed at first sign-in) and citizens register themselves.

Every run uses a unique suffix, so the scripts can run repeatedly. They create accounts and complaints: run them
against a test or staging stack, never against a live deployment with real citizens.

Environment:
  ADMIN_EMAIL               bootstrap administrator email           (default admin@infrapulse.example)
  ADMIN_BOOTSTRAP_PASSWORD  bootstrap password from .env            (default ChangeMe-Admin-2026)
  ADMIN_PASSWORD            password the scripts set for the admin  (default Admin-Secure-2026)
  SMOKE_EMAIL_DOMAIN        domain for generated accounts           (default smoke.test, a reserved test domain)
"""
import json
import os
import time
import urllib.error
import urllib.request
import uuid

ADMIN_EMAIL = os.environ.get("ADMIN_EMAIL", "admin@infrapulse.example")
ADMIN_BOOTSTRAP_PW = os.environ.get("ADMIN_BOOTSTRAP_PASSWORD", "ChangeMe-Admin-2026")
ADMIN_PW = os.environ.get("ADMIN_PASSWORD", "Admin-Secure-2026")
DOMAIN = os.environ.get("SMOKE_EMAIL_DOMAIN", "smoke.test")


def api(origin, method, path, body=None, token=None):
    """JSON call to the API; returns (status, payload). Waits once if the auth rate limit (429) is hit."""
    for attempt in (1, 2):
        headers = {"Content-Type": "application/json"}
        if token:
            headers["Authorization"] = f"Bearer {token}"
        data = json.dumps(body).encode() if body is not None else None
        req = urllib.request.Request(origin + path, data=data, method=method, headers=headers)
        try:
            with urllib.request.urlopen(req) as r:
                raw, status = r.read(), r.status
        except urllib.error.HTTPError as e:
            raw, status = e.read(), e.code
        if status == 429 and attempt == 1:
            print("  ...  auth rate limit reached, waiting 61 s")
            time.sleep(61)
            continue
        try:
            return status, json.loads(raw) if raw else None
        except ValueError:
            return status, None


def _must(status, payload, expected, what):
    if status != expected:
        raise SystemExit(f"SETUP FAILED: {what} -> {status} {payload}")
    return payload


def admin_token(origin):
    """Signs in the administrator; on a fresh stack this also replaces the bootstrap password.

    Returns (token, gated): gated is True/False when the bootstrap password was used (whether the API blocked the
    admin until the password change), None when the password had already been changed by an earlier run."""
    s, p = api(origin, "POST", "/api/auth/login", {"email": ADMIN_EMAIL, "password": ADMIN_BOOTSTRAP_PW})
    if s == 200:
        # Bootstrap admin ko password badalne se pehle koi admin endpoint nahi milna chahiye (403 expected).
        gated = api(origin, "GET", "/api/admin/users", token=p["accessToken"])[0] == 403
        s, p = api(origin, "POST", "/api/auth/change-password",
                   {"currentPassword": ADMIN_BOOTSTRAP_PW, "newPassword": ADMIN_PW}, p["accessToken"])
        return _must(s, p, 200, "admin changes the bootstrap password")["accessToken"], gated
    s, p = api(origin, "POST", "/api/auth/login", {"email": ADMIN_EMAIL, "password": ADMIN_PW})
    return _must(s, p, 200, f"admin sign-in as {ADMIN_EMAIL}")["accessToken"], None


def provision(origin):
    """Creates two officers, two field workers and two citizens. Returns (accounts, admin_token, gated)."""
    run = uuid.uuid4().hex[:6]
    password = f"Smoke-Pass-{run}-26"
    adm, gated = admin_token(origin)
    lookups = _must(*api(origin, "GET", "/api/lookups", token=adm), 200, "lookups")
    dept = {d["code"]: d["id"] for d in lookups["departments"]}
    if "ROADS" not in dept or "WATER" not in dept:
        raise SystemExit("SETUP FAILED: the ROADS and WATER departments from seed/master-data.json are missing")

    accounts = {}
    staff = [
        ("officer_roads", "Test Officer Roads", "Officer", "ROADS"),
        ("officer_water", "Test Officer Water", "Officer", "WATER"),
        ("worker_roads1", "Test Worker Asphalt", "FieldWorker", "ROADS"),
        ("worker_roads2", "Test Worker Builder", "FieldWorker", "ROADS"),
    ]
    for key, base_name, role, code in staff:
        # Naam mein bhi run suffix: scripts workers ko naam se chunti hain, aur dobara chalane par purane run ka
        # same-naam wala account pick ho jaata (assignment galat worker ko chala jaata).
        name = f"{base_name} {run}"
        email = f"{key.replace('_', '.')}.{run}@{DOMAIN}"
        temp = f"Tmp-{run}-Start-1a"
        _must(*api(origin, "POST", "/api/admin/users", {"fullName": name, "email": email, "role": role,
                                                       "departmentId": dept[code], "temporaryPassword": temp}, adm),
              201, f"admin creates {role} {email}")
        s, p = api(origin, "POST", "/api/auth/login", {"email": email, "password": temp})
        token = _must(s, p, 200, f"first sign-in of {email}")["accessToken"]
        _must(*api(origin, "POST", "/api/auth/change-password", {"currentPassword": temp, "newPassword": password}, token),
              200, f"{email} replaces the temporary password")
        accounts[key] = {"email": email, "password": password, "name": name, "phone": None}

    for i, key in enumerate(("citizen1", "citizen2"), start=1):
        email = f"{key}.{run}@{DOMAIN}"
        # +91 5xxxx xxxxx: India mein mobile numbers 6-9 se shuru hote hain, isliye yeh range kisi tak nahi pahunchti.
        phone = f"+91 50000 0010{i}"
        name = f"Test Citizen {i} {run}"
        _must(*api(origin, "POST", "/api/auth/register", {"fullName": name, "email": email, "password": password,
                                                          "phoneNumber": phone}),
              201, f"citizen registers {email}")
        accounts[key] = {"email": email, "password": password, "name": name, "phone": phone}

    print(f"  setup: created 4 staff accounts and 2 citizens (run {run})")
    return accounts, adm, gated
