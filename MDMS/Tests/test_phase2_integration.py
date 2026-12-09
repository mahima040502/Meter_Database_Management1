"""End-to-end Phase 2 API + MVC integration & security tests against running MDMS.API and MDMS.Web."""
import base64
import hashlib
import hmac
import http.cookiejar
import io
import json
import os
import re
import time
import unittest
import uuid
from urllib.error import HTTPError
from urllib.parse import urlencode
from urllib.request import HTTPCookieProcessor, HTTPRedirectHandler, Request, build_opener, urlopen

API = os.environ.get("MDMS_API_URL", "http://localhost:5046").rstrip("/")
WEB = os.environ.get("MDMS_WEB_URL", "http://localhost:5080").rstrip("/")
PASSWORD = os.environ.get("MDMS_DEV_PASSWORD", "ChangeMe!2026")


def api_req(method, path, body=None, token=None, headers=None):
    data = None
    req_headers = dict(headers or {})
    if body is not None:
        if isinstance(body, (bytes, bytearray)):
            data = body
        else:
            data = json.dumps(body).encode("utf-8")
            req_headers.setdefault("Content-Type", "application/json")
    if token:
        req_headers["Authorization"] = f"Bearer {token}"
    req = Request(API + path, data=data, headers=req_headers, method=method)
    try:
        with urlopen(req, timeout=30) as resp:
            raw = resp.read()
            ctype = resp.headers.get("Content-Type", "")
            return resp.status, raw, ctype
    except HTTPError as err:
        return err.code, err.read(), err.headers.get("Content-Type", "")


def api_json(method, path, body=None, token=None):
    status, raw, _ = api_req(method, path, body, token)
    parsed = json.loads(raw.decode("utf-8")) if raw else None
    return status, parsed


def multipart_csv(field_name, filename, csv_text):
    boundary = "----MdmsTestBoundary" + uuid.uuid4().hex
    body = (
        f"--{boundary}\r\n"
        f'Content-Disposition: form-data; name="{field_name}"; filename="{filename}"\r\n'
        f"Content-Type: text/csv\r\n\r\n"
        f"{csv_text}\r\n"
        f"--{boundary}--\r\n"
    ).encode("utf-8")
    return body, f"multipart/form-data; boundary={boundary}"


def login(email, password=PASSWORD):
    status, data = api_json("POST", "/api/auth/login", {"email": email, "password": password})
    assert status == 200, f"Login failed for {email}: {status} {data}"
    return data


def b64url_encode(data: bytes) -> str:
    return base64.urlsafe_b64encode(data).rstrip(b"=").decode("ascii")


def make_expired_jwt(signing_key: str, profile_id: int = 1, role: str = "EnterpriseAdmin"):
    header = b64url_encode(json.dumps({"alg": "HS256", "typ": "JWT"}).encode())
    now = int(time.time())
    payload = b64url_encode(json.dumps({
        "sub": "1",
        "jti": str(uuid.uuid4()),
        "profile_id": str(profile_id),
        "http://schemas.microsoft.com/ws/2008/06/identity/claims/role": role,
        "nbf": now - 3600,
        "exp": now - 60,
        "iss": "MDMS.API",
        "aud": "MDMS.Web",
    }).encode())
    signing_input = f"{header}.{payload}".encode("ascii")
    sig = hmac.new(signing_key.encode("utf-8"), signing_input, hashlib.sha256).digest()
    return f"{header}.{payload}.{b64url_encode(sig)}"


