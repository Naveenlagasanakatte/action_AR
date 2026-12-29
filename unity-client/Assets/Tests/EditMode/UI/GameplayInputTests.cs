using System.Collections.Generic;
using System.Reflection;
using LightWars.Core;
using LightWars.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;

namespace LightWars.UI.Tests
{
    public class GameplayInputTests
    {
        private GameObject _camGo;
        private Camera _cam;
        private DesktopMouseLookController _mouseLook;

        private GameObject _hudGo;
        private HudController _hud;
        private GameObject _btnGo;
        private HoldToFireButton _holdBtn;
        private EventBus _bus;
        private List<bool> _fireEvents;
        private int _reloadCount;

        [SetUp]
        public void SetUp()
        {
            _camGo = new GameObject("MouseLookTestCam");
            _cam = _camGo.AddComponent<Camera>();
            _camGo.transform.rotation = Quaternion.identity;
            _mouseLook = _camGo.AddComponent<DesktopMouseLookController>();
            _mouseLook.InitializeForTesting(_cam, hSens: 0.2f, vSens: 0.25f, minPitch: -75f, maxPitch: 75f);

            _bus = new EventBus();
            _fireEvents = new List<bool>();
            _reloadCount = 0;
            _bus.Subscribe<FireInputEvent>(evt => _fireEvents.Add(evt.Held));
            _bus.Subscribe<ReloadRequestedEvent>(_ => _reloadCount++);

            _hudGo = new GameObject("HudTestHost");
            _hud = _hudGo.AddComponent<HudController>();
            _hud.InitializeForTesting(_bus);

            _btnGo = new GameObject("HoldToFireTestButton");
            _holdBtn = _btnGo.AddComponent<HoldToFireButton>();
            _holdBtn.InitializeForTesting(_hud, _bus);
        }

        [TearDown]
        public void TearDown()
        {
            if (_btnGo != null) Object.DestroyImmediate(_btnGo);
            if (_hudGo != null) Object.DestroyImmediate(_hudGo);
            if (_camGo != null) Object.DestroyImmediate(_camGo);
        }

        [Test]
        public void DesktopMouseLook_ClampsPitchAtMinAndMax()
        {
            // Positive mouse Y pitches up (negative X euler angle in Unity)
            _mouseLook.ApplyLookDelta(new Vector2(0f, 10000f));
            Assert.AreEqual(-75f, _mouseLook.PitchDeg, 0.001f);
            float pitchUpEuler = NormalizePitch(_cam.transform.eulerAngles.x);
            Assert.AreEqual(-75f, pitchUpEuler, 0.01f);

            // Negative mouse Y pitches down (positive X euler angle)
            _mouseLook.ApplyLookDelta(new Vector2(0f, -20000f));
            Assert.AreEqual(75f, _mouseLook.PitchDeg, 0.001f);
            float pitchDownEuler = NormalizePitch(_cam.transform.eulerAngles.x);
            Assert.AreEqual(75f, pitchDownEuler, 0.01f);
        }

        [Test]
        public void DesktopMouseLook_AppliesConfiguredSensitivityAndWrapsYaw()
        {
            // hSens = 0.2, vSens = 0.25
            _mouseLook.ApplyLookDelta(new Vector2(100f, 40f));
            Assert.AreEqual(20f, _mouseLook.YawDeg, 0.001f);
            Assert.AreEqual(-10f, _mouseLook.PitchDeg, 0.001f);

            // Repeated small deltas must accumulate cleanly without drift or double rotation
            for (int i = 0; i < 10; i++)
            {
                _mouseLook.ApplyLookDelta(new Vector2(5f, 0f));
            }
            Assert.AreEqual(30f, _mouseLook.YawDeg, 0.001f);
            Assert.AreEqual(30f, _cam.transform.eulerAngles.y, 0.01f);
            Assert.AreEqual(-10f, NormalizePitch(_cam.transform.eulerAngles.x), 0.01f);

            // Wrap past 360 -> 30 + 350 = 380 -> 20
            _mouseLook.ApplyLookDelta(new Vector2(1750f, 0f));
            Assert.AreEqual(20f, _mouseLook.YawDeg, 0.01f);
            Assert.AreEqual(0f, _cam.transform.eulerAngles.z, 0.01f);
        }

        [Test]
        public void DesktopMouseLook_CursorLockUnlockAndDisableRelease()
        {
            _mouseLook.UnlockCursor();
            Assert.IsFalse(_mouseLook.IsCursorLocked);

            _mouseLook.LockCursor();
            Assert.IsTrue(_mouseLook.IsCursorLocked);

            InvokePrivateLifecycle(_mouseLook, "OnDisable");
            Assert.IsFalse(_mouseLook.IsCursorLocked);
            Assert.AreEqual(CursorLockMode.None, Cursor.lockState);
            Assert.IsTrue(Cursor.visible);

            // Focus loss and pause also release lock
            _mouseLook.LockCursor();
            Assert.IsTrue(_mouseLook.IsCursorLocked);
            InvokePrivateLifecycle(_mouseLook, "OnApplicationFocus", false);
            Assert.IsFalse(_mouseLook.IsCursorLocked);

            _mouseLook.LockCursor();
            Assert.IsTrue(_mouseLook.IsCursorLocked);
            InvokePrivateLifecycle(_mouseLook, "OnApplicationPause", true);
            Assert.IsFalse(_mouseLook.IsCursorLocked);
        }

