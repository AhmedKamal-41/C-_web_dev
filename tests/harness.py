"""Loopback-only Kestrel harness. Requires Python 3.11+ and a Release build."""

import json
import os
import re
import subprocess
import tempfile
import time
from contextlib import contextmanager
from email.message import Message
from http.client import HTTPConnection
from pathlib import Path
from typing import NamedTuple

API = Path(__file__).resolve().parents[1] / "src/TeamDesk.Api/bin/Release/net10.0/TeamDesk.Api.dll"
REQUESTS = "/api/requests"


class Response(NamedTuple):
    status: int
    body: bytes
    headers: Message

    def json(self):
        return json.loads(self.body)


class Client:
    """An independent HTTP/1.1 connection, also used for concurrent requests."""

    def __init__(self, port, token=None):
        self.http = HTTPConnection("127.0.0.1", port, timeout=60)
        self.token = token

    def send(self, method, path, body=None, expected=200):
        headers = {}
        if self.token:
            headers["Authorization"] = "Bearer " + self.token
        if body is not None:
            headers["Content-Type"] = "application/json"
            body = json.dumps(body).encode()
        self.http.request(method, path, body=body, headers=headers)
        reply = self.http.getresponse()
        result = Response(reply.status, reply.read(), reply.headers)
        if result.status not in ((expected,) if isinstance(expected, int) else expected):
            detail = result.body[:300] if result.status >= 400 else b""
            raise AssertionError(f"{method} {path} expected {expected}, got {result.status}: {detail!r}")
        return result

    def get(self, path):
        return self.send("GET", path).json()

    def login(self, name):
        credentials = {"email": name + "@example.test"}
        self.token = self.send("POST", "/api/auth/demo", credentials).json()["accessToken"]
        return self

    def close(self):
        self.http.close()


@contextmanager
def server(count=0, sql_server=None, *, demo=True, setup=None, api=API, probe="/health"):
    """Always start an isolated child process. Never point the tests at a running API."""
    if not api.is_file():
        raise RuntimeError("Run dotnet build TeamDesk.slnx -c Release first.")
    if sql_server:
        # The optional SQL connection is only for a disposable local CI container.
        databases = re.findall(r"(?:^|;)\s*(?:Database|Initial Catalog)\s*=\s*([^;]+)", sql_server, re.IGNORECASE)
        if databases != ["TeamDeskTests"] or not re.match(
            r"Server=(?:(?:localhost|127\.0\.0\.1)(?:,\d+)?|\(localdb\)\\MSSQLLocalDB);", sql_server, re.IGNORECASE
        ):
            raise ValueError("Use Server=localhost,1433;Database=TeamDeskTests;... on a fresh CI instance.")

    with tempfile.TemporaryDirectory() as folder:
        temp = Path(folder)
        env = dict(os.environ, ASPNETCORE_ENVIRONMENT="Development", DOTNET_ENVIRONMENT="Development",
                   Demo__Enabled=str(demo).lower(), Demo__Count=str(count), Database__Migrate="true",
                   Database__Provider="SqlServer" if sql_server else "Sqlite",
                   ConnectionStrings__TeamDesk=sql_server or f"Data Source={temp / 'fixture.db'}",
                   Logging__LogLevel__Default="Warning")
        env["Logging__LogLevel__Microsoft.Hosting.Lifetime"] = "Information"
        if setup:
            setup(env)
        log = temp / "api.log"
        with log.open("wb") as output:
            child = subprocess.Popen(["dotnet", str(api), "--urls", "http://127.0.0.1:0"],
                                     cwd=api.parent, env=env, stdout=output, stderr=output)
            try:
                deadline = time.monotonic() + 120
                while time.monotonic() < deadline and child.poll() is None:
                    info = log.read_text(errors="replace")
                    match = re.search(r"Now listening on: http://127\.0\.0\.1:(\d+)", info)
                    if match:
                        port = int(match[1])
                        check = Client(port)
                        try:
                            check.send("GET", probe)
                        finally:
                            check.close()
                        yield port
                        return
                    time.sleep(0.1)
                raise RuntimeError("Kestrel startup failed.\n" + log.read_text(errors="replace")[-2000:])
            finally:
                if child.poll() is None:
                    child.terminate()
                    try:
                        child.wait(timeout=10)
                    except subprocess.TimeoutExpired:
                        child.kill()
                        child.wait()
