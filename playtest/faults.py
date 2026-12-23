"""Fault replies from agent mode: the invariant rule, a normalised stack, and the stack hash that dedupes issues.

The hash must survive unrelated edits and different machines, so it keeps only what names the failure:
the event, the exception type, the invariant rule (not its detail, which holds this occurrence's numbers)
and the top frames as bare method names (no parameters, files, line numbers or IL offsets).
"""

import hashlib
import re

INVARIANT_PREFIX = "Invariant violated: "
INVARIANT_TYPE = "Boids.Shared.InvariantViolationException"
TOP_FRAMES = 5
HASH_PREFIX = "robo-"

_AT = re.compile(r"^\s*at\s+(?P<frame>.+?)\s*$")
_IN_FILE = re.compile(r"\s+in\s+.*$")              # " in /path/File.cs:line 42"
_OFFSET = re.compile(r"\s*\+\s*0x[0-9a-fA-F]+")      # "+ 0x1f" IL offsets in some traces
_PARAMS = re.compile(r"\(.*\)$")
_ADDRESS = re.compile(r"0x[0-9a-fA-F]+")
# Compiler-generated names carry ordinals that shift whenever the class changes: <Step>b__12_0, <>c__DisplayClass5_0
_ORDINALS = re.compile(r"(__\w*?)\d+(_\d+)?")
_LOCAL_FUNCTION = re.compile(r"\|\d+_\d+")          # local functions: <Update>g__Check|12_0


def parse_rule(msg):
    """The rule of "Invariant violated: <rule>: <detail>", or None for any other message."""
    if not msg or not msg.startswith(INVARIANT_PREFIX):
        return None
    rest = msg[len(INVARIANT_PREFIX):]
    rule, sep, _ = rest.partition(": ")
    rule = rule.strip()
    return rule if sep and rule else (rest.strip() or None)


def exception_type(fault):
    if fault.get("event") == "assert":
        return INVARIANT_TYPE
    return fault.get("type") or "unknown"


def normalize_frame(line):
    m = _AT.match(line)
    if not m:
        return None
    frame = _IN_FILE.sub("", m.group("frame"))
    frame = _OFFSET.sub("", frame)
    frame = _PARAMS.sub("", frame)
    frame = _ADDRESS.sub("0x?", frame)
    frame = _LOCAL_FUNCTION.sub("|N_N", frame)
    frame = _ORDINALS.sub(lambda g: g.group(1) + "N" + ("_N" if g.group(2) else ""), frame)
    return frame.strip()


def normalize_stack(stack, top=TOP_FRAMES):
    """Top frames of a .NET stack trace as bare method names, innermost first."""
    frames = []
    for line in (stack or "").splitlines():
        frame = normalize_frame(line)
        if frame:
            frames.append(frame)
        if len(frames) == top:
            break
    return frames


def _crash_title(msg):
    # Numbers in a crash message are usually this occurrence's values; keep the words
    first = (msg or "").splitlines()[0] if msg else ""
    return re.sub(r"-?\d+(\.\d+)?(E[-+]?\d+)?", "N", first)[:120]


def signature(fault):
    """The parts the hash covers, as a dict (also shown in issues so a maintainer sees what matched)."""
    rule = parse_rule(fault.get("msg"))
    return {
        "event": fault.get("event") or "unknown",
        "type": exception_type(fault),
        "rule": rule if rule is not None else _crash_title(fault.get("msg")),
        "frames": normalize_stack(fault.get("stack")),
    }


def stack_hash(fault):
    sig = signature(fault)
    text = "\n".join([sig["event"], sig["type"], sig["rule"], *sig["frames"]])
    return HASH_PREFIX + hashlib.sha256(text.encode("utf-8")).hexdigest()[:16]


def title(fault):
    return "[robo] " + signature(fault)["rule"]


def is_fault(reply):
    return isinstance(reply, dict) and reply.get("ok") is False and reply.get("event") in ("assert", "crash")


_ABS_PATH = re.compile(r"(?<![\w.>])/[^\s:()]+")


def scrub_paths(text, top_level=()):
    """Absolute source paths rewritten so a public issue shows no local directories. A path through one of the
    repo's top-level entries (`Player`, `Shared`, ...) keeps its repo-relative part: the build may have run in
    another checkout than this one. Other paths keep only their file name."""
    if not text:
        return text
    top = set(top_level)

    def rewrite(m):
        parts = m.group(0).split("/")[1:]
        # The last match: the checkout itself may be called Boids, like the repo's Boids/ folder
        for i in range(len(parts) - 2, -1, -1):
            if parts[i] in top:
                return "<repo>/" + "/".join(parts[i:])
        return "<path>/" + parts[-1]

    text = _ABS_PATH.sub(rewrite, text)
    return "\n".join(line.strip() for line in text.splitlines())
