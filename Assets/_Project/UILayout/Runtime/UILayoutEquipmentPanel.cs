using UnityEngine;
using UnityEngine.UIElements;

namespace KingdomSurvival.UILayout
{
    /// <summary>
    /// Геометрия панели экипировки (канон §13.2 v1.72). Рисунок панели
    /// вписывается в контейнер с сохранением пропорции; ячейки задаются в
    /// базе в тех же координатах, что и панель, а в игре ставятся долями её
    /// видимого прямоугольника. Поэтому превью UI Конструктора и игра дают
    /// одинаковую раскладку при равном размере контейнера, а поля вокруг
    /// рисунка учтены смещением панели.
    /// </summary>
    public static class UILayoutEquipmentPanel
    {
        /// <summary>
        /// Прямоугольник рисунка с пропорцией <paramref name="aspect"/>
        /// (ширина / высота), вписанный по центру в контейнер.
        /// </summary>
        public static Rect Fit(Vector2 hostSize, float aspect)
        {
            if (hostSize.x <= 0f || hostSize.y <= 0f || aspect <= 0f)
                return new Rect(0f, 0f, Mathf.Max(0f, hostSize.x), Mathf.Max(0f, hostSize.y));
            float width = Mathf.Min(hostSize.x, hostSize.y * aspect);
            float height = width / aspect;
            return new Rect((hostSize.x - width) * 0.5f, (hostSize.y - height) * 0.5f, width, height);
        }

        public static float Aspect(UILayoutElementDefinition panel, float fallback)
        {
            if (panel == null || panel.Rect.width <= 0f || panel.Rect.height <= 0f)
                return fallback;
            return panel.Rect.width / panel.Rect.height;
        }

        /// <summary>
        /// Прямоугольник ячейки в долях панели (0…1 от левого верхнего угла).
        /// </summary>
        public static Rect Normalized(UILayoutElementDefinition panel, UILayoutElementDefinition slot)
        {
            if (panel == null || slot == null || panel.Rect.width <= 0f || panel.Rect.height <= 0f)
                return Rect.zero;
            Rect p = panel.Rect;
            Rect s = slot.Rect;
            return new Rect((s.x - p.x) / p.width, (s.y - p.y) / p.height, s.width / p.width, s.height / p.height);
        }

        /// <summary>
        /// Ставит элемент панели в вписанный прямоугольник контейнера.
        /// </summary>
        public static Rect ApplyPanel(VisualElement host, VisualElement panel, float aspect)
        {
            if (host == null || panel == null)
                return Rect.zero;
            Rect fitted = Fit(new Vector2(host.contentRect.width, host.contentRect.height), aspect);
            panel.style.position = Position.Absolute;
            panel.style.left = fitted.x;
            panel.style.top = fitted.y;
            panel.style.width = fitted.width;
            panel.style.height = fitted.height;
            return fitted;
        }

        /// <summary>
        /// Ставит ячейку долями панели: она масштабируется вместе с рисунком,
        /// а её область нажатия совпадает с прямоугольником из базы.
        /// </summary>
        public static void ApplySlot(VisualElement target, Rect normalized)
        {
            if (target == null)
                return;
            target.style.position = Position.Absolute;
            target.style.left = Length.Percent(normalized.x * 100f);
            target.style.top = Length.Percent(normalized.y * 100f);
            target.style.width = Length.Percent(normalized.width * 100f);
            target.style.height = Length.Percent(normalized.height * 100f);
            target.style.right = StyleKeyword.Auto;
            target.style.bottom = StyleKeyword.Auto;
        }
    }
}
