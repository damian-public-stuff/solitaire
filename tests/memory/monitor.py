#!/usr/bin/env python3
"""Measure only explicitly requested smoke and memory-test processes.

Requires psutil. All output and test working directories are under --out.
No process is terminated by this script.
"""
import argparse
import csv
import ctypes
import datetime as dt
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import time

import psutil


FIELDS = ["run", "phase", "utc", "elapsed_s", "pid", "create_time", "role",
          "rss_bytes", "uss_bytes", "private_bytes", "handles", "gdi", "user",
          "cpu_user_s", "cpu_system_s", "child_count"]


def utc():
    return dt.datetime.now(dt.timezone.utc).isoformat(timespec="milliseconds")


def gui_counts(pid):
    if os.name != "nt":
        return None, None
    kernel = ctypes.windll.kernel32
    user = ctypes.windll.user32
    kernel.OpenProcess.argtypes = [ctypes.c_uint32, ctypes.c_int, ctypes.c_uint32]
    kernel.OpenProcess.restype = ctypes.c_void_p
    kernel.CloseHandle.argtypes = [ctypes.c_void_p]
    user.GetGuiResources.argtypes = [ctypes.c_void_p, ctypes.c_uint32]
    user.GetGuiResources.restype = ctypes.c_uint32
    handle = kernel.OpenProcess(0x1000, False, pid)
    if not handle:
        return None, None
    try:
        return user.GetGuiResources(handle, 0), user.GetGuiResources(handle, 1)
    finally:
        kernel.CloseHandle(handle)


def identity(proc):
    return proc.pid, proc.create_time()


def still_same(pid, created):
    try:
        proc = psutil.Process(pid)
        return proc if proc.create_time() == created and proc.is_running() else None
    except (psutil.NoSuchProcess, psutil.AccessDenied, psutil.ZombieProcess):
        return None


def sample(proc, run, phase, start, child_count, role):
    try:
        with proc.oneshot():
            created = proc.create_time()
            mem = proc.memory_info()
            try:
                full = proc.memory_full_info()
            except (psutil.AccessDenied, psutil.NoSuchProcess):
                full = None
            cpu = proc.cpu_times()
            try:
                handles = proc.num_handles() if os.name == "nt" else proc.num_fds()
            except (psutil.AccessDenied, psutil.NoSuchProcess, AttributeError):
                handles = None
            gdi, user = gui_counts(proc.pid)
            return dict(run=run, phase=phase, utc=utc(), elapsed_s=round(time.monotonic() - start, 3),
                        pid=proc.pid, create_time=created, role=role, rss_bytes=mem.rss,
                        uss_bytes=getattr(full, "uss", None), private_bytes=getattr(mem, "private", None),
                        handles=handles, gdi=gdi, user=user, cpu_user_s=cpu.user,
                        cpu_system_s=cpu.system, child_count=child_count)
    except (psutil.NoSuchProcess, psutil.AccessDenied, psutil.ZombieProcess):
        return None


