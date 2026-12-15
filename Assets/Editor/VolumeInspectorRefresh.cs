using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

// 씬이 닫힐 때 인스펙터에 남은 오브젝트 참조를 갱신한다.
[InitializeOnLoad]
internal static class VolumeInspectorRefresh
{
    static VolumeInspectorRefresh()
    {
        SceneManager.sceneUnloaded += RefreshInspector;
        EditorSceneManager.sceneClosed += RefreshInspector;
    }

    private static void RefreshInspector(Scene scene)
    {
        ActiveEditorTracker.sharedTracker.ForceRebuild();
    }
}
