using KingdomSurvival.UILayout;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// Применение экранов `UI Конструктора` к прототипному интерфейсу.
///
/// Экран диалога получает геометрию здесь, а стиль динамических реплик
/// и вариантов ответа применяется при построении содержимого.
///
/// Обычные элементы меняются только по явно включённым override-флагам.
/// Тип `Portrait` сам является явным выбором preset-рамки и изображения,
/// поэтому применяет их без отдельных override Rect/Background.
/// </summary>
public partial class PrototypeUIController
{
    private bool uiLayoutScreensHooked;

    private void InitializeUILayoutScreens()
    {
        if (interfaceRoot == null || uiLayoutScreensHooked)
            return;

        VisualElement screen = interfaceRoot.Q<VisualElement>("screen");
        if (screen == null)
            return;

        uiLayoutScreensHooked = true;
        screen.RegisterCallback<GeometryChangedEvent>(_ => ApplyUILayoutScreens());
        ApplyUILayoutScreens();
    }

    private void ApplyUILayoutScreens()
    {
        if (interfaceRoot == null)
            return;

        VisualElement screen = interfaceRoot.Q<VisualElement>("screen");
        if (screen == null)
            return;

        float width = screen.resolvedStyle.width;
        float height = screen.resolvedStyle.height;
        UILayoutScreenBinder.ApplyAutoScreens(interfaceRoot, new Vector2(width, height));
        if (NarrativeOverlayShownInline)
            ApplyNarrativeLayoutPresentation();
    }

#if UNITY_EDITOR
    private void RefreshEditedUILayout(UILayoutDatabaseAsset database)
    {
        if (database != UILayoutRuntimeApplier.LoadDefaultDatabase())
            return;

        ApplyUILayoutScreens();
        if (IsNarrativeDialogueActive)
        {
            for (int i = narrativeHistory.Count - 1; i >= 0; i--)
            {
                var blocks = narrativeHistory[i].Blocks;
                if (blocks == null)
                    continue;
                string speakerId = blocks.Count > 0 ? blocks[blocks.Count - 1].SpeakerId : string.Empty;
                ApplyNarrativeSpeakerPortrait(narrativeDialogueSession.DialogueId, speakerId);
                break;
            }
        }
        else
            ApplyExplorationNarratorFrame();
        if (IsTextExplorationOpen)
            textScreen?.schedule.Execute(LayoutTextArt);
    }
#endif
}
