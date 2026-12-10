"""Tes unit untuk analisis spike anchor (metrik terkunci M1, M2, M3 dan putusan)."""

from __future__ import annotations

import json
import subprocess
import sys
from pathlib import Path

import pytest

sys.path.insert(0, str(Path(__file__).resolve().parent))
import anchor_analyze  # noqa: E402


def _frame_line(file_name: str, t_ns: int, pos: list[float], segment: int = 0) -> str:
    return json.dumps(
        {
            "file": file_name,
            "t_ns": t_ns,
            "position": pos,
            "rotation_xyzw": [0.0, 0.0, 0.0, 1.0],
            "tracking": "Tracking",
            "K": {"fx": 600.0, "fy": 600.0, "cx": 300.0, "cy": 400.0, "width": 600, "height": 800},
            "segment": segment,
        }
    )


def _anchored_line(
    file_name: str,
    t_ns: int,
    pos_resolved: list[float],
    pos_raw: list[float],
    segment: int = 0,
    anchor_id: str | None = "anc-1",
) -> str:
    return json.dumps(
        {
            "file": file_name,
            "t_ns": t_ns,
            "position": pos_resolved,
            "rotation_xyzw": [0.0, 0.0, 0.0, 1.0],
            "tracking": "Tracking",
            "K": {"fx": 600.0, "fy": 600.0, "cx": 300.0, "cy": 400.0, "width": 600, "height": 800},
            "segment": segment,
            "position_raw": pos_raw,
            "rotation_raw": [0.0, 0.0, 0.0, 1.0],
            "anchor_id": anchor_id,
        }
    )


def _write_hall_session(
    session_dir: Path,
    raw_return_offset_x: float,
    anchored_return_offset_x: float,
    tracking_losses: int = 0,
) -> None:
    peta_dir = session_dir / "peta"
    peta_dir.mkdir(parents=True, exist_ok=True)
    # Kaki pergi: z = 0, 3, 6, 9, 12, 15 m di x = 0.
    outbound_z = [0.0, 3.0, 6.0, 9.0, 12.0, 15.0]
    # Kaki pulang: z = 12, 9, 6, 3, 0 m dengan geseran lateral di X.
    return_z = [12.0, 9.0, 6.0, 3.0, 0.0]

    raw_lines: list[str] = []
    anc_lines: list[str] = []
    idx = 1
    for z in outbound_z:
        fname = f"{idx:06d}.jpg"
        p_raw = [0.0, 1.5, z]
        raw_lines.append(_frame_line(fname, idx * 1_000_000_000, p_raw, segment=0))
        anc_lines.append(_anchored_line(fname, idx * 1_000_000_000, p_raw, p_raw, segment=0))
        idx += 1
    for z in return_z:
        fname = f"{idx:06d}.jpg"
        p_raw = [raw_return_offset_x, 1.5, z]
        p_anc = [anchored_return_offset_x, 1.5, z]
        raw_lines.append(_frame_line(fname, idx * 1_000_000_000, p_raw, segment=1))
        anc_lines.append(_anchored_line(fname, idx * 1_000_000_000, p_anc, p_raw, segment=1))
        idx += 1

    (peta_dir / "frames.jsonl").write_text("\n".join(raw_lines) + "\n", encoding="utf-8")
    (session_dir / "frames-anchored.jsonl").write_text("\n".join(anc_lines) + "\n", encoding="utf-8")
    (session_dir / "session.json").write_text(
        json.dumps({"tracking_losses": tracking_losses}), encoding="utf-8"
    )


