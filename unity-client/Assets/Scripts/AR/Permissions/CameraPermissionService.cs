using System;
using System.Collections;
using LightWars.Core;
using UnityEngine;
#if UNITY_ANDROID
using UnityEngine.Android;
#endif

namespace LightWars.AR.Permissions
{
    public interface ICameraPermissionProvider
    {
        PermissionState GetCameraPermissionState();
        void RequestCameraPermission(Action<PermissionState> onCompleted);
        void OpenAppSettings();
    }

    public sealed class UnityCameraPermissionProvider : ICameraPermissionProvider
    {
#if UNITY_ANDROID || UNITY_IOS
        private bool _requestedOnce;
#endif

        public PermissionState GetCameraPermissionState()
        {
#if UNITY_ANDROID
            if (Permission.HasUserAuthorizedPermission(Permission.Camera))
            {
                return PermissionState.Granted;
            }
            return _requestedOnce ? PermissionState.Denied : PermissionState.Unknown;
#elif UNITY_IOS
            if (Application.HasUserAuthorization(UserAuthorization.WebCam))
            {
                return PermissionState.Granted;
            }
            return _requestedOnce ? PermissionState.Denied : PermissionState.Unknown;
#else
            return PermissionState.Granted;
#endif
        }

        public void RequestCameraPermission(Action<PermissionState> onCompleted)
        {
#if UNITY_ANDROID || UNITY_IOS
            _requestedOnce = true;
#endif
#if UNITY_ANDROID
            var callbacks = new PermissionCallbacks();
            callbacks.PermissionGranted += _ => onCompleted?.Invoke(PermissionState.Granted);
            callbacks.PermissionDenied += _ => onCompleted?.Invoke(PermissionState.Denied);
            callbacks.PermissionDeniedAndDontAskAgain += _ => onCompleted?.Invoke(PermissionState.DeniedPermanently);
            Permission.RequestUserPermission(Permission.Camera, callbacks);
#elif UNITY_IOS
            if (Application.HasUserAuthorization(UserAuthorization.WebCam))
            {
                onCompleted?.Invoke(PermissionState.Granted);
            }
            else
            {
                onCompleted?.Invoke(PermissionState.Denied);
            }
#else
            onCompleted?.Invoke(PermissionState.Granted);
#endif
        }

        public void OpenAppSettings()
        {
#if UNITY_ANDROID
            try
            {
                using var unityClass = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var currentActivity = unityClass.GetStatic<AndroidJavaObject>("currentActivity");
                string pkg = currentActivity.Call<string>("getPackageName");
                using var uriClass = new AndroidJavaClass("android.net.Uri");
                using var uri = uriClass.CallStatic<AndroidJavaObject>("fromParts", "package", pkg, null);
                using var intent = new AndroidJavaObject("android.content.Intent", "android.settings.APPLICATION_DETAILS_SETTINGS", uri);
                currentActivity.Call("startActivity", intent);
            }
            catch (Exception ex)
            {
                Log.Warning("Permissions", $"Failed to open Android settings: {ex.Message}");
            }
#elif UNITY_IOS
            Application.OpenURL("app-settings:");
#endif
        }
    }
}
