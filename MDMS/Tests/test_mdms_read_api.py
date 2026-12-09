"""Run with python Tests/test_mdms_read_api.py against a running, seeded Development API."""
import json
import os
import unittest
from decimal import Decimal
from urllib.error import HTTPError
from urllib.request import Request, urlopen

BASE = os.environ.get("MDMS_API_URL", "http://localhost:5046").rstrip("/")


def get(path):
    with urlopen(BASE + path, timeout=20) as response:
        return json.load(response, parse_float=Decimal)


class PhaseOneTests(unittest.TestCase):
    def test_contract_and_all_reads(self):
        paths = get("/swagger/v1/swagger.json")["paths"]
        bill_id = get("/api/bills")["items"][0]["id"]
        ids = {"zones": 1, "customers": 101, "meters": 1001, "bills": bill_id}
        for path, operations in paths.items():
            with self.subTest(path=path):
                self.assertEqual(set(operations), {"get"})
                if "{id}" in path:
                    path = path.replace("{id}", str(ids[path.split("/")[2]]))
                self.assertIsNotNone(get(path))

    def test_zone_and_meter_ownership(self):
        zones = get("/api/zones")["items"]
        self.assertGreaterEqual(len(zones), 4)
        for zone in zones:
            self.assertTrue(zone["adminId"])
            self.assertGreaterEqual(zone["customerCount"], 12)
            meters = get(f"/api/meters?scope=zone&zoneId={zone['id']}&pageSize=100")
            self.assertEqual(meters["totalCount"], zone["meterCount"])
            self.assertTrue(all(m["zoneId"] == zone["id"] for m in meters["items"]))
        own = get("/api/meters?scope=end-user")["items"]
        self.assertGreater(len(own), 1)
        self.assertTrue(all(m["ownerId"] == 101 for m in own))

    def test_bills_and_balance(self):
        bills = get("/api/bills?pageSize=100")["items"]
        self.assertGreaterEqual(len(bills), 12)
        self.assertEqual({b["status"] for b in bills}, {"Paid", "Pending", "Overdue"})
        for bill in bills:
            days = get(f"/api/bills/{bill['id']}")["days"]
            self.assertEqual(sum(day["cost"] for day in days), bill["amount"])
        balance = sum(b["amount"] for b in bills if b["status"] != "Paid")
        self.assertEqual(balance, get("/api/dashboard/end-user")["outstandingBalance"])

    def test_chart_granularity(self):
        for period, slots in {"day": 24, "week": 7, "month": 5, "year": 12}.items():
            points = get("/api/dashboard/end-user?period=" + period)["consumption"]["points"]
            self.assertEqual(len(points), slots)
            self.assertTrue(any(p["consumptionKwh"] is not None for p in points))
        usage = get("/api/meters/1001/usage?period=day")["current"]
        total = sum(p["consumptionKwh"] for p in usage["points"])
        report = get(f"/api/reports/zone?meterId=1001&from={usage['from']}&to={usage['to']}")
        self.assertEqual(total, report["totalConsumptionKwh"])

    def test_error_contract(self):
        for path, method, expected in [
            ("/api/meters?pageSize=101", "GET", 400),
            ("/api/meters?sort=unrecognised", "GET", 400),
            ("/api/meters?zoenId=1", "GET", 400),
            ("/api/meters?zoneId=1&zoneId=2", "GET", 400),
            ("/api/meters/1001?scope=zone&zoneId=2", "GET", 404),
            ("/api/reports/zone?meterId=2001", "GET", 404),
            ("/api/zones", "POST", 405),
        ]:
            with self.subTest(path=path):
                with self.assertRaises(HTTPError) as error:
                    urlopen(Request(BASE + path, method=method), timeout=20)
                self.assertEqual(error.exception.code, expected)
                self.assertEqual(json.load(error.exception)["status"], expected)
        self.assertEqual(get("/api/meters?search=missing-example")["items"], [])


if __name__ == "__main__":
    unittest.main(verbosity=2)
