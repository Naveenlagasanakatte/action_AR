using System.Collections;
using LightWars.Combat.Solo;
using LightWars.Core;
using LightWars.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace LightWars.Perf.PlayModeTests
{
    public class SoloArenaPlayModeTests
    {
        [UnityTest]
        [Category("PlayMode")]
        public IEnumerator SoloArena_BootsSpawnsFiresAndTransitionsToResults()
        {
            SceneManager.LoadScene(SceneNames.Bootstrap, LoadSceneMode.Single);
            yield return null;
            yield return null;

            // Bootstrap loader advances to MainMenu
            float timeout = 3.0f;
            while (SceneManager.GetActiveScene().name != SceneNames.MainMenu && timeout > 0f)
            {
                timeout -= Time.unscaledDeltaTime;
                yield return null;
            }
            Assert.AreEqual(SceneNames.MainMenu, SceneManager.GetActiveScene().name);
            Assert.IsNotNull(Bootstrap.Services);

            // Load SoloArena directly (same transition as MainMenu Play Solo button)
            SceneManager.LoadScene(SceneNames.SoloArena, LoadSceneMode.Single);
            yield return null;
            yield return null;

            SoloArenaController arena = Object.FindFirstObjectByType<SoloArenaController>();
            Assert.IsNotNull(arena, "SoloArenaController missing in SoloArena scene.");
            Assert.IsFalse(arena.IsArTrackingActive, "AR tracking must not be fabricated in Editor.");

            // Drive simulation deterministically past 3s countdown into Wave 1
            for (int i = 0; i < 8; i++) arena.StepSimulation(0.5f, false);
            Assert.AreEqual(RunState.Playing, arena.Run.State);
            Assert.Greater(arena.ActiveEnemyCount, 0);

            // Aim at an active drone and shoot via real FireController/SoloShotSink pipeline
            Camera cam = Camera.main;
            Assert.IsNotNull(cam);
            cam.transform.LookAt(arena.GetFirstActiveEnemyPosition());
            arena.StepSimulation(0.05f, true);
            Assert.AreEqual(11, arena.CurrentAmmo);
            Assert.Greater(arena.ShotSink.ShotsHit, 0);

            // End run -> persists result and transitions to Results scene
            arena.OnClickEndRun();
            yield return null;
            yield return null;

            Assert.AreEqual(SceneNames.Results, SceneManager.GetActiveScene().name);
            Assert.IsTrue(Bootstrap.Services.TryGet<ISoloRunResultStore>(out var store));
            Assert.IsTrue(store.LastResult.HasResult);
            Assert.AreEqual(1, store.LastResult.WaveReached);
            Assert.Greater(store.LastResult.Accuracy01, 0f);
        }

        [UnityTest]
        [Category("PlayMode")]
        public IEnumerator SoloArena_MouseLookAimHoldFireReleaseAndEndRun()
        {
            if (!Bootstrap.HasInstance)
            {
                SceneManager.LoadScene(SceneNames.Bootstrap, LoadSceneMode.Single);
                yield return null;
                yield return null;

                float timeout = 3.0f;
                while (SceneManager.GetActiveScene().name != SceneNames.MainMenu && timeout > 0f)
                {
                    timeout -= Time.unscaledDeltaTime;
                    yield return null;
                }
                Assert.AreEqual(SceneNames.MainMenu, SceneManager.GetActiveScene().name);
            }
            else
            {
                SceneManager.LoadScene(SceneNames.MainMenu, LoadSceneMode.Single);
                yield return null;
                yield return null;
            }
            Assert.IsNotNull(Bootstrap.Services);

            SceneManager.LoadScene(SceneNames.SoloArena, LoadSceneMode.Single);
            yield return null;
            yield return null;

            SoloArenaController arena = Object.FindFirstObjectByType<SoloArenaController>();
            DesktopMouseLookController mouseLook = Object.FindFirstObjectByType<DesktopMouseLookController>();
            HoldToFireButton holdFire = Object.FindFirstObjectByType<HoldToFireButton>();
            HudController hud = Object.FindFirstObjectByType<HudController>();
            Camera cam = Camera.main;

            Assert.IsNotNull(arena, "SoloArenaController missing.");
            Assert.IsNotNull(mouseLook, "DesktopMouseLookController missing in SoloArena.");
            Assert.IsNotNull(holdFire, "HoldToFireButton missing in SoloArena.");
            Assert.IsNotNull(hud, "HudController missing in SoloArena.");
            Assert.IsNotNull(cam, "Main Camera missing in SoloArena.");

            // Advance past 3s countdown into Wave 1
            for (int i = 0; i < 8; i++) arena.StepSimulation(0.5f, false);
            Assert.AreEqual(RunState.Playing, arena.Run.State);
            Assert.Greater(arena.ActiveEnemyCount, 0);

            // Compute mouse delta to rotate Main Camera toward the first active enemy via DesktopMouseLookController
            Vector3 toEnemy = (arena.GetFirstActiveEnemyPosition() - cam.transform.position).normalized;
            Quaternion targetRot = Quaternion.LookRotation(toEnemy);
            Vector3 targetEuler = targetRot.eulerAngles;
            float targetYaw = Mathf.Repeat(targetEuler.y, 360f);
            float targetPitch = targetEuler.x > 180f ? targetEuler.x - 360f : targetEuler.x;
            targetPitch = Mathf.Clamp(targetPitch, mouseLook.MinPitchDeg, mouseLook.MaxPitchDeg);

            float deltaYaw = Mathf.DeltaAngle(mouseLook.YawDeg, targetYaw);
            float deltaPitch = targetPitch - mouseLook.PitchDeg;
            var mouseDelta = new Vector2(
                deltaYaw / mouseLook.HorizontalSensitivity,
                -deltaPitch / mouseLook.VerticalSensitivity);
            mouseLook.ApplyLookDelta(mouseDelta);

            Assert.Greater(Vector3.Dot(cam.transform.forward, toEnemy), 0.999f,
                "DesktopMouseLookController did not align camera forward with target enemy.");

            // Hold fire via HoldToFireButton -> HudController -> EventBus -> SoloArenaController.Update -> FireController -> SoloShotSink
            var pd = new PointerEventData(EventSystem.current) { pointerId = 1 };
            holdFire.OnPointerDown(pd);
            Assert.IsTrue(holdFire.IsHeld);
            Assert.IsTrue(hud.IsFireHeld);

            yield return null;
            yield return null;

            Assert.AreEqual(1, arena.ShotSink.ShotsFired, "HoldToFireButton press did not fire through real Update path.");
            Assert.AreEqual(11, arena.CurrentAmmo);
            Assert.Greater(arena.ShotSink.ShotsHit, 0, "Mouse-look aimed shot did not hit the targeted enemy.");

            // Pulse Pistol is FireMode.Semi: holding past fireRateMs must NOT auto-repeat
            float holdElapsed = 0f;
            while (holdElapsed < 0.35f)
            {
                holdElapsed += Time.unscaledDeltaTime;
                yield return null;
            }
            Assert.AreEqual(1, arena.ShotSink.ShotsFired, "Semi-auto Pulse Pistol must not auto-repeat while held.");

            // Release button cleanly
            holdFire.OnPointerUp(pd);
            Assert.IsFalse(holdFire.IsHeld);
            Assert.IsFalse(hud.IsFireHeld);

            // Re-press and end run while held -> RunEndedEvent must release both HoldToFireButton and HudController synchronously
            holdFire.OnPointerDown(pd);
            Assert.IsTrue(holdFire.IsHeld);
            Assert.IsTrue(hud.IsFireHeld);

            arena.OnClickEndRun();
            Assert.IsFalse(holdFire.IsHeld, "HoldToFireButton must release on RunEndedEvent.");
            Assert.IsFalse(hud.IsFireHeld, "HudController must release on RunEndedEvent.");
            Assert.AreEqual(1, arena.ShotSink.ShotsFired, "No extra shots may fire when run ends.");

            yield return null;
            yield return null;

            Assert.AreEqual(SceneNames.Results, SceneManager.GetActiveScene().name);
        }
    }
}
