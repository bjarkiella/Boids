"""Brains pick the next macro move for a persona. All share decide(); only the Jev brain spends API requests."""

from playtest import jev


class Decision(dict):
    """What the run log records per move: move, source (random/jev/forced), Jev's pick, confidence,
    probabilities, fallback reason, latency, tokens."""

    @property
    def move(self):
        return self["move"]


class RandomBrain:
    name = "random"

    def __init__(self, rng):
        self.rng = rng

    def decide(self, persona, candidates, situation):
        return Decision(move=self.rng.choice(candidates), source="random")


class JevBrain:
    """Asks Jev a Choice over the persona's moves that fit the current mode. Falls back to the random brain,
    with the reason logged, below `min_confidence`, on API or network errors, and once a cap is reached.
    An auth failure (401/403) turns Jev off for the rest of the batch through `shared`."""

    name = "jev"

    def __init__(self, client, budget, rng, min_confidence=0.25, shared=None):
        self.client = client
        self.budget = budget
        self.fallback = RandomBrain(rng)
        self.min_confidence = min_confidence
        self.shared = shared if shared is not None else {}
        self.stats = {"requests": 0, "answers": 0, "fallbacks": {}, "confidences": [], "latencies": [],
                      "input_tokens": 0, "output_tokens": 0}

    def _fallback(self, candidates, kind, reason, **extra):
        self.stats["fallbacks"][kind] = self.stats["fallbacks"].get(kind, 0) + 1
        d = self.fallback.decide(None, candidates, None)
        d.update(source="random", fallbackKind=kind, fallback=reason, **extra)
        return d

    def decide(self, persona, candidates, situation):
        if len(candidates) == 1:
            return Decision(move=candidates[0], source="forced")
        if self.shared.get("disabled"):
            return self._fallback(candidates, "disabled", f"Jev off for this batch after {self.shared['disabled']}")
        criteria = {m: jev_description(m) for m in candidates}
        state = {"persona": {"name": persona.name, "goal": persona.description}, **situation}
        try:
            response, attempts, latency = self.client.ask(state, jev.next_move_question(criteria), self.budget)
        except jev.JevError as ex:
            self.stats["requests"] += ex.attempts
            if ex.auth:
                self.shared["disabled"] = f"http {ex.status}"
            return self._fallback(candidates, ex.kind, ex.reason)
        self.stats["requests"] += attempts
        in_tok, out_tok = jev.usage(response)
        self.stats["input_tokens"] += in_tok
        self.stats["output_tokens"] += out_tok
        self.stats["latencies"].append(latency)
        extra = {"latencyMs": round(latency * 1000), "inputTokens": in_tok}
        try:
            choice, confidence, probabilities = jev.parse_choice(response, "next_move", candidates)
        except jev.JevError as ex:
            return self._fallback(candidates, ex.kind, ex.reason, **extra)
        self.stats["answers"] += 1
        self.stats["confidences"].append(confidence)
        extra.update(jevChoice=choice, confidence=round(confidence, 4),
                     probabilities={k: round(v, 4) for k, v in probabilities.items()})
        if confidence < self.min_confidence:
            return self._fallback(candidates, "low_confidence", f"low confidence {confidence:.2f} < {self.min_confidence:.2f}", **extra)
        return Decision(move=choice, source="jev", **extra)


def jev_description(move):
    from playtest.macros import MACROS
    return MACROS[move].description


def judge_run(client, budget, run_summary):
    """Difficulty Score and stalled Noul over a finished run's summary: one request, two questions."""
    response, attempts, latency = client.ask({"run": run_summary}, jev.judge_questions(), budget)
    difficulty = jev.parse_score(response, "difficulty")
    return {"difficulty": difficulty, "stalled": jev.parse_noul(response, "stalled"),
            "latencyMs": round(latency * 1000), "requests": attempts, "inputTokens": jev.usage(response)[0]}
