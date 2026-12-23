#!/usr/bin/env python3
"""Send agent-mode requests to a running Boids game and print each reply line.

Start the game with `dotnet run -- --agent [--port 47800] [--seed N]`, then:

    python3 scripts/boids_ctl.py --port 47800 '{"cmd":"state"}'
    python3 scripts/boids_ctl.py '{"cmd":"hello"}' '{"cmd":"step","frames":60}'
    python3 scripts/boids_ctl.py - < commands.jsonl     # one request per line

Requests share one connection and go one at a time. Exit status 1 if any reply has "ok": false.
See docs/agent-mode.md for the protocol.
"""

import argparse
import json
import socket
import sys


def requests_from(args):
    for arg in args:
        if arg == "-":
            for line in sys.stdin:
                if line.strip():
                    yield line.strip()
        else:
            yield arg


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--port", type=int, default=47800)
    parser.add_argument("--timeout", type=float, default=120.0, help="seconds to wait for each reply")
    parser.add_argument("requests", nargs="+", help="JSON request lines, or - to read them from stdin")
    args = parser.parse_args()

    failed = False
    with socket.create_connection(("127.0.0.1", args.port), timeout=args.timeout) as sock:
        replies = sock.makefile("r", encoding="utf-8", newline="\n")
        for request in requests_from(args.requests):
            sock.sendall(request.encode("utf-8") + b"\n")
            reply = replies.readline()
            if not reply:
                print("connection closed before a reply", file=sys.stderr)
                return 1
            print(reply.rstrip("\n"), flush=True)
            try:
                failed |= json.loads(reply).get("ok") is not True
            except json.JSONDecodeError:
                failed = True
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
