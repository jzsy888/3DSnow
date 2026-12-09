using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SnowGame.Prototype.Editor
{
    public static class PrototypeBuild
    {
        public const string ScenePath = "Assets/_Project/Scenes/PrototypeSlope.unity";
        public const string M1ScenePath = "Assets/_Project/Scenes/MountainSkills.unity";
        public const string FreestyleScenePath = "Assets/_Project/Scenes/FreestyleSlice.unity";
        public const string TimeRideScenePath = "Assets/_Project/Scenes/TimeRide.unity";
        [MenuItem("SnowGame/Open Time Ride")]
        public static void OpenTimeRide()
        {
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(TimeRideScenePath);
        }
        [MenuItem("SnowGame/Open Freestyle Slice")]
        public static void OpenFreestyle()
        {
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(FreestyleScenePath);
        }
        [MenuItem("SnowGame/Open M1 Skills")]
        public static void OpenSkills()
        {
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(M1ScenePath);
        }
        [MenuItem("SnowGame/Open M0 Prototype")]
        public static void Open()
        {
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(ScenePath);
        }
        [MenuItem("SnowGame/Build Windows Time Ride")]
        public static void WindowsTimeRide() { Build(BuildTarget.StandaloneWindows64, "Builds/Windows-TimeRide/3dSnow.exe", TimeRideScenePath); }
        [MenuItem("SnowGame/Build Windows M0")]
        public static void Windows() { Build(BuildTarget.StandaloneWindows64, "Builds/Windows/3dSnow.exe"); }
        [MenuItem("SnowGame/Build Android M0")]
        public static void Android() { Build(BuildTarget.Android, "Builds/Android/3dSnow.apk"); }
        [MenuItem("SnowGame/Build Android M1 APK")]
        public static void AndroidSkills()
        {
            RiderArtPipeline.Setup();
            PlayerSettings.productName = "3dSnow";
            PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, "com.snowgame.snow3d");
            PlayerSettings.bundleVersion = "0.2.1";
            PlayerSettings.Android.bundleVersionCode = 3;
            PlayerSettings.Android.useCustomKeystore = false;
            PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARMv7 | AndroidArchitecture.ARM64;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
            EditorUserBuildSettings.buildAppBundle = false;
            Build(BuildTarget.Android, "Builds/Android/3dSnow-M1-0.2.1.apk", M1ScenePath);
        }
        [MenuItem("SnowGame/Build Android Freestyle APK")]
        public static void AndroidFreestyle()
        {
            BuildAndroidRide(FreestyleScenePath, "Freestyle", "0.3.12", 16);
        }
        [MenuItem("SnowGame/Build Android Time Ride APK")]
        public static void AndroidTimeRide()
        {
            BuildAndroidRide(TimeRideScenePath, "TimeRide", "0.3.13", 17);
        }
        static void BuildAndroidRide(string scene, string label, string version, int versionCode)
        {
            if (!Resources.Load<GameObject>("FreestyleRider") || !Resources.Load<Mesh>("FreestyleRiderRightFoot"))
                throw new InvalidOperationException("Rebuild the Freestyle Rider assets before building the APK.");
            PlayerSettings.productName = "3dSnow";
            PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, "com.snowgame.snow3d");
            PlayerSettings.bundleVersion = version;
            PlayerSettings.Android.bundleVersionCode = versionCode;
            PlayerSettings.Android.useCustomKeystore = false;
            PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARMv7 | AndroidArchitecture.ARM64;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
            EditorUserBuildSettings.buildAppBundle = false;
            Build(BuildTarget.Android, "Builds/Android/3dSnow-" + label + "-" + version + ".apk", scene);
        }
        static void Build(BuildTarget target, string path, string scene = ScenePath)
        {
            if (!BuildPipeline.IsBuildTargetSupported(BuildPipeline.GetBuildTargetGroup(target), target))
                throw new InvalidOperationException("Install the editor build support module for " + target);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scene == FreestyleScenePath ? new[] { scene, TimeRideScenePath }
                    : scene == TimeRideScenePath ? new[] { scene, FreestyleScenePath } : new[] { scene }, locationPathName = path, target = target,
                options = BuildOptions.Development
            });
            if (report.summary.result != BuildResult.Succeeded) throw new Exception("Prototype build failed: " + report.summary.result);
            Debug.Log((scene == FreestyleScenePath ? "FREESTYLE_BUILD_OK " : scene == M1ScenePath ? "M1_BUILD_OK " : scene == TimeRideScenePath ? "TIME_RIDE_BUILD_OK " : "M0_BUILD_OK ") + Path.GetFullPath(path));
        }
    }
}
