#!/usr/bin/env python3
"""
InfraPulse end-to-end API smoke test.

Exercises the full complaint workflow plus key security boundaries against a running stack.
Usage:  python scripts/smoke_test.py [base_url]      (default http://localhost:5080)
Creates its own accounts and complaints (see smoke_setup.py): run it against a test or staging stack only.
"""
import io
import json
import os
import struct
import sys
import urllib.error
import urllib.request
import uuid
import zlib

from smoke_setup import ADMIN_EMAIL, provision

BASE = (sys.argv[1] if len(sys.argv) > 1 else "http://localhost:5080").rstrip("/")
passed = failed = 0


def call(method, path, token=None, body=None, files=None, expect=None, cookie=None):
    headers = {}
    data = None
    if token:
        headers["Authorization"] = f"Bearer {token}"
    if cookie:
        headers["Cookie"] = cookie
    if files is not None:
        boundary = uuid.uuid4().hex
        parts = []
        for name, (filename, content, ctype) in files.items():
            parts.append(f"--{boundary}\r\nContent-Disposition: form-data; name=\"{name}\"; filename=\"{filename}\"\r\n"
                         f"Content-Type: {ctype}\r\n\r\n".encode() + content + b"\r\n")
        data = b"".join(parts) + f"--{boundary}--\r\n".encode()
        headers["Content-Type"] = f"multipart/form-data; boundary={boundary}"
    elif body is not None:
        data = json.dumps(body).encode()
        headers["Content-Type"] = "application/json"
    req = urllib.request.Request(BASE + path, data=data, method=method, headers=headers)
    try:
        with urllib.request.urlopen(req) as r:
            status, raw, hdrs = r.status, r.read(), r.headers
    except urllib.error.HTTPError as e:
        status, raw, hdrs = e.code, e.read(), e.headers
    payload = None
    if raw and (hdrs.get("Content-Type") or "").find("json") >= 0:
        payload = json.loads(raw)
    if expect is not None:
        check(status == expect, f"{method} {path} -> {status} (expected {expect})", payload if status != expect else None)
    return status, payload, hdrs


def check(cond, label, detail=None):
    global passed, failed
    if cond:
        passed += 1
        print(f"  PASS  {label}")
    else:
        failed += 1
        print(f"  FAIL  {label}  {json.dumps(detail)[:400] if detail else ''}")


def login(key):
    acc = ACC[key]
    s, p, h = call("POST", "/api/auth/login", body={"email": acc["email"], "password": acc["password"]})
    assert s == 200, f"login failed for {acc['email']}: {s} {p}"
    return p["accessToken"], h.get("Set-Cookie", "").split(";")[0]


def png_with_text_chunk():
    """Tiny 4x4 PNG carrying a tEXt metadata chunk (stands in for embedded metadata)."""
    def chunk(t, d):
        return struct.pack(">I", len(d)) + t + d + struct.pack(">I", zlib.crc32(t + d) & 0xffffffff)
    raw = b"".join(b"\x00" + b"\xff\x00\x00" * 4 for _ in range(4))
    return (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", 4, 4, 8, 2, 0, 0, 0))
            + chunk(b"tEXt", b"GPS\x0012.3456,78.9012") + chunk(b"IDAT", zlib.compress(raw)) + chunk(b"IEND", b""))


print(f"InfraPulse smoke test against {BASE}\n")

print("[setup]")
ACC, adm, gated = provision(BASE)

print("[auth]")
call("GET", "/health", expect=200)
call("GET", "/api/officer/dashboard", expect=401)
s, p, _ = call("POST", "/api/auth/login", body={"email": ACC["citizen1"]["email"], "password": "wrong-password"})
check(s == 401 and p.get("code") == "invalid_credentials", "bad password is rejected generically")
cit, cit_cookie = login("citizen1")
off, _ = login("officer_roads")
wrk, _ = login("worker_roads1")
s, p, h = call("POST", "/api/auth/refresh", cookie=cit_cookie)
check(s == 200 and p.get("accessToken"), "refresh cookie rotates and issues a new access token")
new_cookie = h.get("Set-Cookie", "").split(";")[0]
s, _, _ = call("POST", "/api/auth/refresh", cookie=cit_cookie)
check(s == 401, "re-using a rotated refresh token is rejected (reuse detection)")
s, _, _ = call("POST", "/api/auth/refresh", cookie=new_cookie)
check(s == 401, "reuse detection revoked the whole token family")
cit, _ = login("citizen1")

