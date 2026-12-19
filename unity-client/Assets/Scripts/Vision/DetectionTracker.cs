using System.Collections.Generic;
using LightWars.Core;
using UnityEngine;

namespace LightWars.Vision
{
    /// <summary>
    /// Greedy IoU (>= 0.3) detection tracker with EMA box smoothing, velocity estimation,
    /// 0.3s expiry, and 2-confirmation / >= 0.7 score flicker suppression.
    /// </summary>
    public sealed class DetectionTracker
    {
        public struct TrackEntry
        {
            public int TrackId;
            public PersonDetection Smoothed;
            public double LastUpdateSec;
            public int Confirmations;
            public bool IsConfirmed;
        }

        private readonly List<TrackEntry> _tracks = new List<TrackEntry>(16);
        private readonly float _iouThreshold;
        private readonly float _expirySec;
        private readonly float _firstHitMinScore;
        private int _nextId = 1;

        public IReadOnlyList<TrackEntry> Tracks => _tracks;

        public DetectionTracker(float iouThreshold = 0.30f, float expirySec = 0.30f, float firstHitMinScore = 0.70f)
        {
            _iouThreshold = iouThreshold;
            _expirySec = expirySec;
            _firstHitMinScore = firstHitMinScore;
        }

        public void UpdateTracks(DetectionSet detections, double nowSeconds)
        {
            // Expire stale tracks
            for (int i = _tracks.Count - 1; i >= 0; i--)
            {
                if ((nowSeconds - _tracks[i].LastUpdateSec) > _expirySec)
                {
                    _tracks.RemoveAt(i);
                }
            }

            if (detections == null) return;

            for (int d = 0; d < detections.Count; d++)
            {
                PersonDetection det = detections.Detections[d];
                int bestIdx = -1;
                float bestIoU = _iouThreshold;

                for (int t = 0; t < _tracks.Count; t++)
                {
                    float iou = VisionPostprocessor.ComputeIoU(_tracks[t].Smoothed.NormalizedModelBox, det.NormalizedModelBox);
                    if (iou >= bestIoU)
                    {
                        bestIoU = iou;
                        bestIdx = t;
                    }
                }

                if (bestIdx >= 0)
                {
                    TrackEntry tr = _tracks[bestIdx];
                    float dt = Mathf.Max(0.001f, (float)(nowSeconds - tr.LastUpdateSec));
                    Vector2 prevCenter = tr.Smoothed.NormalizedModelBox.center;
                    Vector2 newCenter = det.NormalizedModelBox.center;

                    Rect prevB = tr.Smoothed.NormalizedModelBox;
                    Rect nextB = det.NormalizedModelBox;
                    det.NormalizedModelBox = new Rect(
                        Mathf.Lerp(prevB.x, nextB.x, 0.55f),
                        Mathf.Lerp(prevB.y, nextB.y, 0.55f),
                        Mathf.Lerp(prevB.width, nextB.width, 0.55f),
                        Mathf.Lerp(prevB.height, nextB.height, 0.55f));
                    det.VelocityPerSec = (newCenter - prevCenter) / dt;
                    det.TrackId = tr.TrackId;

                    tr.Smoothed = det;
                    tr.LastUpdateSec = nowSeconds;
                    tr.Confirmations++;
                    tr.IsConfirmed = tr.Confirmations >= 2 || det.Score >= _firstHitMinScore;
                    _tracks[bestIdx] = tr;
                }
                else
                {
                    det.TrackId = _nextId++;
                    _tracks.Add(new TrackEntry
                    {
                        TrackId = det.TrackId,
                        Smoothed = det,
                        LastUpdateSec = nowSeconds,
                        Confirmations = 1,
                        IsConfirmed = det.Score >= _firstHitMinScore
                    });
                }
            }
        }
    }
}
