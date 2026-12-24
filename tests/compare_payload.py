"""Compare actual uncompressed response body sizes on the same 10,000-row fixture.

Requires full Git history. The original controller and serializer run unchanged in
a temporary directory on loopback. Only the database provider is swapped for SQLite.
"""
import io
import json
import subprocess
import sys
import tempfile
import zipfile
from contextlib import closing
from pathlib import Path

from benchmark import COUNT, PAGE_SIZE
from harness import REQUESTS, Client, server

# src/TeamDesk.Api tree of eb1d8071b670afc5477539091963733fae2940a6
ORIGINAL = "ef86bee13555b9364cc86ece6e9d6abaa98e5170"


def build_original(root):
    archive = subprocess.check_output(["git", "archive", "--format=zip", ORIGINAL], cwd=Path(__file__).resolve().parents[1])
    with zipfile.ZipFile(io.BytesIO(archive)) as files:
        files.extractall(root)
    startup = root / "Program.cs"
    startup.write_text(startup.read_text().replace("UseSqlServer(", "UseSqlite("))
    project = root / "TeamDesk.Api.csproj"
    sqlserver = next(line for line in project.read_text().splitlines() if 'Include="Microsoft.EntityFrameworkCore.SqlServer"' in line)
    project.write_text(project.read_text().replace(sqlserver, sqlserver + "\n" + sqlserver.replace("SqlServer", "Sqlite")))
    subprocess.run(["dotnet", "build", str(project), "-c", "Release", "-m:1", "-v:q"],
                   cwd=root, check=True, stdout=sys.stderr)
    return root / "bin/Release/net10.0/TeamDesk.Api.dll"


def compare(root):
    original = build_original(root)

    def shared_fixture(env):
        env["ConnectionStrings__TeamDesk"] = f"Data Source={root / 'same.db'}"

    with server(count=COUNT, setup=shared_fixture) as port, closing(Client(port).login("jordan")) as client:
        new = client.send("GET", f"{REQUESTS}?pageSize={PAGE_SIZE}")
        summary = client.send("GET", REQUESTS + "/metrics")
    with server(setup=shared_fixture, api=original, probe=REQUESTS) as port, closing(Client(port)) as client:
        old = client.send("GET", REQUESTS)

    page = new.json()
    all_ids = {item["id"] for item in old.json()}
    if (len(all_ids) != COUNT or page["total"] != COUNT or len(page["items"]) != PAGE_SIZE
            or not all(item["id"] in all_ids for item in page["items"]) or summary.json()["total"] != COUNT):
        raise ValueError("Mismatched comparison datasets")
    size = len(new.body) + len(summary.body)
    return {
        "original_api_tree": ORIGINAL,
        "dataset": "Same SQLite database, synthetic requests, Release Kestrel",
        "rows": COUNT, "page_size": PAGE_SIZE,
        "original_full_list_bytes": len(old.body),
        "new_first_page_bytes": len(new.body),
        "new_metrics_bytes": len(summary.body),
        "new_first_page_plus_metrics_bytes": size,
        "initial_data_reduction_percent": round(100 * (1 - size / len(old.body)), 2),
    }


if __name__ == "__main__":
    with tempfile.TemporaryDirectory() as folder:
        print(json.dumps(compare(Path(folder)), indent=2))
