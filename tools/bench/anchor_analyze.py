"""Analisis spike anchor ARCore Eutopos Capture (metrik terkunci M1, M2, M3 dan putusan)."""

from __future__ import annotations

import argparse
import csv
import json
import math
import statistics
from pathlib import Path
from typing import Any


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


def _read_jsonl(path: Path) -> list[dict[str, Any]]:
    rows: list[dict[str, Any]] = []
    for raw in path.read_text(encoding="utf-8-sig").splitlines():
        raw = raw.strip()
        if not raw:
            continue
        try:
            obj = json.loads(raw)
        except json.JSONDecodeError:
            # Abaikan baris akhir terpotong bila proses terhenti mendadak.
            continue
        if isinstance(obj, dict):
            rows.append(obj)
    return rows


def _read_session_losses(session_path: Path | None) -> int | None:
    if session_path is None or not session_path.is_file():
        return None
    data = json.loads(session_path.read_text(encoding="utf-8-sig"))
    return _safe_int(data.get("tracking_losses"))


def _read_sampler(sampler_path: Path | None) -> dict[str, Any] | None:
    if sampler_path is None or not sampler_path.is_file():
        return None
    max_t_s = 0.0
    sf_stalls = 0
    first_thermal3_s: float | None = None
    skin_temps: list[float] = []
    with sampler_path.open("r", encoding="utf-8-sig", newline="") as fh:
        for row in csv.DictReader(fh):
            ts = _safe_float(row.get("t_s"))
            if ts is not None and ts > max_t_s:
                max_t_s = ts
            st = _safe_int(row.get("sf_stall_100ms"))
            if st is not None and st > 0:
                sf_stalls += st
            therm = _safe_int(row.get("thermal_status"))
            if therm is not None and therm >= 3 and ts is not None:
                if first_thermal3_s is None or ts < first_thermal3_s:
                    first_thermal3_s = ts
            skin = _safe_float(row.get("temp_skin_c"))
            if skin is not None:
                skin_temps.append(skin)
    duration_min = max_t_s / 60.0 if max_t_s > 0 else 0.0
    return {
        "duration_s": round(max_t_s, 3),
        "sf_stalls": sf_stalls,
        "sf_stalls_per_min": round(sf_stalls / duration_min, 4) if duration_min > 0 else 0.0,
        "first_thermal_3_s": first_thermal3_s,
        "skin_max_c": max(skin_temps) if skin_temps else None,
    }


def _parse_diag(diag_path: Path, session_path: Path | None = None) -> dict[str, Any]:
    rows = _read_jsonl(diag_path)
    stalls: list[dict[str, Any]] = []
    losses_events: list[dict[str, Any]] = []
    corrections: list[dict[str, Any]] = []
    anchors_samples: list[dict[str, Any]] = []
    anchor_updates: list[dict[str, Any]] = []
    anchor_caps = 0
    anchor_fails = 0
    all_ts: list[float] = []
    max_window_losses = 0
    first_thermal3_s: float | None = None
    t_offset = 0.0
    last_raw_ts: float | None = None

    for item in rows:
        event = item.get("event")
        raw_ts = _safe_float(item.get("t_s"))
        ts: float | None = None
        if raw_ts is not None:
            # Deteksi reset garis waktu (mis. masuk tahap Test atau buka ulang sesi).
            if last_raw_ts is not None and (last_raw_ts - raw_ts) > 5.0:
                t_offset += last_raw_ts
            last_raw_ts = raw_ts
            ts = t_offset + raw_ts
            all_ts.append(ts)
        therm = _safe_int(item.get("thermal"))
        if therm is not None and therm >= 3 and ts is not None:
            if first_thermal3_s is None or ts < first_thermal3_s:
                first_thermal3_s = ts

        if event == "stall":
            frame_ms = _safe_float(item.get("frame_ms"))
            if frame_ms is None or frame_ms > 100.0:
                stalls.append(item)
        elif event == "tracking_lost":
            losses_events.append(item)
        elif event == "correction":
            jump_m = _safe_float(item.get("jump_m"))
            if ts is not None and jump_m is not None:
                corrections.append(
                    {
                        "t_s": ts,
                        "jump_m": jump_m,
                        "yaw_deg": _safe_float(item.get("yaw_deg")) or 0.0,
                        "photos": _safe_int(item.get("photos")) or 0,
                        "segment": _safe_int(item.get("segment")) or 0,
                        "thermal": therm if therm is not None else -1,
                    }
                )
        elif event == "anchors":
            disp_max_m = _safe_float(item.get("disp_max_m"))
            if ts is not None and disp_max_m is not None:
                anchors_samples.append(
                    {
                        "t_s": ts,
                        "count": _safe_int(item.get("count")) or 0,
                        "tracking": _safe_int(item.get("tracking")) or 0,
                        "disp_median_m": _safe_float(item.get("disp_median_m")) or 0.0,
                        "disp_max_m": disp_max_m,
                        "disp_max_deg": _safe_float(item.get("disp_max_deg")) or 0.0,
                    }
                )
        elif event == "anchor_update":
            anchor_updates.append(item)
        elif event == "anchor_cap":
            anchor_caps += 1
        elif event == "anchor_fail":
            anchor_fails += 1
        elif "frame_ms_p50" in item:
            w_losses = _safe_int(item.get("losses"))
            if w_losses is not None and w_losses > max_window_losses:
                max_window_losses = w_losses

    duration_s = max(all_ts) if all_ts else 0.0
    duration_min = duration_s / 60.0 if duration_s > 0 else 0.0
    session_losses = _read_session_losses(session_path)
    tracking_losses = (
        session_losses
        if session_losses is not None
        else max(len(losses_events), max_window_losses)
    )

    return {
        "duration_s": round(duration_s, 3),
        "stalls_gt_100ms": len(stalls),
        "stalls_per_min": round(len(stalls) / duration_min, 4) if duration_min > 0 else 0.0,
        "tracking_losses": tracking_losses,
        "first_thermal_3_s": first_thermal3_s,
        "corrections": corrections,
        "anchors_samples": anchors_samples,
        "anchor_update_events": len(anchor_updates),
        "anchor_caps": anchor_caps,
        "anchor_fails": anchor_fails,
    }


