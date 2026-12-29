using LightWars.Core;
using NUnit.Framework;
using UnityEngine;

namespace LightWars.Combat.Solo.Tests
{
    public class DroneStateMachineTests
    {
        private sealed class FakeLOS : ILineOfSight
        {
            public bool Clear { get; set; } = true;
            public bool HasClearLineOfSight(Vector3 fromWorld, Vector3 toWorld) => Clear;
        }

        [Test]
        public void DroneAI_EnforcesMinTelegraphAttackTokensAndTrackingPause()
        {
            var def = DroneDefinition.CreateRuntimePreset(DroneKind.Gunner);
            var tokens = new AttackTokenPool(2);
            var los = new FakeLOS { Clear = true };

            // Extreme difficulty scaling (0.1x) must still clamp telegraph >= 0.5s
            var d1 = new DroneStateMachine(def, tokens, los, telegraphScale: 0.1f);
            var d2 = new DroneStateMachine(def, tokens, los, telegraphScale: 0.1f);
            var d3 = new DroneStateMachine(def, tokens, los, telegraphScale: 0.1f);

            Assert.GreaterOrEqual(d1.TelegraphDurationSec, DroneStateMachine.MinFairTelegraphSec);

            // Invalid transition from Dead
            d1.TryTransitionTo(DroneAIState.Dying);
            d1.TryTransitionTo(DroneAIState.Dead);
            Assert.IsFalse(d1.TryTransitionTo(DroneAIState.Patrol));

            // Token pool cap = 2
            Assert.IsTrue(tokens.TryAcquire());
            Assert.IsTrue(tokens.TryAcquire());
            Assert.IsFalse(tokens.TryAcquire());

            // Tracking lost pauses Spawning -> Patrol transition
            d2.Tick(1.0f, Vector3.forward * 3f, Vector3.zero, arIsTracking: false);
            Assert.AreEqual(DroneAIState.Spawning, d2.State);

            d2.Tick(0.5f, Vector3.forward * 3f, Vector3.zero, arIsTracking: true);
            Assert.AreEqual(DroneAIState.Patrol, d2.State);

            Object.DestroyImmediate(def);
        }

        [Test]
        public void BoltHitOnPlayer_Respects035MeterRadius()
        {
            Assert.IsTrue(DroneStateMachine.DoesBoltHitPlayer(
                new Vector3(0f, 0f, 2f), new Vector3(0f, 0f, -2f), new Vector3(0.30f, 0f, 0f)));
            Assert.IsFalse(DroneStateMachine.DoesBoltHitPlayer(
                new Vector3(0f, 0f, 2f), new Vector3(0f, 0f, -2f), new Vector3(0.45f, 0f, 0f)));
        }
    }
}
