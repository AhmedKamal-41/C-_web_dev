"""Verify credential-backed access separately from the passwordless demo."""
import secrets
import subprocess
import unittest

from harness import API, Client, server


class Accounts(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.password = secrets.token_urlsafe(24)
        cls.email = "office@example.test"

        def provision(env):
            def add(role, password, status):
                result = subprocess.run(["dotnet", str(API), "add-user", cls.email, role, "Office staff"],
                                        input=password + "\n", text=True, cwd=API.parent, env=env,
                                        capture_output=True, timeout=30)
                if result.returncode != status or password in result.stdout + result.stderr:
                    raise AssertionError("Account setup failed or disclosed credentials")
            add("Administrator", cls.password, 2)
            add("Reviewer", "too-short", 2)
            add("Requester", cls.password, 0)
            add("Manager", secrets.token_urlsafe(24), 2)

        cls.port = cls.enterClassContext(server(demo=False, setup=provision))

    def setUp(self):
        self.client = Client(self.port)
        self.addCleanup(self.client.close)

    def test_demo_sign_in_disabled(self):
        self.assertEqual(self.client.get("/api/auth/demo"), [])
        self.client.send("POST", "/api/auth/demo", {"email": "jordan@example.test"}, 404)

    def test_invalid_password_and_unknown_user(self):
        for email in (self.email, "unknown@example.test"):
            self.client.send("POST", "/api/auth/login", {"email": email, "password": "invalid"}, 401)

    def test_server_assigns_provisioned_role(self):
        body = {"email": self.email.upper(), "password": self.password, "role": "Manager"}
        login = self.client.send("POST", "/api/auth/login", body).json()
        self.assertEqual(login["expiresIn"], 8 * 3600)
        self.client.token = login["accessToken"]
        profile = self.client.get("/api/auth/me")
        self.assertFalse(profile["demo"])
        self.assertEqual(profile["user"]["role"], "Requester")
        self.assertEqual(self.client.get("/api/requests")["total"], 0)


if __name__ == "__main__":
    unittest.main(verbosity=2)
