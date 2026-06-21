using UnityEngine;

public static class AndroidMidiBridge
{
    private const string PluginClass = "com.example.midiplugin.AndroidMidiPlugin";

    public static void Init(string unityObjectName)
    {
        if (Application.platform != RuntimePlatform.Android)
        {
            Debug.Log("AndroidMidi: Unity editor or non-Android platform - skipping init.");
            return;
        }

        using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
        {
            var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity");
            using (var plugin = new AndroidJavaClass(PluginClass))
            {
                plugin.CallStatic("initMidi", activity, unityObjectName);
            }
        }
    }

    public static bool IsMidiConnected()
    {
        if (Application.platform != RuntimePlatform.Android)
        {
            return false;
        }

        using (var plugin = new AndroidJavaClass(PluginClass))
        {
            return plugin.CallStatic<bool>("isMidiConnected");
        }
    }

    public static string GetConnectionStatus()
    {
        if (Application.platform != RuntimePlatform.Android)
        {
            return "Editor";
        }

        using (var plugin = new AndroidJavaClass(PluginClass))
        {
            return plugin.CallStatic<string>("getConnectionStatus");
        }
    }
}