def _write_diag(
    path: Path,
    *,
    duration_s: float = 120.0,
    stalls: int = 2,
    losses: int = 0,
    first_thermal3_s: float | None = 80.0,
    corrections: list[tuple[float, float]] | None = None,
    anchors_series: list[tuple[float, float]] | None = None,
) -> None:
    lines: list[str] = []
    lines.append(json.dumps({"event": "bench", "hud_lite": False}))
    for t in range(1, int(duration_s) + 1):
        thermal = 3 if (first_thermal3_s is not None and t >= first_thermal3_s) else 1
        lines.append(
            json.dumps(
                {
                    "t_s": float(t),
                    "photos": t,
                    "segment": 0,
                    "tracking": True,
                    "losses": losses,
                    "frame_ms_p50": 33.3,
                    "frame_ms_p95": 35.0,
                    "frame_ms_max": 38.0,
                    "thermal": thermal,
                }
            )
        )
    for i in range(stalls):
        lines.append(
            json.dumps(
                {
                    "event": "stall",
                    "t_s": 10.0 + i * 5.0,
                    "frame_ms": 180.0,
                    "photos": 10 + i,
                    "encode_in_flight": False,
                    "point_count": 200,
                    "frustum_count": 10,
                    "tracking": True,
                    "thermal": 1,
                }
            )
        )
    for i in range(losses):
        lines.append(
            json.dumps(
                {
                    "event": "tracking_lost",
                    "t_s": 50.0 + i * 5.0,
                    "reason": "ExcessiveMotion",
                    "photos": 50,
                    "thermal": 2,
                    "last_frame_ms": 40.0,
                }
            )
        )
    for t_c, jump_m in (corrections or []):
        lines.append(
            json.dumps(
                {
                    "event": "correction",
                    "t_s": t_c,
                    "jump_m": jump_m,
                    "yaw_deg": 5.0,
                    "photos": 60,
                    "segment": 1,
                    "thermal": 2,
                }
            )
        )
    for t_a, disp_max in (anchors_series or []):
        lines.append(
            json.dumps(
                {
                    "event": "anchors",
                    "t_s": t_a,
                    "count": 8,
                    "tracking": 8,
                    "disp_median_m": disp_max * 0.5,
                    "disp_max_m": disp_max,
                    "disp_max_deg": 3.0,
                }
            )
        )
    # Urutkan secara kronologis berdasarkan t_s agar meniru urutan antrean PerfLogWriter nyata.
    header = lines[:1]
    body = sorted(lines[1:], key=lambda raw: float(json.loads(raw).get("t_s", 0.0)))
    path.write_text("\n".join(header + body) + "\n", encoding="utf-8")


def test_go_verdict_when_m1_m2_m3_pass(tmp_path: Path) -> None:
    session_dir = tmp_path / "a1-session"
    _write_hall_session(session_dir, raw_return_offset_x=1.0, anchored_return_offset_x=0.2, tracking_losses=0)
    a1_diag = tmp_path / "a1-diag.jsonl"
    _write_diag(
        a1_diag,
        duration_s=120.0,
        stalls=3,
        losses=0,
        first_thermal3_s=75.0,
        corrections=[(60.2, 1.0)],
        anchors_series=[(59.5, 0.02), (61.0, 0.55), (62.0, 0.62)],
    )
    a0_diag = tmp_path / "a0-diag.jsonl"
    _write_diag(a0_diag, duration_s=120.0, stalls=2, losses=0, first_thermal3_s=85.0)
    a0_session = tmp_path / "a0-session.json"
    a0_session.write_text(json.dumps({"tracking_losses": 0}), encoding="utf-8")

    result = anchor_analyze.analyze_spike(
        session_dir=session_dir,
        diag_path=a1_diag,
        a0_diag_path=a0_diag,
        a0_session_path=a0_session,
    )

    assert result["m1"]["passed"] is True
    assert result["m1"]["followed"] == 1
    assert result["m2"]["status"] == "pass"
    assert result["m2"]["median_raw_m"] == pytest.approx(1.0, abs=1e-4)
    assert result["m2"]["median_anchored_m"] == pytest.approx(0.2, abs=1e-4)
    assert result["m3"]["passed"] is True
    assert result["m3"]["spike"]["first_thermal_3_s"] == pytest.approx(75.0)
    assert result["m3"]["a0"]["first_thermal_3_s"] == pytest.approx(85.0)
    assert result["verdict"] == "GO"


