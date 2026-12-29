using UnityEngine;

namespace LightWars.Core
{
    /// <summary>
    /// Registers foundational Core services at application startup.
    /// Guards against duplicate persistent instances across scene transitions.
    /// </summary>
    public sealed class Bootstrap : MonoBehaviour
    {
        private static Bootstrap _instance;

        public static ServiceLocator Services { get; private set; }
        public static bool HasInstance => _instance != null;

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Log.Warning("Bootstrap", "Duplicate Bootstrap detected; destroying duplicate instance.");
                Destroy(gameObject);
                return;
            }

            _instance = this;
            Application.targetFrameRate = 60;
            DontDestroyOnLoad(gameObject);

            if (Services == null)
            {
                Services = new ServiceLocator();
            }
            EnsureCoreServices(Services);

            Log.Info("Bootstrap", "Core services initialized (60 FPS target).");
        }

        public static void EnsureCoreServices(ServiceLocator locator)
        {
            if (locator == null) return;
            if (!locator.TryGet<EventBus>(out _))
            {
                locator.Register(new EventBus());
            }
            if (!locator.TryGet<ISoloRunResultStore>(out _))
            {
                locator.Register<ISoloRunResultStore>(new SoloRunResultStore());
            }
        }

        private void OnDestroy()
        {
            if (_instance != this) return;
            Services?.Clear();
            Services = null;
            _instance = null;
        }
    }
}