def run_one(exe, out, name, flag, interval, timeout, writer, csv_file):
    cwd = out / name
    cwd.mkdir()
    if flag == "--memory-test":
        shutil.copyfile(Path(__file__).with_name("hands.json"), cwd / "hands.json")
    start = time.monotonic()
    started = utc()
    known = {}
    peaks = {key: 0 for key in ("rss_bytes", "uss_bytes", "private_bytes", "handles", "gdi", "user", "child_count")}
    rows = 0
    with (cwd / "stdout.txt").open("wb") as stdout, (cwd / "stderr.txt").open("wb") as stderr:
        process = subprocess.Popen([str(exe), flag], cwd=cwd, stdout=stdout, stderr=stderr,
                                   creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
        try:
            host = psutil.Process(process.pid)
            known[identity(host)] = "host"
        except psutil.NoSuchProcess:
            host = None
        timed_out = False
        while process.poll() is None:
            if time.monotonic() - start >= timeout:
                timed_out = True
                break
            children = []
            if host:
                try:
                    children = host.children(recursive=True)
                except (psutil.NoSuchProcess, psutil.AccessDenied):
                    pass
            for child in children:
                try:
                    known[identity(child)] = "child"
                except (psutil.NoSuchProcess, psutil.AccessDenied):
                    pass
            totals = {key: 0 for key in peaks}
            totals["child_count"] = len(children)
            for (pid, created), role in list(known.items()):
                proc = still_same(pid, created)
                if not proc:
                    continue
                row = sample(proc, name, "active", start, len(children), role)
                if row:
                    writer.writerow(row)
                    rows += 1
                    for key in peaks:
                        if key != "child_count" and row[key] is not None:
                            totals[key] += row[key]
            for key in peaks:
                peaks[key] = max(peaks[key], totals[key])
            csv_file.flush()
            time.sleep(interval)
        code = process.poll()
        # Allow observed children to exit naturally; never kill or adopt unrelated PIDs.
        deadline = time.monotonic() + 5
        while not timed_out and time.monotonic() < deadline:
            if not any(still_same(pid, created) for pid, created in known):
                break
            time.sleep(0.1)
        survivors = []
        for (pid, created), role in known.items():
            proc = still_same(pid, created)
            if proc:
                row = sample(proc, name, "survivor", start, 0, role)
                if row:
                    writer.writerow(row)
                    survivors.append({"pid": pid, "create_time": created, "role": role})
        csv_file.flush()
    report_path = cwd / "result.json"
    try:
        report = json.loads(report_path.read_text(encoding="utf-8-sig"))
    except (OSError, ValueError) as exc:
        report = None
        report_error = str(exc)
    else:
        report_error = None
    return {"name": name, "flag": flag, "started_utc": started, "ended_utc": utc(),
            "elapsed_s": round(time.monotonic() - start, 3), "exit_code": code,
            "timed_out": timed_out, "samples": rows, "peaks": peaks, "survivors": survivors,
            "result": report, "result_error": report_error,
            "passed": code == 0 and isinstance(report, dict) and report.get("passed") is True and not survivors}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--exe", type=Path, required=True)
    parser.add_argument("--out", type=Path, required=True, help="new output directory")
    parser.add_argument("--launches", type=int, default=20)
    parser.add_argument("--skip-long", action="store_true")
    parser.add_argument("--skip-launches", action="store_true")
    parser.add_argument("--timeout", type=float, default=1800, help="seconds per run; reports timeout without killing")
    args = parser.parse_args()
    exe = args.exe.resolve(strict=True)
    if not exe.is_file() or args.launches < 0 or args.timeout <= 0:
        parser.error("exe must be a file, launches nonnegative, and timeout positive")
    out = args.out.resolve()
    out.mkdir(parents=True, exist_ok=False)
    runs = []
    with (out / "samples.csv").open("w", newline="", encoding="utf-8") as f:
        writer = csv.DictWriter(f, fieldnames=FIELDS)
        writer.writeheader()
        jobs = [] if args.skip_launches else [(f"launch-{i:02d}", "--smoke-test", 0.12) for i in range(1, args.launches + 1)]
        if not args.skip_long:
            jobs.append(("sustained", "--memory-test", 0.30))
        for name, flag, interval in jobs:
            result = run_one(exe, out, name, flag, interval, args.timeout, writer, f)
            runs.append(result)
            if result["timed_out"] or result["survivors"]:
                break
    summary = {"exe": exe.name, "sha256": hashlib.sha256(exe.read_bytes()).hexdigest(),
               "generated_utc": utc(), "runs": runs,
               "passed": bool(runs) and len(runs) == len(jobs) and all(r["passed"] for r in runs),
               "definitions": {"rss_bytes": "resident working set", "uss_bytes": "psutil unique set size if available", "private_bytes": "Windows private commit (psutil memory_info.private)", "cpu": "cumulative process user and system seconds", "peaks": "maximum sum across observed processes at a sampling instant"}}
    (out / "summary.json").write_text(json.dumps(summary, indent=2), encoding="utf-8")
    return 0 if summary["passed"] else 1


if __name__ == "__main__":
    sys.exit(main())