def test_inconclusive_when_no_correction_events(tmp_path: Path) -> None:
    session_dir = tmp_path / "a1-session"
    _write_hall_session(session_dir, raw_return_offset_x=0.8, anchored_return_offset_x=0.2)
    a1_diag = tmp_path / "a1-diag.jsonl"
    _write_diag(a1_diag, stalls=2, corrections=[], anchors_series=[(10.0, 0.01)])
    a0_diag = tmp_path / "a0-diag.jsonl"
    _write_diag(a0_diag, stalls=2)

    result = anchor_analyze.analyze_spike(session_dir=session_dir, diag_path=a1_diag, a0_diag_path=a0_diag)

    assert result["m1"]["has_corrections"] is False
    assert result["m1"]["passed"] is False
    assert result["verdict"] == "TIDAK-MEYAKINKAN"


def test_inconclusive_when_raw_drift_below_03m(tmp_path: Path) -> None:
    session_dir = tmp_path / "a1-session"
    _write_hall_session(session_dir, raw_return_offset_x=0.2, anchored_return_offset_x=0.15)
    a1_diag = tmp_path / "a1-diag.jsonl"
    _write_diag(
        a1_diag,
        stalls=2,
        corrections=[(60.0, 1.0)],
        anchors_series=[(59.5, 0.01), (61.0, 0.5)],
    )
    a0_diag = tmp_path / "a0-diag.jsonl"
    _write_diag(a0_diag, stalls=2)

    result = anchor_analyze.analyze_spike(session_dir=session_dir, diag_path=a1_diag, a0_diag_path=a0_diag)

    assert result["m2"]["status"] == "inconclusive"
    assert result["verdict"] == "TIDAK-MEYAKINKAN"


def test_nogo_when_anchor_does_not_follow_correction(tmp_path: Path) -> None:
    session_dir = tmp_path / "a1-session"
    _write_hall_session(session_dir, raw_return_offset_x=1.0, anchored_return_offset_x=0.2)
    a1_diag = tmp_path / "a1-diag.jsonl"
    _write_diag(
        a1_diag,
        stalls=2,
        corrections=[(60.0, 1.2)],
        anchors_series=[(59.5, 0.02), (61.0, 0.05), (62.0, 0.06)],
    )
    a0_diag = tmp_path / "a0-diag.jsonl"
    _write_diag(a0_diag, stalls=2)

    result = anchor_analyze.analyze_spike(session_dir=session_dir, diag_path=a1_diag, a0_diag_path=a0_diag)

    assert result["m1"]["passed"] is False
    assert result["m1"]["followed"] == 0
    assert result["verdict"] == "NO-GO"


def test_nogo_when_m2_improvement_insufficient(tmp_path: Path) -> None:
    session_dir = tmp_path / "a1-session"
    _write_hall_session(session_dir, raw_return_offset_x=1.0, anchored_return_offset_x=0.7)
    a1_diag = tmp_path / "a1-diag.jsonl"
    _write_diag(
        a1_diag,
        stalls=2,
        corrections=[(60.0, 1.0)],
        anchors_series=[(59.5, 0.02), (61.0, 0.5)],
    )
    a0_diag = tmp_path / "a0-diag.jsonl"
    _write_diag(a0_diag, stalls=2)

    result = anchor_analyze.analyze_spike(session_dir=session_dir, diag_path=a1_diag, a0_diag_path=a0_diag)

    assert result["m2"]["status"] == "fail"
    assert result["verdict"] == "NO-GO"


