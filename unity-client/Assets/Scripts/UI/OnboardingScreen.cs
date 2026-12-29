using LightWars.Core;
using UnityEngine;
using UnityEngine.UI;

namespace LightWars.UI
{
    public sealed class OnboardingScreen : MonoBehaviour
    {
        [SerializeField] private Text stageTitleText;
        [SerializeField] private Text stageBodyText;
        [SerializeField] private Button nextButton;
        [SerializeField] private Button skipButton;

        private EventBus _bus;
        private INavigationService _nav;

        private static readonly string[] Titles =
        {
            "1/8 Welcome to Light Wars AR",
            "2/8 Camera Permission",
            "3/8 AR Tracking Setup",
            "4/8 Safe Play Area",
            "5/8 Blaster & Controls",
            "6/8 Practice Drone Drill",
            "7/8 Multiplayer Overview",
            "8/8 Ready for Action"
        };

        private static readonly string[] Bodies =
        {
            "Turn your physical space into a futuristic AR laser-tag arena.",
            "Camera access is used strictly on-device for AR tracking and person detection.",
            "Sweep your phone slowly toward a well-lit floor or surface to lock tracking.",
            "Stay clear of roads, stairs, balconies, and fragile objects. Never run while aiming.",
            "Aim with the center reticle, tap Fire to shoot, Reload to replenish, and trigger Tacticals.",
            "In Solo mode, watch for red telegraph lines and sidestep incoming drone bolts.",
            "Play 2-4 player Free-for-All or 3v3 Teams via room codes or QR.",
            "Tutorial complete! You can replay this guide anytime from Settings."
        };

        private int _stageIdx;

        private void Awake()
        {
            _bus = Bootstrap.Services?.Get<EventBus>();
            Bootstrap.Services?.TryGet<INavigationService>(out _nav);
        }

        private void OnEnable()
        {
            _bus.Subscribe<OnboardingStageChangedEvent>(OnStageChanged);
            RenderStage(0);
        }

        private void OnDisable()
        {
            _bus.Unsubscribe<OnboardingStageChangedEvent>(OnStageChanged);
        }

        public void OnClickNext()
        {
            if (_stageIdx < Titles.Length - 1)
            {
                RenderStage(_stageIdx + 1);
            }
            else
            {
                OnClickSkipOrFinish();
            }
        }

        public void OnClickSkipOrFinish()
        {
            _nav?.ClearTo(ScreenId.HomeHub);
        }

        private void OnStageChanged(OnboardingStageChangedEvent evt)
        {
            RenderStage((int)evt.Stage);
            if (evt.Completed)
            {
                _nav?.ClearTo(ScreenId.HomeHub);
            }
        }

        private void RenderStage(int idx)
        {
            _stageIdx = Mathf.Clamp(idx, 0, Titles.Length - 1);
            if (stageTitleText != null) stageTitleText.text = Titles[_stageIdx];
            if (stageBodyText != null) stageBodyText.text = Bodies[_stageIdx];
        }
    }
}
