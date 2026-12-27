using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SkyDesk.EditorTools
{
    public static class OpenPreview
    {
        const string Demo = "Assets/Scenes/SkyDesk.unity";

        [InitializeOnLoadMethod]
        static void LoadFirstScene()
        {
            if (Application.isBatchMode || SessionState.GetBool("SkyDeskPreviewVisited", false)) return;
            EditorApplication.delayCall += delegate
            {
                SessionState.SetBool("SkyDeskPreviewVisited", true);
                if (EditorApplication.isPlayingOrWillChangePlaymode || SceneManager.sceneCount != 1) return;
                var scene = SceneManager.GetActiveScene();
                if (scene.IsValid() && string.IsNullOrEmpty(scene.path) && !scene.isDirty && File.Exists(Demo))
                    EditorSceneManager.OpenScene(Demo);
            };
        }

        [MenuItem("SkyDesk/打开桌宠预览")]
        static void Open()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                EditorSceneManager.OpenScene(Demo);
        }

        // Optional non-interactive smoke test for a licensed Unity installation.
        public static void Verify()
        {
            var scene = EditorSceneManager.OpenScene(Demo);
            if (!scene.IsValid() || scene.rootCount != 1 ||
                scene.GetRootGameObjects()[0].GetComponent<SkyDeskPreview>() == null)
                throw new InvalidDataException("SkyDesk scene missing its preview component.");
            var all=Entry.Load();
            if (!all.Exists(e => e.Id == "princess"))
                throw new InvalidDataException("Catalog missing the default selection.");
            Debug.Log("SkyDesk OK, entries: " + all.Count);
        }
    }
}
