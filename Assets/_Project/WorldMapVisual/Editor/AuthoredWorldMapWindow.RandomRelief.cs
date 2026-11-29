using UnityEditor;
using UnityEngine;

namespace KingdomSurvival.WorldMapVisual.Editor
{
    // «Рельеф» → «Случайно»: рамкой выделить область (или вся карта) и
    // разложить в ней случайные холмы. Пока идёт подбор, ползунки и «Другой
    // вариант» сразу перестраивают результат от исходных высот; одна Ctrl+Z
    // возвращает рельеф до подбора.
    public sealed partial class AuthoredWorldMapWindow
    {
        private static readonly string[] BlendTitles = { "Заменить", "Добавить", "Только поднять" };

        private bool reliefRandomMode;
        private readonly AuthoredRandomRelief randomRelief = new AuthoredRandomRelief();
        private bool randomWholeMap = true;
        private Rect randomArea;           // пиксели полотна
        private bool selectingArea;
        private Vector2 areaStart;
        private float[] randomSource;      // высоты до подбора; null — подбора нет
        private int randomUndoGroup;

        private bool IsRandomReliefMode => tool == Tool.Relief && reliefRandomMode;

        private int ReliefModeIndex => reliefLedgeMode ? 1 : reliefRandomMode ? 2 : 0;

        private void SetReliefMode(int index)
        {
            if (index == ReliefModeIndex)
                return;
            FinishRandomRelief();
            FinishLine();
            reliefLedgeMode = index == 1;
            reliefRandomMode = index == 2;
        }

        private void DrawRandomReliefInspector()
        {
            Header("Случайный рельеф");
            bool whole = GUILayout.Toolbar(randomWholeMap ? 0 : 1, new[] { "Вся карта", "Область" }) == 0;
            if (whole != randomWholeMap)
            {
                randomWholeMap = whole;
                ReapplyRandomRelief();
            }
            if (!randomWholeMap)
                EditorGUILayout.HelpBox(randomArea.width > 1f
                    ? $"Область: {randomArea.width / Data.Grid.HexWidth:0} × {randomArea.height / Data.Grid.RowStep:0} клеток. Тяните по карте, чтобы выделить другую."
                    : "Выделите область: тяните рамку по карте.", MessageType.None);

            EditorGUI.BeginChangeCheck();
            AuthoredRandomRelief p = randomRelief;
            p.ScaleHexes = EditorGUILayout.Slider(new GUIContent("Размер холмов, клеток", "Расстояние между вершинами"), p.ScaleHexes, 2f, 40f);
            p.Height = EditorGUILayout.Slider(new GUIContent("Высота холмов"), p.Height, 0f, 1f);
            using (new EditorGUI.DisabledScope(p.Mode == AuthoredRandomRelief.Blend.Add))
                p.Base = EditorGUILayout.Slider(new GUIContent("Основание", "Высота низин"), p.Base, 0f, 0.8f);
            p.Roughness = EditorGUILayout.Slider(new GUIContent("Неровность", "0 — гладкие холмы, 1 — изрезанные"), p.Roughness, 0f, 1f);
            p.Sharpness = EditorGUILayout.Slider(new GUIContent("Резкость вершин", "Больше — острые пики и широкие долины"), p.Sharpness, 0.5f, 3f);
            using (new EditorGUI.DisabledScope(randomWholeMap))
                p.EdgeHexes = EditorGUILayout.Slider(new GUIContent("Мягкий край, клеток", "Как плавно область сходит к прежнему рельефу"), p.EdgeHexes, 0f, 10f);
            p.Mode = (AuthoredRandomRelief.Blend)EditorGUILayout.Popup(new GUIContent("Способ", "Заменить высоты, прибавить холмы к рельефу или только поднять"), (int)p.Mode, BlendTitles);
            if (EditorGUI.EndChangeCheck())
                ReapplyRandomRelief();

            EditorGUILayout.BeginHorizontal();
            bool canApply = randomWholeMap || randomArea.width > 1f;
            using (new EditorGUI.DisabledScope(!canApply))
            {
                if (randomSource == null && GUILayout.Button("Создать", GUILayout.Height(26f)))
                    StartRandomRelief();
                if (randomSource != null && GUILayout.Button(new GUIContent("Другой вариант", "Новая случайная раскладка с теми же настройками"), GUILayout.Height(26f)))
                {
                    p.Seed++;
                    ReapplyRandomRelief();
                }
            }
            EditorGUILayout.EndHorizontal();
            if (randomSource != null)
            {
                EditorGUILayout.BeginHorizontal();
                if (GUILayout.Button("Готово"))
                    FinishRandomRelief();
                if (GUILayout.Button("Отменить"))
                    CancelRandomRelief();
                EditorGUILayout.EndHorizontal();
                EditorGUILayout.HelpBox("Подбор: ползунки и «Другой вариант» сразу перестраивают рельеф. «Готово» — оставить, «Отменить» — вернуть как было (или Ctrl+Z).", MessageType.None);
            }
            EditorGUILayout.HelpBox("Холмы и горы в игре ставятся сами по высоте (пороги — в режиме «Кисть»). После подбора рельеф можно доправить кистью.", MessageType.None);
        }

