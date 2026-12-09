"""Validate v3 schemas and independently reconstruct the original motion fixture's digest.

python -B schemas/chart-format-v3/validate.py [--chart-tool path/to/ChartTool.dll]
"""

import argparse
import hashlib
import json
import subprocess
from pathlib import Path

from jsonschema import Draft202012Validator

ROOT = Path(__file__).resolve().parent
REPO = ROOT.parents[1]


def read(path):
    return json.loads(path.read_text(encoding="utf-8"))


def validator(path):
    schema = read(path)
    Draft202012Validator.check_schema(schema)
    return Draft202012Validator(schema)


def fixture_projection(chart, entry, audio_hash):
    """Independent fixture projection; this is not a general expression parser or JCS library."""
    def project(item, *, has_next):
        result = {k: v for k, v in item.items() if k != "id"}
        if has_next:
            result.setdefault("curveToNext", "linear")
        if "customExpr" in result:
            if result["customExpr"] != "t * t":
                raise ValueError("unexpected formula source in the known-answer fixture")
            result["customExpr"] = "(t*t)"
        for field in ("speedKeys", "positionKeys", "headPositionKeys", "nodes"):
            if field in result:
                children = result[field]
                result[field] = [project(x, has_next=i + 1 < len(children)) for i, x in enumerate(children)]
        return result

    return {
        "rulesetId": "dynamite-uv-ruleset-3.0", "judgePreset": entry["difficulty"],
        "audio": {"sha256": audio_hash}, "timing": {**chart["timing"], "audioOffsetSec": chart["audioOffsetSec"]},
        "scrollSpeeds": [project(x, has_next=i + 1 < len(chart["scrollSpeeds"]))
                         for i, x in enumerate(chart["scrollSpeeds"])],
        "notes": {track.lower(): [project(note, has_next="nodes" in note) for note in chart["notes" + track]]
                  for track in ("Left", "Center", "Right")},
    }


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--chart-tool", type=Path, help="Use an already-built chart tool DLL")
    args = parser.parse_args()
    tool = (["dotnet", str(args.chart_tool.resolve())] if args.chart_tool else
            ["dotnet", "run", "--project", str(REPO / "tools/chart-tool/ChartTool.csproj"), "--"])
    vector = read(ROOT / "vectors/gameplay-digest-motion.json")
    package = ROOT / vector["package"]
    meta = read(package / "meta.json")
    entry, = meta["charts"]
    chart = read(package / entry["file"])
    pack_rule = validator(ROOT / "pack.schema.json")
    chart_rule = validator(ROOT / "chart.schema.json")
    pack_rule.validate(meta)
    chart_rule.validate(chart)
    assert not chart_rule.is_valid({**chart, "formatVersion": 2})
    assert not pack_rule.is_valid({**meta, "formatMinor": 0})
    for old in ("chart-format-v2", "chart-format-v2.1"):
        assert not validator(ROOT.parent / old / "chart.schema.json").is_valid(chart)
    audio_hash = hashlib.sha256((package / meta["audio"]).read_bytes()).hexdigest()
    projected = fixture_projection(chart, entry, audio_hash)
    # The controlled fixture uses only ASCII properties, sorted note times, and numbers that
    # Python's JSON numeric formatting emits exactly in their canonical form.
    canonical = json.dumps(projected, sort_keys=True, separators=(",", ":"), ensure_ascii=False)
    assert projected == vector["projection"]
    assert canonical == vector["canonicalJson"]
    assert hashlib.sha256(canonical.encode("utf-8")).hexdigest() == vector["gameplayDigest"]
    result = subprocess.run([*tool, "digest", str(package), "--chart", entry["id"]],
                            cwd=REPO, check=True, text=True, stdout=subprocess.PIPE)
    actual = dict(line.split(": ", 1) for line in result.stdout.splitlines() if ": " in line)
    for key in ("algorithm", "packId", "chartId", "rulesetId", "audioSha256", "gameplayDigest"):
        if actual.get(key) != vector[key]:
            raise ValueError(f"{key}: expected {vector[key]}, got {actual.get(key)}")
    print(f"PASS {entry['id']}: {actual['rulesetId']} {actual['gameplayDigest']}")


if __name__ == "__main__":
    main()
