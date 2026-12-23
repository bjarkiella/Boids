# Agent mode

Agent mode lets a program play the real game: it opens the normal window and takes JSON commands over a local TCP socket.
Playtest drivers that script or reason about play (`playtest/`, see `playtest/README.md`), and `scripts/boids_ctl.py` for manual use, talk to it. Without `--agent` the game starts as usual and opens no socket.

## Launch

```
dotnet run -- --agent [--port 47800] [--seed N] [--artifacts DIR]
dotnet bin/Release/net8.0/Boids.dll --agent --port 47800 --seed 1234
```

| Option | Default | Meaning |
|---|---|---|
| `--agent` | off | Turns agent mode on. The other options need it. |
| `--port` | 47800 | TCP port on 127.0.0.1. |
| `--seed` | random | Seed for gameplay randomness. `hello` reports it either way. |
| `--artifacts` | a new private `<temp>/boids-agent-XXXXXX` | The only directory screenshots may be written to. `hello` reports it. The default one is removed at exit if it is empty. |

Unknown or invalid arguments print the usage and exit with code 2. A port already in use exits with code 3.
Use a Release build for long runs: it steps frames about five times faster than Debug.
Release also keeps invariants strict in agent mode.

Try it by hand:

```
python3 scripts/boids_ctl.py '{"cmd":"hello"}' '{"cmd":"click","target":"Player Mode"}' '{"cmd":"hold","keys":["Up"],"frames":60}'
python3 scripts/boids_ctl.py - < commands.jsonl
```

## Protocol

The socket listens on 127.0.0.1 only and serves one client at a time; a second client gets an error line and is closed.
Each request is one JSON object on one line (at most 64 KiB) and gets exactly one reply line.
The next request is read only after the previous one has its reply.
Malformed requests, unknown commands and unknown fields get `{"ok":false,"error":"..."}`.
If the first line of a connection is malformed, the connection closes after that error (see Security). Blank lines are ignored.

| cmd | request fields | reply |
|---|---|---|
| `hello` | | `{ok, version, seed, mode, frame, artifacts, caps}` |
| `ui` | | `{ok, mode, buttons:[{text, enabled}], sliders:[{name, value, min, max}]}` |
| `click` | `target` | `{ok, mode}` |
| `slider` | `name`, `value` | `{ok, mode, name, value}` |
| `hold` | `keys[]`, `frames`, `pressFirst[]?` | `{ok, frame, mode}` |
| `press` | `keys[]` | same as `hold` with 1 frame |
| `step` | `frames` | `{ok, frame, mode}`; no keys held |
| `state` | `detail?`: `"full"` or `"base"` | see below |
| `restart` | `seed?`, `mode?` (`None`, `Player`, `Simulation`) | `{ok, seed, mode, frame}` |
| `screenshot` | `path` | `{ok, path}` |
| `quit` | | `{ok}`, then the game exits |

- **Keys** are exact MonoGame `Keys` names: `Up`, `Down`, `Left`, `Right`, `LeftShift` (sprint), `Space` (eat), `Escape` (back to the menu). At most 16 per request, `keys` and `pressFirst` together.
- **`frame`** counts frames completed since the last restart, in every mode. `frames` is 1 to 3600 per request.
- **Key presses** are edges against the previous frame, as on a real keyboard. Sprint and eat fire on the first frame a key is down.
  The keys of one `hold` stay down for all its frames and are released after it. `pressFirst` keys are down on its first frame only.
  Holding `LeftShift` across two commands is one press; release it for a frame (or a `step`) to press again.
- **`click`** clicks the first visible button whose text matches exactly, through Gum's `PerformClick`. It runs no frame.
  Clicking `Exit` ends the game after the reply.
- **`ui`** lists visible buttons with text and every slider. A slider is named after the label before it (`Cohesion`, `Music`).
- **`slider`** sets the first visible slider with that name to `value`, as a drag would: its change handler runs
  (Simulation's sliders tune the flock; Options' volume sliders show a popup with an `OK` button and spring back to 50).
  It runs no frame. A value outside the slider's range is refused, not clamped. The reply's `value` is the slider's
  value after its handler ran, or `null` if the handler hid the slider. Gum reads the real mouse, so this is the only way agent mode moves a slider.
- **`restart`** keeps the current seed when `seed` is missing and enters `None` (the startup menu) when `mode` is missing.
  The launch counts as `restart {seed, mode:"None"}`.
- **`screenshot`** renders the current frame off screen at 1280×720 and writes a PNG. `path` must end in `.png`;
  a relative path resolves against the artifacts directory. The reply holds the absolute path.
  A file-system failure gets an error; an exception while drawing faults the session like an assert, with `event:"crash"`.
- **`hello.version`** is the protocol version: 1 at first, 2 since `slider` exists.
- **`hello.caps`** reports `frameSeconds`, `maxFramesPerRequest`, `maxKeysPerRequest`, `maxLineBytes` and `maxSimulationBoids`.

### `state`

```
{ok, frame, seed, mode, arena:{w,h},
 player:{x, y, vx, vy, flight, opacity, inCloud, inTrees} | null,
 boids:{count, fleeing, eatenTotal, list?:[{x, y, vx, vy}]},
 clouds:[{x,y,w,h}], trees:[{x,y,w,h}], timer}
```

