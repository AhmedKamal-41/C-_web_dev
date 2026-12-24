<div align="center">
  <img src="src/TeamDesk.Web/wwwroot/logo.svg" alt="TeamDesk logo" width="88">
</div>

# TeamDesk - Internal Request Management

TeamDesk helps operations teams manage equipment, software, access and purchase requests. Employees can see who owns a request and when a decision is due. Reviewers work from a shared queue, managers authorize high-value purchases, and both can track overdue work through fulfillment.

[![Verify TeamDesk](https://github.com/AhmedKamal-41/C-_web_dev/actions/workflows/verify.yml/badge.svg?branch=main)](https://github.com/AhmedKamal-41/C-_web_dev/actions/workflows/verify.yml)
![C# and .NET 10](https://img.shields.io/badge/C%23-.NET%2010-512BD4?logo=dotnet&logoColor=white)
![ASP.NET Core](https://img.shields.io/badge/ASP.NET%20Core-Web%20API-512BD4)
![Blazor](https://img.shields.io/badge/Blazor-Interactive%20Server-5C2D91?logo=blazor&logoColor=white)
![EF Core](https://img.shields.io/badge/EF%20Core-10-3567A4)
![SQL Server](https://img.shields.io/badge/SQL%20Server-Database-A4262C)
![Playwright](https://img.shields.io/badge/Playwright-Chromium-147961)

**[Run the demo](#run-the-demo)** · [Screenshots](#screenshots) · [Benchmarks](#benchmarks) · [API reference](docs/api.md) · [SQL Server setup](docs/setup.md)

<p align="center">
  <a href="docs/screenshots/queue.png">
    <img src="docs/screenshots/queue.png" alt="TeamDesk reviewer queue showing 160 sample requests, six overdue decisions, filters, owners and deadlines" width="100%">
  </a>
</p>

## Table of contents

| Explore the product | Explore the implementation | Run and verify |
| --- | --- | --- |
| [Key features](#key-features) | [Engineering highlights](#engineering-highlights) | [Local demo](#run-the-demo) |
| [Request lifecycle](#request-lifecycle) | [System architecture](#system-architecture) | [SQL Server and accounts](docs/setup.md) |
| [Screenshots](#screenshots) | [Security and access](#security-and-access) | [Testing strategy](#testing-strategy) |
| [Operational metrics](#operational-metrics) | [API reference](docs/api.md) | [Benchmarks](#benchmarks) |

## Key features

- **Request intake.** Choose a category, set a priority and enter an estimated cost. The form shows the decision target in hours and flags purchases that require a manager.
- **Queue management.** Search by title or ID, filter by status, category or priority, and sort by due date or cost. Reviewers can focus on overdue work or requests they own.
- **Approval history.** Each claim, comment, transfer, decision and fulfillment records the actor, timestamp and resulting status. Rejections require a reason.
- **Reporting.** Compare daily submissions with decisions, inspect requests by priority and export filtered results to CSV. The mobile view keeps the same access rules.

## Engineering highlights

| Challenge | Design | Evidence |
| --- | --- | --- |
| The original queue downloaded every request on first load. | Fetch 20 projected rows and a separate summary. Load descriptions and history on demand. | [99.56% fewer initial response bytes](#benchmarks) on 10,000 synthetic requests |
| Two reviewers can claim the same request at once. | Check the version on each write and commit the status change and history event together. | [Concurrent claim test](tests/integration.py) checks for one successful claim and one conflict |
| A requester could try to retrieve someone else's data through a different endpoint. | Apply the same visibility rule to list, detail, action, reporting and export queries. | [Access tests](tests/integration.py) exercise the API directly |
| Dashboard totals can diverge from the queue. | Aggregate in the database and independently recalculate results from every page in the benchmark. | [Reconciliation across 500 pages](tests/benchmark.py) |

## Run the demo

Install the **.NET 10 SDK**. From the repository root, start the API in one terminal.

```sh
dotnet run --project src/TeamDesk.Api --launch-profile demo
```

Start the Blazor app in a second terminal.

```sh
dotnet run --project src/TeamDesk.Web --launch-profile http
```

Open [http://localhost:5135](http://localhost:5135). The API listens on port 5134. On first launch, the demo creates a local SQLite database with **four fictional profiles and 160 sample requests**. Changes persist across restarts. Keep this Development profile on loopback and use a separate database for [provisioned accounts](docs/setup.md).

### Walk through a purchase

Sign out between profiles. Use the same request ID throughout.

1. As **Alex Morgan**, select **New request**. Request a docking station for the dispatch desk, choose **Equipment** and **High**, and enter **$1,275**. Submit and save the ID.
2. As **Jordan Lee**, find the request and select **Claim request**. Add a comment about the vendor quote. Jordan can review the purchase, but the estimate requires a manager to approve it.
3. As **Priya Shah**, select **Take over**, **Approve** and **Mark fulfilled**. Close the panel and open **Insights**. Return to **Request queue**, search for the ID and select **Export CSV**.
4. As **Alex Morgan**, reopen the request from **My requests**. The activity panel shows all six events from submission through fulfillment.

## Request lifecycle

```mermaid
flowchart TD
    P["Pending"] -->|Claim| R["In review"]
    P -->|Cancel| C["Cancelled"]
    R -->|Cancel| C
    R -->|Reject with reason| X["Rejected"]
    R -->|Approve| A["Approved"]
    A -->|Mark fulfilled| F["Fulfilled"]
```

All three roles can submit requests. Nobody can review or fulfill their own submission. The submitter can cancel before a decision, and anyone with access can comment while the request is open.

The current owner can reject with a reason or approve an estimate below **$1,000**. At or above that threshold, the approver must be a manager who owns the review. A manager can take over an active review without resetting its deadline. The owner or a manager can record fulfillment after approval.

[Workflow rules](src/TeamDesk.Api/Services/RequestWorkflow.cs) · [Action payloads and error handling](docs/api.md#apply-an-action)

## Screenshots

These captures come from a single [Playwright walkthrough](tests/browser.py) using the running Blazor app and API. Select any image to open it at full resolution.

### Choose a profile and submit a request

The demo lets a visitor switch roles without sharing credentials. Alex's high-priority request has a 12-hour decision target. The form also explains why this estimate needs a manager.

| Demo profiles | Request submission |
| --- | --- |
| [![Choose between two requesters, a reviewer and a manager](docs/screenshots/workspace.png)](docs/screenshots/workspace.png) | [![Equipment request for a dispatch desk with the manager approval notice](docs/screenshots/submission.png)](docs/screenshots/submission.png) |

### Review and fulfillment

Priya takes ownership of request **#161** after Jordan checks the quote. The completed record keeps the original submission, reviewer comment, ownership change, decision and fulfillment together.

| Manager review | Completed activity history |
| --- | --- |
| [![Priya can approve or reject the purchase after taking over](docs/screenshots/review.png)](docs/screenshots/review.png) | [![Activity for the fulfilled request with six timestamped events](docs/screenshots/fulfilled.png)](docs/screenshots/fulfilled.png) |

### Mobile follow-up

Alex can see the fulfilled request at the top of the personal queue on a 390-pixel-wide screen.

<p align="center">
  <a href="docs/screenshots/phone.png">
    <img src="docs/screenshots/phone.png" alt="Alex's mobile queue with the fulfilled docking station request" width="290">
  </a>
</p>

## Operational metrics

The reviewer dashboard below shows the **160 sample requests before the walkthrough**. Six of the 17 requests awaiting a decision were overdue. Of the 135 timed decisions, 73 met their target, giving an on-time rate of **54.1%**.

[![Insights dashboard with 14 days of submissions and decisions, estimates, deadlines and category breakdowns](docs/screenshots/insights.png)](docs/screenshots/insights.png)

| Measure | Calculation |
| --- | --- |
| Overdue | Pending or in review with a deadline earlier than the current UTC time |
| On-time decisions | Approvals and rejections made by their deadline divided by all decisions with timing data |
| Mean decision time | Average elapsed time from submission to approval or rejection, based on whole seconds |
| Approved value | Sum of estimates for approved and fulfilled requests, counting each request once |
| Daily volume | Submissions and decisions grouped by their respective UTC dates over 14 days, including zero-activity days |

Decision targets run continuously from submission. Urgent requests get **4 hours**, high **12**, normal **48** and low **96**. Cancellations do not count as decisions. Approved value tracks estimated costs. The dashboard covers all records visible to the user, while the CSV follows queue filters.

[Metrics queries](src/TeamDesk.Api/Services/RequestMetrics.cs) · [Priority rules](src/TeamDesk.Contracts)

## System architecture

```mermaid
flowchart TD
    Browser["Desktop or mobile browser"] <-->|Blazor circuit| Web["TeamDesk.Web · Interactive Server"]
    Web -->|HTTP and bearer token| API["TeamDesk.Api · ASP.NET Core controllers"]
    API --> Actions["Workflow and history"]
    API --> Reports["Queue, reporting and CSV"]
    Actions --> DB["Entity Framework Core 10"]
    Reports --> DB
    DB --> SQL["SQL Server"]
    DB --> Demo["SQLite · demo and tests"]
```

| Component | Responsibility |
| --- | --- |
| [TeamDesk.Web](src/TeamDesk.Web) | Blazor components, protected per-tab session storage and a typed HTTP client |
| [TeamDesk.Api](src/TeamDesk.Api) | Authentication, role checks, request transitions, queries and exports |
| [TeamDesk.Contracts](src/TeamDesk.Contracts) | Shared C# request and response types, priorities, categories and approval threshold |
| [Persistence](src/TeamDesk.Api/Data/AppDbContext.cs) | Users, requests and events with indexes for queue ordering, ownership, deadlines and decisions |
| [Tests](tests) | Python HTTP clients, Playwright browser coverage and repeatable benchmarks |

The web app has no database connection. The API returns the available actions in each request’s detail response and checks the same rules again on submission. Every accepted action advances a version counter. If two clients act on the same version, one receives HTTP 409 and must reload. The database retains all events, and the detail response includes the latest 100.

## Security and access

- Requesters see only their own records. Reviewers and managers see the shared queue. The API derives the acting user and role from the authenticated identity.
- Administrators provision accounts locally. ASP.NET Core Identity hashes passwords. Bearer tokens expire after eight hours. Signing out clears the current tab. Server-side revocation is unavailable.
- Demo sign-in requires explicit Development configuration. CSV export escapes formula-like text and rejects selections above 10,000 rows.

See [configuration and operating limits](docs/setup.md) for login throttling, migrations and hosting considerations.

## Benchmarks

On the **same 10,000 synthetic requests**, the original list endpoint returned **2,051,813 bytes**. The new first page returned **7,523 bytes** and the dashboard summary added **1,535 bytes**. Together they used **9,058 bytes**, a **99.56% reduction in initial uncompressed API response data**.

This comparison measures how much data the initial queue needs. Fetching all 500 pages transferred 4,461,513 bytes in the recorded run. The comparison excludes headers, authentication and browser assets.

| Workload | Operations | HTTP calls | Median | p95 |
| --- | ---: | ---: | ---: | ---: |
| Fetch a 20-row page across the full queue | 500 | 500 | 6.12 ms | 12.45 ms |
| Calculate dashboard metrics | 100 | 100 | 61.07 ms | 77.15 ms |
| Create, claim, approve and fulfill one request | 100 | 400 | 17.89 ms | 29.07 ms |

The timing run used Release Kestrel, .NET 10, SQLite and sequential HTTP/1.1 over loopback on Linux x86-64. Timings include reading and parsing JSON and exclude five warm-ups per workload. The final row measures all four calls together. These local measurements do not establish production capacity, browser load time or employee time savings.

[Raw timings](docs/benchmarks/timings.json) · [Response sizes](docs/benchmarks/payload.json) · [Reproduction steps](docs/setup.md#reproduce-the-benchmarks) · [Original API](https://github.com/AhmedKamal-41/C-_web_dev/tree/eb1d8071b670afc5477539091963733fae2940a6/src/TeamDesk.Api)

## Testing strategy

[GitHub Actions](.github/workflows/verify.yml) runs two jobs on pull requests and pushes to `main`.

| Coverage | Checks |
| --- | --- |
| [Account tests](tests/accounts.py) | 3 tests for password failures, provisioned roles and disabled demo sign-in |
| [API integration](tests/integration.py) | 17 tests on both SQLite and SQL Server Express LocalDB, including simultaneous claims, access boundaries and dashboard totals |
| [Browser workflow](tests/browser.py) | Real sign-in, pagination, form validation cues, session restore, manager handoff, six history entries, CSV contents and mobile layout |
| [Benchmarks](tests/benchmark.py) | Page completeness, metric reconciliation, final fulfillment count and [comparison with the original API](tests/compare_payload.py) |

The Linux job checks for migration drift and publishes the JSON measurements. The Windows job applies SQL Server migrations before exercising the API. [Run the checks and regenerate the screenshots locally](docs/setup.md#run-the-tests).

## Author

[Ahmed Ali](https://github.com/AhmedKamal-41)
