using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LightWars.Core
{
    /// <summary>
    /// Advances from Bootstrap to MainMenu once persistent Core services are initialized.
    /// </summary>
    public sealed class BootstrapSceneLoader : MonoBehaviour
    {
        [SerializeField] private string nextSceneName = SceneNames.MainMenu;
        private bool _loadTriggered;

        private IEnumerator Start()
        {
            // Wait one frame so Bootstrap.Awake completes across all root objects.
            yield return null;
            LoadNextScene();
        }

        public void LoadNextScene()
        {
            if (_loadTriggered || string.IsNullOrEmpty(nextSceneName)) return;
            _loadTriggered = true;
            Log.Info("Bootstrap", $"Transitioning to {nextSceneName}.");
            SceneManager.LoadScene(nextSceneName, LoadSceneMode.Single);
        }
    }
}
