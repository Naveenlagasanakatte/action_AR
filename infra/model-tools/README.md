# Model Conversion Tools (`/infra/model-tools`)

1. Install Python export dependencies in an isolated venv:
   ```bash
   pip install torch onnx onnxsim onnxconverter-common
   ```
2. Export a permissive (`Apache-2.0`) model to fixed-shape ONNX (opset 12) + FP16:
   ```bash
   python export_to_onnx.py --input-size 320 --opset 12 --fp16 --out yolox_nano_320_fp16.onnx
   ```
3. Compute SHA-256 and fill `DetectorModelConfig` (`sourceUrl`, `licenseSpdx`, `trainedOn`, `sha256`).
4. Do **not** commit `.onnx` / `.sentis` weights unless the license permits redistribution; always use Git LFS.
