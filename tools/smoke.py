"""Exercise the public API through the running Compose stack."""
import datetime
import json
import sys
import time
import urllib.error
import urllib.request
import uuid

BASE = sys.argv[1].rstrip("/")
REQUESTS = "/api/assessment-requests"
KEY_A = "demo-key-a"
KEY_B = "demo-key-b"


def call(expected, method, path, *, key=KEY_A, body=None, etag=None):
    headers = {"Accept": "application/json, application/problem+json"}
    if key:
        headers["X-Api-Key"] = key
    if etag:
        headers["If-Match"] = etag
    data = None
    if body is not None:
        data = json.dumps(body).encode()
        headers["Content-Type"] = "application/json"
    request = urllib.request.Request(BASE + path, data=data, headers=headers, method=method)
    try:
        response = urllib.request.urlopen(request, timeout=8)
    except urllib.error.HTTPError as error:
        response = error
    with response:
        payload = response.read()
        if response.status != expected:
            raise RuntimeError(f"{method} {path}: expected {expected}, got {response.status}: {payload!r}")
        result = json.loads(payload) if "json" in response.headers.get("Content-Type", "") else payload
        print(f"{method} {path}: {response.status}", file=sys.stderr)
        return result, response.headers


def main():
    for attempt in range(20):
        try:
            call(200, "GET", "/health", key=None)
            break
        except (urllib.error.URLError, TimeoutError):
            if attempt == 19:
                raise
            time.sleep(1)

    body = {
        "externalOrderId": "smoke-" + uuid.uuid4().hex,
        "countryCode": "DE",
        "currency": "EUR",
        "estimatedDamageAmount": 100,
        "damageType": "Water",
        "incidentDate": datetime.datetime.now(datetime.timezone.utc).date().isoformat(),
        "documents": [],
    }
    call(401, "POST", REQUESTS, key=None, body=body)
    created, first = call(201, "POST", REQUESTS, body=body)
    assert created["status"] == "AwaitingDocuments" and first["ETag"] == '"1"'
    path = first["Location"]
    call(404, "GET", path, key=KEY_B)
    call(404, "GET", path + "/history", key=KEY_B)

    docs = {"documents": ["DamagePhoto", "Invoice"]}
    call(428, "POST", path + "/documents", body=docs)
    opened, second = call(200, "POST", path + "/documents", body=docs, etag=first["ETag"])
    assert opened["status"] == "Open" and opened["route"] == "AutomaticReview"
    call(412, "POST", path + "/transitions", body={"action": "Start"}, etag=first["ETag"])

    started, third = call(200, "POST", path + "/transitions", body={"action": "Start"}, etag=second["ETag"])
    assert started["status"] == "InReview"
    finished, fourth = call(200, "POST", path + "/transitions", body={"action": "Complete"}, etag=third["ETag"])
    assert finished["status"] == "Completed" and fourth["ETag"] == '"4"'
    call(409, "POST", path + "/documents", body=docs, etag=fourth["ETag"])

    replay, replay_headers = call(200, "POST", REQUESTS, body=body)
    assert replay["id"] == created["id"] and replay["status"] == "Completed"
    assert replay_headers["ETag"] == fourth["ETag"]
    conflict, _ = call(409, "POST", REQUESTS, body={**body, "estimatedDamageAmount": 101})
    assert conflict["externalOrderId"] == body["externalOrderId"]

    history, _ = call(200, "GET", path + "/history")
    assert [entry["trigger"] for entry in history] == ["RequestCreated", "AddDocuments", "Start", "Complete"]
    print(uuid.UUID(created["id"]))


if __name__ == "__main__":
    main()