#!/usr/bin/env python3
"""Create an offline HTML report from a monitor.py output directory."""
import csv
import datetime as dt
import html
import json
import sqlite3
import statistics
import sys
from pathlib import Path

MIB = 1024 * 1024
COLORS = {"private_bytes": "#4169bf", "uss_bytes": "#139778", "rss_bytes": "#b36d40"}
LABELS = {"private_bytes": "Private commit", "uss_bytes": "Private resident (USS)", "rss_bytes": "Summed RSS"}


def esc(value):
    return html.escape(str(value))


def utc_ms(text):
    return dt.datetime.fromisoformat(text.replace("Z", "+00:00")).timestamp() * 1000


def format_size(value):
    return "Not available" if value is None else f"{value / MIB:,.1f} MiB <small>({value / 1_000_000:,.1f} MB)</small>"


def read_samples(path):
    batches = []
    with path.open(newline="", encoding="utf-8-sig") as f:
        for row in csv.DictReader(f):
            if row["run"] != "sustained" or row["phase"] != "active":
                continue
            # The monitor emits the host first, then its observed children each cycle.
            if row["role"] == "host":
                batches.append({"ms": utc_ms(row["utc"]), "seconds": float(row["elapsed_s"]), "rows": []})
            if batches:
                batches[-1]["rows"].append(row)
    fields = list(COLORS) + ["handles", "gdi", "user"]
    for batch in batches:
        for field in fields:
            values = [int(r[field]) for r in batch["rows"] if r.get(field)]
            batch[field] = sum(values) if len(values) == len(batch["rows"]) and values else None
    return batches


def nearest(samples, timestamp):
    if not samples or timestamp is None:
        return None
    sample = min(samples, key=lambda s: abs(s["ms"] - timestamp))
    return sample if abs(sample["ms"] - timestamp) <= 5000 else None


def stats(samples, field):
    values = [s[field] for s in samples if s[field] is not None]
    return (statistics.median(values), max(values)) if values else (None, None)


def chart(samples):
    if len(samples) < 2:
        return '<div class="empty">Not enough sustained samples for a chart.</div>'
    all_values = [s[k] / MIB for s in samples for k in COLORS if s[k] is not None]
    if not all_values:
        return '<div class="empty">Memory samples are unavailable.</div>'
    maximum = max(all_values) * 1.08 or 1
    start, end = samples[0]["seconds"], samples[-1]["seconds"]
    span = max(end - start, 1)
    paths = []
    for field, color in COLORS.items():
        points = [f'{54 + 850 * (s["seconds"] - start) / span:.1f},{230 - 195 * (s[field] / MIB) / maximum:.1f}' for s in samples if s[field] is not None]
        if points:
            paths.append(f'<polyline fill="none" stroke="{color}" stroke-width="2.2" points="{" ".join(points)}"/>')
    grid = []
    for i in range(5):
        y = 230 - i * 195 / 4
        grid.append(f'<line x1="54" y1="{y:.1f}" x2="904" y2="{y:.1f}" stroke="#dfe7e6"/><text x="45" y="{y + 4:.1f}" text-anchor="end">{maximum * i / 4:.0f}</text>')
    legend = "".join(f'<span><i style="background:{color}"></i>{LABELS[field]}</span>' for field, color in COLORS.items())
    return f'<div class="legend">{legend}</div><svg viewBox="0 0 920 265" role="img" aria-label="Memory over sustained run in MiB"><g font-size="11" fill="#607477">{"".join(grid)}<text x="54" y="254">{start / 60:.1f} min</text><text x="904" y="254" text-anchor="end">{end / 60:.1f} min</text></g>{"".join(paths)}</svg><p class="caption">MiB, observed process tree. Samples include startup and idle; the median and peak below use the active interval only.</p>'


