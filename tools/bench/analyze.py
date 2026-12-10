"""Analisis data uji ketahanan Eutopos Capture (R1 sampai R6) dengan aturan keputusan terkunci."""

from __future__ import annotations

import argparse
import csv
import json
import math
from collections import Counter
from pathlib import Path
from typing import Any


def _percentile(values: list[float], p: float) -> float | None:
    if not values:
        return None
    ordered = sorted(values)
    if p <= 0:
        return float(ordered[0])
    if p >= 100:
        return float(ordered[-1])
    # Interpolasi linear standar agar median genap konsisten dengan statistik umum.
    pos = (len(ordered) - 1) * (p / 100.0)
    lo = math.floor(pos)
    hi = math.ceil(pos)
    if lo == hi:
        return float(ordered[lo])
    frac = pos - lo
    return float(ordered[lo] + (ordered[hi] - ordered[lo]) * frac)


def _safe_float(value: Any) -> float | None:
    if value is None or value == "" or isinstance(value, bool):
        return None
    try:
        out = float(value)
    except (TypeError, ValueError):
        return None
    return out if math.isfinite(out) else None


def _safe_int(value: Any) -> int | None:
    if value is None or value == "" or isinstance(value, bool):
        return None
    try:
        return int(value)
    except (TypeError, ValueError):
        return None


def _read_diag(diag_path: Path) -> dict[str, Any]:
    windows: list[dict[str, Any]] = []
    stalls: list[dict[str, Any]] = []
    losses: list[dict[str, Any]] = []
    bench_cfg: dict[str, Any] | None = None
    all_ts: list[float] = []

    for raw in diag_path.read_text(encoding="utf-8-sig").splitlines():
        raw = raw.strip()
        if not raw:
            continue
        try:
            item = json.loads(raw)
        except json.JSONDecodeError:
            # Abaikan baris akhir terpotong bila aplikasi dihentikan paksa saat menulis.
            continue
        event = item.get("event")
        ts = _safe_float(item.get("t_s"))
        if ts is not None:
            all_ts.append(ts)
        if event == "bench":
            bench_cfg = item
        elif event == "stall":
            stalls.append(
                {
                    "t_s": ts,
                    "frame_ms": _safe_float(item.get("frame_ms")),
                    "photos": _safe_int(item.get("photos")),
                    "encode_in_flight": bool(item.get("encode_in_flight")),
                    "point_count": _safe_int(item.get("point_count")),
                    "frustum_count": _safe_int(item.get("frustum_count")),
                    "tracking": item.get("tracking"),
                    "thermal": _safe_int(item.get("thermal")),
                }
            )
        elif event == "tracking_lost":
            losses.append(
                {
                    "t_s": ts,
                    "reason": str(item.get("reason") or "Unknown"),
                    "photos": _safe_int(item.get("photos")),
                    "thermal": _safe_int(item.get("thermal")),
                    "last_frame_ms": _safe_float(item.get("last_frame_ms")),
                }
            )
        elif "frame_ms_p50" in item:
            windows.append(item)

    return {
        "windows": windows,
        "stalls": stalls,
        "losses": losses,
        "bench_config": bench_cfg,
        "max_t_s": max(all_ts) if all_ts else 0.0,
    }


def _read_sampler(sampler_path: Path) -> dict[str, Any]:
    rows_total = 0
    rows_ok = 0
    max_t_s = 0.0
    first_severe_s: float | None = None
    sf_stalls = 0
    skin_temps: list[float] = []

    with sampler_path.open("r", encoding="utf-8-sig", newline="") as fh:
        for row in csv.DictReader(fh):
            rows_total += 1
            ts = _safe_float(row.get("t_s"))
            if ts is not None and ts > max_t_s:
                max_t_s = ts
            adb_ok = _safe_int(row.get("adb_ok"))
            if adb_ok == 1:
                rows_ok += 1
            therm = _safe_int(row.get("thermal_status"))
            if therm is not None and therm >= 3 and ts is not None:
                if first_severe_s is None or ts < first_severe_s:
                    first_severe_s = ts
            st = _safe_int(row.get("sf_stall_100ms"))
            if st is not None and st > 0:
                sf_stalls += st
            skin = _safe_float(row.get("temp_skin_c"))
            if skin is not None:
                skin_temps.append(skin)

    return {
        "rows_total": rows_total,
        "rows_ok": rows_ok,
        "adb_ok_ratio": round(rows_ok / rows_total, 4) if rows_total > 0 else None,
        "max_t_s": max_t_s,
        "first_severe_s": first_severe_s,
        "sf_stalls": sf_stalls,
        "skin_max_c": max(skin_temps) if skin_temps else None,
    }


def _read_session_losses(session_path: Path | None) -> int | None:
    if session_path is None or not session_path.is_file():
        return None
    data = json.loads(session_path.read_text(encoding="utf-8-sig"))
    return _safe_int(data.get("tracking_losses"))