def test_nogo_when_m3_stalls_exceed_15x_or_extra_loss(tmp_path: Path) -> None:
    session_dir = tmp_path / "a1-session"
    _write_hall_session(session_dir, raw_return_offset_x=1.0, anchored_return_offset_x=0.2, tracking_losses=0)
    a1_diag = tmp_path / "a1-diag.jsonl"
    _write_diag(
        a1_diag,
        duration_s=120.0,
        stalls=4,
        losses=0,
        corrections=[(60.0, 1.0)],
        anchors_series=[(59.5, 0.02), (61.0, 0.5)],
    )
    a0_diag = tmp_path / "a0-diag.jsonl"
    _write_diag(a0_diag, duration_s=120.0, stalls=2, losses=0)

    res_stalls = anchor_analyze.analyze_spike(session_dir=session_dir, diag_path=a1_diag, a0_diag_path=a0_diag)
    assert res_stalls["m3"]["passed"] is False
    assert res_stalls["verdict"] == "NO-GO"

    # Kasus kedua: macet sama, tetapi tracking_losses bertambah 1.
    _write_hall_session(session_dir, raw_return_offset_x=1.0, anchored_return_offset_x=0.2, tracking_losses=1)
    _write_diag(
        a1_diag,
        duration_s=120.0,
        stalls=2,
        losses=1,
        corrections=[(60.0, 1.0)],
        anchors_series=[(59.5, 0.02), (61.0, 0.5)],
    )
    res_loss = anchor_analyze.analyze_spike(session_dir=session_dir, diag_path=a1_diag, a0_diag_path=a0_diag)
    assert res_loss["m3"]["passed"] is False
    assert res_loss["verdict"] == "NO-GO"


def test_m1_passes_when_exactly_half_of_corrections_followed(tmp_path: Path) -> None:
    session_dir = tmp_path / "a1-session"
    _write_hall_session(session_dir, raw_return_offset_x=1.0, anchored_return_offset_x=0.2)
    a1_diag = tmp_path / "a1-diag.jsonl"
    _write_diag(
        a1_diag,
        stalls=2,
        corrections=[(30.0, 1.0), (80.0, 1.0)],
        anchors_series=[
            (29.5, 0.02),
            (31.0, 0.50),
            (79.5, 0.50),
            (81.0, 0.52),
        ],
    )
    a0_diag = tmp_path / "a0-diag.jsonl"
    _write_diag(a0_diag, stalls=2)

    result = anchor_analyze.analyze_spike(session_dir=session_dir, diag_path=a1_diag, a0_diag_path=a0_diag)

    assert result["m1"]["total_corrections"] == 2
    assert result["m1"]["followed"] == 1
    assert result["m1"]["passed"] is True
    assert result["verdict"] == "GO"


def test_cli_writes_json_and_prints_text_summary(tmp_path: Path) -> None:
    session_dir = tmp_path / "a1-session"
    _write_hall_session(session_dir, raw_return_offset_x=1.0, anchored_return_offset_x=0.2)
    a1_diag = tmp_path / "a1-diag.jsonl"
    _write_diag(
        a1_diag,
        stalls=2,
        corrections=[(60.0, 1.0)],
        anchors_series=[(59.5, 0.02), (61.0, 0.5)],
    )
    a0_diag = tmp_path / "a0-diag.jsonl"
    _write_diag(a0_diag, stalls=2)
    out_json = tmp_path / "out.json"

    script = Path(__file__).resolve().parent / "anchor_analyze.py"
    proc = subprocess.run(
        [
            sys.executable,
            str(script),
            "--session",
            str(session_dir),
            "--diag",
            str(a1_diag),
            "--a0-diag",
            str(a0_diag),
            "--out-json",
            str(out_json),
        ],
        capture_output=True,
        text=True,
        check=True,
        timeout=30,
    )
    assert "Putusan: GO" in proc.stdout
    data = json.loads(out_json.read_text(encoding="utf-8"))
    assert data["verdict"] == "GO"


