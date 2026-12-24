[TeamDesk](../README.md) / Setup and verification

# Setup and verification

For a first look, use the [SQLite demo](../README.md#run-the-demo). The instructions below cover SQL Server, provisioned accounts and the checks used in CI. Run commands from the repository root with the .NET 10 SDK installed.

## SQL Server setup

The API's `http` profile defaults to SQL Server Express LocalDB on Windows and the `TeamDeskLearning` database. To use a different SQL Server instance, supply `ConnectionStrings__TeamDesk` in the environment for the migration and API processes. You can also use .NET user secrets in development.

Back up an existing database before applying schema changes. Stop the demo API before starting the standard profile on the same port.

```sh
dotnet tool restore
dotnet tool run dotnet-ef database update --project src/TeamDesk.Api
```

The [workflow migration](../src/TeamDesk.Api/Migrations/20261224212802_RequestWorkflow.cs) preserves existing requests and statuses. Older records can lack a submitter, owner and creation time. Reviewers and managers can see these records. Missing timing data is excluded from decision rates and durations. Clients upgrading from the original API must handle paginated lists and use [versioned actions](api.md#apply-an-action) for status changes.

### Provision accounts

Use the local `add-user` command once per account. It prompts for a password of 12–256 characters and stores its ASP.NET Core Identity hash. The example addresses below are fictional. Provisioned accounts and demo users require separate databases.

```sh
dotnet run --project src/TeamDesk.Api --launch-profile http -- add-user alex@example.test Requester "Alex Morgan"
dotnet run --project src/TeamDesk.Api --launch-profile http -- add-user jordan@example.test Reviewer "Jordan Lee"
dotnet run --project src/TeamDesk.Api --launch-profile http -- add-user priya@example.test Manager "Priya Shah"
```

Start the API and web application in separate terminals.

```sh
dotnet run --project src/TeamDesk.Api --launch-profile http
```

```sh
dotnet run --project src/TeamDesk.Web --launch-profile http
```

Check [API health](http://localhost:5134/health), open [TeamDesk](http://localhost:5135) and sign in with a provisioned email and password.

## Configuration

| Variable | Process | Purpose |
| --- | --- | --- |
| `ConnectionStrings__TeamDesk` | API | SQL Server connection string or a separate development SQLite file |
| `Database__Provider` | API | Defaults to `SqlServer`. The demo profile selects `Sqlite`. |
| `Database__Migrate` | API | Set to `true` to run SQL Server migrations at startup. The test harness uses this setting. |
| `Demo__Enabled` | API | Enables fictional account selection only in Development. The `demo` profile sets it to `true`. |
| `Demo__Count` | API | Seeds 0–50,000 sample requests on a fresh demo database. Defaults to 160. |
| `TeamDeskApi__BaseAddress` | Web | Defaults to `http://localhost:5134/`. Use the API address reachable from the Blazor server, including the trailing slash. |
| `TEAMDESK_TEST_SQLSERVER` | Integration tests | Optional connection string for an empty local `TeamDeskTests` database |
| `CHROMIUM_PATH` | Browser test | Optional custom Chromium executable |
| `TEAMDESK_SCREENSHOTS` | Browser test | Optional directory for seven PNG captures |

### Operating limits

- The demo and SQLite require Development. Keep the demo on loopback. The sample database persists across launches and existing demo accounts prevent reseeding.
- For hosted environments, configure HTTPS, a SQL Server connection and secure, persistent ASP.NET Core Data Protection keys. Keep connection secrets outside source control.
- Login attempts share a fixed one-minute window per peer IP at the API. The standard limit is 20 attempts and the demo limit is 100. Blazor users connecting through the same web host can share a limit.
- The web app keeps the bearer token in protected session storage for the current tab. Signing out removes that tab's token. Issued tokens expire after eight hours and there is no server-side revocation endpoint.
- Decision targets use elapsed UTC hours. Weekends and holidays count. The detail view shows the latest 100 events, and exports require 10,000 or fewer matching rows.

## Run the tests

Use Python 3.11 or newer. The HTTP tests start isolated Kestrel processes on loopback. The default test database is temporary SQLite.

```sh
dotnet build TeamDesk.slnx -c Release
dotnet tool restore
dotnet tool run dotnet-ef migrations has-pending-model-changes --project src/TeamDesk.Api --configuration Release --no-build
python tests/accounts.py
python tests/integration.py
```

To repeat the Windows SQL Server job, use a fresh, disposable LocalDB database named `TeamDeskTests`. The integration suite adds sample accounts and requests. The harness restricts this setting to local test instances.

```powershell
sqllocaldb start MSSQLLocalDB
$env:TEAMDESK_TEST_SQLSERVER = 'Server=(localdb)\MSSQLLocalDB;Database=TeamDeskTests;Trusted_Connection=True;TrustServerCertificate=True'
python tests/integration.py
Remove-Item Env:TEAMDESK_TEST_SQLSERVER
```

### Browser walkthrough and screenshots

The [browser test](../tests/browser.py) launches both applications against a fresh database, switches profiles and verifies a purchase, a CSV download and the mobile layout. Install Playwright and Chromium once.

```sh
python -m pip install "playwright>=1.50,<2"
python -m playwright install chromium
python tests/browser.py
```

To regenerate the gallery, set `TEAMDESK_SCREENSHOTS` to an output directory before running the test. The following command uses a temporary directory on Linux or macOS. Review the images before replacing the saved gallery.

```sh
TEAMDESK_SCREENSHOTS="$(mktemp -d)"
export TEAMDESK_SCREENSHOTS
echo "$TEAMDESK_SCREENSHOTS"
python tests/browser.py
```

The desktop viewport is 1440 × 960. The mobile viewport is 390 × 844. Dates in the screenshots follow the test run's UTC clock.

## Reproduce the benchmarks

Build the Release solution above and use a clone with full Git history. Neither benchmark needs a running demo server. Each starts its own local services. The following commands write JSON to the console.

```sh
python tests/benchmark.py
python tests/compare_payload.py
```

1. [Timing and reconciliation](../tests/benchmark.py) seeds 10,000 synthetic requests, visits every 20-row page and checks IDs for gaps and duplicates. It independently recalculates the dashboard, then verifies the fulfillment count after the write workload. The three workloads total 1,000 timed HTTP calls, excluding warm-ups, authentication and verification.
2. [Initial response comparison](../tests/compare_payload.py) extracts the [original API](https://github.com/AhmedKamal-41/C-_web_dev/tree/eb1d8071b670afc5477539091963733fae2940a6/src/TeamDesk.Api) into a temporary directory. It switches the database provider to SQLite and keeps the original controller and serializer. Both API versions read the same 10,000 rows. The comparison adds the new first page and metrics response sizes before computing the reduction against the original full list.

The saved [timings](benchmarks/timings.json) and [response sizes](benchmarks/payload.json) come from a local Linux run. Machine load affects elapsed time and generated timestamps can change exact payload sizes. Each successful [CI run](https://github.com/AhmedKamal-41/C-_web_dev/actions/workflows/verify.yml) publishes its own `measurements` artifact.
