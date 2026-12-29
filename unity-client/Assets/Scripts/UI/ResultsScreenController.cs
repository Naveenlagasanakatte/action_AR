using LightWars.Core;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace LightWars.UI
{
    /// <summary>
    /// Displays the latest SoloArena match outcome and navigates back to MainMenu or SoloArena.
    /// </summary>
    public sealed class ResultsScreenController : MonoBehaviour
    {
        [SerializeField] private Text titleText;
        [SerializeField] private Text summaryText;
        private bool _transitioning;

        private void OnEnable()
        {
            _transitioning = false;
            RenderResult();
        }

        private void RenderResult()
        {
            if (Bootstrap.Services != null &&
                Bootstrap.Services.TryGet<ISoloRunResultStore>(out var store) &&
                store.LastResult.HasResult)
            {
                SoloRunResult r = store.LastResult;
                if (titleText != null) titleText.text = $"RUN {r.OutcomeLabel}";
                if (summaryText != null)
                {
                    summaryText.text =
                        $"Final Score: {r.FinalScore}\n" +
                        $"Wave Reached: {r.WaveReached}\n" +
                        $"Accuracy: {r.Accuracy01:P0}";
                }
                return;
            }

            if (titleText != null) titleText.text = "MATCH RESULTS";
            if (summaryText != null) summaryText.text = "No match result recorded yet.";
        }

        public void OnClickPlayAgain()
        {
            if (_transitioning) return;
            _transitioning = true;
            SceneManager.LoadScene(SceneNames.SoloArena, LoadSceneMode.Single);
        }

        public void OnClickMainMenu()
        {
            if (_transitioning) return;
            _transitioning = true;
            SceneManager.LoadScene(SceneNames.MainMenu, LoadSceneMode.Single);
        }
    }
}
