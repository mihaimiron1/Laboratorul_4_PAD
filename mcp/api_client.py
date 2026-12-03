"""HTTP client for the Library API running in AWS (Books and Authors microservices).

Every tool in server.py calls the API through `call_api`, so errors are turned into
clear messages the AI model can read and act on (for example "book not found").
"""

import os
from typing import Any

import httpx
from mcp.server.mcpserver.exceptions import ToolError

# Gateway (Amazon API Gateway) in front of both microservices.
# Override with the LIBRARY_API_URL environment variable, e.g. http://localhost:8090 for docker compose.
API_URL = os.environ.get(
    "LIBRARY_API_URL", "https://ibm9v1n911.execute-api.eu-north-1.amazonaws.com"
).rstrip("/")

TIMEOUT_SECONDS = 15


async def call_api(
    method: str,
    path: str,
    *,
    params: dict[str, Any] | None = None,
    body: dict[str, Any] | None = None,
) -> dict[str, Any]:
    """Calls the API and returns {"data": <JSON body or None>, "served_by": ..., "cache": ...}.

    served_by is the container that answered (X-Instance-Id header, shows round-robin);
    cache is HIT/MISS when the answer came from Valkey/DynamoDB (X-Cache header).
    Raises ToolError with a readable message on any failure.
    """
    # Drop empty filters so the API only gets the ones the model actually set.
    params = {k: v for k, v in (params or {}).items() if v is not None and v != ""}

    try:
        async with httpx.AsyncClient(base_url=API_URL, timeout=TIMEOUT_SECONDS) as http:
            response = await http.request(method, path, params=params, json=body)
    except httpx.TimeoutException:
        raise ToolError(f"The Library API did not answer within {TIMEOUT_SECONDS} s. Try again later.")
    except httpx.HTTPError as error:
        raise ToolError(
            f"Could not reach the Library API at {API_URL} ({error.__class__.__name__}). "
            "The cloud services may be stopped."
        )

    if response.status_code == 404:
        raise ToolError(f"Not found: {method} {path}. Check the id; it may have been deleted.")
    if response.status_code == 400:
        raise ToolError(f"The API rejected the request as invalid: {response.text}")
    if response.status_code >= 500:
        raise ToolError(
            f"The Library API failed with HTTP {response.status_code}. "
            "If this repeats, the cloud services may be stopped or starting."
        )
    response.raise_for_status()

    return {
        "data": response.json() if response.content else None,
        "served_by": response.headers.get("X-Instance-Id"),
        "cache": response.headers.get("X-Cache"),
    }