def _evaluate_m1(corrections: list[dict[str, Any]], anchors_samples: list[dict[str, Any]]) -> dict[str, Any]:
    details: list[dict[str, Any]] = []
    followed = 0
    for corr in corrections:
        t_c = corr["t_s"]
        jump_m = corr["jump_m"]
        window_vals = [
            s["disp_max_m"]
            for s in anchors_samples
            if (t_c - 1.0) <= s["t_s"] <= (t_c + 3.0)
        ]
        delta = (max(window_vals) - min(window_vals)) if len(window_vals) >= 2 else 0.0
        threshold = 0.3 * jump_m
        ok = jump_m > 0.0 and delta >= threshold
        if ok:
            followed += 1
        details.append(
            {
                "t_s": t_c,
                "jump_m": round(jump_m, 4),
                "yaw_deg": round(corr["yaw_deg"], 3),
                "disp_max_delta_m": round(delta, 4),
                "threshold_m": round(threshold, 4),
                "samples_in_window": len(window_vals),
                "followed": ok,
            }
        )

    total = len(corrections)
    has_corrections = total >= 1
    passed = has_corrections and (followed * 2 >= total)
    return {
        "total_corrections": total,
        "followed": followed,
        "has_corrections": has_corrections,
        "passed": passed,
        "events": details,
    }


def _horiz_dist(a: list[float], b: list[float]) -> float:
    # Sistem koordinat Unity: sumbu Y ke atas, bidang horizontal adalah X-Z.
    return math.hypot(float(a[0]) - float(b[0]), float(a[2]) - float(b[2]))


