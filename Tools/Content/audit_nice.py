"""Check local NiceSkill/NiceTd JSON or a ScrapGo overlay. No network or game files are required."""
import argparse
from collections import Counter
import json
from pathlib import Path

from build_rules import OVERLAY, SOURCE, load, nice_rows, render_overlay
from nice import integer, require


def entries(data, level):
    if isinstance(data, dict) and data.get("format") == "laplace-v1":
        require(isinstance(data.get("powers"), list), "expected overlay powers")
        for item in data["powers"]:
            require(isinstance(item, dict), "expected power object")
            yield item["nice"], level if level is not None else item.get("level", 1)
        return
    if isinstance(data, dict) and ("skills" in data or "noblePhantasms" in data):
        records = []
        for key in ("skills", "noblePhantasms"):
            group = data.get(key, [])
            require(isinstance(group, list), f"expected array for {key}")
            records.extend(group)
    else:
        records = data if isinstance(data, list) else [data]
    for record in records:
        yield record, level if level is not None else 1


def audit(data, level=None):
    """A complete record can fail even when every individual function converts."""
    if level is not None:
        integer(level, 1, 10, "level")
    failures = []
    counts = Counter()
    operations = Counter()
    for index, (record, selected) in enumerate(entries(data, level)):
        counts["records"] += 1
        require(isinstance(record, dict), f"record[{index}] should be an object")
        functions = record.get("functions", [])
        require(isinstance(functions, list), f"record[{index}] expected functions array")
        info = {"index": index, "id": record.get("id") if type(record.get("id")) is int else None,
                "level": selected, "kind": "skill" if record.get("coolDown") is not None else "special"}
        try:
            rows = nice_rows(record, selected)
        except (TypeError, KeyError, ValueError) as error:
            failures.append({**info, "error": str(error)})
        else:
            counts["accepted"] += 1
            counts["dynamicOC"] += int(any(row != rows[0] for row in rows[1:]))
        for i, f in enumerate(functions):
            counts["functions"] += 1
            # Isolate each function from sibling errors and record-level restrictions.
            sample = {"id": 1, "functions": [f], "coolDown": record.get("coolDown")}
            try:
                rows = nice_rows(sample, selected)
            except (TypeError, KeyError, ValueError) as error:
                failures.append({**info, "function": i, "error": str(error)})
            else:
                counts["mapped"] += 1
                operations[rows[0]["effects"][0]["kind"]] += 1
    require(counts["records"] > 0, "empty input")
    if isinstance(data, dict) and data.get("format") == "laplace-v1" and not failures:
        try:
            overlay = data if level is None else {**data, "powers": [{**p, "level": level} for p in data["powers"]]}
            render_overlay(load(SOURCE), overlay)
        except (TypeError, KeyError, ValueError) as error:
            failures.append({"kind": "overlay", "error": str(error)})
    return {key: counts[key] for key in ("records", "accepted", "functions", "mapped", "dynamicOC")} | {
        "operations": dict(sorted(operations.items())), "failures": failures}


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("file", nargs="?", type=Path, default=OVERLAY)
    ap.add_argument("--level", type=int, help="override level (default: overlay selection or 1)")
    ap.add_argument("--check", action="store_true", help="fail if anything cannot be used")
    ap.add_argument("--report", type=Path, help="write a new local JSON report, never overwrite")
    args = ap.parse_args()
    try:
        result = audit(load(args.file), args.level)
        if args.report:
            args.report.parent.mkdir(parents=True, exist_ok=True)
            with args.report.open("x", encoding="utf-8", newline="\n") as out:
                json.dump(result, out, ensure_ascii=False, indent=2)
                out.write("\n")
    except (TypeError, ValueError, KeyError, OSError) as error:
        ap.error(str(error))
    print(f"Nice: {result['accepted']}/{result['records']} records, "
          f"{result['mapped']}/{result['functions']} functions, {result['dynamicOC']} dynamic OC")
    if result["failures"]:
        for entry in result["failures"][:10]:
            print(json.dumps(entry, ensure_ascii=True))
        if len(result["failures"]) > 10:
            print("Showing first 10 failures. Use --report for the full list.")
        if args.check:
            raise SystemExit(1)


if __name__ == "__main__":
    main()
