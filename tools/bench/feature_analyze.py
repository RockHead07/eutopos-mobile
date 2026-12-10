"""Analisis offline fitur ARCore dengan aturan H1 dan H2 yang terkunci."""

from __future__ import annotations

import argparse
from bisect import bisect_left
import json
from pathlib import Path
import statistics

from analyze import _percentile, _safe_float, _safe_int


def read_rows(path: Path):
    with path.open(encoding="utf-8-sig") as stream:
        for line in stream:
            try:
                row = json.loads(line)
            except json.JSONDecodeError:
                # Log yang dihentikan mendadak bisa mempunyai ekor parsial.
                continue
            if isinstance(row, dict):
                yield row


def frame_span(run: Path) -> float:
    path = run / "frames.jsonl"
    if not path.is_file():
        return 0.0
    times = [t for row in read_rows(path) if (t := _safe_int(row.get("t_ns"))) is not None and t > 0]
    return (max(times) - min(times)) / 1e9 if times else 0.0


def analyze_run(run: Path, label: str | None) -> tuple[dict, list[float]]:
    times = []
    history = []
    points = []
    ratios = []
    corrections = []
    empty_windows = 0
    elapsed = epoch_max = 0.0
    last_event_at = None
    for row in read_rows(run / "diag.jsonl"):
        event = row.get("event")
        t = _safe_float(row.get("t_s"))
        if event in ("features", "correction", "feature_reset") and t is not None:
            if last_event_at is not None and t < last_event_at:
                # t_s kembali ke nol ketika layar kamera dibuka lagi.
                elapsed += epoch_max
                epoch_max = 0.0
                times.clear()
                history.clear()
            last_event_at = t
        if t is not None:
            epoch_max = max(epoch_max, t)
        if event == "feature_reset":
            times.clear()
            history.clear()
        elif event == "features" and t is not None:
            count = _safe_float(row.get("points_p50"))
            ratio = _safe_float(row.get("below_floor_ratio"))
            frames = _safe_int(row.get("frames")) or 0
            if count is not None and ratio is not None and frames > 0:
                points.append(count)
                ratios.append(ratio)
                sample = (count, ratio)
            else:
                empty_windows += 1
                sample = None
            times.append(t)
            history.append(sample)
        elif event == "correction":
            end = bisect_left(times, t) if t is not None else 0
            previous = [sample for sample in history[max(0, end - 5):end] if sample is not None]
            corrections.append({
                "t_s": round(elapsed + t, 3) if t is not None else None,
                "prior_windows": len(previous),
                "points_p50_mean_before": statistics.fmean(p for p, _ in previous) if len(previous) == 5 else None,
                "below_floor_ratio_mean_before": statistics.fmean(r for _, r in previous) if len(previous) == 5 else None,
            })

    points_median = statistics.median(points) if points else None
    below_median = statistics.median(ratios) if ratios else None
    for correction in corrections:
        previous_points = correction["points_p50_mean_before"]
        previous_below = correction["below_floor_ratio_mean_before"]
        correction["h1_match"] = previous_points is not None and previous_points < points_median
        correction["h2_match"] = previous_below is not None and previous_below >= 2 * below_median
    return {
        "run": run.name,
        "label": label,
        "duration_s": round(max(elapsed + epoch_max, frame_span(run)), 3),
        "feature_windows": len(points),
        "empty_feature_windows": empty_windows,
        "correction_count": len(corrections),
        "points_p50_median": points_median,
        "below_floor_ratio_median": below_median,
        "corrections": corrections,
    }, points


def verdict(corrections: list[dict], key: str, comparable: int) -> dict:
    total = len(corrections)
    supporting = sum(item[key] for item in corrections)
    if total < 4 or comparable == 0:
        status = "TIDAK-MEYAKINKAN"
    elif 10 * supporting >= 7 * total:
        status = "DIDUKUNG"
    else:
        status = "TIDAK-DIDUKUNG"
    return {
        "status": status,
        "supporting": supporting,
        "total": total,
        "percent": round(100 * supporting / total, 2) if total else None,
    }


def analyze_runs(inputs: list[tuple[Path, str | None]]) -> dict:
    runs = []
    textured_points = []
    for folder, label in inputs:
        run, points = analyze_run(folder, label)
        runs.append(run)
        if label == "textured":
            textured_points.extend(points)
    corrections = [item for run in runs for item in run["corrections"]]
    comparable = sum(item["prior_windows"] == 5 for item in corrections)
    return {
        "runs": runs,
        "correction_count": len(corrections),
        "comparable_corrections": comparable,
        "h1": verdict(corrections, "h1_match", comparable),
        "h2": verdict(corrections, "h2_match", comparable),
        "suggested_min_points": _percentile(textured_points, 10),
    }


def print_report(result: dict) -> None:
    for run in result["runs"]:
        print(f"{run['run']} ({run['label'] or 'tanpa label'}): "
              f"{run['duration_s']} s, {run['correction_count']} koreksi")
        if run["feature_windows"] == 0:
            print("  tidak ada data fitur")
        else:
            print(f"  median points_p50={run['points_p50_median']}, "
                  f"median below_floor_ratio={run['below_floor_ratio_median']:.4f}, "
                  f"{run['feature_windows']} jendela berisi sampel, {run['empty_feature_windows']} kosong")
        for item in run["corrections"]:
            if item["prior_windows"] != 5:
                print(f"  t={item['t_s']} s: hanya {item['prior_windows']}/5 jendela dengan sampel")
                continue
            print(f"  t={item['t_s']} s: points_p50={item['points_p50_mean_before']:.2f}, "
                  f"below_floor_ratio={item['below_floor_ratio_mean_before']:.4f}; "
                  f"H1={'ya' if item['h1_match'] else 'tidak'}, H2={'ya' if item['h2_match'] else 'tidak'}")
    for key in ("h1", "h2"):
        verdict_result = result[key]
        print(f"{key.upper()} {verdict_result['status']} "
              f"({verdict_result['supporting']}/{verdict_result['total']} koreksi)")
    p10 = result["suggested_min_points"]
    print(f"Usulan ambang (P10 bertekstur): {p10 if p10 is not None else 'tidak tersedia'}")


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("runs", type=Path, nargs="+", help="Folder dengan diag.jsonl dan opsional frames.jsonl.")
    parser.add_argument("--label", action="append", choices=("textured", "plain"),
                        help="Ulangi sesuai urutan folder untuk memberi label tiap run.")
    parser.add_argument("--json", action="store_true", help="Keluarkan JSON ke stdout.")
    args = parser.parse_args()
    if args.label is not None and len(args.label) != len(args.runs):
        parser.error("isi satu --label untuk tiap folder, atau hilangkan semua label")
    try:
        result = analyze_runs(list(zip(args.runs, args.label or [None] * len(args.runs))))
    except OSError as error:
        parser.error(str(error))
    if args.json:
        print(json.dumps(result, indent=2, allow_nan=False))
    else:
        print_report(result)


if __name__ == "__main__":
    main()
