using UnityEngine;
using UnityEngine.UIElements;

// 06.12.2026: в окне диалога прокручиваются и история реплик (отмотать
// наверх, перечитать ответы), и список вариантов ответа (длинные списки дел
// поселения, разговоры). Прокрутка только вертикальная: длинные строки
// (названия мест и т. п.) переносятся, горизонтальной полосы нет нигде.
// Новый набор ответов открывается с начала списка.
public partial class PrototypeUIController
{
    private VisualElement dialogueChoicesFirstChild;

    private void ConfigureDialogueScrolling()
    {
        ConfigureVerticalDialogueScroll(narrativeTextScroll);
        ConfigureVerticalDialogueScroll(narrativeChoicesContainer as ScrollView);
    }

    private static void ConfigureVerticalDialogueScroll(ScrollView scroll)
    {
        if (scroll == null)
            return;
        scroll.mode = ScrollViewMode.Vertical;
        scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
        scroll.verticalScrollerVisibility = ScrollerVisibility.Auto;
        scroll.AddToClassList("narrative-dialogue-scroll");
    }

    // Тик окна диалога: ответы сменились — список снова с начала.
    private void TickDialogueChoicesScroll()
    {
        if (narrativeChoicesContainer is not ScrollView scroll)
            return;
        VisualElement first = scroll.childCount > 0 ? scroll.ElementAt(0) : null;
        if (first == dialogueChoicesFirstChild)
            return;
        dialogueChoicesFirstChild = first;
        scroll.scrollOffset = Vector2.zero;
    }
}