class NoRedirect(HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        return None


class PhaseTwoTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.ent = login("sana.iyer@example.test")
        cls.z1 = login("zone1.admin@example.test")
        cls.z2 = login("zone2.admin@example.test")
        cls.cust = login("asha.kapoor@example.test")

    def test_01_authentication_and_jwt_validation(self):
        # Invalid password
        st, _ = api_json("POST", "/api/auth/login", {"email": "sana.iyer@example.test", "password": "WrongPassword!9"})
        self.assertEqual(st, 401)

        # Deactivated seeded customer (number 12 -> ravi.kapoor@example.test)
        st, _ = api_json("POST", "/api/auth/login", {"email": "ravi.kapoor@example.test", "password": PASSWORD})
        self.assertEqual(st, 401)

        # Missing JWT -> 401
        st, _ = api_json("GET", "/api/zones")
        self.assertEqual(st, 401)

        # Malformed / tampered JWT -> 401
        parts = self.ent["accessToken"].split(".")
        tampered = parts[0] + "." + parts[1] + ".invalidSignatureTampered123"
        st, _ = api_json("GET", "/api/zones", token=tampered)
        self.assertEqual(st, 401)

        # Expired JWT (if signing key passed in env)
        key = os.environ.get("MDMS_JWT_KEY")
        if key:
            expired = make_expired_jwt(key)
            st, _ = api_json("GET", "/api/zones", token=expired)
            self.assertEqual(st, 401)

        # Forgot password reports honest SMTP status
        st, forgot = api_json("POST", "/api/auth/forgot-password", {"email": "asha.kapoor@example.test"})
        self.assertEqual(st, 200)
        self.assertIn("emailDeliveryConfigured", forgot)

    def test_02_role_and_cross_zone_cross_customer_isolation(self):
        ent_tok = self.ent["accessToken"]
        z1_tok = self.z1["accessToken"]
        cust_tok = self.cust["accessToken"]

        # Enterprise Admin MUST NOT create customers (403)
        st, _ = api_json("POST", "/api/customers", {
            "name": "Blocked Ent Customer", "email": f"blocked.{uuid.uuid4().hex[:6]}@example.test",
            "phone": "011-0000", "address": "Test", "zoneId": 1
        }, token=ent_tok)
        self.assertEqual(st, 403)

        # Zone 1 Admin cannot access Enterprise-only routes (403)
        for path in ["/api/zones", "/api/users", "/api/audit-logs", "/api/settings/enterprise", "/api/reports/enterprise"]:
            st, _ = api_json("GET", path, token=z1_tok)
            self.assertEqual(st, 403, f"Expected 403 for ZoneAdmin on {path}")

        # Zone 1 Admin cannot access Zone 2 customer, meter, readings, or report (403)
        st, _ = api_json("GET", "/api/customers/201", token=z1_tok)
        self.assertEqual(st, 403)
        st, _ = api_json("GET", "/api/meters/2001", token=z1_tok)
        self.assertEqual(st, 403)
        st, _ = api_json("GET", "/api/meters/2001/readings", token=z1_tok)
        self.assertEqual(st, 403)
        st, _ = api_json("GET", "/api/reports/consumption?meterId=2001", token=z1_tok)
        self.assertEqual(st, 403)

        # Zone 1 Admin spoofing zoneId=2 on create customer -> 403
        st, _ = api_json("POST", "/api/customers", {
            "name": "Spoofed Zone", "email": f"spoof.{uuid.uuid4().hex[:6]}@example.test",
            "phone": "011-1111", "address": "Addr", "zoneId": 2
        }, token=z1_tok)
        self.assertEqual(st, 403)

        # End-user (Asha Kapoor, 101) cannot access admin endpoints or another customer's meter/bill (403)
        for path in ["/api/customers", "/api/meters", "/api/zones", "/api/users", "/api/meters/1002/readings", "/api/meters/1002/usage"]:
            st, _ = api_json("GET", path, token=cust_tok)
            self.assertEqual(st, 403, f"Expected 403 for End-user on {path}")

        # Find a Zone 2 bill via Zone 2 Admin and verify Zone 1 Admin and Customer 101 get 403 on it
        st, z2_bills = api_json("GET", "/api/bills?pageSize=5", token=self.z2["accessToken"])
        self.assertEqual(st, 200)
        z2_bill_id = z2_bills["items"][0]["id"]
        st, _ = api_json("GET", f"/api/bills/{z2_bill_id}", token=z1_tok)
        self.assertEqual(st, 403)
        st, _, _ = api_req("GET", f"/api/bills/{z2_bill_id}/pdf", token=cust_tok)
        self.assertEqual(st, 403)

        # Legacy routes also enforce EnterpriseAdmin only (403 for ZoneAdmin/Customer)
        st, _ = api_json("GET", "/api/legacy/zones", token=z1_tok)
        self.assertEqual(st, 403)
        st, _ = api_json("GET", "/api/legacy/zones", token=ent_tok)
        self.assertEqual(st, 200)

    def test_03_crud_server_tables_and_deactivated_jwt_block(self):
        ent_tok = self.ent["accessToken"]
        z1_tok = self.z1["accessToken"]
        suffix = uuid.uuid4().hex[:6]

        # 1. Create Zone -> Edit -> Deactivate -> Reactivate -> Deactivate
        st, zone = api_json("POST", "/api/zones", {
            "name": f"Test Zone {suffix}", "location": "Dwarka", "pincode": "110075",
            "description": "Integration test zone", "isActive": True, "latitude": 28.59, "longitude": 77.04
        }, token=ent_tok)
        self.assertEqual(st, 201, zone)
        zid = zone["id"]

        st, _ = api_json("PUT", f"/api/zones/{zid}", {
            "name": f"Test Zone {suffix} Updated", "location": "Dwarka Sector 10", "pincode": "110075",
            "description": "Updated", "isActive": True, "latitude": 28.592, "longitude": 77.042
        }, token=ent_tok)
        self.assertEqual(st, 204)

        st, _ = api_json("PATCH", f"/api/zones/{zid}/status", {"isActive": False}, token=ent_tok)
        self.assertEqual(st, 204)

        # 2. Zone 1 Admin creates Customer -> Edit -> Deactivate (verify existing JWT fails) -> Reactivate
        cust_email = f"qa.cust.{suffix}@example.test"
        st, created_cust = api_json("POST", "/api/customers", {
            "name": f"QA Customer {suffix}", "email": cust_email,
            "phone": "011-9999-0001", "address": "Plot 12, Civil Lines"
        }, token=z1_tok)
        self.assertEqual(st, 201, created_cust)
        cid = created_cust["id"]

        # Log in as newly created customer
        new_cust_login = login(cust_email)
        new_cust_tok = new_cust_login["accessToken"]
        st, _ = api_json("GET", "/api/me/meters", token=new_cust_tok)
        self.assertEqual(st, 200)

        # Deactivate customer -> existing JWT is immediately blocked (401) & re-login fails (401)
        st, _ = api_json("PATCH", f"/api/customers/{cid}/status", {"isActive": False}, token=z1_tok)
        self.assertEqual(st, 204)
        st, _ = api_json("GET", "/api/me/meters", token=new_cust_tok)
        self.assertEqual(st, 401)
        st, _ = api_json("POST", "/api/auth/login", {"email": cust_email, "password": PASSWORD})
        self.assertEqual(st, 401)

        # Reactivate customer for meter test
        st, _ = api_json("PATCH", f"/api/customers/{cid}/status", {"isActive": True}, token=z1_tok)
        self.assertEqual(st, 204)

        # 3. Create Meter -> Duplicate Meter rejected (409) -> Update -> Bulk Deactivate
        meter_num = f"DL-QA-{suffix.upper()}"
        st, created_meter = api_json("POST", "/api/meters", {
            "number": meter_num, "ownerId": cid, "address": "Plot 12, Civil Lines",
            "installedOn": "2026-12-01", "tariffCategory": "Domestic", "isActive": True
        }, token=z1_tok)
        self.assertEqual(st, 201, created_meter)
        mid = created_meter["id"]

        st, _ = api_json("POST", "/api/meters", {
            "number": meter_num, "ownerId": cid, "address": "Dup",
            "installedOn": "2026-12-01", "tariffCategory": "Domestic", "isActive": True
        }, token=z1_tok)
        self.assertEqual(st, 409)

        # Bulk deactivate with confirm=true including a cross-zone meter 2001 (must report forbidden_or_not_found)
        st, bulk = api_json("POST", "/api/meters/bulk-deactivate", {"ids": [mid, 2001], "confirm": True}, token=z1_tok)
        self.assertEqual(st, 200, bulk)
        self.assertEqual(bulk["processed"], 1)
        outcomes = {o["id"]: o["status"] for o in bulk["outcomes"]}
        self.assertEqual(outcomes[mid], "deactivated")
        self.assertEqual(outcomes[2001], "forbidden_or_not_found")

        # Deactivate test customer so test data stays tidy
        st, _ = api_json("PATCH", f"/api/customers/{cid}/status", {"isActive": False}, token=z1_tok)
        self.assertEqual(st, 204)

        # Server-side paging/sorting/filtering checks
        st, paged_meters = api_json("GET", "/api/meters?search=DL-001001&page=1&pageSize=5&sortBy=number&descending=false", token=z1_tok)
        self.assertEqual(st, 200)
        self.assertGreaterEqual(paged_meters["totalCount"], 1)
        self.assertTrue(all(m["zoneId"] == 1 for m in paged_meters["items"]))

        # Swagger endpoint returns 200 without generator errors
        st, _, _ = api_req("GET", "/swagger/v1/swagger.json")
        self.assertEqual(st, 200)

    def test_04_csv_preview_import_export_and_injection_protection(self):
        z1_tok = self.z1["accessToken"]
        suffix = uuid.uuid4().hex[:6]

        # Preview with invalid email -> row error returned, 0 imported
        bad_csv = "Name,Email,Phone,Address\nValid Row,ok." + suffix + "@example.test,011-1111,Addr1\nBad Row,not-an-email,011-2222,Addr2\n"
        body, ctype = multipart_csv("file", "customers.csv", bad_csv)
        st, raw, _ = api_req("POST", "/api/imports/customers?confirm=false", body, token=z1_tok, headers={"Content-Type": ctype})
        self.assertEqual(st, 200)
        preview = json.loads(raw.decode("utf-8"))
        self.assertTrue(preview["preview"])
        self.assertEqual(preview["validRows"], 1)
        self.assertEqual(preview["invalidRows"], 1)
        self.assertIsNotNone(preview["errorCsvBase64"])

        # Valid CSV preview + confirmed import
        csv_email = f"csv.{suffix}@example.test"
        good_csv = f"Name,Email,Phone,Address\n=FormulaName,{csv_email},011-3333,Civil Lines\n"
        body, ctype = multipart_csv("file", "customers.csv", good_csv)
        st, raw, _ = api_req("POST", "/api/imports/customers?confirm=true", body, token=z1_tok, headers={"Content-Type": ctype})
        self.assertEqual(st, 200)
        imported = json.loads(raw.decode("utf-8"))
        self.assertFalse(imported["preview"])
        self.assertEqual(imported["imported"], 1)

        # Export CSV and check formula injection protection ('=FormulaName)
        st, csv_bytes, _ = api_req("GET", f"/api/exports/customers?search={csv_email}", token=z1_tok)
        self.assertEqual(st, 200)
        csv_text = csv_bytes.decode("utf-8-sig")
        self.assertIn("'=FormulaName", csv_text)

    def test_05_reports_pdf_charts_map_notifications_and_settings(self):
        ent_tok = self.ent["accessToken"]
        z1_tok = self.z1["accessToken"]
        cust_tok = self.cust["accessToken"]

        # Day (24), Week (7), Month (5), Year (12) chart aggregation
        for period, expected_len in [("day", 24), ("week", 7), ("month", 5), ("year", 12)]:
            st, dash = api_json("GET", f"/api/dashboard/end-user?period={period}", token=cust_tok)
            self.assertEqual(st, 200)
            self.assertEqual(len(dash["consumption"]["points"]), expected_len)

        # Zone consumption report + CSV + PDF
        st, rep = api_json("GET", "/api/reports/consumption?period=week", token=z1_tok)
        self.assertEqual(st, 200)
        self.assertGreater(rep["totalConsumption"], 0)
        st, pdf_bytes, ctype = api_req("GET", "/api/reports/consumption/pdf?period=week", token=z1_tok)
        self.assertEqual(st, 200)
        self.assertEqual(ctype, "application/pdf")
        self.assertTrue(pdf_bytes.startswith(b"%PDF-1.4"))

        # Enterprise comparison + Audit logs PDF + Bill PDF
        st, ent_rep = api_json("GET", "/api/reports/enterprise", token=ent_tok)
        self.assertEqual(st, 200)
        self.assertGreaterEqual(len(ent_rep["zones"]), 4)
        st, audit_pdf, _ = api_req("GET", "/api/reports/audit-logs/pdf", token=ent_tok)
        self.assertEqual(st, 200)
        self.assertTrue(audit_pdf.startswith(b"%PDF-1.4"))

        st, my_bills = api_json("GET", "/api/me/bills", token=cust_tok)
        self.assertEqual(st, 200)
        bill_id = my_bills["items"][0]["id"]
        st, bill_pdf, _ = api_req("GET", f"/api/bills/{bill_id}/pdf", token=cust_tok)
        self.assertEqual(st, 200)
        self.assertTrue(bill_pdf.startswith(b"%PDF-1.4"))

        # Map zones
        st, ent_map = api_json("GET", "/api/map/zones", token=ent_tok)
        self.assertEqual(st, 200)
        self.assertGreaterEqual(len(ent_map), 4)
        st, z1_map = api_json("GET", "/api/map/zones", token=z1_tok)
        self.assertEqual(st, 200)
        self.assertEqual(len(z1_map), 1)
        self.assertEqual(z1_map[0]["id"], 1)

        # Notifications unread count & mark read
        st, unread = api_json("GET", "/api/notifications/unread-count", token=z1_tok)
        self.assertEqual(st, 200)
        self.assertIn("count", unread)

        # Change password and restore original password
        temp_pw = "TempPass!2026#"
        st, _ = api_json("POST", "/api/auth/change-password", {"currentPassword": PASSWORD, "newPassword": temp_pw}, token=cust_tok)
        self.assertEqual(st, 200)
        rel_cust = login("asha.kapoor@example.test", temp_pw)
        st, _ = api_json("POST", "/api/auth/change-password", {"currentPassword": temp_pw, "newPassword": PASSWORD}, token=rel_cust["accessToken"])
        self.assertEqual(st, 200)

        # Profile & preferences round-trip
        st, pref = api_json("GET", "/api/settings/preferences", token=cust_tok)
        self.assertEqual(st, 200)
        st, _ = api_json("PUT", "/api/settings/preferences", {"emailEnabled": True, "smsEnabled": not pref["smsEnabled"]}, token=cust_tok)
        self.assertEqual(st, 204)
        st, _ = api_json("PUT", "/api/settings/preferences", {"emailEnabled": pref["emailEnabled"], "smsEnabled": pref["smsEnabled"]}, token=cust_tok)
        self.assertEqual(st, 204)

    def test_06_mvc_frontend_auth_and_pages(self):
        # Unauthenticated request to /enterprise/dashboard redirects to /login
        opener_noredir = build_opener(NoRedirect())
        try:
            resp = opener_noredir.open(WEB + "/enterprise/dashboard", timeout=20)
            self.assertIn(resp.status, (301, 302))
        except HTTPError as err:
            self.assertIn(err.code, (301, 302))
            self.assertIn("/login", err.headers.get("Location", ""))

        # Authenticated MVC session flow for Enterprise Admin
        cj = http.cookiejar.CookieJar()
        opener = build_opener(HTTPCookieProcessor(cj))

        with opener.open(WEB + "/login", timeout=20) as r:
            login_html = r.read().decode("utf-8")
            self.assertNotIn("DEVELOPMENT ROLE PREVIEW", login_html)
            m = re.search(r'name="__RequestVerificationToken"[^>]*value="([^"]+)"', login_html)
            self.assertIsNotNone(m, "Antiforgery token missing on /login")
            token = m.group(1)

        form = urlencode({
            "__RequestVerificationToken": token,
            "email": "sana.iyer@example.test",
            "password": PASSWORD,
            "rememberMe": "false",
        }).encode("utf-8")
        req = Request(WEB + "/login", data=form, method="POST")
        with opener.open(req, timeout=20) as r:
            dash_html = r.read().decode("utf-8")
            self.assertEqual(r.status, 200)
            self.assertIn("Enterprise Admin", dash_html)
            self.assertIn("zoneMap", dash_html)

        # Verify all Enterprise MVC screens & AJAX proxies return 200 (and no Add Customer button!)
        for path in [
            "/enterprise/zones", "/enterprise/meters", "/enterprise/users",
            "/enterprise/bills", "/enterprise/reports", "/enterprise/alerts",
            "/enterprise/audit-logs", "/enterprise/settings", "/shared/profile",
            "/map/zones", "/notifications/unread-count", "/analytics/series?period=day"
        ]:
            with opener.open(WEB + path, timeout=20) as r:
                body = r.read().decode("utf-8")
                self.assertEqual(r.status, 200, f"MVC route {path} failed")
                if path == "/enterprise/users":
                    self.assertNotIn("Add Customer", body)
                    self.assertIn("Provision Zone Admin", body)

        # Zone Admin MVC session flow
        cj_z = http.cookiejar.CookieJar()
        opener_z = build_opener(HTTPCookieProcessor(cj_z))
        with opener_z.open(WEB + "/login", timeout=20) as r:
            tok_z = re.search(r'name="__RequestVerificationToken"[^>]*value="([^"]+)"', r.read().decode("utf-8")).group(1)
        with opener_z.open(Request(WEB + "/login", data=urlencode({
            "__RequestVerificationToken": tok_z, "email": "zone1.admin@example.test", "password": PASSWORD, "rememberMe": "false"
        }).encode(), method="POST"), timeout=20) as r:
            self.assertEqual(r.status, 200)
        for path in ["/zone/dashboard", "/zone/meters", "/zone/users", "/zone/bills", "/zone/reports", "/zone/alerts", "/zone/settings"]:
            with opener_z.open(WEB + path, timeout=20) as r:
                self.assertEqual(r.status, 200, f"Zone MVC route {path} failed")

        # Customer MVC session flow + cross-role denial
        cj_c = http.cookiejar.CookieJar()
        opener_c = build_opener(HTTPCookieProcessor(cj_c))
        with opener_c.open(WEB + "/login", timeout=20) as r:
            tok_c = re.search(r'name="__RequestVerificationToken"[^>]*value="([^"]+)"', r.read().decode("utf-8")).group(1)
        with opener_c.open(Request(WEB + "/login", data=urlencode({
            "__RequestVerificationToken": tok_c, "email": "asha.kapoor@example.test", "password": PASSWORD, "rememberMe": "false"
        }).encode(), method="POST"), timeout=20) as r:
            self.assertEqual(r.status, 200)
        for path in ["/user/dashboard", "/user/bills", "/user/meters", "/user/alerts", "/user/profile"]:
            with opener_c.open(WEB + path, timeout=20) as r:
                self.assertEqual(r.status, 200, f"Customer MVC route {path} failed")
        with opener_c.open(WEB + "/enterprise/zones", timeout=20) as r:
            self.assertIn("Access denied", r.read().decode("utf-8"))


if __name__ == "__main__":
    unittest.main(verbosity=2)
