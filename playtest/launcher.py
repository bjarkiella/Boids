"""Starts game processes in agent mode on free ports and always stops them again.

Every process a Launcher starts is stopped by Launcher.close(), by the with-block exit, and by an atexit hook,
so Ctrl-C or an exception never leaves windows running. The CLI turns SIGTERM into SystemExit for the same path.
"""

import atexit
import os
import socket
import subprocess
import threading
import time
from pathlib import Path

from playtest.client import GameClient, ProtocolError
from playtest.jev import KEY_ENV

REPO_ROOT = Path(__file__).resolve().parent.parent
DEFAULT_DLL = REPO_ROOT / "bin" / "Release" / "net8.0" / "Boids.dll"
EXIT_BAD_ARGS = 2
EXIT_PORT_BUSY = 3

# Every spawned process until it has exited, from Popen on: the atexit hook kills what is left
_live = set()
_live_lock = threading.Lock()


def free_port():
    with socket.socket(socket.AF_INET, socket.SOCK_STREAM) as s:
        s.bind(("127.0.0.1", 0))
        return s.getsockname()[1]


def dotnet_command(dll=DEFAULT_DLL):
    """argv prefix that starts the real game; launch appends --agent --port --seed."""
    dll = Path(dll)
    if not dll.exists():
        raise FileNotFoundError(f"{dll} not found: run `dotnet build -c Release` first, or pass --dll")
    return ["dotnet", str(dll)]


class LaunchError(Exception):
    pass


class GameProcess:
    def __init__(self, proc, port, client, hello, log_path):
        self.proc = proc
        self.port = port
        self.client = client
        self.hello = hello
        self.log_path = log_path

    @property
    def alive(self):
        return self.proc.poll() is None

    def request(self, command):
        return self.client.request(command)

    def stop(self, grace=3.0):
        try:
            if self.alive:
                try:
                    self.client.settimeout(grace)  # a stalled game must not hold shutdown for the reply timeout
                    self.client.request({"cmd": "quit"})
                except (ProtocolError, OSError):
                    pass
            self.client.close()
            try:
                self.proc.wait(timeout=grace)
            except subprocess.TimeoutExpired:
                pass
        finally:
            _forget(self.proc)


class Launcher:
    def __init__(self, command_prefix, log_dir=None, hello_timeout=60.0, reply_timeout=120.0):
        self.command_prefix = list(command_prefix)
        self.log_dir = Path(log_dir) if log_dir else None
        self.hello_timeout = hello_timeout
        self.reply_timeout = reply_timeout
        self._games = []
        self._starting = set()  # spawned, still waiting for hello
        self._lock = threading.Lock()
        self._closed = False

    def start(self, seed, artifacts=None, attempts=5):
        """A running game with a connected client and its hello reply. Retries on a busy port (exit 3)."""
        if self._closed:
            raise LaunchError("launcher is closed")
        last = None
        for _ in range(attempts):
            port = free_port()
            argv = self.command_prefix + ["--agent", "--port", str(port), "--seed", str(seed)]
            if artifacts:
                argv += ["--artifacts", str(artifacts)]
            log_path, log = self._open_log(port)
            # The game needs no secrets; keep the Jev key out of its environment and its log
            env = {k: v for k, v in os.environ.items() if k != KEY_ENV}
            with self._lock:
                if self._closed:
                    raise LaunchError("launcher is closed")
                proc = subprocess.Popen(argv, stdin=subprocess.DEVNULL, stdout=log, stderr=subprocess.STDOUT,
                                        start_new_session=True, env=env)
                self._starting.add(proc)
            with _live_lock:
                _live.add(proc)
            if log is not subprocess.DEVNULL:
                log.close()
            try:
                client, hello = self._connect(proc, port)
            except BaseException as ex:
                _forget(proc)
                with self._lock:
                    self._starting.discard(proc)
                if isinstance(ex, LaunchError) and proc.returncode == EXIT_PORT_BUSY:
                    last = ex
                    continue
                raise
            game = GameProcess(proc, port, client, hello, log_path)
            with self._lock:
                self._starting.discard(proc)
                self._games.append(game)
            return game
        raise LaunchError(f"no free port after {attempts} attempts: {last}")

    def _open_log(self, port):
        if not self.log_dir:
            return None, subprocess.DEVNULL
        self.log_dir.mkdir(parents=True, exist_ok=True)
        path = self.log_dir / f"game-{port}.log"
        return path, open(path, "ab")

    def _connect(self, proc, port):
        deadline = time.monotonic() + self.hello_timeout
        while time.monotonic() < deadline:
            if proc.poll() is not None:
                raise LaunchError(f"game exited with code {proc.returncode} before hello (port {port})")
            try:
                client = GameClient(port, timeout=self.reply_timeout)
            except OSError:
                time.sleep(0.2)
                continue
            try:
                hello = client.request({"cmd": "hello"})
            except ProtocolError as ex:
                client.close()
                raise LaunchError(f"hello failed on port {port}: {ex}") from ex
            if hello.get("ok") is not True:
                client.close()
                raise LaunchError(f"hello refused on port {port}: {hello}")
            return client, hello
        raise LaunchError(f"no hello from port {port} within {self.hello_timeout:.0f} s")

    def stop(self, game):
        game.stop()
        with self._lock:
            if game in self._games:
                self._games.remove(game)

    def close(self):
        with self._lock:
            self._closed = True
            games, self._games = self._games, []
            starting, self._starting = list(self._starting), set()
        for proc in starting:
            _forget(proc)
        for game in games:
            try:
                game.stop()
            except Exception:  # cleanup must reach every process
                _forget(game.proc)

    def __enter__(self):
        return self

    def __exit__(self, *exc):
        self.close()


def _kill(proc):
    if proc.poll() is None:
        try:
            os.killpg(proc.pid, 9)
        except (ProcessLookupError, PermissionError, OSError):
            proc.kill()
    try:
        proc.wait(timeout=5)
    except subprocess.TimeoutExpired:
        pass


def _forget(proc):
    """Kills the process if it still runs and drops it from the atexit list."""
    _kill(proc)
    with _live_lock:
        _live.discard(proc)


@atexit.register
def _kill_leftovers():
    with _live_lock:
        procs = list(_live)
        _live.clear()
    for proc in procs:
        _kill(proc)