print("\n[role isolation]")
call("GET", "/api/officer/complaints", token=cit, expect=403)
call("GET", "/api/admin/users", token=off, expect=403)
call("GET", "/api/worker/assignments", token=off, expect=403)
call("POST", "/api/complaints", token=off, body={}, expect=403)

print("\n[citizen submits]")
s, lookups, _ = call("GET", "/api/lookups", token=cit, expect=200)
pothole = next(c for c in lookups["categories"] if c["name"] == "Pothole")
ward = lookups["wards"][0]
call("POST", "/api/complaints", token=cit, body={"title": "x", "description": "short", "categoryId": pothole["id"],
     "wardId": ward["id"], "latitude": 1.0, "longitude": 1.0}, expect=400)
s, created, _ = call("POST", "/api/complaints", token=cit, expect=201, body={
    "title": "Smoke test pothole", "description": "Smoke-test complaint about a pothole.",
    "categoryId": pothole["id"], "wardId": ward["id"], "latitude": 26.8491, "longitude": 80.94811,
    "addressText": "Smoke test street"})
cid = created["id"]
check(created["complaintNumber"].startswith("IP-") and created["status"] == "Submitted", f"complaint {created['complaintNumber']} created as Submitted")
s, photo, _ = call("POST", f"/api/complaints/{cid}/photos", token=cit, files={"file": ("p.png", png_with_text_chunk(), "image/png")}, expect=201)
s, _, h = call("GET", f"/api/photos/{photo['id']}", token=cit)
check(s == 200 and h.get("Content-Type") == "image/jpeg", "uploaded photo is re-encoded as JPEG")
call("POST", f"/api/complaints/{cid}/photos", token=cit, files={"file": ("x.png", b"not an image at all", "image/png")}, expect=400)
other, _ = login("citizen2")
call("GET", f"/api/complaints/{cid}", token=other, expect=404)
call("GET", f"/api/photos/{photo['id']}", token=other, expect=404)

print("\n[officer verifies and assigns]")
s, detail, _ = call("GET", f"/api/officer/complaints/{cid}", token=off, expect=200)
stale = detail["rowVersion"]
call("POST", f"/api/officer/complaints/{cid}/verify", token=off, body={"priority": "High", "rowVersion": stale}, expect=204)
call("POST", f"/api/officer/complaints/{cid}/verify", token=off, body={"priority": "High"}, expect=409)
call("PUT", f"/api/officer/complaints/{cid}/priority", token=off, body={"priority": "Critical", "rowVersion": stale}, expect=409)
s, workers, _ = call("GET", f"/api/officer/complaints/{cid}/eligible-workers", token=off, expect=200)
w1 = next(w for w in workers if w["fullName"] == ACC["worker_roads1"]["name"])
call("POST", f"/api/officer/complaints/{cid}/assign", token=off, body={"workerId": w1["id"], "note": "Urgent"}, expect=204)
water_off, _ = login("officer_water")
call("GET", f"/api/officer/complaints/{cid}", token=water_off, expect=404)

print("\n[worker declines -> status restored, reassign, accept, work, submit]")
s, assignments, _ = call("GET", "/api/worker/assignments", token=wrk, expect=200)
aid = next(a["assignmentId"] for a in assignments if a["complaintId"] == cid)
call("POST", f"/api/worker/assignments/{aid}/decline", token=wrk, body={"reason": "On leave today"}, expect=204)
s, d, _ = call("GET", f"/api/officer/complaints/{cid}", token=off)
check(d["status"] == "Verified", "decline restores pre-assignment status (Verified)")
call("POST", f"/api/officer/complaints/{cid}/assign", token=off, body={"workerId": w1["id"]}, expect=204)
s, assignments, _ = call("GET", "/api/worker/assignments", token=wrk)
aid = next(a["assignmentId"] for a in assignments if a["complaintId"] == cid and a["status"] == "Pending")
w2, _ = login("worker_roads2")
call("GET", f"/api/worker/assignments/{aid}", token=w2, expect=404)
call("POST", f"/api/worker/assignments/{aid}/start", token=wrk, expect=409)
call("POST", f"/api/worker/assignments/{aid}/accept", token=wrk, expect=204)
call("POST", f"/api/worker/assignments/{aid}/accept", token=wrk, expect=409)
call("POST", f"/api/worker/assignments/{aid}/start", token=wrk, expect=204)
s, wd, _ = call("GET", f"/api/worker/assignments/{aid}", token=wrk, expect=200)
check("citizen" not in json.dumps(wd).lower(), "worker view contains no citizen identity")
call("POST", f"/api/worker/assignments/{aid}/logs", token=wrk, body={"note": "Cold-mix patch applied"}, expect=201)
call("POST", f"/api/worker/assignments/{aid}/submit", token=wrk, body={}, expect=409)
call("POST", f"/api/worker/assignments/{aid}/photos?kind=After", token=wrk, files={"file": ("a.png", png_with_text_chunk(), "image/png")}, expect=201)
call("POST", f"/api/worker/assignments/{aid}/submit", token=wrk, body={"note": "Done"}, expect=204)

