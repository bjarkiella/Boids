"""Faults to GitHub issues: group by stack hash, replay each in a fresh game, then dedupe against open issues.

A fault is filed only when its repro, replayed in a new process, faults again with the same stack hash.
Otherwise it is reported as flaky. An open `robo-reported` issue whose body holds the hash means it is already
known; nothing new is filed. Bodies carry no local paths (the repo is public) and no secrets.
"""

import base64
import gzip
import json
import subprocess

from playtest import faults, jev
from playtest.client import ProtocolError
from playtest.launcher import REPO_ROOT

LABEL = "robo-reported"
LABEL_COLOR = "B60205"
LABEL_DESCRIPTION = "Filed automatically by the playtest bots (playtest/README.md)"
DEFAULT_REPO = "bjarkiella/Boids"
INLINE_REPRO_CHARS = 30000
MAX_BODY_CHARS = 60000
MAX_REPLAYS = 3


def group_faults(records):
    """One group per stack hash, in first-seen order, with how often and where it fired."""
    groups = {}
    for rec in records:
        g = groups.get(rec["hash"])
        if g is None:
            groups[rec["hash"]] = g = {"hash": rec["hash"], "fault": rec, "count": 0, "runs": [], "records": []}
        g["count"] += 1
        g["records"].append(rec)
        g["runs"].append(f"{rec['persona']}/seed {rec['runSeed']}")
    return list(groups.values())


def replay(repro, launcher, expected_hash=None):
    """Sends a repro to a fresh game. {"reproduced", "hash", "frame", "reason"}."""
    if not repro or repro[0].get("cmd") != "restart":
        return {"reproduced": False, "hash": None, "reason": "repro does not start with a restart"}
    game = launcher.start(repro[0].get("seed", 0))
    try:
        for cmd in repro:
            reply = game.request(cmd)
            if faults.is_fault(reply):
                h = faults.stack_hash(reply)
                same = expected_hash is None or h == expected_hash
                return {"reproduced": same, "hash": h, "frame": reply.get("frame"), "msg": reply.get("msg"),
                        "reason": "same stack hash" if same else f"faulted with another hash {h}"}
            if reply.get("ok") is not True:
                return {"reproduced": False, "hash": None, "reason": f"replay error: {reply.get('error')}"}
        return {"reproduced": False, "hash": None, "reason": f"no fault after {len(repro)} commands"}
    except ProtocolError as ex:
        return {"reproduced": False, "hash": None, "reason": f"game died during replay: {ex}"}
    finally:
        launcher.stop(game)


def subprocess_run(argv, input_text=None):
    p = subprocess.run(argv, input=input_text, capture_output=True, text=True)
    return p.returncode, p.stdout, p.stderr


class GhError(Exception):
    pass


class GitHub:
    def __init__(self, repo=DEFAULT_REPO, run=subprocess_run):
        self.repo = repo
        self.run = run
        self._label_ready = False

    def _gh(self, *args, input_text=None):
        try:
            code, out, err = self.run(["gh", *args, "--repo", self.repo], input_text)
        except OSError as ex:  # gh not installed
            raise GhError(f"gh could not run: {ex}") from ex
        if code != 0:
            raise GhError(f"gh {args[0]} {args[1] if len(args) > 1 else ''} failed ({code}): {err.strip()[:300]}")
        return out

    def find_open(self, stack_hash):
        """Open robo-reported issues whose body holds the hash. GitHub search is fuzzy, so the body is checked too.
        Search also lags: an issue filed seconds ago is not found yet (a back-to-back batch filed a duplicate that
        way). With no search hit, the open labelled issues are listed directly, which reads without the index."""
        fields = ("--json", "number,title,url,body")
        out = self._gh("issue", "list", "--state", "open", "--label", LABEL, "--search", stack_hash, *fields)
        hits = [i for i in json.loads(out or "[]") if stack_hash in (i.get("body") or "")]
        if hits:
            return hits
        out = self._gh("issue", "list", "--state", "open", "--label", LABEL, "--limit", "1000", *fields)
        return [i for i in json.loads(out or "[]") if stack_hash in (i.get("body") or "")]

    def ensure_label(self):
        if self._label_ready:
            return
        out = self._gh("label", "list", "--search", LABEL, "--json", "name")
        if not any(lbl.get("name") == LABEL for lbl in json.loads(out or "[]")):
            self._gh("label", "create", LABEL, "--color", LABEL_COLOR, "--description", LABEL_DESCRIPTION)
        self._label_ready = True

    def create(self, title, body):
        self.ensure_label()
        out = self._gh("issue", "create", "--title", title, "--label", LABEL, "--body-file", "-", input_text=body)
        return out.strip().splitlines()[-1] if out.strip() else ""


def git_commit(run=subprocess_run):
    code, out, _ = run(["git", "-C", str(REPO_ROOT), "rev-parse", "HEAD"])
    sha = out.strip() if code == 0 else "unknown"
    code, out, _ = run(["git", "-C", str(REPO_ROOT), "status", "--porcelain", "--untracked-files=no"])
    return sha + (" (with uncommitted changes)" if code == 0 and out.strip() else "")


def repo_top_level():
    """Names at the repo root that source paths run through (Player, Shared, Game1.cs, ...)."""
    return [p.name for p in REPO_ROOT.iterdir() if not p.name.startswith(".") and p.name not in ("bin", "obj")]


def repro_jsonl(repro):
    return "\n".join(json.dumps(c, separators=(",", ":")) for c in repro) + "\n"


