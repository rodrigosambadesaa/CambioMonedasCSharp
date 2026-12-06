#!/usr/bin/env python3
"""Cross-language HTTP/1.x framing oracle, using only loopback sockets."""
from pathlib import Path
import http.client
import os
import shutil
import socket
import subprocess
import sys
import tempfile
import time

ROOT = Path(__file__).resolve().parent.parent
COMMAND = [str(Path(arg).resolve()) if Path(arg).exists() else arg
           for arg in sys.argv[1:]]
if not COMMAND:
    raise SystemExit("usage: test_http_content_length.py PROGRAM [ARG ...]")

POST = b"POST /batch HTTP/1.1\r\nHost: localhost\r\n"
BODY = b"mode,currency,amount,range\na,euro,6,\n"


def post(fields, body=b""):
    return POST + fields + b"\r\n\r\n" + body


CASES = [
    ("substring", post(b"X-Content-Length: 5", b"hello"), 411),
    ("duplicate identical", post(b"Content-Length: 2\r\ncontent-length: 2"), 400),
    ("duplicate conflicting", post(b"Content-Length: 0\r\nContent-Length: 1"), 400),
    ("chunked", post(b"Transfer-Encoding: chunked"), 400),
    ("length plus chunked", post(b"Content-Length: 0\r\nTransfer-Encoding: chunked"), 400),
    ("suffix", post(b"Content-Length: 2junk"), 400),
    ("signed length", post(b"Content-Length: +2"), 400),
    ("empty length", post(b"Content-Length: \t"), 400),
    ("comma-separated", post(b"Content-Length: 0, 0"), 400),
    ("huge length", post(b"Content-Length: " + b"9" * 80), 413),
    ("huge duplicate", post(b"Content-Length: " + b"9" * 80 +
                            b"\r\nContent-Length: 0"), 400),
    ("space before colon", post(b"Content-Length : 0"), 400),
    ("folded field", post(b" Content-Length: 0"), 400),
    ("missing colon", post(b"X-No-Colon"), 400),
    ("empty field name", post(b": value"), 400),
    ("embedded NUL", post(b"X-Invalid: a\0b"), 400),
    ("embedded DEL", post(b"X-Invalid: a\x7fb"), 400),
    ("invalid version", b"GET /health HTTP/9.9\r\nHost: localhost\r\n\r\n", 400),
    ("extra request token", b"GET /health HTTP/1.1 extra\r\nHost: localhost\r\n\r\n", 400),
    ("double space", b"GET  /health HTTP/1.1\r\nHost: localhost\r\n\r\n", 400),
    ("HTTP/1.0 health", b"GET /health HTTP/1.0\r\n\r\n", 200),
    ("valid exact length", post(b"Content-Length: " + str(len(BODY)).encode(), BODY), 200),
    ("valid case/OWS/leading zeros",
     post(b"cOnTeNt-LeNgTh:\t00" + str(len(BODY)).encode() + b" \t", BODY), 200),
]


def free_port():
    with socket.socket() as sock:
        sock.bind(("127.0.0.1", 0))
        return sock.getsockname()[1]


def health(port):
    conn = http.client.HTTPConnection("127.0.0.1", port, timeout=5)
    try:
        conn.request("GET", "/health")
        response = conn.getresponse()
        return response.status, response.read()
    finally:
        conn.close()


def raw(port, payload):
    with socket.create_connection(("127.0.0.1", port), timeout=5) as sock:
        sock.settimeout(12)
        sock.sendall(payload)
        sock.shutdown(socket.SHUT_WR)
        response = bytearray()
        while True:
            chunk = sock.recv(8192)
            if not chunk:
                return bytes(response)
            response.extend(chunk)


def main():
    with tempfile.TemporaryDirectory(prefix="progvoraz-framing-") as dirname:
        work = Path(dirname)
        for name in ("monedas.txt", "stock.txt", "rates_stub.json", "VERSIONES.md"):
            if (ROOT / name).exists():
                shutil.copy2(ROOT / name, work / name)

        port = free_port()
        env = os.environ.copy()
        env.pop("PROGVORAZ_HTTP_BIND_ALL", None)
        env.setdefault("ASAN_OPTIONS", "detect_leaks=1:halt_on_error=1:abort_on_error=1")
        env.setdefault("UBSAN_OPTIONS", "halt_on_error=1:print_stacktrace=1")
        env["PROGVORAZ_HTTP_MAX_REQUESTS"] = str(len(CASES) + 2)
        process = subprocess.Popen([*COMMAND, "--server", "--port", str(port)],
                                   cwd=work, env=env, stdout=subprocess.PIPE,
                                   stderr=subprocess.STDOUT)
        try:
            for _ in range(100):
                try:
                    if health(port) == (200, b"OK"):
                        break
                except OSError:
                    if process.poll() is not None:
                        raise AssertionError("server exited early")
                    time.sleep(.05)
            else:
                raise AssertionError("server never started")

            for label, payload, expected in CASES:
                response = raw(port, payload)
                status = response.split(b"\r\n", 1)[0]
                assert status.split(b" ")[:2] == [b"HTTP/1.1", str(expected).encode()], (
                    label, expected, status)
                if label.startswith("valid"):
                    assert b"OK total=2" in response, (label, response[:500])
                if label == "HTTP/1.0 health":
                    assert response.endswith(b"OK"), response

            assert health(port) == (200, b"OK")
            output, _ = process.communicate(timeout=20)
            assert process.returncode == 0, (process.returncode, output[-4000:])
        finally:
            if process.poll() is None:
                process.kill()
                process.communicate(timeout=5)
    print(f"PASS: {len(CASES)} HTTP framing cases and recovery")


if __name__ == "__main__":
    main()