def analyze_run(
    run_id: str,
    *,
    diag_path: Path | None = None,
    sampler_path: Path | None = None,
    session_path: Path | None = None,
) -> dict[str, Any]:
    """Hitung seluruh metrik ketahanan untuk satu run (R1..R6)."""
    diag = _read_diag(diag_path) if (diag_path is not None and diag_path.is_file()) else None
    sampler = _read_sampler(sampler_path) if (sampler_path is not None and sampler_path.is_file()) else None

    duration_s = 0.0
    if diag is not None and diag["max_t_s"] > 0:
        duration_s = float(diag["max_t_s"])
    elif sampler is not None and sampler["max_t_s"] > 0:
        duration_s = float(sampler["max_t_s"])
    duration_min = duration_s / 60.0 if duration_s > 0 else 0.0

    # Detik pertama thermal_status >= 3 (dari diagnostik atau sampler, ambil yang tersedia/terawal).
    severe_candidates: list[float] = []
    if diag is not None:
        for w in diag["windows"]:
            th = _safe_int(w.get("thermal"))
            ts = _safe_float(w.get("t_s"))
            if th is not None and th >= 3 and ts is not None:
                severe_candidates.append(ts)
                break
        for s in diag["stalls"]:
            if s["thermal"] is not None and s["thermal"] >= 3 and s["t_s"] is not None:
                severe_candidates.append(s["t_s"])
                break
    if sampler is not None and sampler["first_severe_s"] is not None:
        severe_candidates.append(float(sampler["first_severe_s"]))
    first_thermal_severe_s = min(severe_candidates) if severe_candidates else None

    # Macet > 100 ms per menit (utamakan diagnostik v2; bila tidak ada pakai SurfaceFlinger sampler).
    sampler_stalls_per_min: float | None = None
    if sampler is not None and sampler["max_t_s"] > 0:
        sampler_stalls_per_min = round(sampler["sf_stalls"] / (sampler["max_t_s"] / 60.0), 4)

    stalls_list: list[dict[str, Any]] = []
    if diag is not None:
        stall_source = "diagnostics"
        stalls_list = diag["stalls"]
        stalls_count = len(stalls_list)
        stalls_per_min = round(stalls_count / duration_min, 4) if duration_min > 0 else 0.0
    elif sampler is not None:
        stall_source = "sampler_sf"
        stalls_count = int(sampler["sf_stalls"])
        stalls_per_min = round(stalls_count / duration_min, 4) if duration_min > 0 else 0.0
    else:
        stall_source = "none"
        stalls_count = 0
        stalls_per_min = None

    # Tracking putus dan alasannya.
    reasons_counter: Counter[str] = Counter()
    tracking_loss_count: int | None = None
    if diag is not None:
        for ev in diag["losses"]:
            reasons_counter[ev["reason"]] += 1
        win_losses = [_safe_int(w.get("losses")) for w in diag["windows"]]
        max_win_loss = max((v for v in win_losses if v is not None), default=0)
        tracking_loss_count = max(len(diag["losses"]), max_win_loss)
    else:
        session_losses = _read_session_losses(session_path)
        tracking_loss_count = session_losses

    # Jeda frame kamera > 50 ms per menit serta p50/p95 cpu_main, cpu_render, gpu.
    camera_gaps_per_min: float | None = None
    cpu_main_p50 = cpu_main_p95 = None
    cpu_render_p50 = cpu_render_p95 = None
    gpu_p50 = gpu_p95 = None
    if diag is not None and diag["windows"]:
        total_gaps = sum(_safe_int(w.get("camera_gap_count_50ms")) or 0 for w in diag["windows"])
        if duration_min > 0:
            camera_gaps_per_min = round(total_gaps / duration_min, 4)
        cm50 = [v for w in diag["windows"] if (v := _safe_float(w.get("cpu_main_ms_p50"))) is not None]
        cm95 = [v for w in diag["windows"] if (v := _safe_float(w.get("cpu_main_ms_p95"))) is not None]
        cr50 = [v for w in diag["windows"] if (v := _safe_float(w.get("cpu_render_ms_p50"))) is not None]
        cr95 = [v for w in diag["windows"] if (v := _safe_float(w.get("cpu_render_ms_p95"))) is not None]
        g50 = [v for w in diag["windows"] if (v := _safe_float(w.get("gpu_ms_p50"))) is not None]
        g95 = [v for w in diag["windows"] if (v := _safe_float(w.get("gpu_ms_p95"))) is not None]
        cpu_main_p50 = _percentile(cm50, 50)
        cpu_main_p95 = _percentile(cm95, 95)
        cpu_render_p50 = _percentile(cr50, 50)
        cpu_render_p95 = _percentile(cr95, 95)
        gpu_p50 = _percentile(g50, 50)
        gpu_p95 = _percentile(g95, 95)

    stalls_with_encode = sum(1 for s in stalls_list if s.get("encode_in_flight") is True)
    stalls_without_encode = sum(1 for s in stalls_list if s.get("encode_in_flight") is False)

    return {
        "run_id": run_id,
        "duration_s": round(duration_s, 3),
        "stall_source": stall_source,
        "first_thermal_severe_s": round(first_thermal_severe_s, 3) if first_thermal_severe_s is not None else None,
        "stalls_count": stalls_count,
        "stalls_per_min": stalls_per_min,
        "sampler_stalls_per_min": sampler_stalls_per_min,
        "tracking_loss_count": tracking_loss_count,
        "tracking_loss_reasons": dict(reasons_counter),
        "camera_gaps_50ms_per_min": camera_gaps_per_min,
        "cpu_main_ms_p50": round(cpu_main_p50, 3) if cpu_main_p50 is not None else None,
        "cpu_main_ms_p95": round(cpu_main_p95, 3) if cpu_main_p95 is not None else None,
        "cpu_render_ms_p50": round(cpu_render_p50, 3) if cpu_render_p50 is not None else None,
        "cpu_render_ms_p95": round(cpu_render_p95, 3) if cpu_render_p95 is not None else None,
        "gpu_ms_p50": round(gpu_p50, 3) if gpu_p50 is not None else None,
        "gpu_ms_p95": round(gpu_p95, 3) if gpu_p95 is not None else None,
        "stalls_with_encode_in_flight": stalls_with_encode,
        "stalls_without_encode_in_flight": stalls_without_encode,
        "stalls": stalls_list,
        "bench_config": diag["bench_config"] if diag is not None else None,
        "adb_ok_ratio": sampler["adb_ok_ratio"] if sampler is not None else None,
        "skin_max_c": sampler["skin_max_c"] if sampler is not None else None,
    }


