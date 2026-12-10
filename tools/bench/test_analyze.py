"""Tes unit untuk tools/bench/analyze.py dengan data sintetis."""

from __future__ import annotations

import json
from pathlib import Path

import pytest

from analyze import analyze_run, evaluate_decisions


def _write_jsonl(path: Path, rows: list[dict]) -> None:
    path.write_text("\n".join(json.dumps(r) for r in rows) + "\n", encoding="utf-8")


def _write_csv(path: Path, header: str, rows: list[str]) -> None:
    path.write_text("\n".join([header, *rows]) + "\n", encoding="utf-8")


def test_stalls_per_minute_three_in_60s(tmp_path: Path) -> None:
    diag = tmp_path / "r2-diag.jsonl"
    rows = [
        {"event": "bench", "hud_lite": False, "points_overlay": True, "frustum_overlay": True, "encode_on_main": False, "camera_max_long_side": 0},
        {"t_s": 1.0, "photos": 1, "segment": 0, "tracking": True, "losses": 0, "frame_ms_p50": 33.3, "frame_ms_p95": 34.0, "frame_ms_max": 35.0, "cpu_main_ms_p50": 12.0, "cpu_main_ms_p95": 15.0, "cpu_main_ms_max": 18.0, "cpu_render_ms_p50": 6.0, "cpu_render_ms_p95": 8.0, "cpu_render_ms_max": 10.0, "gpu_ms_p50": None, "gpu_ms_p95": None, "gpu_ms_max": None, "camera_gap_count_50ms": 0, "camera_gap_max_ms": 33.3, "thermal": 0, "thermal_headroom": 0.4},
        {"event": "stall", "t_s": 20.0, "frame_ms": 150.0, "photos": 10, "encode_in_flight": True, "point_count": 500, "frustum_count": 10, "tracking": True, "thermal": 2},
        {"t_s": 30.0, "photos": 15, "segment": 0, "tracking": True, "losses": 0, "frame_ms_p50": 33.5, "frame_ms_p95": 40.0, "frame_ms_max": 150.0, "cpu_main_ms_p50": 16.0, "cpu_main_ms_p95": 20.0, "cpu_main_ms_max": 25.0, "cpu_render_ms_p50": 7.0, "cpu_render_ms_p95": 9.0, "cpu_render_ms_max": 11.0, "gpu_ms_p50": 9.5, "gpu_ms_p95": 12.0, "gpu_ms_max": 14.0, "camera_gap_count_50ms": 2, "camera_gap_max_ms": 95.0, "thermal": 3, "thermal_headroom": 0.9},
        {"event": "stall", "t_s": 40.0, "frame_ms": 220.0, "photos": 20, "encode_in_flight": False, "point_count": 800, "frustum_count": 20, "tracking": True, "thermal": 3},
        {"event": "tracking_lost", "t_s": 40.2, "reason": "ExcessiveMotion", "photos": 20, "thermal": 3, "last_frame_ms": 220.0},
        {"event": "stall", "t_s": 55.0, "frame_ms": 310.0, "photos": 25, "encode_in_flight": True, "point_count": 900, "frustum_count": 25, "tracking": False, "thermal": 3},
        {"t_s": 60.0, "photos": 28, "segment": 1, "tracking": True, "losses": 1, "frame_ms_p50": 33.5, "frame_ms_p95": 42.0, "frame_ms_max": 310.0, "cpu_main_ms_p50": 14.0, "cpu_main_ms_p95": 18.0, "cpu_main_ms_max": 22.0, "cpu_render_ms_p50": 6.5, "cpu_render_ms_p95": 8.5, "cpu_render_ms_max": 10.5, "gpu_ms_p50": 10.5, "gpu_ms_p95": 13.0, "gpu_ms_max": 15.0, "camera_gap_count_50ms": 1, "camera_gap_max_ms": 120.0, "thermal": 3, "thermal_headroom": 0.95},
    ]
    _write_jsonl(diag, rows)

    res = analyze_run("R2", diag_path=diag)

    assert res["duration_s"] == pytest.approx(60.0)
    assert res["stalls_count"] == 3
    assert res["stalls_per_min"] == pytest.approx(3.0)
    assert res["first_thermal_severe_s"] == pytest.approx(30.0)
    assert res["tracking_loss_count"] == 1
    assert res["tracking_loss_reasons"] == {"ExcessiveMotion": 1}
    assert res["camera_gaps_50ms_per_min"] == pytest.approx(3.0)
    assert res["cpu_main_ms_p50"] == pytest.approx(14.0)
    assert res["gpu_ms_p50"] == pytest.approx(10.0)
    assert res["stalls_with_encode_in_flight"] == 2
    assert res["stalls_without_encode_in_flight"] == 1
    assert [s["encode_in_flight"] for s in res["stalls"]] == [True, False, True]


