using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

public static class SpaceMissionAndroidBuild
{
    const string ScenePath = "Assets/_SpaceMission/Scenes/MissionAR.unity";
    const string ApkPath = "Builds/Android/SpaceMission-FirstCrew.apk";

    [MenuItem("Space Mission/Build Android APK")]
    public static void Build()
    {
        if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Android, BuildTarget.Android))
            throw new BuildFailedException("Install Android Build Support for this Unity version.");

        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            throw new BuildFailedException("Select Android as the active build profile first.");

        FirstCrewChecks.Run();
        Directory.CreateDirectory(Path.GetDirectoryName(ApkPath));
        bool previousBundleSetting = EditorUserBuildSettings.buildAppBundle;
        try
        {
            EditorUserBuildSettings.buildAppBundle = false;
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = ApkPath,
                target = BuildTarget.Android,
                options = BuildOptions.None
            });

            if (report.summary.result != BuildResult.Succeeded)
                throw new BuildFailedException($"Android build result: {report.summary.result}");

            UnityEngine.Debug.Log($"SpaceMission APK: {Path.GetFullPath(ApkPath)}");
        }
        finally
        {
            EditorUserBuildSettings.buildAppBundle = previousBundleSetting;
        }
    }
}