print("\n[officer review: return, then approve]")
call("POST", f"/api/officer/complaints/{cid}/review", token=off, body={"approve": False}, expect=409)
call("POST", f"/api/officer/complaints/{cid}/review", token=off, body={"approve": False, "note": "Edges not sealed"}, expect=204)
call("POST", f"/api/worker/assignments/{aid}/submit", token=wrk, body={"note": "Edges sealed"}, expect=204)
call("POST", f"/api/officer/complaints/{cid}/review", token=off, body={"approve": True, "note": "Good"}, expect=204)
s, cd, _ = call("GET", f"/api/complaints/{cid}", token=cit, expect=200)
check(cd["status"] == "Resolved" and cd["canRequestReopen"], "citizen sees Resolved and may request reopening")
check(ACC["worker_roads1"]["name"] not in json.dumps(cd), "citizen view does not disclose worker identity")
check([h["toStatus"] for h in cd["history"]][:3] == ["Submitted", "Verified", "Assigned"], "lifecycle history recorded")

print("\n[reopening]")
s, rr, _ = call("POST", f"/api/complaints/{cid}/reopen-requests", token=cit, body={"reason": "Pothole has reappeared after rain"}, expect=201)
call("POST", f"/api/complaints/{cid}/reopen-requests", token=cit, body={"reason": "Pothole has reappeared after rain"}, expect=409)
call("POST", f"/api/officer/reopen-requests/{rr['id']}/decide", token=off, body={"approve": True, "note": "Will re-inspect"}, expect=204)
s, d, _ = call("GET", f"/api/officer/complaints/{cid}", token=off)
check(d["status"] == "Reopened" and d["reopenCount"] == 1, "complaint reopened")

print("\n[maps & analytics privacy]")
# Citizen ke map par doosron ki sirf verified complaints anonymous dots ki tarah dikhti hain, isliye citizen2 ki ek
# complaint verify karte hain; fresh stack par warna koi public marker hota hi nahi.
s, other_c, _ = call("POST", "/api/complaints", token=other, expect=201, body={
    "title": "Smoke test streetlight", "description": "Smoke-test complaint from a second citizen.",
    "categoryId": pothole["id"], "wardId": ward["id"], "latitude": 26.85123, "longitude": 80.94567})
s, od2, _ = call("GET", f"/api/officer/complaints/{other_c['id']}", token=off)
call("POST", f"/api/officer/complaints/{other_c['id']}/verify", token=off, body={"priority": "Low", "rowVersion": od2["rowVersion"]}, expect=204)
s, markers, _ = call("GET", "/api/map/complaints", token=cit, expect=200)
public = [m for m in markers if not m["isPrecise"]]
check(public and all(m["id"] is None and m["title"] is None for m in public), "citizen public markers carry no identifiers")
check(all(round(m["latitude"], 3) == m["latitude"] for m in public), "citizen public markers are coarsened")
call("GET", "/api/analytics/summary", token=off, expect=200)
call("GET", "/api/analytics/summary", token=cit, expect=403)

print("\n[administrator (BR-37)]")
if gated is None:
    print("  (admin password was already changed by an earlier run; bootstrap gate check skipped)")
else:
    check(gated, "bootstrap admin is blocked until the password is changed")
