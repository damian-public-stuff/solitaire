"""Package only the monitor counters, fixture and test receipts, without private profiles."""
import argparse
import hashlib
import json
import sqlite3
from pathlib import Path
from zipfile import ZipFile, ZIP_DEFLATED

from report import main as make_report


def archive(source, destination, exe):
    source = source.resolve(strict=True)
    summary = json.loads((source / "summary.json").read_text(encoding="utf-8"))
    digest = hashlib.sha256(exe.read_bytes()).hexdigest()
    if summary.get("sha256", digest) != digest:
        raise ValueError("The measured EXE does not match the supplied file.")
    summary.update(exe=exe.name, sha256=digest)
    sustained = next(r for r in summary["runs"] if r["name"] == "sustained")
    db_file = (source / "sustained" / sustained["result"]["profile"] / "Solitaire.db").resolve(strict=True)
    if not db_file.is_relative_to(source / "sustained"):
        raise ValueError("Unexpected profile path")
    with sqlite3.connect(db_file.as_uri() + "?mode=ro", uri=True) as db:
        integrity = db.execute("pragma integrity_check").fetchone()[0]
        rows = db.execute("""
            SELECT mode, result, COUNT(*) AS hands, SUM(moves) AS moves, SUM(hints) AS hints,
                   SUM(undos) AS undos FROM results GROUP BY mode,result ORDER BY mode,result
        """).fetchall()
    counts = [dict(zip(("mode", "result", "hands", "moves", "hints", "undos"), row)) for row in rows]
    if integrity != "ok" or sum(c["hands"] for c in counts) != 60 or sum(c["moves"] for c in counts) != 2568:
        raise RuntimeError("Workload result counts or database integrity did not match the benchmark.")
    make_report(source, digest)
    destination.mkdir(parents=True, exist_ok=True)
    (destination / "report.html").write_bytes((source / "report.html").read_bytes())
    with ZipFile(destination / "measurements.zip", "w", compression=ZIP_DEFLATED) as package:
        package.writestr("summary.json", json.dumps(summary, indent=2))
        package.writestr("outcomes.json", json.dumps(dict(integrity=integrity, results=counts), indent=2))
        for name in ("samples.csv", "sustained/progress.jsonl", "sustained/hands.json", "report.html"):
            package.write(source / name, name)
        for receipt in sorted(source.glob("*/result.json")):
            package.write(receipt, receipt.relative_to(source))
    print(destination.name, digest, len(summary["runs"]), "runs; all passed:", summary["passed"])


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path)
    parser.add_argument("destination", type=Path)
    parser.add_argument("exe", type=Path)
    args = parser.parse_args()
    archive(args.source, args.destination, args.exe)