def _diag_rate(run: dict[str, Any] | None) -> float | None:
    if run is None:
        return None
    if run.get("stall_source") == "sampler_sf":
        return None
    return run.get("stalls_per_min")


def evaluate_decisions(runs: dict[str, dict[str, Any]]) -> dict[str, Any]:
    """Evaluasi aturan keputusan terkunci dari rencana 2026-12-10-uji-ketahanan-capture.md.

    Regresi (R1 vs R2) dan pemicu panas (R6 vs R2) wajib memakai sumber ukur yang sama,
    yaitu sampler laptop (SurfaceFlinger) `sampler_stalls_per_min`, karena APK-FASE1 tidak
    memiliki diagnostik in-app. Aturan saklar (R3/R4/R5 vs R2) memakai diagnostik in-app
    (kedua sisi APK-HEAD) sekaligus melaporkan angka sampler secara berdampingan.
    """
    r1 = runs.get("R1")
    r2 = runs.get("R2")
    r6 = runs.get("R6")

    r1_sampler = r1.get("sampler_stalls_per_min") if r1 is not None else None
    r2_sampler = r2.get("sampler_stalls_per_min") if r2 is not None else None
    r6_sampler = r6.get("sampler_stalls_per_min") if r6 is not None else None
    r2_diag = _diag_rate(r2)
    r6_diag = _diag_rate(r6)

    # Regresi terbukti: R1 <= 1/3 macet/menit R2 (sama-sama dari sampler) dan tracking putus R1 <= R2.
    regression_proven = False
    if r1 is not None and r2 is not None:
        r1_loss = r1.get("tracking_loss_count")
        r2_loss = r2.get("tracking_loss_count")
        if (
            r1_sampler is not None
            and r2_sampler is not None
            and r2_sampler > 0
            and r1_loss is not None
            and r2_loss is not None
        ):
            regression_proven = (r1_sampler <= (r2_sampler / 3.0)) and (r1_loss <= r2_loss)

    # Tersangka utama: saklar (R3, R4, R5) menurunkan macet/menit >= 50% dibanding R2
    # (aturan utama memakai diagnostik in-app karena keduanya HEAD; angka sampler ikut dilaporkan).
    primary_suspects: list[str] = []
    primary_suspects_sampler: list[str] = []
    switch_comparison: dict[str, dict[str, Any]] = {}
    for key in ("R3", "R4", "R5"):
        run = runs.get(key)
        if run is None:
            continue
        run_diag = _diag_rate(run)
        run_sampler = run.get("sampler_stalls_per_min")
        diag_reduces = bool(
            r2_diag is not None and r2_diag > 0 and run_diag is not None and run_diag <= 0.5 * r2_diag
        )
        sampler_reduces = bool(
            r2_sampler is not None
            and r2_sampler > 0
            and run_sampler is not None
            and run_sampler <= 0.5 * r2_sampler
        )
        if diag_reduces:
            primary_suspects.append(key)
        if sampler_reduces:
            primary_suspects_sampler.append(key)
        switch_comparison[key] = {
            "diag_stalls_per_min": run_diag,
            "r2_diag_stalls_per_min": r2_diag,
            "diag_reduces_50pct": diag_reduces,
            "sampler_stalls_per_min": run_sampler,
            "r2_sampler_stalls_per_min": r2_sampler,
            "sampler_reduces_50pct": sampler_reduces,
        }

    # Panas sebagai pemicu: R6 >= 2x macet/menit dibanding R2 (sama-sama dari sampler; atau R2 = 0 dan R6 > 0).
    heat_trigger_proven = False
    if r6_sampler is not None and r2_sampler is not None:
        heat_trigger_proven = (
            (r2_sampler > 0 and r6_sampler >= 2.0 * r2_sampler)
            or (r2_sampler == 0 and r6_sampler > 0)
        )

    verdicts = []
    if regression_proven:
        verdicts.append("regression_proven")
    if primary_suspects:
        verdicts.append("primary_suspect:" + ",".join(primary_suspects))
    if heat_trigger_proven:
        verdicts.append("heat_trigger_proven")

    return {
        "regression_proven": regression_proven,
        "regression_metric": "sampler_stalls_per_min",
        "regression_r1_sampler_rate": r1_sampler,
        "regression_r2_sampler_rate": r2_sampler,
        "primary_suspects": primary_suspects,
        "primary_suspects_metric": "diagnostics_stalls_per_min",
        "primary_suspects_sampler": primary_suspects_sampler,
        "switch_comparison": switch_comparison,
        "heat_trigger_proven": heat_trigger_proven,
        "heat_trigger_metric": "sampler_stalls_per_min",
        "heat_r2_sampler_rate": r2_sampler,
        "heat_r6_sampler_rate": r6_sampler,
        "heat_r2_diag_rate": r2_diag,
        "heat_r6_diag_rate": r6_diag,
        "verdict": verdicts if verdicts else ["inconclusive"],
    }


