"""Verify sample output and malformed inputs with an already built project."""
import json
from pathlib import Path
import subprocess
from tempfile import TemporaryDirectory

ROOT = Path(__file__).resolve().parent
COMMAND = ["dotnet", str(ROOT / "bin/Release/net8.0/App.dll")]


def run(path, expected_code=0, summary=False):
    arguments = [*COMMAND, str(path)]
    if summary:
        arguments.append("--summary")
    result = subprocess.run(arguments, cwd=ROOT, text=True, encoding="utf-8", capture_output=True, timeout=20)
    assert result.returncode == expected_code, (result.returncode, result.stdout, result.stderr)
    if summary:
        return result.stdout.strip()
    return json.loads(result.stdout) if expected_code == 0 else result.stderr.strip()


def variant(data, expected_code=0):
    with TemporaryDirectory() as directory:
        path = Path(directory) / "input.json"
        path.write_text(json.dumps(data), encoding="utf-8")
        return run(path, expected_code)


sample = json.loads((ROOT / "sample.json").read_text(encoding="utf-8"))
report = run(ROOT / "sample.json")
summary = run(ROOT / "sample.json", summary=True)
assert variant({}, 2), "Expected a clear error for missing input fields"

assert report["matched"] == 4
assert [(row["activity"], row["voucher"], row["eligibleActivities"]) for row in report["schedule"]] == [
    ("Clay night", "Studio coupon", 1), ("Practice room", "December room", 1),
    ("Indoor swim", "Week pass", 3), ("Matinee", "Matinee day", 1),
]
assert report["unused"] == ["Studio late", "Winter flexible"]
assert "4 of 4 activities matched" in summary and "Winter flexible" in summary
same_day = "2026-12-10"
edge = variant({
    "activities": [{"id": item, "date": same_day, "category": item} for item in "ABC"],
    "vouchers": [{"id": str(index), "starts": same_day, "expires": same_day, "categories": list(items)}
                 for index, items in enumerate(["AB", "BC", "AC"])],
})
assert edge["matched"] == 3 and edge["unused"] == []
assert len({row["voucher"] for row in edge["schedule"]}) == 3
assert variant({**sample, "vouchers": []})["matched"] == 0
bad = {**sample["vouchers"][0], "expires": "2026-11-30"}
assert "before" in variant({**sample, "vouchers": [bad]}, 2)
assert "Duplicate" in variant({**sample, "activities": sample["activities"] * 2}, 2)
print("Sample, edge case and invalid input checks passed.")
