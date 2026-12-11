using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ShortsLab.Editor
{
    /// <summary>
    /// Creates the scene used for play mode and WebGL (Assets/Scenes/Lab.unity) and adds it to the build list.
    /// Menu: ShortsLab > Setup Lab Scene, or -executeMethod ShortsLab.Editor.LabSetup.CreateSceneBatch
    /// </summary>
    public static class LabSetup
    {
        const string ScenePath = "Assets/Scenes/Lab.unity";

        [MenuItem("ShortsLab/Setup Lab Scene")]
        public static void CreateScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // This camera only clears the screen to black. The actual image is drawn by LabRunner in OnGUI.
            var camGo = new GameObject("ScreenCamera");
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            cam.cullingMask = 0;

            new GameObject("LabRunner").AddComponent<LabRunner>();

            System.IO.Directory.CreateDirectory("Assets/Scenes");
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };

            PlayerSettings.companyName = "ShortsLab";
            PlayerSettings.productName = "ShortsLab";
            PlayerSettings.defaultScreenWidth = 540;
            PlayerSettings.defaultScreenHeight = 960;
            PlayerSettings.defaultWebScreenWidth = 540;
            PlayerSettings.defaultWebScreenHeight = 960;
            PlayerSettings.runInBackground = true;
            AssetDatabase.SaveAssets();
            Debug.Log("[ShortsLab] Scene created: " + ScenePath);
        }

        public static void CreateSceneBatch()
        {
            int code = 0;
            try { CreateScene(); }
            catch (System.Exception e) { Debug.LogError(e); code = 1; }
            EditorApplication.Exit(code);
        }
    }
}
