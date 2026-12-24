"""Single-user HTTP benchmark for Release Kestrel on a new 10k-row SQLite fixture.

Elapsed time covers each full client operation including JSON parsing. Throughput
and nearest-rank percentiles exclude startup, authentication and five warm-ups
per workload. Synthetic measurements describe this host, not production usage.
"""

import json
import platform
import time
from collections import Counter
from contextlib import closing
from datetime import datetime, timedelta
from decimal import Decimal
from math import ceil

from harness import REQUESTS, Client, server

COUNT = 10_000
PAGE_SIZE = 20
WARMUPS = 5


def measure(operation, samples, requests_per_operation=1):
    for _ in range(WARMUPS):
        operation(0)
    timings = []
    results = []
    start = time.perf_counter()
    for index in range(samples):
        before = time.perf_counter()
        results.append(operation(index))
        timings.append((time.perf_counter() - before) * 1000)
    elapsed = time.perf_counter() - start
    timings.sort()
    summary = {
        "operations": samples,
        "http_requests": samples * requests_per_operation,
        "operations_per_second": round(samples / elapsed, 2),
        "p50_ms": round(timings[ceil(0.50 * samples) - 1], 3),
        "p95_ms": round(timings[ceil(0.95 * samples) - 1], 3),
    }
    return summary, results


def reconcile(rows, report):
    """Compute the dashboard independently over every row before reporting timings."""
    if len(rows) != COUNT or len({r["id"] for r in rows}) != COUNT:
        raise ValueError("Pagination missed or duplicated requests")
    statuses = Counter(r["status"] for r in rows)
    decided = [r for r in rows if r["decidedAtUtc"]]
    as_of = datetime.fromisoformat(report["asOfUtc"])
    expected = {
        "total": COUNT,
        "decisions": len(decided),
        "onTime": sum(datetime.fromisoformat(r["decidedAtUtc"]) <= datetime.fromisoformat(r["dueAtUtc"])
                      for r in decided),
        "overdue": sum(r["status"] in {"Pending", "InReview"} and datetime.fromisoformat(r["dueAtUtc"]) < as_of
                       for r in rows),
    }
    for status, count in statuses.items():
        expected[status[0].lower() + status[1:]] = count
    for field, value in expected.items():
        if report[field] != value:
            raise ValueError(f"{field} should be {value}, got {report[field]}")
    spend = sum(Decimal(str(r["estimatedCost"])) for r in rows if r["status"] in {"Approved", "Fulfilled"})
    if Decimal(str(report["approvedSpend"])) != spend:
        raise ValueError("Approved spend differs from the sum of approved and fulfilled rows")
    durations = [datetime.fromisoformat(r["decidedAtUtc"]) - datetime.fromisoformat(r["createdAtUtc"])
                 for r in decided]
    hours = sum(d.total_seconds() for d in durations) / (len(decided) * 3600)
    if abs(hours - report["averageDecisionHours"]) > 1 / 3600:
        raise ValueError("Average decision time differs by more than a second")
    submitted_days = Counter(r["createdAtUtc"][:10] for r in rows)
    decided_days = Counter(r["decidedAtUtc"][:10] for r in decided)
    days = [(as_of.date() - timedelta(days=i)).isoformat() for i in reversed(range(14))]
    expected_trend = [(day, submitted_days[day], decided_days[day]) for day in days]
    if [(d["dateUtc"][:10], d["submitted"], d["decided"]) for d in report["trend"]] != expected_trend:
        raise ValueError("14-day trend differs from the dated requests")
    for field, breakdown in [("category", "byCategory"), ("priority", "byPriority")]:
        distribution = {item["label"]: item["count"] for item in report[breakdown]}
        if distribution != Counter(row[field] for row in rows):
            raise ValueError(f"Incorrect {field} breakdown")


def run(requester, reviewer):
    def read_page(index):
        reply = reviewer.send("GET", f"{REQUESTS}?page={index + 1}&pageSize={PAGE_SIZE}")
        page = reply.json()
        if page["total"] != COUNT or len(page["items"]) != PAGE_SIZE or page["page"] != index + 1:
            raise ValueError("Unexpected page")
        return page["items"], len(reply.body)

    def workflow(index):
        body = {"title": f"Dock {index}", "category": "Equipment", "priority": "Normal",
                "description": "New hire workstation", "estimatedCost": 79.99}
        detail = requester.send("POST", REQUESTS, body, 201).json()
        path = f"{REQUESTS}/{detail['request']['id']}/actions"
        for action in ("Claim", "Approve", "Fulfill"):
            command = {"action": action, "version": detail["request"]["version"]}
            detail = reviewer.send("POST", path, command).json()
        if detail["request"]["status"] != "Fulfilled" or len(detail["history"]) != 4:
            raise ValueError("Workflow did not save four events")

    queue, pages = measure(read_page, COUNT // PAGE_SIZE)
    queue["first_page_bytes"] = pages[0][1]
    queue["all_pages_bytes"] = sum(size for _, size in pages)
    rows = [row for items, _ in pages for row in items]
    metrics, reports = measure(lambda _: reviewer.get(REQUESTS + "/metrics"), 100)
    reconcile(rows, reports[-1])
    writes, _ = measure(workflow, 100, requests_per_operation=4)
    after = reviewer.get(REQUESTS + "/metrics")
    if after["fulfilled"] != reports[-1]["fulfilled"] + WARMUPS + writes["operations"]:
        raise ValueError("Fulfillment count does not reconcile after the writes")
    return {
        "host": f"{platform.system()} {platform.machine()}",
        "scenario": "Kestrel Release, SQLite, synthetic data, sequential HTTP/1.1 on loopback",
        "seeded_requests": COUNT,
        "warmups_per_workload": WARMUPS,
        "page_size": PAGE_SIZE,
        "queue_pages": queue,
        "dashboard": metrics,
        "create_claim_approve_fulfill": writes,
    }


if __name__ == "__main__":
    with server(count=COUNT) as port, closing(Client(port)) as requester, closing(Client(port)) as reviewer:
        print(json.dumps(run(requester.login("alex"), reviewer.login("jordan")), indent=2))