- `player` and `timer` are null outside Player mode. `clouds` and `trees` are empty in the menus.
- `timer` is round frames times the frame time, in seconds (60 frames = 0.999996). The on-screen timer shows it rounded down.
- `flight` is `Cruise` or `Sprint`. `inCloud` and `inTrees` test the player's box against this frame's terrain.
- `fleeing` counts boids that see the player right now: within their sight radius times the player's opacity.
- `detail:"full"` adds `boids.list` in flock order.
- A float that is NaN or infinite is sent as the string `"NaN"`, `"Infinity"` or `"-Infinity"`, because JSON has no such numbers.

## Determinism

The same seed and the same commands give the same game, down to the bits of every position in `state detail:"full"`.
These rules keep it so:

- Frames advance only on `hold`, `press` and `step`, at a fixed 1/60 s. The client never sends dt; a negative dt would make
  `Math.Clamp` throw in `PlayerFlight.UpdateOpacity`.
- Each frame runs `Game1.UpdateFrame`, the same code a normal frame runs. In Player mode that is the background update,
  then `PlayerRound.Step`, in that order: the clouds draw from the same random stream as the boids.
- Restart seeds `Utils`, puts back the launch values of `Constants`, `BoidConstants` (the Simulation sliders) and `Time`,
  reloads the resources and rebuilds the background, then enters the mode. A restart into `Player` therefore matches a
  fresh launch followed by a click on "Player Mode".
- The arena stays 1280×720 whatever size the window manager gives the window.
- Drawing uses a separate random stream, so how often the window redraws never changes the game.
- Per MonoGame tick the game runs up to 240 frames or 12 ms of frames, then draws. Wall-clock time decides only how frames
  split across ticks.
- Keep the mouse and keyboard off the window during frames. Menus run `Gum.Update` each frame, as in normal play; it lays
  out the UI and also reads the real mouse and keyboard, so a real click there changes the game (and skips the boid cap).
  Between commands no frame runs, so nothing reacts.

## Asserts and the faulted state

Agent mode sets `Invariants.Strict` before any round exists, in Debug and Release. When a frame (or a `click`, `slider` or `restart`)
throws, the command answers

```
{ok:false, event:"assert", msg, seed, frame, stack, repro:[...]}
```

- `event` is `assert` for an `InvariantViolationException` and `crash` for any other exception, which also carries `type`.
- `msg` is the exception message. `frame` is the frame that failed: frames completed so far, plus one if a frame was running.
- `repro` lists the commands since the last restart that change the game (`click`, `slider`, `hold`, `press`, `step`), starting with
  that restart and ending with the failing command, which may also be a `screenshot` whose drawing threw.
  Sent to a fresh game, they replay the failure. Past 100 000 entries recording stops and the reply adds `reproTruncated:true`.

The world is then half-stepped: the round never steps again. The session is faulted and accepts only `state`,
`restart` and `quit`. Other commands get `{ok:false, error, faulted:true}`. `state` adds `faulted:true` and `fault:{event, msg, frame}`.
`restart` clears the fault.

## Caps

| Cap | Value |
|---|---|
| Request line | 64 KiB |
| Frames per request | 3600 (one minute of game) |
| Keys per request | 16 |
| Frames per tick | 240, or 12 ms, at least one |
| Requests per tick | 32 |
| Simulation boids | 5000: a `+N` click past it is refused. That count still updates within a 60 fps frame (`Boids.Bench`). |
| Repro entries | 100 000 |
| Screenshots | 1000 attempts per launch (failed saves count), restarts included |
| Screenshot path | 512 characters |

## Security

- The socket exists only with `--agent` and binds 127.0.0.1, never another interface.
- Any local user can connect to it; there is no token. Don't run agent mode on a shared machine you don't trust.
  A client that connects and stays silent holds the only slot until it disconnects.
- A web page can POST to 127.0.0.1 and put request lines in its body. Its HTTP request line comes first, is not JSON,
  and closes the connection before the body is read.
- Screenshots write only inside the artifacts directory: `..`, absolute paths elsewhere and symbolic links below it are refused.
  The default directory is new and private to the user. A directory given with `--artifacts` must not be writable by other users:
  someone who can write there can swap a screenshot for a link between the check and the write.
- Assert replies carry stack traces with source paths. They stay on the loopback socket.

## Code map

- `Agent/AgentProtocol.cs`, `Agent/AgentRequest.cs`: parsing and validation, canonical request JSON for repro lists.
- `Agent/AgentSession.cs`: commands, frame budget, repro recording, faulted state. Tested headlessly through `IAgentGame`.
- `Agent/AgentState.cs`: the `state` reply.
- `Agent/AgentServer.cs`, `Agent/BoundedLineReader.cs`: the socket. Its threads only parse and queue; all game work runs on the game thread in `Update`.
- `Agent/AgentHost.cs`, `Game1.Agent.cs`, `Agent/GumUi.cs`: the glue into `Game1`.
- `Boids.Tests/HeadlessAgentGame.cs`: `IAgentGame` over a headless `PlayerRound`, for the session tests.
