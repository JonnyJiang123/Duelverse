#!/usr/bin/env python3
"""Run three provenance-distinct Blender CLI checks and one failure-path check."""
import argparse
import json
import subprocess
import tempfile
from datetime import datetime, timezone
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SCRIPT = ROOT / "asset-pipeline/scripts/process_monster.py"
FIXTURE = ROOT / "asset-pipeline/tests/create_original_fixture.py"
INVALID_FIXTURE = ROOT / "asset-pipeline/tests/create_invalid_fixture.py"
DEFAULT_BLENDER = "/Applications/Blender.app/Contents/MacOS/Blender"


def run(command, expect_success=True):
    result = subprocess.run(command, cwd=ROOT, text=True, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, timeout=120)
    if (result.returncode == 0) != expect_success:
        raise RuntimeError("Unexpected Blender exit %s:\n%s" % (result.returncode, result.stdout[-6000:]))
    return result.stdout


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--blender", default=DEFAULT_BLENDER)
    parser.add_argument("--report", default=str(ROOT / "asset-pipeline/reports/validation_report.json"))
    args = parser.parse_args()
    result = {"schemaVersion": 1, "generatedAt": datetime.now(timezone.utc).isoformat(), "passed": False, "models": [], "checks": {}, "errors": []}
    try:
        result["blenderVersion"] = run([args.blender, "--version"]).splitlines()[0]
        with tempfile.TemporaryDirectory(prefix="duelverse-monsters-") as directory:
            folder = Path(directory)
            original = folder / "original_dense.glb"
            run([args.blender, "--background", "--python-exit-code", "2", "--python", str(FIXTURE), "--", str(original)])
            cases = [
                ("Quaternius Animated Monster Pack / CC0", ROOT / "client/UnityProject/Assets/Game/Monsters/PoC/Dragon/Dragon.fbx", 1),
                ("Quaternius RPG Character Pack / CC0", ROOT / "client/UnityProject/Assets/Game/Monsters/PoC/Wizard/Wizard.fbx", 2),
                ("Original procedural dense mesh", original, 2),
            ]
            for index, (source, input_file, tier) in enumerate(cases):
                output = folder / ("model_%d.glb" % index)
                report_file = folder / ("model_%d.json" % index)
                run([args.blender, "--background", "--python-exit-code", "2", "--python", str(SCRIPT), "--",
                     "--input", str(input_file), "--output", str(output), "--tier", str(tier), "--report", str(report_file)])
                data = json.loads(report_file.read_text(encoding="utf-8"))
                exported = data.get("exportVerification", {})
                if (not data["passed"] or not output.is_file() or abs(exported.get("height", 0) - 2.6) > .002 or
                        abs(exported.get("minZ", 1)) > .002 or exported.get("missingSockets") or
                        exported.get("triangles", 10**9) > data["limits"]["triangles"]):
                    raise RuntimeError("Invalid exported model: " + source)
                if index == 2 and not (data["trisBefore"] > 12000 and data["trisAfter"] <= 12000):
                    raise RuntimeError("Dense fixture did not exercise decimation")
                data.pop("input", None); data.pop("output", None)
                result["models"].append({"source": source, **data})
            sentinel = folder / "do_not_overwrite.glb"; sentinel.write_bytes(b"original")
            failure_report = folder / "failure.json"
            run([args.blender, "--background", "--python-exit-code", "2", "--python", str(SCRIPT), "--",
                 "--input", str(folder / "missing.glb"), "--output", str(sentinel), "--report", str(failure_report)], expect_success=False)
            failure = json.loads(failure_report.read_text(encoding="utf-8"))
            result["checks"]["invalidInputRejectedWithoutOverwriting"] = not failure["passed"] and sentinel.read_bytes() == b"original"
            if not result["checks"]["invalidInputRejectedWithoutOverwriting"]:
                raise RuntimeError("Failure path overwrote an existing output")
            for kind, expected_error in (("bones", "Bone budget"), ("texture", "Texture exceeds")):
                fixture = folder / ("over_" + kind + ".glb")
                report_file = folder / ("over_" + kind + ".json")
                run([args.blender, "--background", "--python-exit-code", "2", "--python", str(INVALID_FIXTURE), "--", str(fixture), kind])
                run([args.blender, "--background", "--python-exit-code", "2", "--python", str(SCRIPT), "--",
                     "--input", str(fixture), "--output", str(sentinel), "--report", str(report_file)], expect_success=False)
                failure = json.loads(report_file.read_text(encoding="utf-8"))
                passed = not failure["passed"] and any(expected_error in error for error in failure["errors"]) and sentinel.read_bytes() == b"original"
                result["checks"]["overBudget" + kind.title() + "Rejected"] = passed
                if not passed:
                    raise RuntimeError("Budget check did not reject " + kind + ": " + str(failure))
        result["passed"] = True
    except Exception as exc:
        result["errors"].append(str(exc))
    destination = Path(args.report); destination.parent.mkdir(parents=True, exist_ok=True)
    destination.write_text(json.dumps(result, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(json.dumps(result, ensure_ascii=False, indent=2))
    if not result["passed"]:
        raise SystemExit(1)


if __name__ == "__main__":
    main()