def _evaluate_m2(raw_path: Path, anchored_path: Path) -> dict[str, Any]:
    if not raw_path.is_file():
        raise FileNotFoundError(f"Berkas pose mentah tidak ditemukan: {raw_path}")
    if not anchored_path.is_file():
        raise FileNotFoundError(f"Berkas pose teranchor tidak ditemukan: {anchored_path}")
    raw_rows = _read_jsonl(raw_path)
    anc_rows = _read_jsonl(anchored_path)
    anc_by_file = {r.get("file"): r for r in anc_rows if isinstance(r.get("file"), str)}

    raw_positions: list[list[float]] = []
    anc_positions: list[list[float]] = []
    anchored_count = 0

    for row in raw_rows:
        pos = row.get("position")
        if not isinstance(pos, list) or len(pos) != 3:
            continue
        raw_p = [float(pos[0]), float(pos[1]), float(pos[2])]
        raw_positions.append(raw_p)
        fname = row.get("file")
        anc_row = anc_by_file.get(fname) if isinstance(fname, str) else None
        if anc_row is not None and isinstance(anc_row.get("position"), list) and len(anc_row["position"]) == 3:
            ap = anc_row["position"]
            anc_positions.append([float(ap[0]), float(ap[1]), float(ap[2])])
            if anc_row.get("anchor_id") is not None:
                anchored_count += 1
        else:
            anc_positions.append(raw_p)

    n = len(raw_positions)
    if n < 3:
        return {
            "photo_count": n,
            "anchored_photo_count": anchored_count,
            "turnaround_index": None,
            "outbound_count": 0,
            "return_count": 0,
            "median_raw_m": None,
            "median_anchored_m": None,
            "ratio": None,
            "status": "inconclusive",
            "reason": "Jumlah foto tidak cukup untuk membagi kaki pergi dan pulang.",
        }

    origin = raw_positions[0]
    turn_idx = max(range(n), key=lambda i: _horiz_dist(origin, raw_positions[i]))
    if turn_idx <= 0 or turn_idx >= n - 1:
        return {
            "photo_count": n,
            "anchored_photo_count": anchored_count,
            "turnaround_index": turn_idx,
            "outbound_count": turn_idx + 1,
            "return_count": max(0, n - turn_idx - 1),
            "median_raw_m": None,
            "median_anchored_m": None,
            "ratio": None,
            "status": "inconclusive",
            "reason": "Tidak ditemukan kaki pulang setelah titik terjauh.",
        }

    out_raw = raw_positions[: turn_idx + 1]
    ret_raw = raw_positions[turn_idx + 1 :]
    out_anc = anc_positions[: turn_idx + 1]
    ret_anc = anc_positions[turn_idx + 1 :]

    raw_dists = [min(_horiz_dist(r, o) for o in out_raw) for r in ret_raw]
    anc_dists = [min(_horiz_dist(r, o) for o in out_anc) for r in ret_anc]

    med_raw = float(statistics.median(raw_dists))
    med_anc = float(statistics.median(anc_dists))
    ratio = (med_anc / med_raw) if med_raw > 0.0 else None

    if med_raw < 0.3:
        status = "inconclusive"
        reason = "Median jarak mentah < 0,3 m (tidak ada drift yang cukup untuk diperbaiki)."
    elif med_anc <= 0.5 * med_raw + 1e-9:
        status = "pass"
        reason = "Median teranchor <= 50% median mentah."
    else:
        status = "fail"
        reason = "Median teranchor > 50% median mentah."

    return {
        "photo_count": n,
        "anchored_photo_count": anchored_count,
        "turnaround_index": turn_idx,
        "turnaround_dist_m": round(_horiz_dist(origin, raw_positions[turn_idx]), 4),
        "outbound_count": len(out_raw),
        "return_count": len(ret_raw),
        "median_raw_m": round(med_raw, 4),
        "median_anchored_m": round(med_anc, 4),
        "ratio": round(ratio, 4) if ratio is not None else None,
        "status": status,
        "reason": reason,
    }


def _evaluate_m3(
    spike_diag: dict[str, Any],
    a0_diag: dict[str, Any] | None,
    spike_sampler: dict[str, Any] | None = None,
    a0_sampler: dict[str, Any] | None = None,
) -> dict[str, Any]:
    spike_summary = {
        "duration_s": spike_diag["duration_s"],
        "stalls_gt_100ms": spike_diag["stalls_gt_100ms"],
        "stalls_per_min": spike_diag["stalls_per_min"],
        "tracking_losses": spike_diag["tracking_losses"],
        "first_thermal_3_s": spike_diag["first_thermal_3_s"],
        "sampler": spike_sampler,
    }
    if a0_diag is None:
        return {
            "spike": spike_summary,
            "a0": None,
            "stalls_ok": None,
            "losses_ok": None,
            "passed": None,
            "status": "no_baseline",
        }

    a0_summary = {
        "duration_s": a0_diag["duration_s"],
        "stalls_gt_100ms": a0_diag["stalls_gt_100ms"],
        "stalls_per_min": a0_diag["stalls_per_min"],
        "tracking_losses": a0_diag["tracking_losses"],
        "first_thermal_3_s": a0_diag["first_thermal_3_s"],
        "sampler": a0_sampler,
    }
    stalls_ok = spike_diag["stalls_per_min"] <= (1.5 * a0_diag["stalls_per_min"] + 1e-9)
    losses_ok = spike_diag["tracking_losses"] <= a0_diag["tracking_losses"]
    passed = stalls_ok and losses_ok
    return {
        "spike": spike_summary,
        "a0": a0_summary,
        "stalls_limit_per_min": round(1.5 * a0_diag["stalls_per_min"], 4),
        "stalls_ok": stalls_ok,
        "losses_ok": losses_ok,
        "passed": passed,
        "status": "pass" if passed else "fail",
    }


