# Light Wars AR — On-Device Person Detection Model Selection

## 1. Licensing Policy (Hard Exclusions)
- **Excluded**: `AGPL`, `GPL`, `CC-NC`, and "research-only" weights. Specifically, Ultralytics YOLOv8/YOLO11 (`AGPL-3.0`) is **excluded**.
- **Required**: Permissive commercial licenses (`Apache-2.0`, `MIT`, `BSD-3-Clause`) verified on the official model card/repository.
- **Redistribution**: No `.onnx`, `.tflite`, or `.sentis` weights are committed to git unless explicitly licensed; any added binary weights must pass `ModelLicenseGate` (non-empty SPDX, not denylisted, matching SHA-256) and be tracked via Git LFS.

## 2. Candidate Models
| Model | Source URL | Model License (SPDX) | Training Data & License | Input Size | Sentis `2.1.2` Opset Compat | Size (FP16) | Built-in NMS | Keypoints |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| **YOLOX-Nano / YOLOX-Tiny** | https://github.com/Megvii-BaseDetection/YOLOX | `Apache-2.0` | COCO-2017 (`CC-BY-4.0` images/annotations) | `320x320` or `416x416` (`1x3xHxW`) | Opset 11–13 (supported) | ~3.5 MB (Nano) / ~10 MB (Tiny) | No (handled in `VisionPostprocessor`) | None |
| **NanoDet-Plus-m** | https://github.com/RangiLyu/nanodet | `Apache-2.0` | COCO-2017 (`CC-BY-4.0`) | `320x320` or `416x416` (`1x3xHxW`) | Opset 11–13 (supported) | ~2.4 MB | No (handled in `VisionPostprocessor`) | None |
| **MediaPipe BlazePose / Pose Landmarker** | https://github.com/google/mediapipe | `Apache-2.0` | Internal/Google pose datasets (Apache-2.0 model card) | `256x256` / `320x320` | Opset 12–13 (via tf2onnx) | ~3–6 MB | N/A (single-person ROI) | 33 landmarks (maps to COCO17 head/shoulders/hips) |

## 3. Conversion & Quantization Recipe (`/infra/model-tools/`)
1. Export PyTorch/TF model to ONNX with a **fixed static input shape** (`1x3x320x320` or `1x3x416x416`) at **opset 12**.
2. Simplify graph with `onnxsim` (`onnx-simplifier`) to fold constants and remove dynamic shape ops.
3. Quantize weights to **FP16** (`ModelQuantizer.QuantizeWeights(QuantizationType.Float16, model)` in Sentis `2.1.2` or `onnxconverter-common` FP16). FP16 is chosen over INT8 for `GPUCompute` stability and accuracy across mid-range iOS/Android GPUs.
4. Record `sourceUrl`, `licenseSpdx`, `trainedOn`, and `sha256` in `DetectorModelConfig` before building.
