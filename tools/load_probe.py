#!/usr/bin/env python3
"""Open-loop, aggregate-rate baseline against two independently addressed APIs."""
import argparse
import concurrent.futures
import datetime
import json
import math
import platform
import time
import urllib.error
import urllib.request
import uuid
from collections import Counter, defaultdict

PATH = "/api/assessment-requests"


def request(origin, method, body, timeout, key):
    data = json.dumps(body).encode() if body is not None else None
    req = urllib.request.Request(origin.rstrip("/") + PATH, data=data, method=method,
                                 headers={"X-Api-Key": key, "Content-Type": "application/json"})
    start = time.monotonic()
    try:
        with urllib.request.urlopen(req, timeout=timeout) as response:
            response.read()
            return (time.monotonic() - start) * 1000, str(response.status)
    except urllib.error.HTTPError as error:
        return None, "conflict_409" if error.code == 409 else f"http_{error.code}"
    except (TimeoutError, OSError, urllib.error.URLError) as error:
        return None, "timeout" if isinstance(error, TimeoutError) or "timed out" in str(error).lower() else "network_error"


def order(order_id):
    return {"externalOrderId": order_id, "countryCode": "DE", "currency": "EUR",
            "estimatedDamageAmount": 100, "damageType": "Water",
            "incidentDate": datetime.datetime.now(datetime.timezone.utc).date().isoformat(),
            "documents": ["DamagePhoto", "Invoice"]}


def warm_up(args, run_id):
    for index, origin in enumerate(args.origins):
        for method, body in (("POST", order(f"warmup-{run_id}-{index}")), ("GET", None)):
            duration, status = request(origin, method, body, args.timeout, args.key)
            if duration is None:
                raise RuntimeError(f"Warm-up failed for {method} {origin}: {status}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--origins", nargs=2, required=True, help="Two API origins, e.g. http://localhost:8080 http://localhost:8081")
    parser.add_argument("--seconds", type=int, default=30, help="Duration per rate (default: 30)")
    parser.add_argument("--timeout", type=float, default=10)
    parser.add_argument("--key", default="demo-key-a")
    args = parser.parse_args()
    if args.seconds < 1 or args.timeout <= 0 or args.origins[0].rstrip('/') == args.origins[1].rstrip('/'):
        parser.error("seconds and timeout must be positive and origins must differ")
    run_id = uuid.uuid4().hex[:12]
    print(json.dumps({"utc": datetime.datetime.now(datetime.timezone.utc).isoformat(),
                      "platform": platform.platform(), "python": platform.python_version(),
                      "origins": args.origins, "seconds_per_rate": args.seconds,
                      "timeout_seconds": args.timeout, "mix": "50% list GET, 50% unique create POST",
                      "run_id": run_id}), flush=True)
    warm_up(args, run_id)
    sequence = 0
    for rate in (10, 25, 50):
        results = defaultdict(list)
        failures = defaultdict(Counter)
        jobs = []
        started = time.monotonic()
        with concurrent.futures.ThreadPoolExecutor(max_workers=128) as pool:
            for i in range(rate * args.seconds):
                scheduled = started + i / rate
                delay = scheduled - time.monotonic()
                if delay > 0:
                    time.sleep(delay)
                method = "GET" if sequence % 2 == 0 else "POST"
                # Alternate origins independently of the GET/POST alternation.
                origin = args.origins[(sequence // 2) % 2]
                body = None if method == "GET" else order(f"load-{run_id}-{sequence}")
                jobs.append((method, pool.submit(request, origin, method, body, args.timeout, args.key)))
                sequence += 1
            scheduling_seconds = time.monotonic() - started
            for method, future in jobs:
                elapsed, status = future.result()
                if elapsed is None:
                    failures[method][status] += 1
                else:
                    results[method].append(elapsed)
        for method in ("GET", "POST"):
            values = sorted(results[method])
            print(json.dumps({"rate_per_second": rate, "endpoint": f"{method} {PATH}",
                              "success": len(values), "p95_ms": round(values[math.ceil(.95 * len(values)) - 1], 2) if values else None,
                              "failures": dict(failures[method]), "scheduling_seconds": round(scheduling_seconds, 2)}), flush=True)


if __name__ == "__main__":
    main()
