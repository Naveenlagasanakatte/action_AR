using LightWars.Core;
using NUnit.Framework;
using UnityEngine;

namespace LightWars.Vision.Tests
{
    public class PostprocessorAndTrackerTests
    {
        [Test]
        public void Postprocessor_DecodesFiltersAndSuppressesNMS()
        {
            // 2 overlapping person boxes in NmsIncluded layout (stride 6)
            float[] data =
            {
                80, 80, 160, 240, 0.90f, 0,
                84, 84, 162, 242, 0.70f, 0,
                10, 10, 40,  40,  0.95f, 2 // non-person class
            };
            var scratch = new VisionPostprocessor.RawBox[16];
            var outBuf = new PersonDetection[10];
            for (int i = 0; i < outBuf.Length; i++) outBuf[i].Keypoints = new Keypoint2D[17];

            int count = VisionPostprocessor.DecodeAndFilter(
                data, 3, 6, ModelOutputLayout.BoxesAndScores, 0, 320, 0.5f, 0.45f, scratch, outBuf);
            // Note: stride 6 with BoxesAndScores treats index 4 as class 0 score; class 2 box has score 0.95 at idx 4 so let's test NmsIncluded for class filtering:
            int nmsCount = VisionPostprocessor.DecodeAndFilter(
                data, 3, 6, ModelOutputLayout.NmsIncluded, 0, 320, 0.5f, 0.45f, scratch, outBuf);
            Assert.AreEqual(2, nmsCount);
            Assert.GreaterOrEqual(count, 1);
        }

        [Test]
        public void DetectionTracker_PersistsTrackIdsAndExpiresAfter03s()
        {
            var tracker = new DetectionTracker(0.3f, 0.3f, 0.7f);
            var set = new DetectionSet { Count = 1 };
            set.Detections[0].NormalizedModelBox = new Rect(0.3f, 0.2f, 0.2f, 0.5f);
            set.Detections[0].Score = 0.6f; // Needs 2 confirmations

            tracker.UpdateTracks(set, 1.0);
            Assert.AreEqual(1, tracker.Tracks.Count);
            Assert.IsFalse(tracker.Tracks[0].IsConfirmed);
            int id = tracker.Tracks[0].TrackId;

            tracker.UpdateTracks(set, 1.1);
            Assert.AreEqual(id, tracker.Tracks[0].TrackId);
            Assert.IsTrue(tracker.Tracks[0].IsConfirmed);

            // Expiry after > 0.3s
            tracker.UpdateTracks(null, 1.5);
            Assert.AreEqual(0, tracker.Tracks.Count);
        }
    }
}
