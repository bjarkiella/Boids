#!/usr/bin/env python3
"""A stand-in for `Boids.dll --agent` that speaks enough of the protocol to test the pipeline without the game.

The real game has no test-only fault hook, so this one fakes the fault path: with --fault-at F, the frame that
crosses F in Player mode answers an assert reply (with a .NET-style stack and the repro list), exactly as
docs/agent-mode.md describes. With --flaky-marker PATH, it faults only while PATH does not exist and then
creates it, so a replay in a fresh process does not reproduce.

    python3 playtest/tests/fake_game.py --fault-at 300 --agent --port 47800 --seed 1
"""

import argparse
import json
import os
import socket
import sys

STACK = (
    "   at Boids.Shared.Invariants.Fail(String rule, String detail) in /home/someone/dev/Boids/Shared/Invariants.cs:line 62\n"
    "   at Boids.Shared.Invariants.Finite(Vector2 value, Object owner, String field) in /home/someone/dev/Boids/Shared/Invariants.cs:line 33\n"
    "   at Boids.Particles.ParticleManager.SpawnParticles(Vector2 position, Vector2 velocity) in /home/someone/dev/Boids/Particles/ParticleManager.cs:line 21\n"
    "   at Boids.Player.PlayerEntity.EmitSprintParticles(Vector2 startPosition, Vector2 startVelocity) in /home/someone/dev/Boids/Player/PlayerEntity.cs:line 88\n"
    "   at Boids.Player.PlayerEntity.Update(PredatorIntent intent, List`1 clouds, List`1 trees) in /home/someone/dev/Boids/Player/PlayerEntity.cs:line 70\n"
    "   at Boids.Rounds.PlayerRound.Step(PredatorIntent intent, List`1 clouds, List`1 trees) in /home/someone/dev/Boids/Rounds/PlayerRound.cs:line 33\n"
)
MSG = "Invariant violated: ParticleManager spawn position is not finite: {X:-Infinity Y:-Infinity}"


class Fake:
    def __init__(self, seed, fault_at, flaky_marker):
        self.fault_at = fault_at
        self.flaky_marker = flaky_marker
        self.restart(seed, "None")

    def restart(self, seed, mode):
        self.seed, self.mode, self.frame = seed, mode, 0
        self.faulted = None
        self.eaten = 0
        self.repro = [{"cmd": "restart", "seed": seed, "mode": mode}]

    def should_fault(self, end):
        if not self.fault_at or self.mode != "Player" or not (self.frame < self.fault_at <= end):
            return False
        if self.flaky_marker:
            if os.path.exists(self.flaky_marker):
                return False
            open(self.flaky_marker, "w").close()
        return True

    def handle(self, req):
        cmd = req.get("cmd")
        if self.faulted and cmd not in ("state", "restart", "quit"):
            return {"ok": False, "error": "faulted", "faulted": True}
        if cmd == "hello":
            return {"ok": True, "version": 1, "seed": self.seed, "mode": self.mode, "frame": self.frame,
                    "artifacts": "/tmp/fake", "caps": {"maxFramesPerRequest": 3600}}
        if cmd == "restart":
            self.restart(req.get("seed", self.seed), req.get("mode", "None"))
            return {"ok": True, "seed": self.seed, "mode": self.mode, "frame": 0}
        if cmd == "state":
            player = None
            if self.mode == "Player":
                player = {"x": 640, "y": 360, "vx": 0, "vy": 0, "flight": "Cruise", "opacity": 1,
                          "inCloud": False, "inTrees": False}
            reply = {"ok": True, "frame": self.frame, "seed": self.seed, "mode": self.mode,
                     "arena": {"w": 1280, "h": 720}, "player": player,
                     "boids": {"count": 150 - self.eaten if self.mode == "Player" else 0, "fleeing": 0,
                               "eatenTotal": self.eaten if self.mode == "Player" else 0},
                     "clouds": [{"x": 100, "y": 100, "w": 80, "h": 50}], "trees": [], "timer": self.frame / 60}
            if req.get("detail") == "full":
                reply["boids"]["list"] = [{"x": 700, "y": 400, "vx": 1, "vy": 0}] * reply["boids"]["count"]
            if self.faulted:
                reply.update(faulted=True, fault=self.faulted)
            return reply
        if cmd == "click":
            self.repro.append(req)
            target = req.get("target")
            modes = {"Player Mode": "Player", "Simulation Mode": "Simulation", "Options": "Options", "Back": "None"}
            if target not in modes:
                return {"ok": False, "error": f"no visible button '{target}'"}
            self.mode = modes[target]
            return {"ok": True, "mode": self.mode}
        if cmd == "ui":
            return {"ok": True, "mode": self.mode, "buttons": [], "sliders": []}
        if cmd in ("hold", "press", "step"):
            self.repro.append(req)
            frames = req.get("frames", 1)
            end = self.frame + frames
            if self.should_fault(end):
                failing = self.fault_at
                self.frame = failing - 1
                self.faulted = {"event": "assert", "msg": MSG, "frame": failing}
                return {"ok": False, "event": "assert", "msg": MSG, "seed": self.seed, "frame": failing,
                        "stack": STACK, "repro": self.repro}
            if "Escape" in req.get("keys", []):
                self.mode = "None"
            if self.mode == "Player" and "Space" in req.get("pressFirst", []) + req.get("keys", []):
                self.eaten = min(150, self.eaten + 1)
            self.frame = end
            return {"ok": True, "frame": self.frame, "mode": self.mode}
        if cmd == "quit":
            return {"ok": True}
        return {"ok": False, "error": f"unknown cmd '{cmd}'"}


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--agent", action="store_true")
    ap.add_argument("--port", type=int, default=47800)
    ap.add_argument("--seed", type=int, default=0)
    ap.add_argument("--artifacts")
    ap.add_argument("--fault-at", type=int, default=0)
    ap.add_argument("--flaky-marker")
    args = ap.parse_args()
    srv = socket.socket()
    srv.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
    try:
        srv.bind(("127.0.0.1", args.port))
    except OSError:
        sys.exit(3)
    srv.listen(1)
    game = Fake(args.seed, args.fault_at, args.flaky_marker)
    while True:
        conn, _ = srv.accept()
        with conn, conn.makefile("r", encoding="utf-8") as lines:
            for line in lines:
                if not line.strip():
                    continue
                reply = game.handle(json.loads(line))
                conn.sendall((json.dumps(reply) + "\n").encode("utf-8"))
                if line and json.loads(line).get("cmd") == "quit":
                    return


if __name__ == "__main__":
    main()
