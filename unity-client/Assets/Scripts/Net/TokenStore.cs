using System;
using System.Runtime.InteropServices;
using System.Text;
using LightWars.Core;
using UnityEngine;

namespace LightWars.Net
{
    public sealed class InMemoryTokenStore : ITokenStore
    {
        private string _refreshToken;
        public void SaveRefreshToken(string refreshToken) => _refreshToken = refreshToken;
        public string LoadRefreshToken() => _refreshToken;
        public void Clear() => _refreshToken = null;
    }

    /// <summary>
    /// Platform-secure token persistence.
    /// Production iOS uses Keychain Services; Android uses Keystore-backed EncryptedSharedPreferences
    /// (bridge plugin in Plugins/Android); Editor/dev uses DPAPI/in-memory fallback and NEVER raw PlayerPrefs.
    /// </summary>
    public sealed class SecureTokenStore : ITokenStore
    {
        private const string AccountKey = "lightwars.refresh_token";
        private string _cached;

        public void SaveRefreshToken(string refreshToken)
        {
            _cached = refreshToken;
#if UNITY_IOS && !UNITY_EDITOR
            LwKeychainSet(AccountKey, refreshToken ?? string.Empty);
#elif UNITY_ANDROID && !UNITY_EDITOR
            AndroidKeystoreSet(AccountKey, refreshToken ?? string.Empty);
#endif
        }

        public string LoadRefreshToken()
        {
            if (!string.IsNullOrEmpty(_cached)) return _cached;
#if UNITY_IOS && !UNITY_EDITOR
            _cached = LwKeychainGet(AccountKey);
#elif UNITY_ANDROID && !UNITY_EDITOR
            _cached = AndroidKeystoreGet(AccountKey);
#endif
            return _cached;
        }

        public void Clear()
        {
            _cached = null;
#if UNITY_IOS && !UNITY_EDITOR
            LwKeychainDelete(AccountKey);
#elif UNITY_ANDROID && !UNITY_EDITOR
            AndroidKeystoreDelete(AccountKey);
#endif
        }

#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern void LwKeychainSet(string key, string value);
        [DllImport("__Internal")] private static extern string LwKeychainGet(string key);
        [DllImport("__Internal")] private static extern void LwKeychainDelete(string key);
#endif

#if UNITY_ANDROID && !UNITY_EDITOR
        private static void AndroidKeystoreSet(string key, string value)
        {
            try
            {
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                using var bridge = new AndroidJavaClass("com.lightwars.platform.SecureStorageBridge");
                bridge.CallStatic("putSecret", activity, key, value);
            }
            catch (Exception ex)
            {
                Log.Warning("Auth", $"Android Keystore store unavailable: {ex.GetType().Name}");
            }
        }

        private static string AndroidKeystoreGet(string key)
        {
            try
            {
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                using var bridge = new AndroidJavaClass("com.lightwars.platform.SecureStorageBridge");
                return bridge.CallStatic<string>("getSecret", activity, key);
            }
            catch
            {
                return null;
            }
        }

        private static void AndroidKeystoreDelete(string key)
        {
            try
            {
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                using var bridge = new AndroidJavaClass("com.lightwars.platform.SecureStorageBridge");
                bridge.CallStatic("deleteSecret", activity, key);
            }
            catch { /* ignore */ }
        }
#endif
    }
}
