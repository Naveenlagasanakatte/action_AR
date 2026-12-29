using LightWars.Core;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace LightWars.UI
{
    /// <summary>
    /// Minimal placeholder Main Menu controller routing into SoloArena.
    /// </summary>
    public sealed class MainMenuController : MonoBehaviour
    {
        [SerializeField] private Text statusText;
        private bool _transitioning;

        private void OnEnable()
        {
            _transitioning = false;
            if (statusText != null)
            {
                statusText.text = Application.isEditor
                    ? "Placeholder Menu — Editor mode (AR hardware optional)"
                    : "Placeholder Menu — Solo Mode Ready";
            }
        }

        public void OnClickPlaySolo()
        {
            if (_transitioning) return;
            _transitioning = true;
            Log.Info("UI", "MainMenu -> SoloArena");
            SceneManager.LoadScene(SceneNames.SoloArena, LoadSceneMode.Single);
        }
    }
}
