import pathlib
from plot_soak import plot_soak_csv


def test_plot_soak_generates_png_from_synthetic_csv(tmp_path: pathlib.Path):
    csv_file = tmp_path / "synthetic.csv"
    png_file = tmp_path / "soak.png"

    rows = [
        "# device=Pixel;os=Android;unity=6000.0.32f1",
        "time_s,fps,p50_ms,p95_ms,p99_ms,main_ms,render_ms,gpu_ms,gc_bytes,heap_mb,total_mb,thermal,headroom,batt_pct,batt_temp_c,gov_level,gov_reason,ml_hz,render_cap,scale,pool_misses",
        "0,60.0,14.0,16.0,17.0,5.0,6.0,7.0,0,42.0,180.0,None,0.2,95,28.0,0,Init,15,60,1.00,0",
        "60,59.5,14.5,16.5,18.0,5.5,6.2,7.5,0,42.1,181.0,Light,0.5,93,34.5,1,FrameP95,10,60,1.00,0",
        "120,58.0,15.0,17.2,19.0,5.8,6.5,8.0,0,42.2,182.0,Moderate,0.8,91,39.0,3,ThermalFloor,6,30,1.00,0",
    ]
    csv_file.write_text("\n".join(rows), encoding="utf-8")

    plot_soak_csv(csv_file, png_file)
    assert png_file.exists()
    assert png_file.stat().st_size > 1000
