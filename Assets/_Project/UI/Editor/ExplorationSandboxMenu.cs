using UnityEditor;
using UnityEditor.SceneManagement;

// «Полигон исследования» (бриф 30.11.2026, §8): открыть отдельную сцену
// стандартным механизмом Unity с предложением сохранить текущие изменения.
// В Play Mode сцена показывает список мест из базы и даёт войти в любое.
public static class ExplorationSandboxMenu
{
    public const string ScenePath = "Assets/_Project/Scenes/ExplorationSandbox.unity";

    [MenuItem("Kingdom Survival/Полигон исследования")]
    public static void OpenScene()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
    }

    [MenuItem("Kingdom Survival/Полигон исследования — запустить")]
    public static void OpenAndPlay()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        EditorApplication.isPlaying = true;
    }
}