call("GET", "/api/admin/users", token=adm, expect=200)
call("GET", f"/api/officer/complaints/{cid}", token=adm, expect=403)
call("GET", f"/api/complaints/{cid}", token=adm, expect=403)
call("GET", f"/api/photos/{photo['id']}", token=adm, expect=403)
call("GET", "/api/map/complaints", token=adm, expect=403)
s, an, _ = call("GET", "/api/analytics/summary", token=adm, expect=200)
check(an["workload"] is None, "admin analytics has no worker workload/names")
s, audit, _ = call("GET", "/api/admin/audit?pageSize=100", token=adm, expect=200)
check(all("Smoke test" not in json.dumps(e) for e in audit["items"]), "audit trail contains no complaint content")

print("\n[ticket routing + citizen call]")
s, dash, _ = call("GET", "/api/admin/tickets/dashboard", token=adm, expect=200)
check(dash["total"] >= 1 and len(dash["byDepartment"]) > 0, f"admin ticket dashboard: {dash['open']} open, {dash['unassigned']} not routed")
s, tickets, _ = call("GET", f"/api/admin/tickets?number={created['complaintNumber']}", token=adm, expect=200)
raw = json.dumps(tickets)
check(len(tickets["items"]) == 1 and "Smoke test" not in raw and ACC["citizen1"]["name"] not in raw and "latitude" not in raw,
      "admin ticket list is de-identified (no title, citizen or location)")
s, users, _ = call("GET", f"/api/admin/users?search={ACC['officer_roads']['email']}", token=adm, expect=200)
s, wusers, _ = call("GET", f"/api/admin/users?search={ACC['officer_water']['email']}", token=adm, expect=200)
call("PUT", f"/api/admin/tickets/{cid}/handling-officer", token=adm, body={"officerId": wusers["items"][0]["id"]}, expect=400)
call("PUT", f"/api/admin/tickets/{cid}/handling-officer", token=adm, body={"officerId": users["items"][0]["id"]}, expect=204)
call("POST", f"/api/officer/complaints/{cid}/calls", token=adm, body={"outcome": "Answered"}, expect=403)
s, od, _ = call("GET", f"/api/officer/complaints/{cid}", token=off, expect=200)
check(od["canLogCalls"] and od["citizenPhone"] == ACC["citizen1"]["phone"], "handling officer sees the citizen's phone number")
call("POST", f"/api/officer/complaints/{cid}/calls", token=off, body={"outcome": "Answered", "notes": "Smoke call note"}, expect=201)
s, cd, _ = call("GET", f"/api/complaints/{cid}", token=cit, expect=200)
check(len(cd["officerCalls"]) == 1 and "Smoke call note" not in json.dumps(cd), "citizen sees the call outcome but not the notes")
s, audit, _ = call("GET", "/api/admin/audit?eventType=complaint.citizen_called", token=adm, expect=200)
check(audit["totalCount"] >= 1 and "Smoke call note" not in json.dumps(audit), "call is audited without notes")

print("\n[profiles and account monitoring]")
s, me, _ = call("GET", "/api/profile", token=cit, expect=200)
check(me["role"] == "Citizen" and me["email"] == ACC["citizen1"]["email"], "citizen sees own profile")
call("PUT", "/api/profile", token=cit, body={"fullName": me["fullName"], "phoneNumber": "not a phone"}, expect=400)
s, me2, _ = call("PUT", "/api/profile", token=cit, body={"fullName": me["fullName"], "phoneNumber": me["phoneNumber"]}, expect=200)
check(me2["phoneNumber"] == me["phoneNumber"], "citizen saves profile")
s, users, _ = call("GET", f"/api/admin/users?search={ACC['officer_roads']['email']}", token=adm, expect=200)
s, ud, _ = call("GET", f"/api/admin/users/{users['items'][0]['id']}", token=adm, expect=200)
check(ud["lastSignInAt"] and any(w["label"] == "Open tickets handled" for w in ud["workload"]), "admin monitors an officer account")
check("Smoke" not in json.dumps(ud) and "entityId" not in json.dumps(ud), "account monitoring carries no complaint content or record ids")
call("GET", f"/api/admin/users/{users['items'][0]['id']}", token=off, expect=403)

print(f"\n{passed} passed, {failed} failed")
sys.exit(1 if failed else 0)
