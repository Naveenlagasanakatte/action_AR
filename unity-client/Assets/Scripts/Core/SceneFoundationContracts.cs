namespace LightWars.Core
{
    /// <summary>
    /// Canonical scene names matching EditorBuildSettings order for the initial scene flow.
    /// </summary>
    public static class SceneNames
    {
        public const string Bootstrap = "Bootstrap";
        public const string MainMenu = "MainMenu";
        public const string SoloArena = "SoloArena";
        public const string Results = "Results";
    }

    public readonly struct SoloRunResult
    {
        public readonly bool HasResult;
        public readonly int FinalScore;
        public readonly int WaveReached;
        public readonly float Accuracy01;
        public readonly string OutcomeLabel;

        public SoloRunResult(int finalScore, int waveReached, float accuracy01, string outcomeLabel)
        {
            HasResult = true;
            FinalScore = finalScore;
            WaveReached = waveReached;
            Accuracy01 = accuracy01;
            OutcomeLabel = string.IsNullOrEmpty(outcomeLabel) ? "COMPLETED" : outcomeLabel;
        }
    }

    public interface ISoloRunResultStore
    {
        SoloRunResult LastResult { get; }
        void SetResult(in SoloRunResult result);
        void Clear();
    }

    public sealed class SoloRunResultStore : ISoloRunResultStore
    {
        public SoloRunResult LastResult { get; private set; }

        public void SetResult(in SoloRunResult result)
        {
            LastResult = result;
        }

        public void Clear()
        {
            LastResult = default;
        }
    }
}
