using UnityEditor;
using UnityEngine;

// 06.12.2026: открыть настройки анимации диалога (создаёт ассет в Resources при первом вызове).
public static class DialogueAnimationSettingsMenu
{
    private const string AssetPath = "Assets/_Project/UI/Resources/DialogueAnimationSettings.asset";

    [MenuItem("Kingdom Survival/Анимация диалога")]
    public static void Open()
    {
        DialogueAnimationSettings settings = AssetDatabase.LoadAssetAtPath<DialogueAnimationSettings>(AssetPath);
        if (settings == null)
        {
            settings = ScriptableObject.CreateInstance<DialogueAnimationSettings>();
            AssetDatabase.CreateAsset(settings, AssetPath);
            AssetDatabase.SaveAssets();
        }
        Selection.activeObject = settings;
        EditorGUIUtility.PingObject(settings);
    }

    // Пакетная сборка ассета (-executeMethod).
    public static void CreateBatch() => Open();
}