def test_sampler_only_run_for_fase1(tmp_path: Path) -> None:
    csv_path = tmp_path / "r1-sampler.csv"
    header = "t_s,thermal_status,temp_cpu_c,temp_gpu_c,temp_skin_c,temp_battery_c,temp_npu_c,cpu_cluster_mhz,sf_layer,sf_frames,sf_gap_p50_ms,sf_gap_p95_ms,sf_gap_max_ms,sf_stall_100ms,adb_ok"
    rows = [
        "0.0,0,40.0,40.0,36.0,32.0,40.0,policy0=2000;policy6=2200,SurfaceView,60,33.3,33.6,34.0,0,1",
        "30.0,3,58.0,55.0,47.2,39.0,56.0,policy0=1600;policy6=1200,SurfaceView,55,33.4,50.0,140.0,1,1",
        "45.0,,,,,,,,,,,,,,0",
        "60.0,3,59.0,56.0,47.5,39.5,57.0,policy0=1600;policy6=1200,SurfaceView,58,33.4,34.0,36.0,0,1",
    ]
    _write_csv(csv_path, header, rows)

    res = analyze_run("R1", sampler_path=csv_path)
    assert res["duration_s"] == pytest.approx(60.0)
    assert res["stall_source"] == "sampler_sf"
    assert res["stalls_per_min"] == pytest.approx(1.0)
    assert res["first_thermal_severe_s"] == pytest.approx(30.0)
    assert res["adb_ok_ratio"] == pytest.approx(0.75)


def test_locked_decision_rules() -> None:
    runs = {
        "R1": {"stalls_per_min": 1.0, "sampler_stalls_per_min": 1.0, "tracking_loss_count": 0},
        "R2": {"stalls_per_min": 4.0, "sampler_stalls_per_min": 4.0, "tracking_loss_count": 2},
        "R3": {"stalls_per_min": 1.5, "sampler_stalls_per_min": 1.5, "tracking_loss_count": 0},
        "R4": {"stalls_per_min": 3.5, "sampler_stalls_per_min": 3.5, "tracking_loss_count": 2},
        "R5": {"stalls_per_min": 2.0, "sampler_stalls_per_min": 2.0, "tracking_loss_count": 1},
        "R6": {"stalls_per_min": 9.0, "sampler_stalls_per_min": 9.0, "tracking_loss_count": 3},
    }
    decision = evaluate_decisions(runs)
    assert decision["regression_proven"] is True
    assert decision["primary_suspects"] == ["R3", "R5"]
    assert decision["heat_trigger_proven"] is True


def test_heat_trigger_when_cold_baseline_has_zero_stalls() -> None:
    hot_stalls = {
        "R2": {"stalls_per_min": 0.0, "sampler_stalls_per_min": 0.0, "tracking_loss_count": 0},
        "R6": {"stalls_per_min": 4.0, "sampler_stalls_per_min": 4.0, "tracking_loss_count": 1},
    }
    assert evaluate_decisions(hot_stalls)["heat_trigger_proven"] is True

    both_zero = {
        "R2": {"stalls_per_min": 0.0, "sampler_stalls_per_min": 0.0, "tracking_loss_count": 0},
        "R6": {"stalls_per_min": 0.0, "sampler_stalls_per_min": 0.0, "tracking_loss_count": 0},
    }
    assert evaluate_decisions(both_zero)["heat_trigger_proven"] is False