def main(folder, exe_sha=None):
    folder = folder.resolve(strict=True)
    summary = json.loads((folder / "summary.json").read_text(encoding="utf-8-sig"))
    samples = read_samples(folder / "samples.csv")
    progress_path = folder / "sustained" / "progress.jsonl"
    progress = [json.loads(line) for line in progress_path.read_text(encoding="utf-8-sig").splitlines() if line.strip()] if progress_path.exists() else []
    def milestone(kind, hands=None):
        return next((p for p in progress if p.get("kind") == kind and (hands is None or p.get("hands") == hands)), None)
    begin = milestone("smoke_pass")
    idle = milestone("idle15")
    # Work starts after the smoke exercise; the final hand closes the active interval.
    final_hand = milestone("hand", 60)
    start_ms = begin.get("utc_ms") if begin else None
    end_ms = final_hand.get("utc_ms") if final_hand else None
    active = [s for s in samples if start_ms is not None and end_ms is not None and start_ms <= s["ms"] <= end_ms]
    measures = {field: stats(active, field) for field in COLORS}
    comparisons = [("Private commit", "private_bytes", 726.1, 882.1), ("Private resident (USS)", "uss_bytes", 351.5, 494.6), ("Summed RSS", "rss_bytes", None, 922.2)]
    table = "".join(f'<tr><th>{label}</th><td>{format_size(measures[field][0])}</td><td>{format_size(measures[field][1])}</td><td>{"—" if old_median is None else f"{old_median:.1f} MiB"}</td><td>{old_peak:.1f} MiB</td></tr>' for label, field, old_median, old_peak in comparisons)
    markers = []
    for label, item in [("After 20 hands", milestone("settled", 20)), ("After 60 hands", milestone("settled", 60)), ("After 30 seconds idle", milestone("idle30")), ("After final collection", milestone("final_gc"))]:
        row = nearest(samples, item.get("utc_ms") if item else None)
        markers.append(f'<tr><th>{label}</th><td>{format_size(row["private_bytes"] if row else None)}</td><td>{format_size(row["uss_bytes"] if row else None)}</td><td>{format_size(row["rss_bytes"] if row else None)}</td></tr>')
    runs = summary.get("runs", [])
    launches = [r for r in runs if r.get("flag") == "--smoke-test"]
    long_run = next((r for r in runs if r.get("flag") == "--memory-test"), None)
    launch_peaks = [r.get("peaks", {}).get("private_bytes") for r in launches if r.get("samples", 0) and r.get("peaks", {}).get("private_bytes")]
    launch_median = statistics.median(launch_peaks) if launch_peaks else None
    failures = [r for r in runs if not r.get("passed")]
    survivors = sum(len(r.get("survivors", [])) for r in runs)
    max_children = max((r.get("peaks", {}).get("child_count", 0) for r in runs), default=0)
    last = progress[-1] if progress else {}
    rounds, hands, actions = last.get("round"), last.get("hands"), last.get("count")
    duration = long_run.get("elapsed_s") if long_run else None
    duration_text = f"{duration / 60:.1f} minutes" if isinstance(duration, (int, float)) else "unavailable"
    db_rows = None
    profile = (long_run or {}).get("result", {}).get("profile") if isinstance((long_run or {}).get("result"), dict) else None
    if profile and Path(profile).name == profile:
        db = folder / "sustained" / profile / "Solitaire.db"
        if db.is_file():
            try:
                with sqlite3.connect(db.resolve().as_uri() + "?mode=ro", uri=True) as conn:
                    db_rows = conn.execute("SELECT COUNT(*) FROM results").fetchone()[0]
            except sqlite3.Error:
                pass
    target = measures["private_bytes"][1]
    threshold = "Not available" if target is None else ("Below" if target < 100_000_000 else "At or above") + " 100 MB decimal"
    hand_text = f"{hands} hands across {rounds} rounds and {actions} moves" if hands is not None else "Workload progress unavailable"
    equivalent = "The 60-hand workload is an approximate two-hour action equivalent, not a two-hour wall-clock soak." if hands == 60 and actions == 2568 else "No two-hour action equivalence is claimed for an incomplete workload."
    run_rows = "".join(f'<tr><td>{esc(r.get("name"))}</td><td>{esc(r.get("exit_code"))}</td><td>{esc((r.get("result") or {}).get("passed", "unavailable"))}</td><td>{len(r.get("survivors", []))}</td></tr>' for r in runs)
    def peak(field):
        return max((s[field] for s in samples if s[field] is not None), default=None)
    uss = measures["uss_bytes"][0]
    reduction = (1 - uss / (351.5 * MIB)) * 100 if uss is not None else None
    headline = (f"Median private RAM fell {reduction:.1f}% compared with v1.0.4." if reduction is not None
                else "No complete active-play comparison is available.")
    full_peaks = {k: max((r.get("peaks", {}).get(k, 0) for r in runs), default=0) for k in COLORS}
    limit_rows = "".join(f'<tr><th>{LABELS[k]}</th><td>{format_size(v) if v else "—"}</td>'
                         f'<td>{("Below" if v < 100_000_000 else "Above or equal") if v else "Unknown"}</td></tr>'
                         for k,v in full_peaks.items())
    signature = esc(exe_sha or summary.get("sha256","Not recorded"))
    page = f'''<!doctype html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>Solitaire memory benchmark</title><style>
    :root{{color-scheme:light}}*{{box-sizing:border-box}}body{{margin:0;background:#edf2ef;color:#192d2e;font:15px/1.55 system-ui,-apple-system,Segoe UI,sans-serif}}main{{max-width:1060px;margin:auto;padding:40px 24px 70px}}h1{{font:600 38px/1.1 Georgia,serif;letter-spacing:-.02em;margin:8px 0 14px}}h2{{font:600 23px Georgia,serif;margin:0 0 14px}}p{{margin:8px 0 14px}}.eyebrow{{text-transform:uppercase;letter-spacing:.14em;color:#317963;font-weight:700;font-size:11px}}.lead{{color:#536b6a;max-width:780px}}.cards{{display:grid;grid-template-columns:repeat(auto-fit,minmax(200px,1fr));gap:12px;margin:28px 0}}.card,section{{background:#fff;border:1px solid #dce6e1;border-radius:12px;padding:20px;box-shadow:0 2px 8px #18352b08}}.card b{{display:block;font-size:22px;margin-top:5px}}section{{margin:14px 0;padding:24px}}small,.caption{{font-size:12px;color:#687d7b}}table{{border-collapse:collapse;width:100%;font-size:13px}}th,td{{text-align:left;padding:10px;border-bottom:1px solid #edf1ee;vertical-align:top}}th{{font-weight:600}}td small{{display:block}}.legend{{display:flex;gap:20px;flex-wrap:wrap;font-size:12px}}i{{display:inline-block;width:10px;height:10px;border-radius:50%;margin-right:6px}}svg{{display:block;width:100%;height:auto}}.empty{{padding:30px;background:#f6f8f7}}details{{margin-top:12px}}@media(max-width:600px){{table{{font-size:11px}}th,td{{padding:6px}}}}
    </style></head><body><main><div class="eyebrow">Solitaire · Native Windows x64 · Memory benchmark</div><h1>Memory during play</h1><p class="lead"><strong>{headline}</strong> {esc(hand_text)}. {esc(equivalent)} Actual monitored runtime: {duration_text}.</p>
    <div class="cards"><div class="card"><span>Active private commit peak</span><b>{format_size(target)}</b><small>{threshold}</small></div><div class="card"><span>Startup private peak · median</span><b>{format_size(launch_median)}</b><small>v1.0.4: 422.0 MiB across 20 launches</small></div><div class="card"><span>Completed runs</span><b>{len(runs) - len(failures)} / {len(runs)}</b><small>{survivors} observed survivors · {max_children} peak children</small></div><div class="card"><span>History rows</span><b>{esc(db_rows if db_rows is not None else "Unavailable")}</b><small>isolated workload database</small></div></div>
    <section><h2>Sustained memory</h2>{chart(samples)}<table><thead><tr><th>Measure</th><th>Native median</th><th>Native peak</th><th>v1.0.4 median</th><th>v1.0.4 peak</th></tr></thead><tbody>{table}</tbody></table><p class="caption">Active interval begins after the smoke exercise and ends at the 60th hand. Prior values are measured v1.0.4 results on the same workload. Summed RSS can count shared pages more than once; USS measures private resident pages. Private commit is not the same as resident memory.</p></section>
    <section><h2>100 MB target</h2><p>The table covers the highest sample across launches, sustained play, and idle. Private resident memory measures physical pages exclusive to the app. Private commit includes pages that can be paged out. The total working set also includes shared code and runtime pages.</p><table><thead><tr><th>Measure</th><th>Peak across all runs</th><th>Compared to 100 MB</th></tr></thead><tbody>{limit_rows}</tbody></table></section>
    <section><h2>After play and idle</h2><table><thead><tr><th>Milestone</th><th>Private commit</th><th>USS</th><th>Summed RSS</th></tr></thead><tbody>{"".join(markers)}</tbody></table><p class="caption">Nearest observed sample within five seconds of each diagnostic milestone. Handles peak: {esc(peak("handles") if peak("handles") is not None else "unavailable")}; GDI peak: {esc(peak("gdi") if peak("gdi") is not None else "unavailable")}; USER peak: {esc(peak("user") if peak("user") is not None else "unavailable")}.</p></section>
    <section><h2>Method</h2><p>Each round plays the same five deals. There is one Klondike win, a FreeCell win and loss, and a Spider win and loss. The run uses all four decks, undo, redo, hints, and records. Test progress is recorded in an isolated SQLite database. The app returns to the same game chooser for the settled samples.</p><p>The native test runs the actual published executable in an offscreen 1,280 × 820 window. It uses the same game and drawing code as interactive play, with sound muted. A high-DPI monitor or a larger full-screen window can use more memory. Diagnostic garbage collection runs after rounds 4 and 12. OS samples are approximately 120 ms apart at launch and 300 ms apart in play, plus collection overhead. Very short peaks may not be sampled.</p><p>The v1.0.4 comparison used the same deals in a separate Windows measurement host with WebView2. The previous private RAM sampler began about one minute after startup. The comparison measures the same number of moves, not identical elapsed times.</p><p class="caption">Executable SHA-256<br><code style="overflow-wrap:anywhere">{signature}</code></p></section>
    <section><h2>Run integrity</h2><p>{len(launches)} startup runs and {1 if long_run else 0} sustained run recorded. {len(failures)} did not meet the monitor's exit, result, and survivor checks. Child counts cover processes observed during sampling; short-lived children may be missed.</p><details><summary>Exit codes and observed survivors</summary><table><thead><tr><th>Run</th><th>Exit code</th><th>Reported result</th><th>Survivors</th></tr></thead><tbody>{run_rows}</tbody></table></details><p class="caption">Generated {esc(summary.get("generated_utc", "unknown"))}. The measurements archive contains the sampled counters and diagnostic milestones. The 100 MB threshold is 100,000,000 bytes, approximately 95.4 MiB.</p></section></main></body></html>'''
    # Missing or incomplete sustained runs should still produce a useful report.
    (folder / "report.html").write_text(page, encoding="utf-8")


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Usage: python tests/memory/report.py <run-folder>")
    main(Path(sys.argv[1]))
