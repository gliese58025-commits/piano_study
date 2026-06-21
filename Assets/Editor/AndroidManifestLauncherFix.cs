using System.IO;
using System.Xml;
using UnityEditor.Android;

public sealed class AndroidManifestLauncherFix : IPostGenerateGradleAndroidProject
{
    private const string AndroidNamespace = "http://schemas.android.com/apk/res/android";
    private const string UnityPlayerActivityName = "com.unity3d.player.UnityPlayerGameActivity";
    private const string RequiredTheme = "@style/BaseUnityGameActivityTheme";
    private const string RequiredOrientation = "landscape";

    public int callbackOrder => 0;

    public void OnPostGenerateGradleAndroidProject(string path)
    {
        var manifestPath = Path.Combine(path, "src", "main", "AndroidManifest.xml");
        if (!File.Exists(manifestPath))
        {
            return;
        }

        var document = new XmlDocument();
        document.PreserveWhitespace = true;
        document.Load(manifestPath);

        var activities = document.GetElementsByTagName("activity");
        foreach (XmlNode activityNode in activities)
        {
            if (activityNode is not XmlElement activity)
            {
                continue;
            }

            var activityName = activity.GetAttribute("name", AndroidNamespace);
            if (activityName != UnityPlayerActivityName)
            {
                continue;
            }

            activity.SetAttribute("enabled", AndroidNamespace, "true");
            activity.SetAttribute("theme", AndroidNamespace, RequiredTheme);
            activity.SetAttribute("screenOrientation", AndroidNamespace, RequiredOrientation);
            document.Save(manifestPath);
            return;
        }
    }
}