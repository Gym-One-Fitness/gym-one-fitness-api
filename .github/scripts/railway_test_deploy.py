#!/usr/bin/env python3
"""Deploy pinned Test images through Railway's public GraphQL API."""

import http.client
import json
import os
import re
import sys
import time
import urllib.error
import urllib.request

PROJECT_ID = "872e7201-35f6-4fcc-bffd-31b593765e50"
ENVIRONMENT_ID = "476b9148-f6db-4628-b2c2-46582624009b"
SERVICES = (
    ("api", "7fef277c-bf3f-4bcc-a9f5-a123ca37f560", "api"),
    ("identity", "ba381d23-a6a4-40dd-9723-2e06284e7495", "identity"),
    ("worker", "cf3a5560-50a1-4da2-859c-e208106e6d1f", "worker"),
)
READY_URLS = (
    "https://api-test-35bc0917.up.railway.app/health/ready",
    "https://identity-test-641a5a98.up.railway.app/health/ready",
)
TERMINAL_FAILURES = frozenset(("FAILED", "CRASHED", "REMOVED", "SKIPPED"))

SCOPE_QUERY = "query { projectToken { projectId environmentId } }"
UPDATE_SOURCE_MUTATION = """
mutation ($serviceId: String!, $environmentId: String!, $input: ServiceInstanceUpdateInput!) {
  serviceInstanceUpdate(serviceId: $serviceId, environmentId: $environmentId, input: $input)
}
"""
DEPLOY_MUTATION = """
mutation ($serviceId: String!, $environmentId: String!) {
  serviceInstanceDeployV2(serviceId: $serviceId, environmentId: $environmentId)
}
"""
DEPLOYMENT_QUERY = """
query ($id: String!) {
  deployment(id: $id) { id status meta }
}
"""


class DeployError(RuntimeError):
    """A safe deployment failure that can be written to CI logs."""


class RailwayClient:
    def __init__(self, token):
        self._token = token

    def query(self, stage, document, variables=None):
        if not self._token:
            raise DeployError(f"{stage}: Railway token is missing.")
        connection = http.client.HTTPSConnection("backboard.railway.com", timeout=15)
        try:
            body = json.dumps({"query": document, "variables": variables or {}})
            connection.request(
                "POST",
                "/graphql/v2",
                body,
                {
                    "Content-Type": "application/json",
                    "Project-Access-Token": self._token,
                },
            )
            response = connection.getresponse()
            if response.status != 200:
                raise DeployError(f"{stage}: Railway returned HTTP {response.status}.")
            result = json.load(response)
        except DeployError:
            raise
        except (ValueError, OSError, http.client.HTTPException):
            raise DeployError(f"{stage}: Railway HTTPS request or response failed.") from None
        finally:
            connection.close()
        if not isinstance(result, dict) or result.get("errors"):
            raise DeployError(f"{stage}: Railway rejected the GraphQL request.")
        data = result.get("data")
        if not isinstance(data, dict):
            raise DeployError(f"{stage}: Railway returned no query data.")
        return data


def load_config(env):
    token = env.get("RAILWAY_TOKEN", "").strip()
    if not token:
        raise DeployError("Railway scope check: Test secret is missing.")
    if env.get("RAILWAY_PROJECT_ID") != PROJECT_ID or env.get("RAILWAY_ENVIRONMENT_ID") != ENVIRONMENT_ID:
        raise DeployError("Railway scope check: workflow Test IDs do not match the expected Test scope.")
    registry = env.get("REGISTRY", "")
    repository = env.get("REPOSITORY", "").lower()
    revision = env.get("GITHUB_SHA", "")
    if registry != "ghcr.io" or not re.fullmatch(r"[a-z0-9][a-z0-9._-]*/[a-z0-9][a-z0-9._-]*", repository):
        raise DeployError("Deployment configuration: registry or repository is invalid.")
    if not re.fullmatch(r"[0-9a-f]{40}", revision):
        raise DeployError("Deployment configuration: commit revision is invalid.")
    return token, registry, repository, revision


