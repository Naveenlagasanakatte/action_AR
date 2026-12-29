using System;
using LightWars.Core;

namespace LightWars.Combat.Solo
{
    /// <summary>
    /// Solo run lifecycle: Ready -> Countdown (3s) -> Playing -> Paused -> GameOver -> Summary.
    /// Auto-pauses on app background, phone call, tracking lost > 2s, or low-light banner.
    /// </summary>
    public sealed class RunController
    {
        public const float CountdownSeconds = 3.0f;
        public const float TrackingLostPauseThresholdSec = 2.0f;

        private readonly EventBus _bus;
        private float _countdownTimer;
        private float _trackingLostTimer;
        private bool _ended;

        public RunState State { get; private set; } = RunState.Ready;
        public string PauseReason { get; private set; } = string.Empty;

        public RunController(EventBus bus) { _bus = bus; }

        public void StartRun()
        {
            if (State != RunState.Ready && State != RunState.GameOver && State != RunState.Summary) return;
            _ended = false;
            _countdownTimer = CountdownSeconds;
            SetState(RunState.Countdown, string.Empty);
        }

        public void Pause(string reason)
        {
            if (State != RunState.Playing && State != RunState.Countdown) return;
            SetState(RunState.Paused, reason);
        }

        public void Resume()
        {
            if (State != RunState.Paused) return;
            _trackingLostTimer = 0f;
            SetState(RunState.Playing, string.Empty);
        }

        public void OnAppBackgrounded(bool paused)
        {
            if (paused) Pause("App backgrounded");
        }

        public void OnLowLightChanged(bool isLowLight)
        {
            if (isLowLight) Pause("Low ambient light");
        }

        public void OnPlayerDied(int finalScore, int waveReached, float accuracy01)
        {
            if (_ended) return;
            _ended = true;
            SetState(RunState.GameOver, string.Empty);
            _bus?.Publish(new RunEndedEvent(finalScore, waveReached, accuracy01));
        }

        public void OnVictory(int finalScore, int waveReached, float accuracy01)
        {
            if (_ended) return;
            _ended = true;
            SetState(RunState.Summary, string.Empty);
            _bus?.Publish(new RunEndedEvent(finalScore, waveReached, accuracy01));
        }

        public void Tick(float dt, bool arIsTracking)
        {
            if (dt <= 0f) return;

            if (State == RunState.Countdown)
            {
                _countdownTimer -= dt;
                if (_countdownTimer <= 0f)
                {
                    SetState(RunState.Playing, string.Empty);
                }
                return;
            }

            if (State == RunState.Playing)
            {
                if (!arIsTracking)
                {
                    _trackingLostTimer += dt;
                    if (_trackingLostTimer >= TrackingLostPauseThresholdSec)
                    {
                        Pause("AR tracking lost");
                    }
                }
                else
                {
                    _trackingLostTimer = 0f;
                }
            }
        }

        private void SetState(RunState next, string reason)
        {
            State = next;
            PauseReason = reason ?? string.Empty;
            _bus?.Publish(new RunStateChangedEvent(State, PauseReason));
        }
    }
}
