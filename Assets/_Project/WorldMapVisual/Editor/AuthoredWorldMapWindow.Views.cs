using System;
using System.Collections.Generic;
using System.IO;
using KingdomSurvival.MapLab;
using KingdomSurvival.MapLab.Editor;
using UnityEditor;
using UnityEngine;

namespace KingdomSurvival.WorldMapVisual.Editor
{
    // «Ракурсы» любого рисунка MapLab (изба, здание мест, пещера, деталь, рисунок
    // карты): четыре ячейки — спереди слева/справа, сзади слева/справа. Ячейка
    // с картинкой — выбрать этот ракурс; пустая — подгрузить PNG (кнопка или
    // перетаскивание файла): новая запись того же набора по образцу рисунка.
    public sealed partial class AuthoredWorldMapWindow
    {
        private static readonly string[] SlotTitles = { "спереди слева", "спереди справа", "сзади слева", "сзади справа" };
        private const string ViewFolderKey = "KingdomSurvival.AuthoredMap.ViewFolder";

        private Dictionary<string, (MapLabArtSet Set, MapLabArtEntry Entry)> anyArt;

        private bool FindAnyArt(string id, out MapLabArtSet set, out MapLabArtEntry entry)
        {
            set = null;
            entry = null;
            if (string.IsNullOrEmpty(id))
                return false;
            if (anyArt == null)
            {
                anyArt = new Dictionary<string, (MapLabArtSet, MapLabArtEntry)>();
                // Сначала набор этапа 05 и набор мест — как их ищет игра.
                List<string> paths = new List<string> { ArtSet05Path, ArtSetPoiPath };
                foreach (string guid in AssetDatabase.FindAssets("t:MapLabArtSet"))
                {
                    string p = AssetDatabase.GUIDToAssetPath(guid);
                    if (!paths.Contains(p))
                        paths.Add(p);
                }
                foreach (string p in paths)
                {
                    MapLabArtSet s = AssetDatabase.LoadAssetAtPath<MapLabArtSet>(p);
                    if (s?.Entries == null)
                        continue;
                    foreach (MapLabArtEntry e in s.Entries)
                        if (e != null && !string.IsNullOrEmpty(e.Id) && !anyArt.ContainsKey(e.Id))
                            anyArt[e.Id] = (s, e);
                }
            }
            if (!anyArt.TryGetValue(id, out (MapLabArtSet Set, MapLabArtEntry Entry) found))
                return false;
            set = found.Set;
            entry = found.Entry;
            return true;
        }

        // Наборы рисунков изменились (подгружен ракурс) — перечитать списки.
        private void ForgetArtCaches()
        {
            anyArt = null;
            artById = null;
            artSet05 = null;
            decorPalette = null;
            artPreviews = null;
        }

        // Один ID без выражения (A, A*7, A+B) — у него есть ракурсы.
        private static bool SingleId(string visual) =>
            !string.IsNullOrWhiteSpace(visual) && visual.IndexOfAny(new[] { ',', '*', '+', ' ' }) < 0;

