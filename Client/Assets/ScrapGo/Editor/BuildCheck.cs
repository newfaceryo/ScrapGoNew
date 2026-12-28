using System;
using System.IO;
using ScrapGo.Client;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ScrapGo.Editor
{
    public static class BuildCheck
    {
        private const string ScenePath = "Assets/ScrapGo/Match.unity";

        [MenuItem("ScrapGo/Build Windows player")]
        public static void Windows()
        {
            SharedCoreCheck.Run();
            if (!File.Exists(ScenePath))
            {
                if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                new GameObject("ScrapGo").AddComponent<MatchTable>();
                if (!EditorSceneManager.SaveScene(scene, ScenePath))
                    throw new InvalidOperationException("Scene could not be saved");
                EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
                AssetDatabase.SaveAssets();
            }
            string output = Path.GetFullPath(Path.Combine(Application.dataPath, "../../Artifacts/Windows/ScrapGo.exe"));
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            var result = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = output,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            });
            if (result.summary.result != BuildResult.Succeeded)
                throw new InvalidOperationException("Player build failed with " + result.summary.totalErrors + " errors");
            Debug.Log("SCRAPGO_BUILD_OK " + output);
        }
    }
}
