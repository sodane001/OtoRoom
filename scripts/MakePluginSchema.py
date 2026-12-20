"""Build the editor schema from the reference written by 'plugin-catalog'."""
import json
import re
from collections import defaultdict
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1] / "plugins"


def integer(lo, hi, default=None):
    schema = {"type": "integer", "minimum": lo, "maximum": hi}
    if default is not None:
        schema["default"] = default
    return schema


def text(limit, empty=False):
    pattern = r"^(?!.*[\u0000-\u001f\u007f-\u009f\u202a-\u202e\u2066-\u2069])(?=.*\S).+$"
    return {"type": "string", "pattern": pattern + ("|^$" if empty else ""), "maxLength": limit}


def ref(name):
    return {"$ref": "#/$defs/" + name}


def record(props, *required):
    return {"type": "object", "additionalProperties": False, "required": list(required), "properties": props}


def array(name, limit, minimum=1):
    return {"type": "array", "minItems": minimum, "maxItems": limit, "items": ref(name)}


def entry(props, *required):
    return record({"id": ref("id"), "name": text(40), "tags": text(100, True),
                   "description": text(180, True), **props}, "id", "name", *required)


def catalog():
    sounds, kinds = [], []
    groups = defaultdict(list)

    def bounds(cell):
        if cell == "—":
            return None
        match = re.search(r"　(-?\d+)〜(-?\d+)（", cell)
        if not match:
            raise ValueError(cell)
        return tuple(map(int, match.groups()))

    for row in (ROOT / "Catalog.md").read_text(encoding="utf-8").splitlines():
        if re.match(r"^\| \d+ \|", row):
            sounds.append(int(row.split("|")[1]))
        elif row.startswith("| " + chr(96)):
            key, _, a, b, _ = [c.strip() for c in row.split("|")[1:-1]]
            kinds.append(key.strip(chr(96)))
            groups[bounds(a), bounds(b)].append(kinds[-1])
    if not sounds or not kinds:
        raise ValueError("Regenerate Catalog.md before building the schema")
    limits = []
    for (a, b), keys in groups.items():
        limits.append({"if": {"properties": {"kind": {"enum": keys}}},
                       "then": {"properties": {"a": integer(*a), "b": integer(*b) if b else False}}})
    return sounds, kinds, limits


def make():
    sounds, kinds, limits = catalog()
    tools = "roll arrange mix sounds fx fxpanel track synth utau tune master beat tempo score".split()
    plain = {"label": {"const": ""}, "target": {"const": ""}}
    control = {"oneOf": [
        record({"type": {"const": kind}, "label": text(limit), "target": {"const": ""}}, "type", "label")
        for kind, limit in [("heading", 48), ("text", 240)]
    ] + [
        record({"type": {"enum": ["status", "meter"]}, **plain}, "type"),
        record({"type": {"enum": ["instrument", "newInstrument", "preview", "effect"]},
                "target": ref("id"), "label": text(48, True)}, "type", "target"),
        record({"type": {"const": "command"}, "target": {"enum": ["playPause", "stop"]},
                "label": text(48, True)}, "type", "target"),
        record({"type": {"const": "tool"}, "target": {"enum": tools},
                "label": text(48, True)}, "type", "target")
    ]}
    tone = {
        "type": "object", "additionalProperties": False,
        "properties": {
            "harmonics": {"type": "array", "minItems": 1, "maxItems": 32,
                          "prefixItems": [integer(1, 100)], "items": integer(-100, 100)},
            "wave": integer(0, 19, 3), "blend": integer(0, 100, 0),
            "spread": integer(0, 48, 8), "octave": integer(-2, 2, 0),
            "fine": integer(-100, 100, 0), "filter": integer(0, 4, 0),
            "cutoff": integer(30, 19000, 3800), "resonance": integer(0, 100, 12),
            "rate": integer(1, 180, 8), "depth": integer(0, 100, 0),
            "drive": integer(0, 100, 0), "volume": integer(-24, 12, 0),
            "attack": integer(1, 4000), "decay": integer(1, 6000),
            "sustain": integer(0, 100), "release": integer(5, 4000),
        },
        "if": {"required": ["harmonics"]},
        "then": {"required": ["blend"], "properties": {"blend": {"minimum": 1}}},
    }
    stage = record({"kind": ref("kind"), "a": {"type": "integer"}, "b": {"type": "integer"},
                    "mix": integer(0, 100)}, "kind")
    stage["allOf"] = limits
    definitions = {
        "id": {"type": "string", "maxLength": 48,
               "pattern": r"^(?!.*\.\.)[a-z](?:[a-z0-9.-]*[a-z0-9])?$"},
        "baseSound": {"type": "integer", "enum": sounds, "default": 200},
        "kind": {"type": "string", "enum": kinds},
        "window": entry({"controls": array("control", 32)}, "controls"),
        "control": control,
        "instrument": entry({"baseSound": ref("baseSound"), "tone": ref("tone")}, "tone"),
        "tone": tone,
        "effect": entry({"mix": integer(0, 100, 100), "stages": array("stage", 6),
                         "knobs": array("knob", 2)}, "stages", "knobs"),
        "stage": stage,
        "knob": record({"name": text(16), "initial": integer(0, 100), "links": array("link", 18)},
                       "name", "initial", "links"),
        "link": record({"stage": integer(0, 5), "param": {"enum": ["a", "b", "mix"]},
                        "from": {"type": "integer"}, "to": {"type": "integer"}},
                       "stage", "param", "from", "to"),
    }
    package = record({
        "formatVersion": {"const": 1}, "id": ref("id"), "name": text(48),
        "version": {"type": "string", "pattern": r"^[0-9]{1,4}\.[0-9]{1,4}\.[0-9]{1,4}$"},
        "author": text(64, True), "description": text(240, True),
        "windows": array("window", 8, 0), "instruments": array("instrument", 32, 0),
        "effects": array("effect", 32, 0)
    }, "formatVersion", "id", "name", "version")
    return {
        "$schema": "https://json-schema.org/draft/2020-12/schema",
        "title": "OtoRoom .otoroomp v1",
        "description": "参照先、ID の重複やノブの接続も OtoRoom の --check-plugin で確認してください。",
        **package,
        "anyOf": [{"required": [key], "properties": {key: {"minItems": 1}}}
                  for key in ("windows", "instruments", "effects")],
        "$defs": definitions,
    }


if __name__ == "__main__":
    (ROOT / "otoroomp.schema.json").write_text(
        json.dumps(make(), indent=2, ensure_ascii=False) + "\n", encoding="utf-8", newline="\n"
    )