        private void DrawViewSlots(string currentId, Action<string> choose)
        {
            if (!SingleId(currentId) || !FindAnyArt(currentId.Trim(), out MapLabArtSet set, out MapLabArtEntry current))
            {
                if (!string.IsNullOrWhiteSpace(currentId) && !SingleId(currentId))
                    EditorGUILayout.HelpBox("Ракурсы — у рисунка с одним ID (без «,», «*», «+»).", MessageType.None);
                return;
            }
            Dictionary<string, MapLabArtEntry> views = MapLabViewImport.Views(set, current);
            Header("Ракурсы: " + MapLabViewImport.GroupOf(current));
            if (views.TryGetValue(string.Empty, out MapLabArtEntry plain))
                EditorGUILayout.LabelField("Основной рисунок без ракурса: " + plain.Id, EditorStyles.miniLabel);
            const float cell = 74f;
            for (int row = 0; row < 2; row++)
            {
                EditorGUILayout.BeginHorizontal();
                for (int col = 0; col < 2; col++)
                {
                    int i = row * 2 + col;
                    string tag = MapLabViewImport.Tags[i];
                    views.TryGetValue(tag, out MapLabArtEntry e);
                    Rect r = GUILayoutUtility.GetRect(cell, cell + 14f, GUILayout.Width(cell));
                    bool on = e != null && e.Id == current.Id;
                    string tip = e != null ? e.Id + " — выбрать этот ракурс" : "Пусто: нажмите или перетащите сюда PNG, чтобы подгрузить ракурс «" + SlotTitles[i] + "»";
                    if (SlotDrop(r, set, current, tag, choose))
                        GUIUtility.ExitGUI();
                    if (GUI.Button(r, new GUIContent(string.Empty, tip)))
                    {
                        if (e != null)
                        {
                            if (!on)
                                choose(e.Id);
                        }
                        else
                        {
                            string png = EditorUtility.OpenFilePanel("PNG: ракурс «" + SlotTitles[i] + "» для " + MapLabViewImport.GroupOf(current),
                                EditorPrefs.GetString(ViewFolderKey, string.Empty), "png");
                            if (!string.IsNullOrEmpty(png))
                            {
                                EditorPrefs.SetString(ViewFolderKey, Path.GetDirectoryName(png));
                                LoadView(set, current, tag, png, choose);
                            }
                            GUIUtility.ExitGUI();
                        }
                    }
                    if (Event.current.type == EventType.Repaint)
                    {
                        if (on)
                            EditorGUI.DrawRect(new Rect(r.x + 1f, r.y + 1f, r.width - 2f, r.height - 2f), new Color(1f, 0.85f, 0.3f, 0.45f));
                        if (e?.Texture != null)
                            GUI.DrawTexture(new Rect(r.x + 3f, r.y + 2f, r.width - 6f, r.height - 18f), e.Texture, ScaleMode.ScaleToFit, true);
                        else
                            GUI.Label(new Rect(r.x, r.y + r.height * 0.3f, r.width, 16f), "+ PNG", EditorStyles.centeredGreyMiniLabel);
                        GUI.Label(new Rect(r.x, r.yMax - 14f, r.width, 12f), SlotTitles[i], EditorStyles.centeredGreyMiniLabel);
                    }
                }
                EditorGUILayout.EndHorizontal();
            }
            EditorGUILayout.HelpBox("Пустая ячейка — подгрузить PNG этого ракурса (размер в мире, опора и настройки — как у образца). Картинка ляжет рядом с рисунком в папку Views; в git попадает только .meta и запись набора.", MessageType.None);
        }

        // Перетаскивание PNG из проводника на ячейку.
        private bool SlotDrop(Rect r, MapLabArtSet set, MapLabArtEntry sample, string tag, Action<string> choose)
        {
            Event ev = Event.current;
            if ((ev.type != EventType.DragUpdated && ev.type != EventType.DragPerform) || !r.Contains(ev.mousePosition))
                return false;
            string png = null;
            foreach (string p in DragAndDrop.paths)
                if (p.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                    png = p;
            if (png == null)
                return false;
            DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
            if (ev.type == EventType.DragPerform)
            {
                DragAndDrop.AcceptDrag();
                ev.Use();
                LoadView(set, sample, tag, Path.GetFullPath(png), choose);
                return true;
            }
            ev.Use();
            return false;
        }

        private void LoadView(MapLabArtSet set, MapLabArtEntry sample, string tag, string png, Action<string> choose)
        {
            MapLabArtEntry added = MapLabViewImport.AddView(set, sample, tag, png, out string error);
            if (added == null)
            {
                EditorUtility.DisplayDialog("Ракурс не подгружен", error, "OK");
                return;
            }
            ForgetArtCaches();
            ShowNotification(new GUIContent("Ракурс подгружен: " + added.Id), 2.0);
            choose(added.Id);
            // Рисунок карты строится заново: в наборе новая запись.
            paintShownPlan = null;
            NotifyPaintingChanged();
        }
    }
}
