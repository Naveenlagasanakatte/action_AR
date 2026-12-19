using System.Diagnostics;
using UnityEngine;

namespace LightWars.Core
{
    public enum LogLevel
    {
        Debug = 0,
        Info = 1,
        Warning = 2,
        Error = 3
    }

    /// <summary>
    /// Lightweight logger wrapper with compile-time stripping of Debug/Info logs in release builds.
    /// </summary>
    public static class Log
    {
        public static LogLevel MinimumLevel { get; set; } = LogLevel.Debug;

        [Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]
        public static void Debug(string tag, string message)
        {
            if (MinimumLevel <= LogLevel.Debug)
            {
                UnityEngine.Debug.Log($"[{tag}] {message}");
            }
        }

        [Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]
        public static void Info(string tag, string message)
        {
            if (MinimumLevel <= LogLevel.Info)
            {
                UnityEngine.Debug.Log($"[{tag}] {message}");
            }
        }

        public static void Warning(string tag, string message)
        {
            if (MinimumLevel <= LogLevel.Warning)
            {
                UnityEngine.Debug.LogWarning($"[{tag}] {message}");
            }
        }

        public static void Error(string tag, string message)
        {
            if (MinimumLevel <= LogLevel.Error)
            {
                UnityEngine.Debug.LogError($"[{tag}] {message}");
            }
        }
    }
}
