"""Export and simplify an ONNX person-detection model with fixed static input shape for Unity Sentis 2.1.2."""
from __future__ import annotations

import argparse
import hashlib
from pathlib import Path


def compute_sha256(file_path: Path) -> str:
    h = hashlib.sha256()
    with file_path.open("rb") as f:
        for chunk in iter(lambda: f.read(65536), b""):
            h.update(chunk)
    return h.hexdigest()


def export_dummy_or_model(onnx_in: Path | None, out_path: Path, input_size: int, opset: int, fp16: bool) -> None:
    if input_size not in (320, 416):
        raise ValueError(f"input_size must be 320 or 416, got {input_size}")
    if opset < 11 or opset > 15:
        raise ValueError(f"opset {opset} is outside Sentis 2.1.2 recommended range [11..15]")

    if onnx_in is None:
        raise SystemExit("Provide --onnx-in <exported_model.onnx> from your Apache-2.0 model repo (e.g. YOLOX / NanoDet).")

    import onnx
    from onnxsim import simplify

    model = onnx.load(str(onnx_in))
    simplified, ok = simplify(model, overwrite_input_shapes={"images": [1, 3, input_size, input_size]})
    if not ok:
        raise RuntimeError("onnxsim simplification failed")

    if fp16:
        from onnxconverter_common import float16
        simplified = float16.convert_float_to_float16(simplified, keep_io_types=True)

    onnx.save(simplified, str(out_path))
    print(f"Saved {out_path} (sha256={compute_sha256(out_path)})")


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--onnx-in", type=Path, default=None)
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("--input-size", type=int, default=320, choices=[320, 416])
    parser.add_argument("--opset", type=int, default=12)
    parser.add_argument("--fp16", action="store_true")
    args = parser.parse_args()
    export_dummy_or_model(args.onnx_in, args.out, args.input_size, args.opset, args.fp16)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
