"""A persistent agent-mode connection: one request line out, one reply line back (docs/agent-mode.md)."""

import json
import socket


class ProtocolError(Exception):
    """The game closed the connection or sent something that is not a JSON reply."""


class GameClient:
    def __init__(self, port, host="127.0.0.1", timeout=120.0):
        self.port = port
        self._sock = socket.create_connection((host, port), timeout=timeout)
        self._reader = self._sock.makefile("r", encoding="utf-8", newline="\n")

    def request(self, command):
        line = json.dumps(command, separators=(",", ":"))
        try:
            self._sock.sendall(line.encode("utf-8") + b"\n")
            reply = self._reader.readline()
        except OSError as ex:
            raise ProtocolError(f"connection to port {self.port} failed: {ex}") from ex
        if not reply:
            raise ProtocolError(f"port {self.port} closed the connection")
        try:
            return json.loads(reply)
        except json.JSONDecodeError as ex:
            raise ProtocolError(f"port {self.port} sent a line that is not JSON: {reply[:200]!r}") from ex

    def __call__(self, cmd, **fields):
        return self.request({"cmd": cmd, **fields})

    def settimeout(self, seconds):
        self._sock.settimeout(seconds)

    def close(self):
        for closer in (self._reader.close, self._sock.close):
            try:
                closer()
            except OSError:
                pass

    def __enter__(self):
        return self

    def __exit__(self, *exc):
        self.close()
