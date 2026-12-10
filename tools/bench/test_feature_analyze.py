"""Tes monitor fitur dengan log sintetis."""

import json
import subprocess
import sys
from pathlib import Path

import pytest

from feature_analyze import analyze_runs


def feature(t, points, below, frames=10):
    return dict(event="features", t_s=t, frames=frames, points_p50=points, below_floor_ratio=below)


def correction(t):
    return dict(event="correction", t_s=t, jump_m=1.0)


def write_run(tmp_path, name, rows):
    run = tmp_path / name
    run.mkdir()
    (run / "diag.jsonl").write_text("".join(json.dumps(row) + "\n" for row in rows), encoding="utf-8")
    return run


def test_hypotheses_use_pooled_corrections_and_threshold_is_inclusive(tmp_path):
    low = [feature(t, 10, 0.2) for t in range(16, 21)]
    normal = [feature(t, 30, 0.1) for t in range(1, 16)]
    textured = write_run(tmp_path, "textured", normal + low + [correction(21 + i) for i in range(7)])
    plain = write_run(tmp_path, "plain", normal + [correction(16 + i) for i in range(3)])

    result = analyze_runs([(textured, "textured"), (plain, "plain")])
    assert result["h1"]["status"] == "DIDUKUNG"
    assert result["h2"]["status"] == "DIDUKUNG"
    assert result["h1"]["supporting"] == result["h2"]["supporting"] == 7
    assert result["correction_count"] == 10
    assert result["suggested_min_points"] == 10
    assert result["runs"][0]["points_p50_median"] == 30
    assert result["runs"][0]["below_floor_ratio_median"] == pytest.approx(0.1)
    first = result["runs"][0]["corrections"][0]
    assert first["prior_windows"] == 5
    assert first["points_p50_mean_before"] == 10
    assert first["below_floor_ratio_mean_before"] == pytest.approx(0.2)


def test_four_corrections_are_required_and_seventy_percent_uses_all_corrections(tmp_path):
    normal = [feature(t, 30, 0.1) for t in range(1, 16)]
    low = [feature(t, 10, 0.4) for t in range(16, 21)]
    too_few = write_run(tmp_path, "too-few", normal + low + [correction(21 + i) for i in range(3)])
    one_without_history = write_run(tmp_path, "empty-history", [correction(0.25)])
    three_without_history = write_run(tmp_path, "more-empty-history", [correction(i) for i in range(3)])

    result = analyze_runs([(too_few, None)])
    assert result["h1"]["status"] == result["h2"]["status"] == "TIDAK-MEYAKINKAN"
    result = analyze_runs([(too_few, None), (one_without_history, None)])
    assert result["h1"]["status"] == result["h2"]["status"] == "DIDUKUNG"
    assert result["comparable_corrections"] == 3
    result = analyze_runs([(too_few, None), (three_without_history, None)])
    assert result["h1"]["status"] == result["h2"]["status"] == "TIDAK-DIDUKUNG"


def test_five_prior_windows_exclude_same_time_future_and_previous_camera_stage(tmp_path):
    rows = [feature(t, 50, 0.01) for t in range(1, 7)]
    rows += [feature(1, 10, 0.25), correction(2), feature(2, 200, 0.01), correction(6.5)]
    run = write_run(tmp_path, "reset", rows)

    result = analyze_runs([(run, None)])["runs"][0]
    assert [event["prior_windows"] for event in result["corrections"]] == [1, 2]
    assert [event["points_p50_mean_before"] for event in result["corrections"]] == [None, None]
    assert result["duration_s"] == pytest.approx(12.5)


@pytest.mark.parametrize("after_pause", range(6))
def test_correction_after_pause_cannot_use_old_feature_windows(tmp_path, after_pause):
    rows = [feature(t, 30, 0.1) for t in range(1, 11)]
    rows += [feature(t, 10, 0.4) for t in range(11, 16)]
    rows += [{"event": "feature_reset", "t_s": 16}]
    rows += [feature(115 + t, 3, 1) for t in range(after_pause)]
    rows += [correction(120.1)]
    run = write_run(tmp_path, "paused", rows)

    item = analyze_runs([(run, None)])["runs"][0]["corrections"][0]
    assert item["prior_windows"] == after_pause
    if after_pause == 5:
        assert item["points_p50_mean_before"] == 3
        assert item["below_floor_ratio_mean_before"] == 1
        assert item["h1_match"] and item["h2_match"]
    else:
        assert item["points_p50_mean_before"] is None
        assert item["below_floor_ratio_mean_before"] is None
        assert not item["h1_match"] and not item["h2_match"]


def test_empty_windows_are_reported_and_cannot_supply_a_complete_history(tmp_path):
    rows = [feature(t, 30, 0.2) for t in range(1, 8)]
    rows += [feature(8, 0, 0, frames=0), correction(9)]
    run = write_run(tmp_path, "empty", rows)
    result = analyze_runs([(run, "textured")])
    assert result["suggested_min_points"] == 30
    assert result["runs"][0]["feature_windows"] == 7
    assert result["runs"][0]["corrections"][0]["prior_windows"] == 4
    assert result["comparable_corrections"] == 0


def test_cli_legacy_run_reports_missing_features_and_accepts_optional_frames(tmp_path):
    run = write_run(tmp_path, "legacy", [correction(2)])
    (run / "frames.jsonl").write_text('{"t_ns":1000000000}\n{"t_ns":6000000000}\n', encoding="utf-8")
    command = [sys.executable, "-B", str(Path(__file__).with_name("feature_analyze.py")), str(run)]
    text = subprocess.run(command, check=True, capture_output=True, text=True, timeout=10)
    assert "tidak ada data fitur" in text.stdout
    structured = subprocess.run(command + ["--json"], check=True, capture_output=True, text=True, timeout=10)
    result = json.loads(structured.stdout)
    assert result["suggested_min_points"] is None
    assert result["runs"][0]["duration_s"] == 5
    assert result["runs"][0]["correction_count"] == 1


def test_cli_distributes_labels_in_folder_order(tmp_path):
    plain = write_run(tmp_path, "plain", [feature(1, 1, 0.2)])
    textured = write_run(tmp_path, "textured", [feature(1, 100, 0.1), feature(2, 200, 0.2)])
    cmd = [sys.executable, "-B", str(Path(__file__).with_name("feature_analyze.py"))]
    completed = subprocess.run(
        cmd + [str(plain), str(textured), "--label", "plain", "--label", "textured", "--json"],
        check=True, capture_output=True, text=True, timeout=10,
    )
    assert json.loads(completed.stdout)["suggested_min_points"] == 110

    bad = subprocess.run(
        cmd + [str(plain), str(textured), "--label", "plain"], capture_output=True, text=True, timeout=10,
    )
    assert bad.returncode == 2
    assert "satu --label untuk tiap folder" in bad.stderr
