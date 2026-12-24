# TeamDesk

**An internal request queue for equipment, software, access and purchasing.** Employees track their own requests. Reviewers take ownership and record decisions. Managers handle high-value approvals and can see which requests have missed their deadlines.

[Run the demo](#run-the-demo) · [Review workflow](#review-workflow) · [Measurements](#measurements) · [SQL Server setup](#sql-server-setup) · [API](#api) · [Verification](#verification)

![TeamDesk reviewer queue with ownership, due dates and overdue requests](docs/screenshots/queue.png)

## Run the demo

Install the **.NET 10 SDK**. Run these commands from the repository root in separate terminals.

```sh
dotnet run --project src/TeamDesk.Api --launch-profile demo
```

```sh
dotnet run --project src/TeamDesk.Web --launch-profile http
```

Open [TeamDesk on localhost](http://localhost:5135). The API runs on port 5134. The demo creates a local SQLite file with four fictional profiles and 160 sample requests on first use. Changes persist across restarts.

### Try a purchase approval

1. Choose **Alex Morgan**. Submit a high-priority equipment request with an estimate of $1,275. Note its ID, then sign out.
2. Choose **Jordan Lee**. Open the request, select **Claim request** and add a comment. The amount requires a manager.
3. Choose **Priya Shah**. Select **Take over**, **Approve**, then **Mark fulfilled**. Reopen the request as Alex to see the history.
4. Open **Insights** to see the decision and approved estimate reflected in the totals. Search for the ID and export the matching row as CSV.

Demo sign-in is opt-in and available only in Development. Keep the demo on loopback and separate from real data. The standard SQL Server profile uses provisioned accounts.

## Review workflow

![Manager reviewing a purchase after taking over from a reviewer](docs/screenshots/review.png)

| Stage | Who can act | Outcome |
| --- | --- | --- |
| Pending | A reviewer or manager other than the submitter | Claim the request and start review |
| In review | The owner, or a manager who takes ownership | Approve, or reject with a required reason. Approval at $1,000 or more requires a manager. |
| Approved | Owner or manager, excluding the submitter | Record fulfillment |
| Pending or in review | Submitter | Cancel the request |
| Any open stage | Anyone with access to that request | Add a timestamped comment |
| Rejected, cancelled or fulfilled | Anyone with access to that request | View the decision and history |

All three roles can submit requests. A requester sees only their own records in the queue, details, dashboard and CSV. The API derives actor identity from the authenticated principal. It checks permissions and workflow state on every action, including direct API calls.

A request starts at version 1. Each accepted action increments the version and records an event in the same EF Core transaction. Two people claiming the same version cannot both succeed. The second gets HTTP 409 and can reload the current request. The database retains all events. The detail view shows the most recent 100.

## Operational reporting

![Metrics dashboard with a 14-day activity chart, decisions, estimated cost and priority breakdown](docs/screenshots/insights.png)

| Measure | Definition |
| --- | --- |
| Overdue | Pending or in review with a decision deadline earlier than the current UTC time |
| On-time decisions | Approvals and rejections by the deadline divided by all decisions with timing data |
| Mean decision time | Mean elapsed time from creation to approval or rejection, calculated from whole seconds |
| Approved value | Estimated cost of approved and fulfilled requests, counted once each |
| Daily volume | Submissions and decisions grouped by their own UTC dates across the last 14 days, including days with zero activity |

Decision deadlines use elapsed hours from submission. Urgent requests get 4 hours, high 12, normal 48 and low 96. The dashboard covers all records visible to the signed-in user. The CSV follows the current queue filters. Approved value represents estimates, and cancellation does not count as a decision.

[Mobile queue screenshot](docs/screenshots/phone.png)

## Measurements

The original list endpoint returned every record. The updated queue loads a 20-row page and a separate metrics summary. On the **same 10,000 synthetic requests**, initial uncompressed API response bodies fell from **2,051,813 bytes to 9,058 bytes** (7,523 for the queue and 1,535 for metrics). That is a **99.56% reduction** for the initial view. Loading all pages transfers more data in total.

| Local workload | Measured operations | HTTP calls | Median | p95 |
| --- | ---: | ---: | ---: | ---: |
| Fetch a 20-row page, visiting all 500 pages | 500 | 500 | 6.12 ms | 12.45 ms |
| Calculate dashboard metrics | 100 | 100 | 61.07 ms | 77.15 ms |
| Create, claim, approve and fulfill | 100 | 400 | 17.89 ms | 29.07 ms |

The timing run used Release Kestrel, .NET 10, SQLite and sequential HTTP/1.1 on a Linux x86-64 host. Times include reading and parsing JSON. Each workload excludes five warm-ups. The four-step timing covers all four calls. These are local engineering benchmarks with generated data. They do not measure production usage, multi-user capacity, browser load time or time saved by employees.

The benchmark checks for gaps and duplicate IDs, recalculates the metrics from every page, and verifies the final fulfillment count. The payload comparison builds the [original API](https://github.com/AhmedKamal-41/C-_web_dev/tree/eb1d8071b670afc5477539091963733fae2940a6/src/TeamDesk.Api) in a temporary directory, switches its database provider to SQLite, then reads the same database with both versions. It measures response bodies only. Authentication, headers and UI assets are excluded.

[Raw timings](docs/benchmarks/timings.json) · [Payload comparison](docs/benchmarks/payload.json) · [Benchmark source](tests/benchmark.py)

## Architecture

- [TeamDesk.Web](src/TeamDesk.Web) uses Blazor Interactive Server and a typed HTTP client. Protected per-tab storage preserves sign-in on refresh. The web app has no database connection.
- [TeamDesk.Api](src/TeamDesk.Api) uses ASP.NET Core controllers, bearer authentication and Entity Framework Core 10. Shared request rules control which actions appear in the detail panel and which commands the API accepts.
- [TeamDesk.Contracts](src/TeamDesk.Contracts) holds the shared request, response and dashboard types.
- SQL Server stores users, requests and history. Indexes support requester, owner, queue order, deadline and decision queries. SQLite provides a disposable development and benchmark option.

## SQL Server setup

The `http` API profile defaults to SQL Server LocalDB and uses the original `TeamDeskLearning` database. For another instance, supply `ConnectionStrings__TeamDesk` through the environment or use .NET user secrets in development. Back up an existing database before applying schema changes.

```sh
dotnet tool restore
dotnet tool run dotnet-ef database update --project src/TeamDesk.Api
dotnet run --project src/TeamDesk.Api --launch-profile http -- add-user alex@example.test Requester "Alex Morgan"
dotnet run --project src/TeamDesk.Api --launch-profile http -- add-user jordan@example.test Reviewer "Jordan Lee"
dotnet run --project src/TeamDesk.Api --launch-profile http -- add-user priya@example.test Manager "Priya Shah"
dotnet run --project src/TeamDesk.Api --launch-profile http
```

The local provisioning command prompts for a password and stores its ASP.NET Core Identity hash. Use the Web command in [Run the demo](#run-the-demo) to open the sign-in screen. For non-local use, configure HTTPS, stable protected Data Protection keys and an appropriate SQL Server connection. The bearer token expires after eight hours. Signing out removes the token from the current tab. There is no server-side revocation interface.

The migration preserves existing requests and statuses. Legacy rows have unknown owners, submitters and creation times. Reviewers and managers can see them. The system omits missing times from duration and deadline calculations. The new action endpoint replaces the old unrestricted status update. The list endpoint now returns a page.

## API

| Method | Route | Purpose |
| --- | --- | --- |
| GET | `/health` | Check database connectivity |
| POST | `/api/auth/login` | Exchange email and password for a bearer token |
| GET | `/api/auth/me` | Resolve the current user and role |
| GET or POST | `/api/auth/demo` | List or select a fictional profile in the demo |
| GET | `/api/requests` | Read a page of visible requests |
| POST | `/api/requests` | Create a pending request and return its detail and Location header |
| GET | `/api/requests/{id}` | Read the request, history and allowed actions |
| POST | `/api/requests/{id}/actions` | Submit an action, current version and optional note |
| GET | `/api/requests/metrics` | Compute dashboard values |
| GET | `/api/requests/export` | Export up to 10,000 matching rows with spreadsheet formula protection |

Use `Authorization: Bearer <accessToken>` for protected requests. Example creation and review bodies follow.

```json
{"title":"Docking station","description":"Connect two dispatch screens","category":"Equipment","priority":"High","estimatedCost":149}
```

```json
{"action":"Claim","version":1,"note":"Checking the equipment inventory."}
```

The list supports `q`, `status`, `priority`, `category`, `mine`, `assigned`, `overdue`, `sort`, `page` and `pageSize` (1–100). Sort by `newest`, `oldest`, `due` or `cost`. Search accepts a title fragment or request ID. The API rejects invalid input with 400, unauthorized actions with 403 and stale or invalid transitions with 409. Inaccessible request IDs return 404.

## Verification

Use Python 3.11+ and the .NET 10 SDK. The HTTP tests start isolated API processes on loopback. The comparison also needs full Git history.

```sh
dotnet build TeamDesk.slnx -c Release
python tests/accounts.py
python tests/integration.py
python tests/benchmark.py
python tests/compare_payload.py
```

For the browser walkthrough, install Playwright and Chromium.

```sh
python -m pip install playwright
python -m playwright install chromium
python tests/browser.py
```

Set `TEAMDESK_SCREENSHOTS` to a directory to capture desktop and mobile views during the browser test. The SQL Server integration suite requires an empty, disposable local database named `TeamDeskTests` and a connection string supplied as `TEAMDESK_TEST_SQLSERVER`.
