"""Personas from personas.json: a description (sent to Jev as the persona's goal), a start mode and a move set."""

import json
from pathlib import Path

from playtest.macros import MACROS

PERSONAS_FILE = Path(__file__).with_name("personas.json")
START_MODES = ("None", "Player", "Simulation")


class Persona:
    def __init__(self, name, description, moves, start="Player"):
        self.name = name
        self.description = description
        self.moves = list(moves)
        self.start = start

    def __repr__(self):
        return f"Persona({self.name!r})"


def load(path=PERSONAS_FILE):
    with open(path, encoding="utf-8") as f:
        data = json.load(f)
    personas = {}
    for name, spec in data.items():
        unknown = [m for m in spec["moves"] if m not in MACROS]
        if unknown:
            raise ValueError(f"persona {name}: unknown moves {unknown}; known: {sorted(MACROS)}")
        start = spec.get("start", "Player")
        if start not in START_MODES:
            raise ValueError(f"persona {name}: start must be one of {START_MODES}, not {start!r}")
        personas[name] = Persona(name, spec["description"], spec["moves"], start)
    return personas


def select(personas, names):
    if not names or names == "all":
        return list(personas.values())
    chosen = []
    for name in names.split(","):
        name = name.strip()
        if name not in personas:
            raise ValueError(f"unknown persona {name!r}; known: {', '.join(personas)}")
        chosen.append(personas[name])
    return chosen