        [Test]
        public void HoldToFireButton_PointerDownUpExitCancelAndMultiTouch()
        {
            var p0 = new PointerEventData(null) { pointerId = 0 };
            var p1 = new PointerEventData(null) { pointerId = 1 };

            _holdBtn.OnPointerDown(p0);
            Assert.IsTrue(_holdBtn.IsHeld);
            Assert.AreEqual(1, _holdBtn.ActivePointerCount);
            CollectionAssert.AreEqual(new[] { true }, _fireEvents);

            // Duplicate down with same pointerId must be ignored
            _holdBtn.OnPointerDown(p0);
            Assert.AreEqual(1, _holdBtn.ActivePointerCount);
            Assert.AreEqual(1, _fireEvents.Count);

            // Second finger down must NOT emit duplicate start event
            _holdBtn.OnPointerDown(p1);
            Assert.IsTrue(_holdBtn.IsHeld);
            Assert.AreEqual(2, _holdBtn.ActivePointerCount);
            Assert.AreEqual(1, _fireEvents.Count);

            // Lifting first finger keeps firing held because second finger is still down
            _holdBtn.OnPointerUp(p0);
            Assert.IsTrue(_holdBtn.IsHeld);
            Assert.AreEqual(1, _holdBtn.ActivePointerCount);
            Assert.AreEqual(1, _fireEvents.Count);

            // Exiting with second finger releases firing cleanly
            _holdBtn.OnPointerExit(p1);
            Assert.IsFalse(_holdBtn.IsHeld);
            Assert.AreEqual(0, _holdBtn.ActivePointerCount);
            CollectionAssert.AreEqual(new[] { true, false }, _fireEvents);

            // Cancel releases all active pointers at once
            _holdBtn.OnPointerDown(p0);
            _holdBtn.OnPointerDown(p1);
            Assert.AreEqual(2, _holdBtn.ActivePointerCount);
            _holdBtn.OnCancel(null);
            Assert.IsFalse(_holdBtn.IsHeld);
            Assert.AreEqual(0, _holdBtn.ActivePointerCount);
            CollectionAssert.AreEqual(new[] { true, false, true, false }, _fireEvents);
        }

        [Test]
        public void HoldToFireButton_DisableFocusLossAndRunEndedStopFiring()
        {
            var p0 = new PointerEventData(null) { pointerId = 0 };

            // OnDisable stops firing (EditMode does not auto-invoke OnDisable on SetActive(false))
            _holdBtn.OnPointerDown(p0);
            Assert.IsTrue(_holdBtn.IsHeld);
            InvokePrivateLifecycle(_holdBtn, "OnDisable");
            Assert.IsFalse(_holdBtn.IsHeld);
            Assert.IsFalse(_hud.IsFireHeld);

            // Re-subscribe and verify RunEndedEvent stops firing
            InvokePrivateLifecycle(_holdBtn, "OnEnable");
            _holdBtn.OnPointerDown(p0);
            Assert.IsTrue(_holdBtn.IsHeld);
            _bus.Publish(new RunEndedEvent(finalScore: 500, waveReached: 2, accuracy01: 0.75f));
            Assert.IsFalse(_holdBtn.IsHeld);
            Assert.IsFalse(_hud.IsFireHeld);

            // Focus loss stops firing
            _holdBtn.OnPointerDown(p0);
            Assert.IsTrue(_holdBtn.IsHeld);
            InvokePrivateLifecycle(_holdBtn, "OnApplicationFocus", false);
            Assert.IsFalse(_holdBtn.IsHeld);
            Assert.IsFalse(_hud.IsFireHeld);

            // App pause stops firing
            _holdBtn.OnPointerDown(p0);
            Assert.IsTrue(_holdBtn.IsHeld);
            InvokePrivateLifecycle(_holdBtn, "OnApplicationPause", true);
            Assert.IsFalse(_holdBtn.IsHeld);
            Assert.IsFalse(_hud.IsFireHeld);

            CollectionAssert.AreEqual(
                new[] { true, false, true, false, true, false, true, false },
                _fireEvents);
        }

        [Test]
        public void HudController_SetFireReleaseAllFocusLossAndReload()
        {
            _hud.SetFireButtonHeld(true);
            Assert.IsTrue(_hud.IsFireHeld);

            // Duplicate true must not emit redundant events
            _hud.SetFireButtonHeld(true);
            CollectionAssert.AreEqual(new[] { true }, _fireEvents);

            // ReleaseAllFireInputs clears fire state
            _hud.ReleaseAllFireInputs();
            Assert.IsFalse(_hud.IsFireHeld);
            CollectionAssert.AreEqual(new[] { true, false }, _fireEvents);

            // Focus loss releases held fire input
            _hud.SetFireButtonHeld(true);
            InvokePrivateLifecycle(_hud, "OnApplicationFocus", false);
            Assert.IsFalse(_hud.IsFireHeld);

            // Pause releases held fire input
            _hud.SetFireButtonHeld(true);
            InvokePrivateLifecycle(_hud, "OnApplicationPause", true);
            Assert.IsFalse(_hud.IsFireHeld);

            // OnDisable releases held fire input (EditMode does not auto-invoke OnDisable on SetActive(false))
            _hud.SetFireButtonHeld(true);
            InvokePrivateLifecycle(_hud, "OnDisable");
            Assert.IsFalse(_hud.IsFireHeld);

            // Reload button publishes ReloadRequestedEvent
            _hud.OnReloadPressed();
            Assert.AreEqual(1, _reloadCount);
        }

        private static float NormalizePitch(float eulerX)
        {
            return eulerX > 180f ? eulerX - 360f : eulerX;
        }

        private static void InvokePrivateLifecycle(object target, string methodName, params object[] args)
        {
            MethodInfo mi = target.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(mi, $"Lifecycle method '{methodName}' not found on {target.GetType().Name}.");
            mi.Invoke(target, args);
        }
    }
}