def _discover_run_files(runs_dir: Path, run_id: str) -> tuple[Path | None, Path | None, Path | None]:
    tag = run_id.lower()
    diag = runs_dir / f"{tag}-diag.jsonl"
    sampler = runs_dir / f"{tag}-sampler.csv"
    session = runs_dir / f"{tag}-session.json"
    return (
        diag if diag.is_file() else None,
        sampler if sampler.is_file() else None,
        session if session.is_file() else None,
    )


def main() -> None:
    ap = argparse.ArgumentParser(description="Analisis uji ketahanan Eutopos Capture (R1..R6).")
    ap.add_argument("--runs-dir", type=Path, required=True, help="Folder berisi berkas r1..r6 (-diag.jsonl, -sampler.csv, -session.json).")
    ap.add_argument("--out-json", type=Path, default=None, help="Jalur keluaran JSON ringkasan.")
    ap.add_argument("--out-csv", type=Path, default=None, help="Jalur keluaran CSV tabel per run.")
    args = ap.parse_args()

    runs: dict[str, dict[str, Any]] = {}
    for run_id in ("R1", "R2", "R3", "R4", "R5", "R6"):
        diag, sampler, session = _discover_run_files(args.runs_dir, run_id)
        if diag is None and sampler is None:
            continue
        runs[run_id] = analyze_run(run_id, diag_path=diag, sampler_path=sampler, session_path=session)

    decisions = evaluate_decisions(runs)
    report = {"runs": runs, "decisions": decisions}

    if args.out_json is not None:
        args.out_json.parent.mkdir(parents=True, exist_ok=True)
        args.out_json.write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")

    if args.out_csv is not None:
        args.out_csv.parent.mkdir(parents=True, exist_ok=True)
        fields = [
            "run_id",
            "duration_s",
            "stall_source",
            "first_thermal_severe_s",
            "stalls_count",
            "stalls_per_min",
            "sampler_stalls_per_min",
            "tracking_loss_count",
            "camera_gaps_50ms_per_min",
            "cpu_main_ms_p50",
            "cpu_main_ms_p95",
            "cpu_render_ms_p50",
            "cpu_render_ms_p95",
            "gpu_ms_p50",
            "gpu_ms_p95",
            "stalls_with_encode_in_flight",
            "stalls_without_encode_in_flight",
            "adb_ok_ratio",
            "skin_max_c",
        ]
        with args.out_csv.open("w", newline="", encoding="utf-8") as fh:
            w = csv.DictWriter(fh, fieldnames=fields)
            w.writeheader()
            for run_id in ("R1", "R2", "R3", "R4", "R5", "R6"):
                if run_id in runs:
                    w.writerow({k: runs[run_id].get(k) for k in fields})

    print(json.dumps(report, indent=2))


if __name__ == "__main__":
    main()