def test_missing_anchored_file_raises_file_not_found(tmp_path: Path) -> None:
    session_dir = tmp_path / "a1-missing"
    _write_hall_session(session_dir, raw_return_offset_x=1.0, anchored_return_offset_x=0.2)
    (session_dir / "frames-anchored.jsonl").unlink()
    a1_diag = tmp_path / "a1-diag.jsonl"
    _write_diag(a1_diag, stalls=2, corrections=[(60.0, 1.0)], anchors_series=[(59.5, 0.02), (61.0, 0.5)])

    with pytest.raises(FileNotFoundError):
        anchor_analyze.analyze_spike(session_dir=session_dir, diag_path=a1_diag)


def test_missing_a0_baseline_returns_inconclusive_not_nogo(tmp_path: Path) -> None:
    session_dir = tmp_path / "a1-no-a0"
    _write_hall_session(session_dir, raw_return_offset_x=1.0, anchored_return_offset_x=0.2)
    a1_diag = tmp_path / "a1-diag.jsonl"
    _write_diag(a1_diag, stalls=2, corrections=[(60.0, 1.0)], anchors_series=[(59.5, 0.02), (61.0, 0.5)])

    result = anchor_analyze.analyze_spike(session_dir=session_dir, diag_path=a1_diag)

    assert result["m1"]["passed"] is True
    assert result["m2"]["status"] == "pass"
    assert result["m3"]["status"] == "no_baseline"
    assert result["verdict"] == "TIDAK-MEYAKINKAN"


def test_monotonic_offset_on_ts_reset_preserves_m1_and_duration(tmp_path: Path) -> None:
    session_dir = tmp_path / "a1-reset"
    _write_hall_session(session_dir, raw_return_offset_x=1.0, anchored_return_offset_x=0.2)
    a1_diag = tmp_path / "a1-diag.jsonl"
    # Segmen 1 (Record): 0..60 s dengan koreksi di t=5.0 s (anchor tidak bergerak -> M1 gagal).
    # Segmen 2 (Test setelah Done): t_s reset ke 1..60 s dengan disp_max_m tinggi 0.9 m.
    # Tanpa offset monotonik, t_s=5.0 di segmen 2 akan salah masuk jendela M1 segmen 1.
    lines = [
        json.dumps({"event": "anchors", "t_s": 4.5, "count": 2, "tracking": 2, "disp_median_m": 0.01, "disp_max_m": 0.01, "disp_max_deg": 0.1}),
        json.dumps({"event": "correction", "t_s": 5.0, "jump_m": 1.0, "yaw_deg": 2.0, "photos": 10, "segment": 1, "thermal": 1}),
        json.dumps({"event": "anchors", "t_s": 6.0, "count": 2, "tracking": 2, "disp_median_m": 0.02, "disp_max_m": 0.02, "disp_max_deg": 0.2}),
        json.dumps({"t_s": 60.0, "photos": 30, "segment": 1, "tracking": True, "losses": 0, "frame_ms_p50": 33.0, "frame_ms_p95": 35.0, "frame_ms_max": 36.0, "thermal": 1}),
        json.dumps({"event": "anchors", "t_s": 5.5, "count": 2, "tracking": 2, "disp_median_m": 0.9, "disp_max_m": 0.9, "disp_max_deg": 5.0}),
        json.dumps({"t_s": 60.0, "photos": 35, "segment": 1, "tracking": True, "losses": 0, "frame_ms_p50": 33.0, "frame_ms_p95": 35.0, "frame_ms_max": 36.0, "thermal": 1}),
    ]
    a1_diag.write_text("\n".join(lines) + "\n", encoding="utf-8")
    a0_diag = tmp_path / "a0-diag.jsonl"
    _write_diag(a0_diag, duration_s=120.0, stalls=2)

    result = anchor_analyze.analyze_spike(session_dir=session_dir, diag_path=a1_diag, a0_diag_path=a0_diag)

    assert result["m3"]["spike"]["duration_s"] == pytest.approx(120.0, abs=0.1)
    assert result["m1"]["passed"] is False
    assert result["verdict"] == "NO-GO"