def test_r1_sampler_only_and_r2_both_sources_compared_on_sampler(tmp_path: Path) -> None:
    header = "t_s,thermal_status,temp_cpu_c,temp_gpu_c,temp_skin_c,temp_battery_c,temp_npu_c,cpu_cluster_mhz,sf_layer,sf_frames,sf_gap_p50_ms,sf_gap_p95_ms,sf_gap_max_ms,sf_stall_100ms,adb_ok"

    def make_sampler(name: str, stalls: int) -> Path:
        p = tmp_path / name
        _write_csv(
            p,
            header,
            [
                "0.0,0,40.0,40.0,36.0,32.0,40.0,policy0=2000;policy6=2200,SurfaceView,60,33.3,33.6,34.0,0,1",
                f"60.0,3,58.0,55.0,47.5,39.0,56.0,policy0=1600;policy6=1200,SurfaceView,55,33.4,50.0,140.0,{stalls},1",
            ],
        )
        return p

    def make_diag(name: str, stalls: int, losses: int = 0) -> Path:
        p = tmp_path / name
        rows = [
            {"event": "bench", "hud_lite": False, "points_overlay": True, "frustum_overlay": True, "encode_on_main": False, "camera_max_long_side": 0},
            {"t_s": 1.0, "photos": 1, "segment": 0, "tracking": True, "losses": 0, "frame_ms_p50": 33.3, "frame_ms_p95": 34.0, "frame_ms_max": 35.0, "thermal": 0},
        ]
        for i in range(stalls):
            rows.append({"event": "stall", "t_s": 5.0 + i, "frame_ms": 180.0, "photos": i + 2, "encode_in_flight": False, "point_count": 0, "frustum_count": 5, "tracking": True, "thermal": 3})
        rows.append({"t_s": 60.0, "photos": 30, "segment": losses, "tracking": True, "losses": losses, "frame_ms_p50": 33.5, "frame_ms_p95": 40.0, "frame_ms_max": 180.0, "thermal": 3})
        _write_jsonl(p, rows)
        return p

    r1_session = tmp_path / "r1-session.json"
    r1_session.write_text(json.dumps({"tracking_losses": 0}), encoding="utf-8")

    # R1: hanya sampler (2 macet/menit).
    # R2: keduanya (diag 9 macet/menit, sampler 3 macet/menit).
    # Bila keliru mencampur sumber (2 <= 9/3), regresi akan salah jadi True.
    # Dengan sumber sama (sampler): 2 > 3/3 = 1 -> regresi harus False.
    # R6: keduanya (diag 20 macet/menit >= 2x9, sampler 4 macet/menit < 2x3).
    # Dengan sumber sama (sampler): 4 < 6 -> heat_trigger_proven harus False.
    # R3: keduanya (diag 4 <= 0.5*9 -> tersangka utama; sampler 2 > 0.5*3 -> dilaporkan berdampingan).
    runs = {
        "R1": analyze_run("R1", sampler_path=make_sampler("r1-sampler.csv", 2), session_path=r1_session),
        "R2": analyze_run("R2", diag_path=make_diag("r2-diag.jsonl", 9, losses=1), sampler_path=make_sampler("r2-sampler.csv", 3)),
        "R3": analyze_run("R3", diag_path=make_diag("r3-diag.jsonl", 4, losses=0), sampler_path=make_sampler("r3-sampler.csv", 2)),
        "R6": analyze_run("R6", diag_path=make_diag("r6-diag.jsonl", 20, losses=2), sampler_path=make_sampler("r6-sampler.csv", 4)),
    }

    decision = evaluate_decisions(runs)
    assert decision["regression_metric"] == "sampler_stalls_per_min"
    assert decision["regression_proven"] is False
    assert decision["heat_trigger_metric"] == "sampler_stalls_per_min"
    assert decision["heat_trigger_proven"] is False
    assert decision["primary_suspects"] == ["R3"]
    assert decision["primary_suspects_sampler"] == []
    r3_cmp = decision["switch_comparison"]["R3"]
    assert r3_cmp["diag_stalls_per_min"] == pytest.approx(4.0)
    assert r3_cmp["r2_diag_stalls_per_min"] == pytest.approx(9.0)
    assert r3_cmp["diag_reduces_50pct"] is True
    assert r3_cmp["sampler_stalls_per_min"] == pytest.approx(2.0)
    assert r3_cmp["r2_sampler_stalls_per_min"] == pytest.approx(3.0)
    assert r3_cmp["sampler_reduces_50pct"] is False


def test_no_cross_source_fallback_when_sampler_missing() -> None:
    runs = {
        "R1": {"stall_source": "sampler_sf", "stalls_per_min": 1.0, "sampler_stalls_per_min": 1.0, "tracking_loss_count": 0},
        "R2": {"stall_source": "diagnostics", "stalls_per_min": 9.0, "sampler_stalls_per_min": None, "tracking_loss_count": 1},
        "R6": {"stall_source": "diagnostics", "stalls_per_min": 20.0, "sampler_stalls_per_min": None, "tracking_loss_count": 2},
    }
    decision = evaluate_decisions(runs)
    assert decision["regression_proven"] is False
    assert decision["heat_trigger_proven"] is False