def verify_scope(client):
    scope = client.query("Railway scope check", SCOPE_QUERY).get("projectToken")
    if (
        not isinstance(scope, dict)
        or scope.get("projectId") != PROJECT_ID
        or scope.get("environmentId") != ENVIRONMENT_ID
    ):
        raise DeployError("Railway scope check: token did not match the expected Test project and environment.")
    print("Railway scope check: existing token matched the expected Test project and environment.", flush=True)


def deploy_service(client, service_name, service_id, tag, registry, repository, revision, sleep=time.sleep):
    image = f"{registry}/{repository}:{tag}-{revision}"
    updated = client.query(
        f"Railway source update for {service_name}",
        UPDATE_SOURCE_MUTATION,
        {
            "serviceId": service_id,
            "environmentId": ENVIRONMENT_ID,
            "input": {"source": {"image": image}},
        },
    ).get("serviceInstanceUpdate")
    if updated is not True:
        raise DeployError(f"Railway source update for {service_name}: Railway did not confirm the update.")
    print(f"Railway source update: {service_name} set to {image}.", flush=True)

    deployment_id = client.query(
        f"Railway deployment start for {service_name}",
        DEPLOY_MUTATION,
        {"serviceId": service_id, "environmentId": ENVIRONMENT_ID},
    ).get("serviceInstanceDeployV2")
    if not isinstance(deployment_id, str) or not deployment_id:
        raise DeployError(f"Railway deployment start for {service_name}: Railway returned no deployment ID.")
    print(f"Railway deployment started: {service_name} {deployment_id}.", flush=True)

    for attempt in range(1, 61):
        deployment = client.query(
            f"Railway deployment status for {service_name}",
            DEPLOYMENT_QUERY,
            {"id": deployment_id},
        ).get("deployment")
        if not isinstance(deployment, dict) or deployment.get("id") != deployment_id:
            raise DeployError(f"Railway deployment status for {service_name}: unexpected deployment data.")
        status = deployment.get("status")
        if status == "SUCCESS":
            meta = deployment.get("meta")
            if not isinstance(meta, dict) or meta.get("image") != image:
                raise DeployError(
                    f"Railway deployment for {service_name} succeeded with unexpected image metadata."
                )
            print(f"Railway deployment ready: {service_name} {deployment_id}.", flush=True)
            return deployment_id
        if status in TERMINAL_FAILURES:
            raise DeployError(f"Railway deployment for {service_name} ended with {status}.")
        if attempt == 60:
            raise DeployError(f"Timed out waiting for {service_name} deployment.")
        sleep(5)
    raise DeployError(f"Timed out waiting for {service_name} deployment.")


def wait_for_readiness(urls, sleep=time.sleep):
    for url in urls:
        for attempt in range(1, 31):
            try:
                with urllib.request.urlopen(url, timeout=5) as response:
                    if response.status == 200 and response.read(64).decode("utf-8").strip() == "Healthy":
                        print(f"Ready: {url}", flush=True)
                        break
            except (urllib.error.HTTPError, urllib.error.URLError, OSError, UnicodeError):
                pass
            if attempt == 30:
                raise DeployError(f"Readiness check failed for {url}.")
            sleep(5)


def deploy_all(client, registry, repository, revision, sleep=time.sleep, services=SERVICES, urls=READY_URLS):
    verify_scope(client)
    for service_name, service_id, tag in services:
        deploy_service(
            client,
            service_name,
            service_id,
            tag,
            registry,
            repository,
            revision,
            sleep=sleep,
        )
    wait_for_readiness(urls, sleep=sleep)
    print("Railway Test deployment completed.", flush=True)


def main(env=None, sleep=time.sleep):
    env = os.environ if env is None else env
    token, registry, repository, revision = load_config(env)
    deploy_all(RailwayClient(token), registry, repository, revision, sleep=sleep)


if __name__ == "__main__":
    try:
        main()
    except DeployError as error:
        print(str(error), file=sys.stderr)
        raise SystemExit(1)