def analyze_spike(
    *,
    session_dir: Path,
    diag_path: Path,
    sampler_path: Path | None = None,
    a0_diag_path: Path | None = None,
    a0_session_path: Path | None = None,
    a0_sampler_path: Path | None = None,
) -> dict[str, Any]:
    session_json = session_dir / "session.json"
    spike_diag = _parse_diag(diag_path, session_json if session_json.is_file() else None)
    a0_diag = _parse_diag(a0_diag_path, a0_session_path) if a0_diag_path is not None else None
    spike_sampler = _read_sampler(sampler_path)
    a0_sampler = _read_sampler(a0_sampler_path)

    m1 = _evaluate_m1(spike_diag["corrections"], spike_diag["anchors_samples"])
    m2 = _evaluate_m2(session_dir / "peta" / "frames.jsonl", session_dir / "frames-anchored.jsonl")
    m3 = _evaluate_m3(spike_diag, a0_diag, spike_sampler, a0_sampler)

    if (not m1["has_corrections"]) or (m2["status"] == "inconclusive"):
        verdict = "TIDAK-MEYAKINKAN"
    elif m1["passed"] is True and m2["status"] == "pass" and m3["passed"] is None:
        verdict = "TIDAK-MEYAKINKAN"
    elif m1["passed"] is True and m2["status"] == "pass" and m3["passed"] is True:
        verdict = "GO"
    else:
        verdict = "NO-GO"

    return {
        "session_dir": str(session_dir),
        "diag_path": str(diag_path),
        "m1": m1,
        "m2": m2,
        "m3": m3,
        "anchor_events": {
            "anchor_update_events": spike_diag["anchor_update_events"],
            "anchor_caps": spike_diag["anchor_caps"],
            "anchor_fails": spike_diag["anchor_fails"],
        },
        "verdict": verdict,
    }


def format_summary(result: dict[str, Any]) -> str:
    m1 = result["m1"]
    m2 = result["m2"]
    m3 = result["m3"]
    ae = result["anchor_events"]

    lines = [
        f"Putusan: {result['verdict']}",
        f"M1 (anchor ikut koreksi): {'LULUS' if m1['passed'] else 'GAGAL'} "
        f"({m1['followed']}/{m1['total_corrections']} kejadian memenuhi delta disp_max_m >= 0,3 x jump_m)",
        f"M2 (pergi-pulang lebih rapat): {m2['status'].upper()} "
        f"(median mentah={m2['median_raw_m']} m, teranchor={m2['median_anchored_m']} m, "
        f"foto={m2['photo_count']}, beranchor={m2['anchored_photo_count']})",
    ]
    sp = m3["spike"]
    if m3["a0"] is not None:
        a0 = m3["a0"]
        lines.append(
            f"M3 (biaya vs A0): {'LULUS' if m3['passed'] else 'GAGAL'} "
            f"(macet/menit spike={sp['stalls_per_min']} vs A0={a0['stalls_per_min']} [batas {m3['stalls_limit_per_min']}], "
            f"losses spike={sp['tracking_losses']} vs A0={a0['tracking_losses']}, "
            f"thermal>=3 pertama spike={sp['first_thermal_3_s']} s vs A0={a0['first_thermal_3_s']} s)"
        )
    else:
        lines.append(
            f"M3 (biaya, tanpa A0): macet/menit={sp['stalls_per_min']}, "
            f"losses={sp['tracking_losses']}, thermal>=3 pertama={sp['first_thermal_3_s']} s"
        )
    lines.append(
        f"Kejadian anchor: anchor_update={ae['anchor_update_events']}, "
        f"anchor_cap={ae['anchor_caps']}, anchor_fail={ae['anchor_fails']}"
    )
    return "\n".join(lines)


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description="Analisis spike anchor ARCore (M1, M2, M3).")
    parser.add_argument("--session", required=True, type=Path, help="Folder sesi spike (berisi peta/frames.jsonl dan frames-anchored.jsonl).")
    parser.add_argument("--diag", required=True, type=Path, help="Berkas diagnostik .jsonl milik run spike.")
    parser.add_argument("--sampler", type=Path, default=None, help="Opsional: berkas sampler.csv milik run spike.")
    parser.add_argument("--a0-diag", type=Path, default=None, help="Berkas diagnostik .jsonl milik run baseline A0 (APK-HEAD).")
    parser.add_argument("--a0-session", type=Path, default=None, help="Opsional: berkas session.json milik run A0.")
    parser.add_argument("--a0-sampler", type=Path, default=None, help="Opsional: berkas sampler.csv milik run A0.")
    parser.add_argument("--out-json", type=Path, default=None, help="Opsional: tulis hasil lengkap JSON ke jalur ini.")
    args = parser.parse_args(argv)

    result = analyze_spike(
        session_dir=args.session,
        diag_path=args.diag,
        sampler_path=args.sampler,
        a0_diag_path=args.a0_diag,
        a0_session_path=args.a0_session,
        a0_sampler_path=args.a0_sampler,
    )
    print(format_summary(result))
    if args.out_json is not None:
        args.out_json.parent.mkdir(parents=True, exist_ok=True)
        args.out_json.write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
