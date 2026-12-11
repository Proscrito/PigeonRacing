"""Black-box simulator checks against an isolated loopback HTTP receiver."""

from contextlib import contextmanager
from http.server import BaseHTTPRequestHandler, HTTPServer
import json
import os
from pathlib import Path
from queue import Queue
import re
import subprocess
from threading import Thread
from time import monotonic
import unittest


ROOT = Path(__file__).resolve().parent
DLL = ROOT / "bin" / "Release" / "net10.0" / "PigeonRacing.Simulator.dll"
FIXTURE = ROOT / "demo.jsonl"


@contextmanager
def capture(statuses=(), ready_statuses=()):
    statuses, ready_statuses = iter(statuses), iter(ready_statuses)
    calls = Queue()

    class Receiver(BaseHTTPRequestHandler):
        def do_GET(self):
            status = next(ready_statuses, 200) if self.path == "/health/ready" else 404
            self.reply(status, b"")

        def do_POST(self):
            body = self.rfile.read(int(self.headers["Content-Length"]))
            if self.path != "/events":
                status = 404
            elif self.headers.get_content_type() != "application/json":
                status = 415
            else:
                status = next(statuses, 200)
            self.reply(status, body)

        def reply(self, status, body):
            calls.put((self.command, self.path, status, body, monotonic()))
            self.send_response(status)
            self.send_header("Content-Length", "0")
            self.end_headers()

        def log_message(self, *_):
            pass

    with HTTPServer(("127.0.0.1", 0), Receiver) as server:
        thread = Thread(target=server.serve_forever)
        thread.start()
        try:
            with subprocess.Popen(
                ["dotnet", str(DLL)], stdout=subprocess.PIPE, stderr=subprocess.PIPE,
                text=True, env={**os.environ, "API_BASE_URL": f"http://127.0.0.1:{server.server_port}"}
            ) as process:
                try:
                    yield process, calls
                finally:
                    if process.poll() is None:
                        process.terminate()
                    try:
                        process.communicate(timeout=5)
                    except subprocess.TimeoutExpired:
                        process.kill()
                        process.communicate()
                        raise
        finally:
            server.shutdown()
            thread.join()


class SimulatorReplayTests(unittest.TestCase):
    def test_restart_replays_demo_bytes_in_order_and_only_demo_ids(self):
        expected = FIXTURE.read_bytes().splitlines()
        self.assertEqual(len(expected), 10)
        for launch in range(2):
            with capture() as (_, calls):
                self.assertEqual(calls.get(timeout=8)[:3], ("GET", "/health/ready", 200))
                for payload in expected:
                    last = calls.get(timeout=8)
                    self.assertEqual(last[:4], ("POST", "/events", 200, payload))
                if launch == 0:
                    repeated = calls.get(timeout=38)
                    self.assertEqual(repeated[:4], ("POST", "/events", 200, expected[0]))
                    self.assertGreaterEqual(repeated[4] - last[4], 29.9)

        race_ids, timer_ids, rings, loft_ids = set(), set(), set(), set()
        for payload in expected:
            event = json.loads(payload)
            if "race_id" in event:
                race_ids.add(event["race_id"])
            if "timer_id" in event:
                timer_ids.add(event["timer_id"])
            rings.update(event[key] for key in ("ring", "old_ring", "new_ring") if key in event)
            rings.update(entry["ring"] for entry in event.get("entries", []))
            loft_ids.update(entry["loft_id"] for entry in event.get("entries", []))
            loft_ids.update(event.get("distances_m", {}))
        for ids in (race_ids, timer_ids, rings, loft_ids):
            self.assertTrue(ids)
            self.assertTrue(all(value.startswith("PR-DEMO-") for value in ids), ids)

    def test_transient_posts_retry_identical_bytes_with_capped_backoff(self):
        statuses = (503, 429, 408, 500, 200)
        with capture((200, 200, *statuses), ready_statuses=(503, 200)) as (process, calls):
            for status in (503, 200):
                self.assertEqual(calls.get(timeout=8)[:3], ("GET", "/health/ready", status))
            expected = FIXTURE.read_bytes().splitlines()
            for payload in expected[:2]:
                self.assertEqual(calls.get(timeout=8)[:4], ("POST", "/events", 200, payload))
            attempts = [calls.get(timeout=8) for _ in statuses]
            self.assertEqual([attempt[:4] for attempt in attempts],
                             [("POST", "/events", status, expected[2]) for status in statuses])
            for delay, (earlier, later) in zip((0.25, 0.5, 1, 1), zip(attempts, attempts[1:])):
                self.assertGreaterEqual(later[4] - earlier[4], delay - 0.05)
            self.assertEqual(calls.get(timeout=8)[:4], ("POST", "/events", 200, expected[3]))
            process.terminate()
            _, stderr = process.communicate(timeout=5)
            requested_delays = re.findall(
                r"Demo event 3/10 attempt \d+ failed .*; retrying in (\d+) ms\.", stderr)
            self.assertEqual(requested_delays, ["250", "500", "1000", "1000"])

    def test_exhausted_transient_burst_pauses_then_resumes_same_event(self):
        with capture((503,) * 5) as (_, calls):
            self.assertEqual(calls.get(timeout=8)[:3], ("GET", "/health/ready", 200))
            first = FIXTURE.read_bytes().splitlines()[0]
            for _ in range(5):
                last = calls.get(timeout=8)
                self.assertEqual(last[:4], ("POST", "/events", 503, first))
            resumed = calls.get(timeout=38)
            self.assertEqual(resumed[:4], ("POST", "/events", 200, first))
            self.assertGreaterEqual(resumed[4] - last[4], 29.9)

    def test_permanent_conflict_reports_error_and_does_not_retry(self):
        with capture((409,)) as (process, calls):
            self.assertEqual(calls.get(timeout=8)[:3], ("GET", "/health/ready", 200))
            self.assertEqual(calls.get(timeout=8)[:3], ("POST", "/events", 409))
            _, stderr = process.communicate(timeout=5)
            self.assertEqual(process.returncode, 1)
            self.assertIn("HTTP 409", stderr)
            self.assertTrue(calls.empty())


if __name__ == "__main__":
    unittest.main(verbosity=2)