        private void StartRandomRelief()
        {
            Undo.IncrementCurrentGroup();
            randomUndoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Редактор карты: случайный рельеф");
            randomSource = (float[])Data.Heights.Clone();
            ReapplyRandomRelief();
        }

        private void ReapplyRandomRelief()
        {
            if (randomSource == null || randomSource.Length != Data.CellCount)
                return;
            if (!randomWholeMap && randomArea.width <= 1f)
                return;
            Undo.RecordObject(asset, "Редактор карты: случайный рельеф");
            AuthoredWorldMapRandomRelief.Apply(Data, randomSource, randomRelief,
                randomArea.x, randomArea.y, randomArea.width, randomArea.height, randomWholeMap);
            Undo.CollapseUndoOperations(randomUndoGroup);
            MarkChanged(true);
        }

        private void FinishRandomRelief()
        {
            randomSource = null;
        }

        private void CancelRandomRelief()
        {
            if (randomSource == null)
                return;
            Undo.RecordObject(asset, "Редактор карты: случайный рельеф");
            System.Array.Copy(randomSource, Data.Heights, Mathf.Min(randomSource.Length, Data.Heights.Length));
            Undo.CollapseUndoOperations(randomUndoGroup);
            randomSource = null;
            MarkChanged(true);
        }

        // Рамка области: тянуть по карте.
        private void RandomPointerDown(double px, double py)
        {
            randomWholeMap = false;
            selectingArea = true;
            areaStart = new Vector2((float)px, (float)py);
            randomArea = new Rect(areaStart, Vector2.zero);
        }

        private void RandomPointerDrag(double px, double py)
        {
            if (!selectingArea)
                return;
            WorldMapHexGrid g = Data.Grid;
            Vector2 p = new Vector2(Mathf.Clamp((float)px, 0f, g.CanvasWidth), Mathf.Clamp((float)py, 0f, g.CanvasHeight));
            randomArea = Rect.MinMaxRect(Mathf.Min(areaStart.x, p.x), Mathf.Min(areaStart.y, p.y), Mathf.Max(areaStart.x, p.x), Mathf.Max(areaStart.y, p.y));
            Repaint();
        }

        private void RandomPointerUp()
        {
            if (!selectingArea)
                return;
            selectingArea = false;
            ReapplyRandomRelief();
        }

        private void DrawRandomArea(Rect local)
        {
            if (!IsRandomReliefMode || randomWholeMap || randomArea.width <= 1f)
                return;
            WorldMapHexGrid g = Data.Grid;
            Vector2 a = CanvasToLocal(local, g, randomArea.xMin, randomArea.yMin);
            Vector2 b = CanvasToLocal(local, g, randomArea.xMax, randomArea.yMax);
            Color line = new Color(1f, 0.9f, 0.4f, 0.95f);
            DrawSegment(new Vector2(a.x, a.y), new Vector2(b.x, a.y), 2f, line);
            DrawSegment(new Vector2(b.x, a.y), new Vector2(b.x, b.y), 2f, line);
            DrawSegment(new Vector2(b.x, b.y), new Vector2(a.x, b.y), 2f, line);
            DrawSegment(new Vector2(a.x, b.y), new Vector2(a.x, a.y), 2f, line);
            if (Event.current.type == EventType.Repaint)
                EditorGUI.DrawRect(Rect.MinMaxRect(a.x, a.y, b.x, b.y), new Color(1f, 0.9f, 0.4f, 0.08f));
        }
    }
}
