# Playtest

Personas play real copies of the game through agent mode (`docs/agent-mode.md`). A brain picks a macro move for the persona, and code turns the move into key holds and clicks. Code also checks the replies and writes the reports. Game asserts become deduped GitHub issues.

Python 3 standard library only. Every command runs from the repo root.

## Setup

```
dotnet build -c Release              # the batch runs bin/Release/net8.0/Boids.dll (or pass --dll, or --build)
export TYPESAFE_API_KEY=...          # only for --brain jev and --judge
gh auth status                       # only for filing issues
```

Each game opens a window. In menus, Gum still reads the real mouse and keyboard, so keep your hands off the windows while a batch runs. A Release build steps a game minute in about 3 s.

## Running a batch

```
python3 -m playtest run --personas hider,glutton --brain random --seeds 1-5 --parallel 4 --minutes 2
python3 -m playtest run --brain jev --seeds 3 --parallel 5 --minutes 1 --judge
python3 -m playtest run ... --no-file          # print would-be issues instead of filing them
python3 -m playtest replay repro.jsonl         # replay a fault in a fresh game (exit 1 if it faults)
python3 -m playtest report .agent/Playtest/runs/<stamp>   # rebuild report.md from summary.json
python3 -m unittest discover playtest          # tests, about 2 s, no game or network needed
```

The runner makes one job per persona and seed. It starts `--parallel` games on free ports and reuses each one through `restart`. It replaces a game that dies. `--minutes` is game time per run (3600 frames a minute), not wall time, and `--max-run-seconds` caps the wall time. A run ends when its frames are spent, Player mode has no boids left (`cleared`), the game faults, or the game dies.

The launcher always stops its games, through the with-block exit, an atexit hook, and SIGTERM turned into SystemExit. Ctrl-C leaves no windows behind.

## Personas and moves

`personas.json` gives each persona three fields. `description` is sent to Jev as the persona's goal. `start` is the mode each run restarts into. `moves` lists the macro moves it may use.

| Persona | Plays |
|---|---|
| hider | cover to cover, ambushes from clouds and trees |
| glutton | chases and spams eat |
| wall-hugger | edges and corners |
| speedrunner | sprints, including after long idles and right after a sprint ends |
| menu-masher | menus, Simulation `+N`/`-N` and sliders, Options volume, Escape mid-run, restarts |

`macros.py` holds the moves. Each one is a pure function of the latest `state detail:"full"` and a seeded random stream, and it returns one or a few long `hold`/`step`/`click` commands. The helpers (nearest cloud, tree, boid, wall, flock centre by greedy clustering, direction to keys) are on `View`. Each move lists the modes it works in. A persona with no move for the current mode (it pressed Escape, say) gets the mode's default from `MODE_DEFAULT`.

To add a move, write `m_<name>`, register it in `MACROS` with its modes and a one-line description, and list it under a persona. Jev sees that description as the option's meaning, so make it say what the move does.

Input facts the moves rely on: sprint (LeftShift) and eat (Space) fire on a key's down edge. Moves put them in `pressFirst`, so each command is a fresh press. A hold with `pressFirst` runs at least 2 frames, so the key is up again before the next command presses it. On protocol 2 or later, the menu-masher can set Simulation and Options volume sliders. It reads `ui` before each slider move, picks an endpoint other than the current value, then dismisses the Options volume popup with `OK`. Older builds only read the controls.

## Brains

