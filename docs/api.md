[TeamDesk](../README.md) / API reference

# TeamDesk API

The local API listens at `http://localhost:5134`. Send JSON using `Content-Type: application/json`. Protected routes require `Authorization: Bearer <accessToken>`. All timestamps are UTC. Monetary amounts are USD.

[Try the demo workflow](#try-the-demo-workflow) · [Query the queue](#query-the-queue) · [Apply an action](#apply-an-action) · [Handle errors](#handle-errors)

## Endpoints

| Method | Path | Result |
| --- | --- | --- |
| GET | `/health` | Database connection check. Returns 200 or 503. |
| POST | `/api/auth/login` | Exchange a provisioned email and password for a bearer token. |
| GET | `/api/auth/demo` | List fictional profiles. Returns an empty array outside demo mode. |
| POST | `/api/auth/demo` | Select a demo profile by email. Returns 404 outside demo mode. |
| GET | `/api/auth/me` | Read the current user, role and demo flag. |
| GET | `/api/requests` | Return a page with `items`, `total`, `page` and `pageSize`. |
| POST | `/api/requests` | Create a pending request. Returns 201, request detail and a `Location` header. |
| GET | `/api/requests/{id}` | Return `request`, `description`, `allowedActions` and `history`. |
| POST | `/api/requests/{id}/actions` | Apply a versioned command and return updated detail. |
| GET | `/api/requests/metrics` | Aggregate [dashboard measures](../README.md#operational-metrics) over all visible requests. |
| GET | `/api/requests/export` | Download a UTF-8 CSV using queue filters and sort order. |

## Try the demo workflow

Start the [demo API](../README.md#run-the-demo). Run this example with Python 3.11 or newer. It signs in as three fictional users and creates one fulfilled request in your local demo database. It reads each new version from the API and prints the six events in order.

```python
import json
from urllib.request import Request, urlopen

base = "http://localhost:5134/api"

def post(path, body, token=None):
    headers = {"Content-Type": "application/json"}
    if token:
        headers["Authorization"] = f"Bearer {token}"
    request = Request(base + path, data=json.dumps(body).encode(), headers=headers)
    with urlopen(request, timeout=15) as response:
        return json.load(response)

def profile(name):
    return post("/auth/demo", {"email": f"{name}@example.test"})["accessToken"]

alex, jordan, priya = map(profile, ["alex", "jordan", "priya"])
detail = post("/requests", {
    "title": "Dock station for the dispatch desk",
    "description": "Connect two monitors and the wired scanner before next shift.",
    "category": "Equipment",
    "priority": "High",
    "estimatedCost": 1275
}, alex)

path = f"/requests/{detail['request']['id']}/actions"
for token, action, note in [
    (jordan, "Claim", None),
    (jordan, "Comment", "Vendor quote checked. Ready for manager review."),
    (priya, "TakeOver", None),
    (priya, "Approve", None),
    (priya, "Fulfill", None),
]:
    detail = post(path, {
        "action": action,
        "version": detail["request"]["version"],
        "note": note
    }, token)

for event in detail["history"]:
    print(event["actor"]["name"], event["action"], event["status"])
```

For provisioned accounts, send `email` and `password` to `/api/auth/login`. The API issues an eight-hour bearer token. The demo disables password sign-in. The two modes use separate databases.

## Query the queue

```http
GET /api/requests?priority=High&overdue=true&sort=due&page=1&pageSize=20
Authorization: Bearer <accessToken>
```

| Parameter | Accepted values |
| --- | --- |
| `q` | Title fragment or numeric ID, optionally prefixed with `#`. Encode the prefix as `%23` in a URL. Maximum 120 characters. |
| `status` | `Pending`, `InReview`, `Approved`, `Rejected`, `Fulfilled`, `Cancelled` |
| `category` | `Equipment`, `Software`, `Access`, `Facilities`, `Purchase`, `Other` |
| `priority` | `Urgent`, `High`, `Normal`, `Low` |
| `mine`, `assigned`, `overdue` | Boolean flags for requests submitted by the caller, owned by the caller or past their decision deadline |
| `sort` | `newest` (default), `oldest`, `due` (earliest first), `cost` (highest first) |
| `page`, `pageSize` | One-based page number and 1–100 rows per page. Defaults are 1 and 20. |

Filters combine with AND. The API restricts rows by user before applying filters. Exports span all matching pages and reject selections above 10,000 rows with HTTP 400. Narrow the filters and try again. The exporter quotes text and prefixes formula-like values with an apostrophe.

## Create a request

Supply a title of 1–120 characters, a description of 1–2,000 characters, a valid category and an estimated cost from 0 to 1,000,000 with up to two decimal places. Priority defaults to `Normal`. The server assigns the submitter, initial status, version 1, submission time and deadline.

## Apply an action

Read `request.version` and `allowedActions` from the current detail response. Send the exact action name and version to `POST /api/requests/{id}/actions`.

```json
{
  "action": "Claim",
  "version": 1,
  "note": "Checking the vendor quote."
}
```

| Action | Availability |
| --- | --- |
| `Claim` | A reviewer or manager claims a pending request. |
| `TakeOver` | A manager takes ownership of another person's active review. |
| `Approve` | The review owner approves. At $1,000 or more, the owner must be a manager. |
| `Reject` | The review owner closes the request with a reason. |
| `Fulfill` | The owner or a manager closes an approved request. |
| `Cancel` | The submitter cancels a pending request or one in review. |
| `Comment` | A user with access adds a note to a pending, in-review or approved request. |

The submitter can only cancel or comment, even with a reviewer or manager role. Notes are limited to 1,000 characters and are required for `Comment` and `Reject`. Every accepted action increments the version, including comments. The API returns the most recent 100 events in chronological order.

## Handle errors

| Status | Client behavior |
| --- | --- |
| 400 | Correct invalid input, query options or export size. |
| 401 | Check credentials or sign in again. |
| 403 | The user lacks permission for this action. Consult `allowedActions`. |
| 404 | The resource is missing or outside the user's visibility. |
| 409 | Reload the request and reconsider the action against the current version and status. |
| 429 | Wait for the sign-in rate limit window to reset. |

[Controllers](../src/TeamDesk.Api/Controllers) · [Shared contracts](../src/TeamDesk.Contracts/Contracts.cs) · [Integration tests](../tests/integration.py)
