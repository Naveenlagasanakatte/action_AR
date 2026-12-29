using System;
using LightWars.AR.Permissions;
using LightWars.AR.Session;
using LightWars.Core;
using NUnit.Framework;
using UnityEngine.XR.ARFoundation;

namespace LightWars.AR.Tests
{
    public class ARSessionGateTests
    {
        private sealed class FakeARProvider : IARSessionProvider
        {
            public ARAvailability Availability { get; set; } = ARAvailability.Ready;
            public ARSessionState SessionState { get; set; } = ARSessionState.Ready;
            public string NotTrackingReasonText { get; set; } = "InsufficientFeatures";
            public bool InstallResult { get; set; } = true;
            public bool SessionEnabled { get; private set; }

            public void CheckAvailability(Action<ARAvailability> onCompleted) => onCompleted(Availability);
            public void Install(Action<bool> onCompleted) => onCompleted(InstallResult);
            public void SetSessionEnabled(bool enabled) => SessionEnabled = enabled;
        }

        private sealed class FakePermProvider : ICameraPermissionProvider
        {
            public PermissionState State { get; set; } = PermissionState.Granted;
            public PermissionState RequestResult { get; set; } = PermissionState.Granted;
            public bool OpenedSettings { get; private set; }

            public PermissionState GetCameraPermissionState() => State;
            public void RequestCameraPermission(Action<PermissionState> onCompleted) => onCompleted(RequestResult);
            public void OpenAppSettings() => OpenedSettings = true;
        }

        [Test]
        public void Gate_TransitionsThroughUnsupportedNeedsInstallDeniedAndTracking()
        {
            var bus = new EventBus();
            var ar = new FakeARProvider();
            var perm = new FakePermProvider();
            var gate = new ARSessionGate(ar, perm, bus);

            // Unsupported
            ar.Availability = ARAvailability.Unsupported;
            gate.Begin();
            Assert.AreEqual(ARGateState.Unsupported, gate.CurrentState);
            Assert.IsFalse(ar.SessionEnabled);

            // NeedsInstall -> Installing -> Ready
            ar.Availability = ARAvailability.NeedsInstall;
            gate.Begin();
            Assert.AreEqual(ARGateState.NeedsInstall, gate.CurrentState);
            gate.RequestInstall();
            Assert.AreEqual(ARGateState.Ready, gate.CurrentState);
            Assert.IsTrue(ar.SessionEnabled);

            // Tracking -> Lost -> Tracking
            ar.SessionState = ARSessionState.SessionTracking;
            gate.UpdateTracking();
            Assert.AreEqual(ARGateState.Tracking, gate.CurrentState);

            ar.SessionState = ARSessionState.SessionInitializing;
            gate.UpdateTracking();
            Assert.AreEqual(ARGateState.Lost, gate.CurrentState);
        }

        [Test]
        public void Gate_HandlesPermissionDeniedAndResume()
        {
            var bus = new EventBus();
            var ar = new FakeARProvider { Availability = ARAvailability.Ready };
            var perm = new FakePermProvider { State = PermissionState.Unknown, RequestResult = PermissionState.Denied };
            var gate = new ARSessionGate(ar, perm, bus);

            gate.Begin();
            Assert.AreEqual(ARGateState.PermissionDenied, gate.CurrentState);
            Assert.IsFalse(ar.SessionEnabled);

            gate.OpenSettings();
            Assert.IsTrue(perm.OpenedSettings);

            // User grants permission in Settings and returns
            perm.State = PermissionState.Granted;
            gate.OnAppResumed();
            Assert.AreEqual(ARGateState.Ready, gate.CurrentState);
            Assert.IsTrue(ar.SessionEnabled);
        }
    }
}