def issue_body(group, commit, replay_result, batch_name):
    f = group["fault"]
    stack = faults.scrub_paths(f.get("stack") or "", repo_top_level())
    jsonl = repro_jsonl(f["repro"])
    seed = f["repro"][0].get("seed", f.get("seed")) if f["repro"] else f.get("seed")
    if len(jsonl) <= INLINE_REPRO_CHARS:
        repro_block = f"Save as `repro.jsonl`:\n\n```jsonl\n{jsonl}```\n"
    else:
        packed = base64.b64encode(gzip.compress(jsonl.encode("utf-8"))).decode("ascii")
        wrapped = "\n".join(packed[i:i + 100] for i in range(0, len(packed), 100))
        repro_block = (f"{len(f['repro'])} commands, gzipped. Save the block below as `repro.b64`, then "
                       f"`base64 -d repro.b64 | gunzip > repro.jsonl`.\n\n<details><summary>repro.b64</summary>\n\n"
                       f"```\n{wrapped}\n```\n\n</details>\n")
    sig = group["fault"]["signature"]
    lines = [
        f"<!-- {group['hash']} -->",
        f"An agent playtest hit a game {f['event']}.",
        "",
        f"**Message:** `{f.get('msg')}`",
        "",
        "| | |", "|---|---|",
        f"| Stack hash | `{group['hash']}` |",
        f"| Exception | `{f['type']}` |",
        f"| Seed | {seed} |",
        f"| Failing frame | {f.get('frame')} |",
        f"| Persona | {f['persona']} |",
        f"| Brain | {f['brain']} |",
        f"| Commit | `{commit}` |",
        f"| Seen | {group['count']}x in batch `{batch_name}`: {', '.join(group['runs'][:10])} |",
        f"| Replay | {replay_result.get('reason')} (fresh process, frame {replay_result.get('frame')}) |",
        "",
        "### Repro",
        "",
        repro_block,
        "Replay it (from the repo root, after `dotnet build -c Release`):",
        "",
        "```",
        "python3 -m playtest replay repro.jsonl",
        "```",
        "",
        "or by hand:",
        "",
        "```",
        f"dotnet bin/Release/net8.0/Boids.dll --agent --port 47800 --seed {seed} &",
        "python3 scripts/boids_ctl.py --port 47800 - < repro.jsonl",
        "```",
        "",
        "### Stack",
        "",
        "```",
        stack.strip(),
        "```",
        "",
        "<details><summary>What the hash covers</summary>",
        "",
        "```",
        json.dumps(sig, indent=2),
        "```",
        "",
        "</details>",
        "",
        "_Filed by `python3 -m playtest` (playtest/README.md). Dedupe: open `robo-reported` issues with this hash._",
    ]
    body = jev.redact("\n".join(lines))
    if len(body) > MAX_BODY_CHARS:
        body = body[:MAX_BODY_CHARS] + "\n\n_(cut at GitHub's body limit)_\n"
    return body


def _replay_group(group, launcher):
    """Replays up to MAX_REPLAYS of the group's repros, stopping at the first that reproduces. A repro can depend on
    something the replay does not rebuild, while another run of the same bug replays fine. Returns the group
    with that run as its `fault` (the issue then shows the repro that works) and the replay result."""
    rep = None
    for rec in group["records"][:MAX_REPLAYS]:
        try:
            rep = replay(rec["repro"], launcher, group["hash"])
        except Exception as ex:
            rep = {"reproduced": False, "hash": None, "reason": f"replay failed to start: {ex}"}
        if rep.get("reproduced"):
            return dict(group, fault=rec), rep
    return group, rep


def decide(replay_result, existing):
    """flaky (did not reproduce) | existing (an open issue has the hash) | file."""
    if not replay_result.get("reproduced"):
        return "flaky"
    if existing:
        return "existing"
    return "file"


def process(groups, launcher, gh, batch_name, file_issues=True, commit=None, echo=print):
    """Replays, dedupes and files (or prints) each fault group. Returns one outcome dict per group."""
    commit = commit or git_commit()
    outcomes = []
    for g in groups:
        g, rep = _replay_group(g, launcher)
        f = g["fault"]
        title = jev.redact(f["title"])
        out = {"hash": g["hash"], "title": title, "count": g["count"], "runs": g["runs"], "msg": f.get("msg"),
               "replay": rep}
        existing = []
        if rep.get("reproduced"):
            try:
                existing = gh.find_open(g["hash"])
            except GhError as ex:
                if file_issues:
                    out.update(action="gh_error", error=str(ex))
                    outcomes.append(out)
                    echo(f"{g['hash']}: gh search failed, not filed: {ex}")
                    continue
                # A dry run still shows the issue; it just cannot say whether one is open already
                out["ghError"] = str(ex)
                echo(f"{g['hash']}: gh search failed ({ex}); dedupe against GitHub skipped")
        action = decide(rep, existing)
        out["action"] = action
        if action == "existing":
            out["issue"] = {"number": existing[0]["number"], "url": existing[0]["url"]}
            echo(f"{g['hash']}: already open as #{existing[0]['number']}, not filed")
        elif action == "flaky":
            echo(f"{g['hash']}: did not reproduce ({rep.get('reason')}), recorded as flaky")
        else:
            body = issue_body(g, commit, rep, batch_name)
            if not file_issues:
                out["action"] = "dry_run"
                out["wouldFile"] = {"title": title, "label": LABEL, "body": body}
                echo(f"--- would file (--no-file) ---\ntitle: {title}\nlabel: {LABEL}\n{body}\n--- end ---")
            else:
                try:
                    url = gh.create(title, body)
                    out["issue"] = {"url": url}
                    echo(f"{g['hash']}: filed {url}")
                except GhError as ex:
                    out.update(action="gh_error", error=str(ex))
                    echo(f"{g['hash']}: filing failed: {ex}")
        outcomes.append(out)
    return outcomes