- `random`: seeded per persona and seed (`brain:<persona>:<seed>`). It picks uniformly from the moves that fit the current mode.
- `jev`: one TypeSafe System One Choice question, `next_move`, per decision ([API](https://docs.typesafe.ai/api), [Choice](https://docs.typesafe.ai/primitives/choice)). The state holds the persona's name and goal plus a compact situation: the player (position, flight, opacity, inCloud, inTrees, nearest wall), dx/dy/distance to the nearest cloud, tree, boid and flock (with its size), the boids left and fleeing, eatenTotal, the time played and left, `sprintReady`, and the last four moves with the boids eaten during each. The criteria are the moves that fit the current mode, with their descriptions. A single fitting move needs no request (`forced`).
  The brain falls back to random, and logs the reason, in these cases. `low_confidence`: below `--min-confidence`, default 0.25; the log keeps what Jev picked. `http`, `network`, `bad_response`: an error or an answer that is not an option. `cap`: a request cap was reached. `disabled`: a 401 or 403 turns Jev off for the rest of the batch. A 429 or 529 is retried once.
- `--judge` (any brain): after each run, one request asks a difficulty Score (0 trivial .. 3 hopeless, against the persona's goal) and a `stalled` Noul over the run summary: outcome, boids eaten after each 10 s, moves used, screens visited. It uses one of the run's `--jev-max-per-run` requests, kept back from the move decisions.

The key is read from `TYPESAFE_API_KEY` and lives only in the client's Authorization header. Game processes start without it in their environment. Every log line, `summary.json`, report, issue title and issue body also goes through `jev.redact`.

## Costs and caps

| Flag | Default | Meaning |
|---|---|---|
| `--jev-max-per-run` | 150 per game minute | Jev requests per run, judge included; the rest of the run is random |
| `--jev-max-per-batch` | 5000 | Jev requests for the whole batch, shared by all runs (judge requests count too) |
| `--min-confidence` | 0.25 | below it, fall back to random |
| `--jev-timeout` | 15 s | per HTTP request |

Every HTTP attempt counts against the caps, retries included. In the first batch a request took about 900 input tokens and 180 ms (p95 300 ms). That makes 300 requests about $0.01 at the standard $0.042 per million input tokens, and a full default batch cap about $0.20. The caps stop a runaway batch; cost is not what limits a batch. A glutton decides about 100 times per game minute, a hider 80, a wall-hugger 50 and a speedrunner 30, so the per-run default keeps whole runs on Jev.

Wall time is the real price: each decision waits for Jev, so a Jev glutton takes about 20 s per game minute against 3 s with the random brain. More `--parallel` games make up for it. TypeSafe's rate limits are not known here; a 429 or 529 gets one retry, then that decision falls back to random.

## Faults and issues

A reply with `ok:false` and `event` `assert` or `crash` ends the run. Then:

1. **Stack hash** (`faults.py`). The hash covers the event, the exception type, the invariant rule and the top 5 frames. The rule comes from `Invariant violated: <rule>: <detail>`; the detail is dropped because it holds this occurrence's numbers. A crash uses its message with numbers removed instead. Frames are bare method names: no parameters, files, line numbers, IL offsets or compiler ordinals such as `b__12_0`. The hash is `robo-` plus 16 hex digits of SHA-256.
2. **Batch dedupe**. One group per hash. Its repro is saved as `faults/<hash>.jsonl`.
3. **Replay**. The group's repro is sent to a new game process. It counts as reproduced only if it faults again with the same hash. Up to 3 runs of a hash are tried in turn, and the issue shows the repro that worked. If none reproduces, the report lists the fault as `flaky` and nothing is filed.
4. **GitHub dedupe** against open issues labelled `robo-reported` whose body holds the hash. This runs `gh issue list --repo bjarkiella/Boids --state open --label robo-reported --search <hash>`, then a plain labelled listing, because search misses issues filed seconds earlier. A match is reported as `existing #N`.
5. **File**. `gh issue create` with the label, which is created if it is missing. The title is `[robo] <rule>`. The body holds the message, seed, failing frame, persona, brain, `git rev-parse HEAD`, the repro as JSONL (gzipped and base64-encoded past 30 000 characters), the replay commands and the stack. The repo is public, so source paths are rewritten to `<repo>/...`. `--no-file` prints the issue instead, and still prints it when `gh` is missing or not logged in.

Two batches running at the same moment can both miss each other's new issue and file it twice: lookup and create are not atomic across processes.

Agent mode has no test-only fault hook. `tests/fake_game.py` stands in for the game: `--fault-at F` asserts at frame F, and `--flaky-marker PATH` asserts only once. `--game-cmd` swaps it in to try the whole path without the game:

```
python3 -m playtest run --personas glutton --seeds 1 --minutes 0.2 --no-file \
    --game-cmd "python3 playtest/tests/fake_game.py --fault-at 300"
```

Without `--no-file` this files a real issue. Close any such test issue with a comment.

## Code checks

Exact rules checked from the replies in `runner.Checks`:

- values are finite and the player is inside the arena (64 px slack)
- opacity stays within 0.4..1
- boids + eatenTotal stays constant within a round
- Escape returns to the menu
- clicks open the screen they name
- `+N`/`-N` change the Simulation count by N
- slider values sit inside their ranges

A failure is listed under "Code checks" in the report, with the first detail. It is not filed: only the game's own asserts file issues.

## Logs

`.agent/Playtest/runs/<stamp>/` (gitignored; `--out` overrides it):

- `<persona>-seed<N>.jsonl`, one line per event:
  - `start`
  - `state`: a digest, without the boid list
  - `decision`: move, source, Jev's pick, confidence, probabilities, fallback reason, latency, tokens
  - `cmd`: the request and a reply digest
  - `check`
  - `judge`
  - `end`
- `summary.json`: the config, each run's result, fault outcomes and Jev totals.
- `report.md`: outcomes per persona, each run, faults and their issue actions, code checks, Jev use (requests, fallbacks by reason, confidence bands, latency, tokens, cost) and difficulty when judged.
- `faults/<hash>.jsonl`: the repro of each fault.
- `games/game-<port>.log`: each game's stdout and stderr.
- `config.json`

## Code map

| File | Role |
|---|---|
| `client.py` | persistent connection, one JSON line each way |
| `launcher.py` | free ports, hello wait, busy-port retry, cleanup |
| `macros.py` | `View` helpers and the moves |
| `personas.py`, `personas.json` | personas |
| `jev.py` | TypeSafe HTTP client, caps (`Budget`, `RunBudget`), answer parsing, question texts |
| `brains.py` | random and Jev brains, run judge |
| `runner.py` | one run (`play`), code checks, the worker pool (`Batch`) |
| `faults.py` | rule parsing, stack normalisation, hash, path scrubbing |
| `issues.py` | grouping, replay, gh dedupe and filing, issue body |
| `report.py` | `summary.json` and `report.md` |
| `cli.py` | `run`, `replay`, `report` |
