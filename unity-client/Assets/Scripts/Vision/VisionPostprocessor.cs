using System;
using LightWars.Core;
using UnityEngine;

namespace LightWars.Vision
{
    /// <summary>
    /// Pure-C#, zero-allocation postprocessor supporting ChannelFirstYolo, BoxesAndScores, and NmsIncluded layouts.
    /// </summary>
    public static class VisionPostprocessor
    {
        public struct RawBox
        {
            public float X1, Y1, X2, Y2, Score;
            public bool Suppressed;
        }

        public static int DecodeAndFilter(
            float[] tensorData,
            int numDetections,
            int stride,
            ModelOutputLayout layout,
            int personClassIndex,
            int inputSize,
            float scoreThreshold,
            float nmsIouThreshold,
            RawBox[] scratch,
            PersonDetection[] outputBuffer)
        {
            if (tensorData == null || scratch == null || outputBuffer == null || numDetections <= 0) return 0;

            int candidateCount = 0;
            int maxScratch = scratch.Length;
            float invSize = inputSize > 0 ? 1f / inputSize : 1f;

            for (int i = 0; i < numDetections && candidateCount < maxScratch; i++)
            {
                float x1, y1, x2, y2, score;
                int clsId;

                if (layout == ModelOutputLayout.NmsIncluded)
                {
                    int b = i * stride;
                    x1 = tensorData[b] * invSize;
                    y1 = tensorData[b + 1] * invSize;
                    x2 = tensorData[b + 2] * invSize;
                    y2 = tensorData[b + 3] * invSize;
                    score = tensorData[b + 4];
                    clsId = Mathf.RoundToInt(tensorData[b + 5]);
                    if (clsId != personClassIndex || score < scoreThreshold) continue;
                }
                else if (layout == ModelOutputLayout.BoxesAndScores)
                {
                    int b = i * stride;
                    x1 = tensorData[b] * invSize;
                    y1 = tensorData[b + 1] * invSize;
                    x2 = tensorData[b + 2] * invSize;
                    y2 = tensorData[b + 3] * invSize;
                    score = tensorData[b + 4 + personClassIndex];
                    if (score < scoreThreshold) continue;
                }
                else // ChannelFirstYolo: [4 + C, N]
                {
                    float cx = tensorData[0 * numDetections + i] * invSize;
                    float cy = tensorData[1 * numDetections + i] * invSize;
                    float w = tensorData[2 * numDetections + i] * invSize;
                    float h = tensorData[3 * numDetections + i] * invSize;
                    score = tensorData[(4 + personClassIndex) * numDetections + i];
                    if (score < scoreThreshold) continue;
                    x1 = cx - w * 0.5f;
                    y1 = cy - h * 0.5f;
                    x2 = cx + w * 0.5f;
                    y2 = cy + h * 0.5f;
                }

                scratch[candidateCount++] = new RawBox
                {
                    X1 = Mathf.Clamp01(x1),
                    Y1 = Mathf.Clamp01(y1),
                    X2 = Mathf.Clamp01(x2),
                    Y2 = Mathf.Clamp01(y2),
                    Score = score,
                    Suppressed = false
                };
            }

            // Sort descending by Score (in-place insertion sort, zero alloc)
            for (int i = 1; i < candidateCount; i++)
            {
                RawBox key = scratch[i];
                int j = i - 1;
                while (j >= 0 && scratch[j].Score < key.Score)
                {
                    scratch[j + 1] = scratch[j];
                    j--;
                }
                scratch[j + 1] = key;
            }

            // Greedy NMS (skip if layout already includes NMS)
            int outCount = 0;
            int maxOut = outputBuffer.Length;
            for (int i = 0; i < candidateCount && outCount < maxOut; i++)
            {
                if (scratch[i].Suppressed) continue;

                RawBox kept = scratch[i];
                float w = Mathf.Max(0f, kept.X2 - kept.X1);
                float h = Mathf.Max(0f, kept.Y2 - kept.Y1);
                outputBuffer[outCount].NormalizedModelBox = new Rect(kept.X1, kept.Y1, w, h);
                outputBuffer[outCount].Score = kept.Score;
                outputBuffer[outCount].HasKeypoints = false;
                outputBuffer[outCount].TorsoQuadNorm = new Rect(kept.X1 + w * 0.2f, kept.Y1 + h * 0.2f, w * 0.6f, h * 0.4f);
                outCount++;

                if (layout != ModelOutputLayout.NmsIncluded)
                {
                    for (int j = i + 1; j < candidateCount; j++)
                    {
                        if (!scratch[j].Suppressed && ComputeIoU(kept, scratch[j]) > nmsIouThreshold)
                        {
                            scratch[j].Suppressed = true;
                        }
                    }
                }
            }

            return outCount;
        }

        public static float ComputeIoU(in RawBox a, in RawBox b) =>
            ComputeIoU(new Rect(a.X1, a.Y1, a.X2 - a.X1, a.Y2 - a.Y1), new Rect(b.X1, b.Y1, b.X2 - b.X1, b.Y2 - b.Y1));

        public static float ComputeIoU(Rect a, Rect b)
        {
            float x1 = Mathf.Max(a.xMin, b.xMin);
            float y1 = Mathf.Max(a.yMin, b.yMin);
            float x2 = Mathf.Min(a.xMax, b.xMax);
            float y2 = Mathf.Min(a.yMax, b.yMax);
            float inter = Mathf.Max(0f, x2 - x1) * Mathf.Max(0f, y2 - y1);
            float union = a.width * a.height + b.width * b.height - inter;
            return union > 1e-6f ? inter / union : 0f;
        }
    }
}
