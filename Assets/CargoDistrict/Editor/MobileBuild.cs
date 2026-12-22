using System;
using System.IO;
using System.Linq;
using CargoDistrict.Game.UI;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace CargoDistrict.EditorTools
{
    /// <summary>
    /// Telefon sürümleri. Menü: Cargo District → Mobil.
    /// iOS: Windows'ta yalnızca Xcode projesi çıkar; iPhone'a kurmak için bir Mac'te Xcode ile açılıp imzalanır.
    /// </summary>
    static class MobileBuild
    {
        const string AppId = "com.mighthawk.cargodistrict", Name = "Cargo District", Version = "3.44.0", Menu = "Cargo District/Mobil/";
        const int BuildNo = 34400;
        /// <summary>Unity 6000.7 bundan düşüğünü kabul etmiyor.</summary>
        const string MinIos = "16.0";

        [MenuItem(Menu + "Mobil ayarları uygula")]
        static void Settings()
        {
            PlayerSettings.bundleVersion = Version;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToPortrait = PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = PlayerSettings.allowedAutorotateToLandscapeRight = true;

            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.iOS, AppId);
            PlayerSettings.iOS.targetOSVersionString = MinIos;
            PlayerSettings.iOS.buildNumber = BuildNo.ToString();
            PlayerSettings.iOS.sdkVersion = iOSSdkVersion.DeviceSDK;
            PlayerSettings.iOS.targetDevice = iOSTargetDevice.iPhoneAndiPad;
            PlayerSettings.iOS.requiresFullScreen = true;
            PlayerSettings.iOS.deferSystemGesturesMode = UnityEngine.iOS.SystemGestureDeferMode.BottomEdge; // alttan kaydırınca oyun hemen kapanmasın
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.iOS, ScriptingImplementation.IL2CPP);

            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, AppId);
            PlayerSettings.Android.bundleVersionCode = BuildNo;
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            AssetDatabase.SaveAssets();
        }

        [MenuItem(Menu + "Android APK çıkar")]
        static void Android() { EditorUserBuildSettings.buildAppBundle = false; Build(BuildTarget.Android, "Android/CargoDistrict.apk"); }

        [MenuItem(Menu + "iOS Xcode projesi çıkar")]
        static void IOS() => Build(BuildTarget.iOS, "iOS_Xcode");

        static void Build(BuildTarget target, string path)
        {
            Settings();
            var root = Environment.GetEnvironmentVariable("CD_OUT"); if (string.IsNullOrEmpty(root)) root = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Builds"));
            var output = Path.Combine(root, path); Directory.CreateDirectory(Path.GetDirectoryName(output));
            // Telefondaki ad "Cargo District"; proje adı değişmez, yoksa bilgisayardaki kayıtların yeri değişir.
            var old = PlayerSettings.productName; BuildReport report;
            try
            {
                PlayerSettings.productName = Name;
                report = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(), target = target, targetGroup = BuildPipeline.GetBuildTargetGroup(target), locationPathName = output });
            }
            finally { PlayerSettings.productName = old; AssetDatabase.SaveAssets(); }
            var ok = report.summary.result == BuildResult.Succeeded;
            Debug.Log($"DERLEME {target} {report.summary.result} hata={report.summary.totalErrors} süre={report.summary.totalTime.TotalSeconds:0} sn: {output}");
            if (Application.isBatchMode) { if (!ok) EditorApplication.Exit(5); }
            else if (ok) EditorUtility.RevealInFinder(output);
        }

        // ------------------------------------------------------------------ editörde telefon düzenini deneme
        const string Key = "CargoDistrict.Phone", Preview = Menu + "Telefon görünümünü dene";

        [InitializeOnLoadMethod]
        static void Restore() { if (SessionState.GetBool(Key, false)) Apply(true); }

        [MenuItem(Preview)]
        static void Toggle()
        {
            var on = !SessionState.GetBool(Key, false); SessionState.SetBool(Key, on); Apply(on);
            if (on) PlayModeWindow.SetCustomRenderingResolution(2532, 1170, "Cargo District telefon");
            else PlayModeWindow.SetCustomRenderingResolution(1920, 1080, "Cargo District");
        }

        [MenuItem(Preview, true)]
        static bool Check() { UnityEditor.Menu.SetChecked(Preview, SessionState.GetBool(Key, false)); return !EditorApplication.isPlaying; }

        static void Apply(bool on) { Phone.Force = on; Phone.ForcedSafe = on ? new Rect(0.056f, 0.054f, 0.888f, 0.946f) : new Rect(0, 0, 1, 1); }
    }
}
