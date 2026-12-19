using UnityEngine;

namespace LightWars.Core
{
    /// <summary>
    /// Registers foundational Core services at application startup.
    /// </summary>
    public sealed class Bootstrap : MonoBehaviour
    {
        public static ServiceLocator Services { get; private set; }

        private void Awake()
        {
            Application.targetFrameRate = 60;
            DontDestroyOnLoad(gameObject);

            Services = new ServiceLocator();
            Services.Register(new EventBus());

            Log.Info("Bootstrap", "Core services initialized (60 FPS target).");
        }

        private void OnDestroy()
        {
            Services?.Clear();
            Services = null;
        }
    }
}
