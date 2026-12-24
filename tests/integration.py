"""Exercise the real API, auth middleware, workflows and database over HTTP."""

import csv
import io
import os
import unittest
from concurrent.futures import ThreadPoolExecutor
from datetime import datetime, timedelta
from threading import Barrier
from urllib.parse import urlsplit

from harness import REQUESTS, Client, server


def form(**fields):
    return {"title": "Desk lamp", "description": "For the new workstation",
            "category": "Equipment", "priority": "Normal", "estimatedCost": 45.99, **fields}


def path(row):
    return f"{REQUESTS}/{row['id']}"


def act(client, row, action, note=None, expected=200):
    body = {"action": action, "version": row["version"], "note": note}
    result = client.send("POST", path(row) + "/actions", body, expected)
    if result.status == 200:
        return result.json()["request"]


class TeamDesk(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.port = cls.enterClassContext(server(sql_server=os.getenv("TEAMDESK_TEST_SQLSERVER")))
        for name in ("alex", "sam", "jordan", "priya"):
            account = Client(cls.port).login(name)
            cls.addClassCleanup(account.close)
            setattr(cls, name, account)
        if cls.priya.get(REQUESTS)["total"]:
            raise RuntimeError("Integration tests require a fresh test database.")

    def create(self, client=None, **fields):
        response = (client or self.alex).send("POST", REQUESTS, form(**fields), 201)
        row = response.json()["request"]
        self.assertEqual(urlsplit(response.headers["Location"]).path, path(row))
        return row

    def test_sign_in_and_profile(self):
        for client, role in [(self.alex, "Requester"), (self.jordan, "Reviewer"), (self.priya, "Manager")]:
            profile = client.get("/api/auth/me")
            self.assertEqual(profile["user"]["role"], role)
            self.assertTrue(profile["demo"])
            self.assertNotIn("passwordHash", profile["user"])

    def test_protected_endpoints_require_authentication(self):
        guest = Client(self.port)
        self.addCleanup(guest.close)
        for route in ("", "/metrics", "/export", "/1"):
            guest.send("GET", REQUESTS + route, expected=401)
        guest.send("POST", REQUESTS, form(), 401)
        guest.send("POST", REQUESTS + "/1/actions", {"action": "Claim", "version": 1}, 401)

    def test_invalid_input_creates_no_rows(self):
        before = self.alex.get(REQUESTS)["total"]
        for bad in [{"title": "  "}, {"title": "x" * 121}, {"description": " "},
                    {"description": "x" * 2001}, {"category": "Misc"}, {"priority": "ASAP"},
                    {"estimatedCost": -1}, {"estimatedCost": 5.555}, {"estimatedCost": 1000000.01}]:
            with self.subTest(fields=bad.keys()):
                self.alex.send("POST", REQUESTS, form(**bad), 400)
        self.assertEqual(self.alex.get(REQUESTS)["total"], before)

    def test_identity_and_state_are_assigned_by_server(self):
        row = self.create(id=555555, status="Approved", version=4, requesterId=self.priya.get("/api/auth/me")["user"]["id"])
        self.assertNotEqual(row["id"], 555555)
        self.assertEqual(row["requester"], self.alex.get("/api/auth/me")["user"])
        self.assertEqual(row["status"], "Pending")
        self.assertEqual(row["version"], 1)
        self.assertIsNone(row["owner"])

    def test_sla_windows(self):
        for priority, hours in [("Urgent", 4), ("High", 12), ("Normal", 48), ("Low", 96)]:
            with self.subTest(priority=priority):
                row = self.create(priority=priority)
                start, due = (datetime.fromisoformat(row[key]) for key in ("createdAtUtc", "dueAtUtc"))
                self.assertEqual(due - start, timedelta(hours=hours))
                self.assertFalse(row["overdue"])

    def test_requesters_cannot_access_another_persons_records(self):
        row = self.create(title="Alex private equipment")
        self.sam.send("GET", path(row), expected=404)
        act(self.sam, row, "Comment", "Unrelated", 404)
        self.assertEqual(self.sam.get(REQUESTS + "?q=private")["total"], 0)
        self.assertNotIn(row["title"].encode(), self.sam.send("GET", REQUESTS + "/export").body)
        self.assertEqual(self.priya.get(path(row))["request"]["id"], row["id"])

    def test_self_review_is_forbidden(self):
        for client in (self.alex, self.jordan, self.priya):
            row = self.create(client)
            self.assertNotIn("Claim", client.get(path(row))["allowedActions"])
            act(client, row, "Claim", expected=403)

    def test_fulfillment_and_audit_trail(self):
        row = self.create(estimatedCost=999.99)
        row = act(self.jordan, row, "Claim")
        self.assertEqual(row["status"], "InReview")
        self.assertEqual(row["owner"]["role"], "Reviewer")
        act(self.alex, row, "Approve", expected=403)
        row = act(self.jordan, row, "Approve", "Within budget")
        self.assertIsNotNone(row["decidedAtUtc"])
        row = act(self.priya, row, "Fulfill")
        self.assertEqual(row["status"], "Fulfilled")
        self.assertIsNotNone(row["closedAtUtc"])
        detail = self.alex.get(path(row))
        self.assertEqual(detail["allowedActions"], [])
        self.assertEqual([h["action"] for h in detail["history"]], ["Create", "Claim", "Approve", "Fulfill"])
        self.assertEqual([h["actor"]["role"] for h in detail["history"]], ["Requester", "Reviewer", "Reviewer", "Manager"])
        self.assertEqual(detail["history"][2]["note"], "Within budget")
        self.assertEqual(len(detail["history"]), row["version"])

    def test_threshold_requires_manager_takeover(self):
        row = act(self.jordan, self.create(estimatedCost=1000), "Claim")
        self.assertNotIn("Approve", self.jordan.get(path(row))["allowedActions"])
        act(self.jordan, row, "Approve", expected=403)
        row = act(self.priya, row, "TakeOver")
        self.assertEqual(row["owner"]["role"], "Manager")
        act(self.jordan, row, "Reject", "No longer owner", 403)
        self.assertEqual(act(self.priya, row, "Approve")["status"], "Approved")

    def test_rejection_requires_a_reason_and_is_terminal(self):
        row = act(self.jordan, self.create(), "Claim")
        act(self.jordan, row, "Reject", " ", 400)
        row = act(self.jordan, row, "Reject", "Available in stock")
        self.assertEqual(row["status"], "Rejected")
        act(self.jordan, row, "Approve", expected=409)
        self.assertEqual(self.alex.get(path(row))["history"][-1]["note"], "Available in stock")

    def test_requester_cancellation(self):
        for claim in (False, True):
            row = self.create()
            if claim:
                row = act(self.jordan, row, "Claim")
            act(self.priya, row, "Cancel", expected=403)
            row = act(self.alex, row, "Cancel")
            self.assertEqual(row["status"], "Cancelled")
            act(self.jordan, row, "Claim", expected=409)

    def test_invalid_actions_and_stale_version_leave_history_unchanged(self):
        row = self.create()
        act(self.jordan, row, "Approve", expected=409)
        act(self.alex, row, "Comment", " ", 400)
        act(self.alex, row, "Comment", "x" * 1001, 400)
        act(self.alex, row, "Edit", expected=400)
        updated = act(self.alex, row, "Comment", "Desk 4")
        act(self.jordan, row, "Claim", expected=409)
        detail = self.alex.get(path(row))
        self.assertEqual(detail["request"], updated)
        self.assertEqual([h["action"] for h in detail["history"]], ["Create", "Comment"])

    def test_two_simultaneous_claims_produce_one_change(self):
        row = self.create()
        gate = Barrier(2, timeout=10)

        def claim(client):
            gate.wait()
            body = {"action": "Claim", "version": row["version"]}
            return client.send("POST", path(row) + "/actions", body, (200, 409)).status

        with ThreadPoolExecutor(max_workers=2) as pool:
            statuses = list(pool.map(claim, (self.jordan, self.priya)))
        self.assertEqual(sorted(statuses), [200, 409])
        detail = self.alex.get(path(row))
        self.assertEqual(detail["request"]["version"], 2)
        self.assertEqual([h["action"] for h in detail["history"]], ["Create", "Claim"])

    def test_invalid_query_options(self):
        for query in ["page=0", "pageSize=0", "pageSize=101", "sort=random", "priority=ASAP",
                      "status=Done", "category=Invalid"]:
            self.alex.send("GET", REQUESTS + "?" + query, expected=400)

    def test_filters_pagination_and_sort(self):
        rows = [self.create(title=f"BatchCheck {cost}", estimatedCost=cost, priority="High") for cost in (5, 10, 15)]
        self.create(title="BatchCheck excluded", priority="Normal")
        query = REQUESTS + "?q=BatchCheck&category=Equipment&status=Pending&priority=High&sort=cost&pageSize=2"
        first = self.jordan.get(query)
        second = self.jordan.get(query + "&page=2")
        self.assertEqual((first["total"], first["page"], first["pageSize"]), (3, 1, 2))
        self.assertEqual([r["id"] for r in first["items"] + second["items"]], [r["id"] for r in rows[::-1]])
        self.assertEqual(self.jordan.get(query + "&mine=true")["total"], 0)
        act(self.jordan, rows[0], "Claim")
        self.assertEqual(self.jordan.get(REQUESTS + "?q=BatchCheck&assigned=true")["total"], 1)

    def test_csv_escapes_formulas_and_preserves_quoted_titles(self):
        title = '=ExampleExport("apple, pear")'
        self.create(title=title)
        response = self.alex.send("GET", REQUESTS + "/export?q=ExampleExport")
        self.assertIn("text/csv", response.headers["Content-Type"])
        rows = list(csv.reader(io.StringIO(response.body.decode("utf-8-sig"))))
        self.assertEqual(len(rows), 2)
        self.assertEqual(len(rows[0]), len(rows[1]))
        self.assertIn("'" + title, rows[1])

    def test_scoped_dashboard_reconciles_decisions_and_costs(self):
        # Sam only submits in this test, independently of the other tests' run order.
        metrics = REQUESTS + "/metrics"
        empty = self.sam.get(metrics)
        self.assertEqual(empty["total"], 0)
        self.assertIsNone(empty["averageDecisionHours"])
        self.create(self.sam, priority="Urgent")
        act(self.sam, self.create(self.sam), "Cancel")
        act(self.jordan, self.create(self.sam), "Claim")
        for decision, amount in [("Approve", 5.50), ("Approve", 2.01), ("Reject", 35)]:
            row = self.create(self.sam, estimatedCost=amount, category="Software")
            row = act(self.jordan, row, "Claim")
            row = act(self.jordan, row, decision, "Reviewed")
            if amount == 5.50:
                act(self.jordan, row, "Fulfill")
        report = self.sam.get(metrics)
        self.assertEqual(report["total"], 6)
        for status in ("pending", "inReview", "approved", "fulfilled", "rejected", "cancelled"):
            self.assertEqual(report[status], 1)
        self.assertEqual((report["decisions"], report["onTime"], report["overdue"]), (3, 3, 0))
        self.assertGreaterEqual(report["averageDecisionHours"], 0)
        self.assertAlmostEqual(report["approvedSpend"], 7.51)
        self.assertEqual(len(report["trend"]), 14)
        self.assertEqual(sum(day["submitted"] for day in report["trend"]), 6)
        self.assertEqual(sum(day["decided"] for day in report["trend"]), 3)
        categories = {item["label"]: item["count"] for item in report["byCategory"]}
        self.assertEqual((categories["Equipment"], categories["Software"]), (3, 3))
        self.assertEqual(sum(item["count"] for item in report["byPriority"]), 6)


if __name__ == "__main__":
    unittest.main(verbosity=2)
