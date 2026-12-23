"""TypeSafe System One over HTTP (https://docs.typesafe.ai/api): request building, sending, answer parsing.

The API key comes from TYPESAFE_API_KEY and lives only in this client's Authorization header. Nothing here
logs or returns it; error texts are cut from the response body and passed through redact() as well.
"""

import json
import os
import threading
import time
import urllib.error
import urllib.request

API_URL = "https://api.typesafe.ai/v1/systemone"
DEFAULT_MODEL = "jev-latest"
KEY_ENV = "TYPESAFE_API_KEY"
RETRY_STATUSES = (429, 529)


class JevError(Exception):
    """A request that produced no usable answer. `status` is the HTTP status, or None for network errors."""

    def __init__(self, reason, status=None, attempts=0):
        super().__init__(reason)
        self.reason = reason
        self.status = status
        self.attempts = attempts  # HTTP requests sent before giving up

    @property
    def auth(self):
        return self.status in (401, 403)

    @property
    def kind(self):
        """cap, network, http or bad_response: the fallback counters in the report."""
        if self.reason.startswith(CAP_REASONS):
            return "cap"
        if self.reason.startswith("network"):
            return "network"
        if self.status not in (None, 200):
            return "http"
        return "bad_response"


CAP_REASONS = ("run cap", "batch cap")


def redact(text, secret=None):
    secret = secret if secret is not None else os.environ.get(KEY_ENV)
    if text and secret and len(secret) >= 4:
        text = text.replace(secret, "<redacted>")
    return text


def urllib_transport(url, body, headers, timeout):
    req = urllib.request.Request(url, data=body, headers=headers, method="POST")
    try:
        with urllib.request.urlopen(req, timeout=timeout) as resp:
            return resp.status, resp.read()
    except urllib.error.HTTPError as ex:
        return ex.code, ex.read()


class Budget:
    """Hard cap on Jev requests per batch, shared by every run (thread-safe). Each HTTP attempt costs one."""

    def __init__(self, max_requests):
        self.max_requests = max_requests
        self.used = 0
        self._lock = threading.Lock()

    def take(self):
        with self._lock:
            if self.used >= self.max_requests:
                return False
            self.used += 1
            return True


class RunBudget:
    """Per-run cap on top of the batch budget."""

    def __init__(self, batch, max_requests):
        self.batch = batch
        self.max_requests = max_requests
        self.used = 0

    def take(self):
        """None when a request may go out, else why not."""
        if self.used >= self.max_requests:
            return f"run cap {self.max_requests} reached"
        if not self.batch.take():
            return f"batch cap {self.batch.max_requests} reached"
        self.used += 1
        return None


class JevClient:
    def __init__(self, api_key, model=DEFAULT_MODEL, url=API_URL, timeout=15.0, transport=urllib_transport,
                 retries=1, backoff=1.0, sleep=time.sleep):
        if not api_key:
            raise ValueError(f"{KEY_ENV} is not set")
        self._key = api_key
        self.model = model
        self.url = url
        self.timeout = timeout
        self.transport = transport
        self.retries = retries
        self.backoff = backoff
        self.sleep = sleep

    def __repr__(self):
        return f"JevClient(model={self.model!r}, url={self.url!r})"

    def ask(self, state, questions, budget):
        """(response dict, attempts, latency seconds). Raises JevError; a refused budget raises before sending."""
        body = json.dumps({"model": self.model, "state": state, "questions": questions},
                          allow_nan=False, separators=(",", ":")).encode("utf-8")
        headers = {"Authorization": "Bearer " + self._key, "Content-Type": "application/json"}
        attempts = 0
        started = time.monotonic()
        while True:
            refused = budget.take()
            if refused:
                raise JevError(refused, attempts=attempts)
            attempts += 1
            try:
                status, raw = self.transport(self.url, body, headers, self.timeout)
            except (urllib.error.URLError, OSError, TimeoutError) as ex:
                raise JevError(redact(f"network: {type(ex).__name__}: {ex}", self._key), attempts=attempts) from None
            if status in RETRY_STATUSES and attempts <= self.retries:
                self.sleep(self.backoff * attempts)
                continue
            if status != 200:
                text = raw.decode("utf-8", "replace")[:200] if raw else ""
                raise JevError(redact(f"http {status}: {text}", self._key), status, attempts)
            try:
                response = json.loads(raw)
            except (json.JSONDecodeError, UnicodeDecodeError):
                raise JevError("bad response: not JSON", status, attempts) from None
            if not isinstance(response, dict):
                raise JevError("bad response: not a JSON object", status, attempts)
            return response, attempts, time.monotonic() - started


def parse_choice(response, question, options):
    """(choice, confidence, probabilities) of a Choice answer; JevError when it does not fit the question."""
    try:
        answer = response["answers"][question]
        choice = answer["choice"]
        confidence = float(answer["confidence"])
        probabilities = {k: float(v) for k, v in answer["probabilities"].items()}
    except (KeyError, TypeError, ValueError, AttributeError) as ex:
        raise JevError(f"bad response: {type(ex).__name__} {ex}") from None
    if choice not in options:
        raise JevError(f"bad response: choice {choice!r} is not an option")
    return choice, confidence, probabilities


def parse_score(response, question):
    try:
        answer = response["answers"][question]
        return {"score": float(answer["score"]), "confidence": float(answer["confidence"]),
                "probabilities": {k: float(v) for k, v in answer["probabilities"].items()}}
    except (KeyError, TypeError, ValueError, AttributeError) as ex:
        raise JevError(f"bad response: {type(ex).__name__} {ex}") from None


def parse_noul(response, question):
    try:
        return float(response["answers"][question]["noul"])
    except (KeyError, TypeError, ValueError) as ex:
        raise JevError(f"bad response: {type(ex).__name__} {ex}") from None


def usage(response):
    u = response.get("usage")
    try:
        return int(u.get("input_tokens") or 0), int(u.get("output_tokens") or 0)
    except (AttributeError, TypeError, ValueError):
        return 0, 0


NEXT_MOVE_INSTRUCTIONS = (
    "You control the predator in a 2D flocking game, playing as the persona in `persona`. "
    "The predator eats boids (small birds) by flying close and biting; boids flee when they can see it, "
    "and clouds and trees make it harder to see. Coordinates are pixels, dx/dy are offsets from the predator "
    "(positive dx is right, positive dy is down). Using `situation` and `recentMoves`, pick the next move "
    "that best fits the persona's goal and play style right now."
)

DIFFICULTY_LEVELS = [
    "Trivial: the persona met its goal with no trouble, for example eating most boids or exploring every screen.",
    "Fair: the persona made steady progress toward its goal and met part of it.",
    "Hard: the persona made little progress; most of its moves achieved nothing.",
    "Hopeless: the persona achieved essentially nothing toward its goal in the whole run.",
]

STALLED_INSTRUCTIONS = (
    "Did the persona in `run.persona` stop making progress toward its goal during this run, "
    "for example eating nothing for long stretches or repeating moves that changed nothing?"
)


def next_move_question(criteria):
    return {"next_move": {"type": "choice", "instructions": NEXT_MOVE_INSTRUCTIONS, "criteria": criteria}}


def judge_questions():
    return {
        "difficulty": {"type": "score", "instructions": "How hard was this run for the persona in `run.persona`, "
                       "judged against that persona's own goal?", "criteria": DIFFICULTY_LEVELS},
        "stalled": {"type": "noul", "instructions": STALLED_INSTRUCTIONS,
                    "criteria": {"true": "Progress stopped for a large part of the run.",
                                 "false": "The persona kept making progress, or met its goal."}},
    }
