using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace LightWars.Combat.Editor
{
    /// <summary>
    /// Generates original CC0 procedural placeholder WAV clips (noise bursts, sine sweeps, decay envelopes)
    /// so Light Wars AR has zero third-party copyrighted audio.
    /// </summary>
    public static class ProceduralAudioGenerator
    {
        private const int SampleRate = 44100;
        private const string OutputDir = "Assets/Audio/Generated";

        [MenuItem("LightWars/Generate Procedural Audio")]
        public static void GenerateAll()
        {
            Directory.CreateDirectory(OutputDir);
            WriteWav(Path.Combine(OutputDir, "sfx_shot_transient.wav"), GenerateSweep(0.06f, 1800f, 320f, 0.8f));
            WriteWav(Path.Combine(OutputDir, "sfx_shot_body.wav"), GenerateSweep(0.14f, 420f, 110f, 0.7f));
            WriteWav(Path.Combine(OutputDir, "sfx_shot_tail.wav"), GenerateNoiseDecay(0.28f, 0.45f));
            WriteWav(Path.Combine(OutputDir, "sfx_dry_fire.wav"), GenerateSweep(0.03f, 2400f, 1200f, 0.5f));
            WriteWav(Path.Combine(OutputDir, "sfx_reload_out.wav"), GenerateSweep(0.08f, 600f, 260f, 0.6f));
            WriteWav(Path.Combine(OutputDir, "sfx_reload_in.wav"), GenerateSweep(0.08f, 280f, 750f, 0.6f));
            WriteWav(Path.Combine(OutputDir, "sfx_reload_chamber.wav"), GenerateSweep(0.10f, 900f, 1400f, 0.65f));
            AssetDatabase.Refresh();
            Debug.Log($"[LightWars] Generated procedural CC0 WAV clips in {OutputDir}");
        }

        private static float[] GenerateSweep(float durationSec, float fStart, float fEnd, float gain)
        {
            int count = Mathf.RoundToInt(SampleRate * durationSec);
            float[] samples = new float[count];
            double phase = 0.0;
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / count;
                float freq = Mathf.Lerp(fStart, fEnd, t);
                float env = Mathf.Pow(1f - t, 2f);
                phase += (2.0 * Math.PI * freq) / SampleRate;
                samples[i] = (float)Math.Sin(phase) * env * gain;
            }
            return samples;
        }

        private static float[] GenerateNoiseDecay(float durationSec, float gain)
        {
            int count = Mathf.RoundToInt(SampleRate * durationSec);
            float[] samples = new float[count];
            var rng = new System.Random(42);
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / count;
                float env = Mathf.Pow(1f - t, 2.5f);
                samples[i] = ((float)rng.NextDouble() * 2f - 1f) * env * gain;
            }
            return samples;
        }

        private static void WriteWav(string path, float[] samples)
        {
            using var fs = new FileStream(path, FileMode.Create);
            using var bw = new BinaryWriter(fs);
            int byteCount = samples.Length * 2;
            bw.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
            bw.Write(36 + byteCount);
            bw.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));
            bw.Write(16);
            bw.Write((short)1);
            bw.Write((short)1);
            bw.Write(SampleRate);
            bw.Write(SampleRate * 2);
            bw.Write((short)2);
            bw.Write((short)16);
            bw.Write(System.Text.Encoding.ASCII.GetBytes("data"));
            bw.Write(byteCount);
            for (int i = 0; i < samples.Length; i++)
            {
                short s = (short)Mathf.Clamp(Mathf.RoundToInt(samples[i] * 32767f), -32768, 32767);
                bw.Write(s);
            }
        }
    }
}
