import importlib.util
import io
import json
import pathlib
import unittest
from unittest.mock import patch

SCRIPT = pathlib.Path(__file__).with_name("railway_test_deploy.py")
SPEC = importlib.util.spec_from_file_location("railway_test_deploy", SCRIPT)
MODULE = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(MODULE)

REVISION = "a" * 40
REPOSITORY = "gym-one-fitness/gym-one-fitness-api"
REGISTRY = "ghcr.io"


class FakeClient:
    def __init__(self, replies):
        self.replies = list(replies)
        self.calls = []

    def query(self, stage, document, variables=None):
        self.calls.append((stage, document, variables))
        reply = self.replies.pop(0)
        if isinstance(reply, Exception):
            raise reply
        return reply


class Response:
    status = 200

    def __init__(self, body=b"Healthy\n"):
        self.body = body

    def __enter__(self):
        return self

    def __exit__(self, *args):
        return False

    def read(self, limit):
        return self.body[:limit]


class RailwayDeployTests(unittest.TestCase):
    def test_scope_must_match_exact_test_project_and_environment(self):
        client = FakeClient([{"projectToken": {"projectId": MODULE.PROJECT_ID, "environmentId": MODULE.ENVIRONMENT_ID}}])
        MODULE.verify_scope(client)
        self.assertEqual(len(client.calls), 1)
        for scope in (
            {"projectId": MODULE.PROJECT_ID, "environmentId": "wrong"},
            {"projectId": "wrong", "environmentId": MODULE.ENVIRONMENT_ID},
            {},
        ):
            with self.subTest(scope=scope):
                with self.assertRaisesRegex(MODULE.DeployError, "did not match the expected Test"):
                    MODULE.verify_scope(FakeClient([{"projectToken": scope}]))

    def test_deploy_service_updates_source_starts_deployment_and_validates_image(self):
        image = f"{REGISTRY}/{REPOSITORY}:api-{REVISION}"
        client = FakeClient([
            {"serviceInstanceUpdate": True},
            {"serviceInstanceDeployV2": "dep-1"},
            {"deployment": {"id": "dep-1", "status": "INITIALIZING", "meta": None}},
            {"deployment": {"id": "dep-1", "status": "SUCCESS", "meta": {"image": image}}},
        ])
        sleeps = []
        deployment_id = MODULE.deploy_service(
            client, "api", "service-1", "api", REGISTRY, REPOSITORY, REVISION, sleep=sleeps.append
        )
        self.assertEqual(deployment_id, "dep-1")
        self.assertEqual(sleeps, [5])
        update = client.calls[0][2]
        self.assertEqual(update["serviceId"], "service-1")
        self.assertEqual(update["environmentId"], MODULE.ENVIRONMENT_ID)
        self.assertEqual(update["input"]["source"]["image"], image)
        self.assertIn("serviceInstanceUpdate", client.calls[0][1])
        self.assertIn("serviceInstanceDeployV2", client.calls[1][1])
        self.assertEqual(client.calls[-1][2], {"id": "dep-1"})

    def test_deploy_service_rejects_terminal_failure_and_bad_metadata(self):
        for terminal_status in ("FAILED", "CRASHED", "REMOVED", "SKIPPED"):
            with self.subTest(status=terminal_status):
                client = FakeClient([
                    {"serviceInstanceUpdate": True},
                    {"serviceInstanceDeployV2": "dep-1"},
                    {"deployment": {"id": "dep-1", "status": terminal_status, "meta": None}},
                ])
                with self.assertRaisesRegex(MODULE.DeployError, f"ended with {terminal_status}"):
                    MODULE.deploy_service(
                        client, "api", "service-1", "api", REGISTRY, REPOSITORY, REVISION, sleep=lambda _: None
                    )
        bad_image_client = FakeClient([
            {"serviceInstanceUpdate": True},
            {"serviceInstanceDeployV2": "dep-1"},
            {"deployment": {"id": "dep-1", "status": "SUCCESS", "meta": {"image": "wrong"}}},
        ])
        with self.assertRaisesRegex(MODULE.DeployError, "unexpected image metadata"):
            MODULE.deploy_service(
                bad_image_client, "api", "service-1", "api", REGISTRY, REPOSITORY, REVISION, sleep=lambda _: None
            )

    def test_deploy_service_times_out_and_does_not_accept_missing_update(self):
        client = FakeClient(
            [{"serviceInstanceUpdate": True}, {"serviceInstanceDeployV2": "dep-1"}]
            + [{"deployment": {"id": "dep-1", "status": "BUILDING", "meta": None}}] * 60
        )
        sleeps = []
        with self.assertRaisesRegex(MODULE.DeployError, "Timed out waiting for api deployment"):
            MODULE.deploy_service(
                client, "api", "service-1", "api", REGISTRY, REPOSITORY, REVISION, sleep=sleeps.append
            )
        self.assertEqual(len(sleeps), 59)
        with self.assertRaisesRegex(MODULE.DeployError, "did not confirm"):
            MODULE.deploy_service(
                FakeClient([{"serviceInstanceUpdate": False}]),
                "api", "service-1", "api", REGISTRY, REPOSITORY, REVISION, sleep=lambda _: None
            )

    def test_deploy_all_uses_exact_service_ids_and_readiness(self):
        services = (("api", "sid-api", "api"), ("identity", "sid-id", "identity"), ("worker", "sid-worker", "worker"))
        replies = []
        for name, _, tag in services:
            image = f"{REGISTRY}/{REPOSITORY}:{tag}-{REVISION}"
            replies.extend([
                {"serviceInstanceUpdate": True},
                {"serviceInstanceDeployV2": f"dep-{name}"},
                {"deployment": {"id": f"dep-{name}", "status": "SUCCESS", "meta": {"image": image}}},
            ])
        client = FakeClient([{"projectToken": {"projectId": MODULE.PROJECT_ID, "environmentId": MODULE.ENVIRONMENT_ID}}] + replies)
        with patch.object(MODULE.urllib.request, "urlopen", side_effect=[Response(), Response()]):
            MODULE.deploy_all(
                client, REGISTRY, REPOSITORY, REVISION, sleep=lambda _: None, services=services, urls=("https://api/ready", "https://identity/ready")
            )
        updates = [call[2]["serviceId"] for call in client.calls if call[0].startswith("Railway source update")]
        self.assertEqual(updates, ["sid-api", "sid-id", "sid-worker"])
        self.assertEqual(len([c for c in client.calls if "serviceInstanceDeployV2" in c[1]]), 3)

    def test_readiness_retries_and_fails_after_limit(self):
        sleeps = []
        with patch.object(
            MODULE.urllib.request,
            "urlopen",
            side_effect=[MODULE.urllib.error.URLError("no"), Response(b"Unhealthy\n"), Response()],
        ):
            MODULE.wait_for_readiness(("https://api/ready",), sleep=sleeps.append)
        self.assertEqual(sleeps, [5, 5])
        sleeps = []
        with patch.object(MODULE.urllib.request, "urlopen", return_value=Response(b"Unhealthy\n")):
            with self.assertRaisesRegex(MODULE.DeployError, "Readiness check failed"):
                MODULE.wait_for_readiness(("https://api/ready",), sleep=sleeps.append)
        self.assertEqual(len(sleeps), 29)
        sleeps = []
        with patch.object(MODULE.urllib.request, "urlopen", side_effect=MODULE.urllib.error.URLError("no")):
            with self.assertRaisesRegex(MODULE.DeployError, "Readiness check failed"):
                MODULE.wait_for_readiness(("https://api/ready",), sleep=sleeps.append)
        self.assertEqual(len(sleeps), 29)

    def test_client_uses_project_token_header_and_hides_response_details(self):
        captured = {}

        class Connection:
            def __init__(self, host, timeout):
                self.host = host
                self.timeout = timeout

            def request(self, method, path, body, headers):
                captured.update(method=method, path=path, body=json.loads(body), headers=headers)

            def getresponse(self):
                response = io.StringIO(json.dumps({"data": {"projectToken": {}}}))
                response.status = 200
                return response

            def close(self):
                pass

        with patch.object(MODULE.http.client, "HTTPSConnection", Connection):
            MODULE.RailwayClient("fictional-secret").query("Scope check", MODULE.SCOPE_QUERY)
        self.assertEqual(captured["path"], "/graphql/v2")
        self.assertEqual(captured["headers"]["Project-Access-Token"], "fictional-secret")
        self.assertNotIn("Authorization", captured["headers"])

        class ErrorConnection(Connection):
            def getresponse(self):
                response = io.StringIO(json.dumps({"errors": [{"message": "Not Authorized fictional-secret"}]}))
                response.status = 200
                return response

        with patch.object(MODULE.http.client, "HTTPSConnection", ErrorConnection):
            with self.assertRaises(MODULE.DeployError) as ctx:
                MODULE.RailwayClient("fictional-secret").query("Source update for api", MODULE.UPDATE_SOURCE_MUTATION)
        self.assertEqual(str(ctx.exception), "Source update for api: Railway rejected the GraphQL request.")
        self.assertNotIn("fictional-secret", str(ctx.exception))

    def test_configuration_rejects_missing_or_unexpected_values(self):
        valid = {
            "RAILWAY_TOKEN": "fictional",
            "RAILWAY_PROJECT_ID": MODULE.PROJECT_ID,
            "RAILWAY_ENVIRONMENT_ID": MODULE.ENVIRONMENT_ID,
            "REGISTRY": REGISTRY,
            "REPOSITORY": "Gym-One-Fitness/gym-one-fitness-api",
            "GITHUB_SHA": REVISION,
        }
        token, registry, repository, revision = MODULE.load_config(valid)
        self.assertEqual((token, registry, repository, revision), ("fictional", REGISTRY, REPOSITORY, REVISION))
        for key, value in (
            ("RAILWAY_TOKEN", ""),
            ("RAILWAY_PROJECT_ID", "wrong"),
            ("RAILWAY_ENVIRONMENT_ID", "wrong"),
            ("REGISTRY", "docker.io"),
            ("REPOSITORY", "bad"),
            ("GITHUB_SHA", "short"),
        ):
            with self.subTest(key=key):
                bad = dict(valid)
                bad[key] = value
                with self.assertRaises(MODULE.DeployError):
                    MODULE.load_config(bad)


if __name__ == "__main__":
    unittest.main()
