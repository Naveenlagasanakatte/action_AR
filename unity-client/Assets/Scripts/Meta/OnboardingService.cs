using System;
using LightWars.Core;

namespace LightWars.Meta
{
    /// <summary>
    /// 8-stage modular first-run onboarding state machine with persistence, skip, and restart.
    /// </summary>
    public sealed class OnboardingService
    {
        private const string CompletedKey = "lw.onboarding.completed";
        private readonly ISettingsStorage _storage;
        private readonly EventBus _bus;

        public OnboardingStage CurrentStage { get; private set; } = OnboardingStage.Welcome;
        public bool IsCompleted { get; private set; }
        public bool IsFirstRun => !IsCompleted;

        public OnboardingService(ISettingsStorage storage, EventBus bus)
        {
            _storage = storage ?? throw new ArgumentNullException(nameof(storage));
            _bus = bus;
            IsCompleted = _storage.LoadInt(CompletedKey, 0) == 1;
        }

        public void AdvanceStage()
        {
            if (IsCompleted) return;
            if (CurrentStage < OnboardingStage.Completion)
            {
                CurrentStage = (OnboardingStage)((byte)CurrentStage + 1);
                _bus?.Publish(new OnboardingStageChangedEvent(CurrentStage, false));
            }
            else
            {
                Complete();
            }
        }

        public void Complete()
        {
            IsCompleted = true;
            CurrentStage = OnboardingStage.Completion;
            _storage.SaveInt(CompletedKey, 1);
            _bus?.Publish(new OnboardingStageChangedEvent(CurrentStage, true));
        }

        public void Skip()
        {
            Complete();
        }

        public void Restart()
        {
            IsCompleted = false;
            CurrentStage = OnboardingStage.Welcome;
            _storage.SaveInt(CompletedKey, 0);
            _bus?.Publish(new OnboardingStageChangedEvent(CurrentStage, false));
        }
    }
}
