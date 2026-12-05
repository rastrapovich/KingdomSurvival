using System.Collections.Generic;
using System.IO;
using KingdomSurvival.MapLab;
using KingdomSurvival.MapLab.Editor;
using KingdomSurvival.MapLabBridge;
using UnityEditor;
using UnityEngine;

namespace KingdomSurvival.WorldMapVisual.Editor
{
    // 12Х (канон v1.76): «Деревни» → рисунок деревни на карте. Деревня — один
    // рисунок-пропс из набора MapLab POI (ID «Village_*»); пусто — по виду
    // профиля Базы поселений и варианту (MapLabRegionPlan.VillageVisual).
    // PNG можно перетащить в галерею — он станет новым рисунком набора.
    // Прежняя ручная планировка (избы, амбары, здания услуг) отменена: её
    // данные в старых картах читаются, но в сборку не попадают.
    public sealed partial class AuthoredWorldMapWindow
    {
        private const string ArtSet05Path = "Assets/_Project/Art/MapLabStage05/MapLabArtSet_Stage05.asset";
        private const string ArtSetPoiPath = "Assets/_Project/Art/MapLabPoi/MapLabArtSet_Poi.asset";
        private const string VillagePropFolder = "Assets/_Project/Art/MapLabPoi/Sprites/Props";
        private const string VillagePropPrefix = "Village_";
        // Образец записи: высота в мире и категория — как у пропса места.
        private const string VillagePropSample = "Mine_Entrance_A";
        private const float VillagePropWorldHeight = 6.5f;

        // Прежние поля планировки — для общего кода окна (выбор и перетаскивание).
        private int selectedBuilding = -1;
        private bool draggingBuilding;

        private MapLabArtSet villagePropSet;
        private List<MapLabArtEntry> villageProps;
        private string villagePropMessage;

        private void EnsureVillageProps(bool reload = false)
        {
            if (villageProps != null && villagePropSet != null && !reload)
                return;
            villagePropSet = AssetDatabase.LoadAssetAtPath<MapLabArtSet>(ArtSetPoiPath);
            villageProps = new List<MapLabArtEntry>();
            if (villagePropSet == null)
                return;
            foreach (MapLabArtEntry e in villagePropSet.Entries)
                if (e != null && e.HasTexture && !string.IsNullOrEmpty(e.Id) && e.Id.StartsWith(VillagePropPrefix))
                    villageProps.Add(e);
            villageProps.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
        }

        private void DrawVillageLayout(AuthoredVillage village)
        {
            Header("Рисунок на карте");
            EnsureVillageProps();
            string auto = MapLabRegionPlan.VillageVisual(new GeneratedMapSite
            {
                SettlementProfileId = village.ProfileId ?? string.Empty,
                Size = village.Size,
                Variant = unchecked(Data.Grid.IndexOf(new WorldMapHexCell(village.Column, village.Row)) * 7919)
            });
            string first = auto.Split('|')[0];
            bool isAuto = string.IsNullOrWhiteSpace(village.Prop);
            if (GUILayout.Toggle(isAuto, new GUIContent("По профилю (сам)", "Тип по виду профиля Базы поселений, вариант — по месту и партии. Например: " + first), "Button") && !isAuto)
                SetVillageProp(village, string.Empty);
            EditorGUILayout.LabelField(isAuto ? "Сейчас: " + first + (FindVillageProp(first) == null ? " (рисунка ещё нет — временно три избы)" : string.Empty)
                : "Выбран: " + village.Prop + (FindVillageProp(village.Prop) == null ? " (рисунка нет — временно три избы)" : string.Empty), EditorStyles.wordWrappedMiniLabel);

            const float cell = 72f;
            int perRow = Mathf.Clamp(Mathf.FloorToInt((EditorGUIUtility.currentViewWidth - 40f) / (cell + 4f)), 1, 4);
            Rect gallery = EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            if (villageProps.Count == 0)
                EditorGUILayout.LabelField("Рисунков «" + VillagePropPrefix + "*» в наборе POI пока нет. Перетащите сюда PNG деревни (с диска или из Project).", EditorStyles.wordWrappedMiniLabel);
            for (int i = 0; i < villageProps.Count; i += perRow)
            {
                EditorGUILayout.BeginHorizontal();
                for (int j = i; j < Mathf.Min(villageProps.Count, i + perRow); j++)
                {
                    MapLabArtEntry e = villageProps[j];
                    bool on = village.Prop == e.Id;
                    Rect r = GUILayoutUtility.GetRect(cell, cell + 12f, GUILayout.Width(cell));
                    if (GUI.Button(r, new GUIContent(string.Empty, e.Id)))
                        SetVillageProp(village, on ? string.Empty : e.Id);
                    if (Event.current.type == EventType.Repaint)
                    {
                        if (on)
                            EditorGUI.DrawRect(new Rect(r.x + 1f, r.y + 1f, r.width - 2f, r.height - 2f), new Color(1f, 0.85f, 0.3f, 0.45f));
                        if (e.Texture != null)
                            GUI.DrawTexture(new Rect(r.x + 3f, r.y + 2f, r.width - 6f, r.height - 16f), e.Texture, ScaleMode.ScaleToFit, true);
                        GUI.Label(new Rect(r.x, r.yMax - 13f, r.width, 12f), e.Id.Substring(VillagePropPrefix.Length), EditorStyles.centeredGreyMiniLabel);
                    }
                }
                EditorGUILayout.EndHorizontal();
            }
            EditorGUILayout.LabelField("Перетащите PNG сюда — новый рисунок деревни.", EditorStyles.centeredGreyMiniLabel);
            EditorGUILayout.EndVertical();
            HandleVillagePropDrop(gallery, village);
            if (!string.IsNullOrEmpty(villagePropMessage))
                EditorGUILayout.HelpBox(villagePropMessage, MessageType.None);
            EditorGUILayout.HelpBox("Внутри деревни — экран с точками зданий (корчма, лавка, доска…). Фон и точки задаются в «Базе поселений» у профиля.", MessageType.None);
        }

        private MapLabArtEntry FindVillageProp(string id)
        {
            EnsureVillageProps();
            return string.IsNullOrEmpty(id) ? null : villageProps.Find(e => e.Id == id);
        }

        private void SetVillageProp(AuthoredVillage village, string id)
        {
            Undo.RecordObject(asset, "Редактор карты: рисунок деревни");
            village.Prop = id ?? string.Empty;
            MarkChanged(true);
        }

        private void HandleVillagePropDrop(Rect rect, AuthoredVillage village)
        {
            Event e = Event.current;
            if (!rect.Contains(e.mousePosition) || (e.type != EventType.DragUpdated && e.type != EventType.DragPerform))
                return;
            string path = null;
            foreach (string p in DragAndDrop.paths ?? new string[0])
                if (!string.IsNullOrEmpty(p) && Path.GetExtension(p).ToLowerInvariant() == ".png")
                {
                    path = p;
                    break;
                }
            if (path == null)
                foreach (Object o in DragAndDrop.objectReferences ?? new Object[0])
                    if (o is Texture2D || o is Sprite)
                    {
                        string asset = AssetDatabase.GetAssetPath(o);
                        if (Path.GetExtension(asset).ToLowerInvariant() == ".png")
                        {
                            path = Path.GetFullPath(asset);
                            break;
                        }
                    }
            if (path == null)
                return;
            DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
            if (e.type == EventType.DragPerform)
            {
                DragAndDrop.AcceptDrag();
                MapLabArtEntry added = AddVillageProp(path, out string error);
                villagePropMessage = added != null ? "Добавлен рисунок " + added.Id + "." : error;
                if (added != null)
                    SetVillageProp(village, added.Id);
            }
            e.Use();
        }

        // PNG → запись набора POI по образцу пропса места: файл копируется в
        // Sprites/Props, ID — имя файла (с приставкой «Village_», если её нет).
        private MapLabArtEntry AddVillageProp(string pngPath, out string error)
        {
            error = null;
            EnsureVillageProps();
            MapLabArtEntry sample = villagePropSet != null ? villagePropSet.Find(VillagePropSample) : null;
            if (villagePropSet == null || sample == null)
            {
                error = "Нет набора MapLab POI или образца " + VillagePropSample + ".";
                return null;
            }
            if (!File.Exists(pngPath))
            {
                error = "Файл не найден: " + pngPath;
                return null;
            }
            byte[] bytes = File.ReadAllBytes(pngPath);
            if (!MapLabArtImport.TryReadPngSize(bytes, out int width, out int height))
            {
                error = "Это не PNG: " + Path.GetFileName(pngPath);
                return null;
            }
            string name = Path.GetFileNameWithoutExtension(pngPath).Replace(' ', '_');
            string id = name.StartsWith(VillagePropPrefix) ? name : VillagePropPrefix + name;
            string assetPath = VillagePropFolder + "/" + id + ".png";
            Directory.CreateDirectory(Path.GetFullPath(VillagePropFolder));
            if (!string.Equals(Path.GetFullPath(pngPath), Path.GetFullPath(assetPath), System.StringComparison.OrdinalIgnoreCase))
                File.Copy(pngPath, Path.GetFullPath(assetPath), true);
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
            if (sample.Texture != null && AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(sample.Texture)) is TextureImporter from &&
                AssetImporter.GetAtPath(assetPath) is TextureImporter to)
            {
                TextureImporterSettings settings = new TextureImporterSettings();
                from.ReadTextureSettings(settings);
                to.SetTextureSettings(settings);
                to.maxTextureSize = Mathf.Max(from.maxTextureSize, 2048);
                to.SaveAndReimport();
            }
            Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
            if (texture == null)
            {
                error = "Unity не импортировала " + assetPath;
                return null;
            }
            Undo.RecordObject(villagePropSet, "Редактор карты: рисунок деревни");
            MapLabArtEntry entry = villagePropSet.Find(id);
            bool fresh = entry == null;
            if (fresh)
                entry = JsonUtility.FromJson<MapLabArtEntry>(JsonUtility.ToJson(sample));
            entry.Id = id;
            entry.Texture = texture;
            entry.ReusedFrom = string.Empty;
            entry.SourcePath = "Sprites/Props/" + id + ".png";
            entry.Sha256 = MapLabArtImport.Sha256(bytes);
            entry.Width = width;
            entry.Height = height;
            entry.ViewTag = string.Empty;
            entry.VariantGroup = string.Empty;
            entry.Provenance = "author-village-prop";
            entry.WorldHeight = VillagePropWorldHeight;
            MapLabArtAnalysis.Result analysis = MapLabArtAnalysis.Analyze(bytes, 160);
            entry.SolidRect = analysis.Solid;
            entry.MeanColor = analysis.Mean;
            entry.Pivot = new Vector2(entry.SolidRect.center.x, Mathf.Max(0f, entry.SolidRect.yMin + entry.SolidRect.height * 0.08f));
            entry.PivotEdited = false;
            if (fresh)
                villagePropSet.Entries.Add(entry);
            villagePropSet.ImportVersion++;
            EditorUtility.SetDirty(villagePropSet);
            AssetDatabase.SaveAssetIfDirty(villagePropSet);
            EnsureVillageProps(true);
            anyArt = null;
            return entry;
        }

        private bool VillageLayoutPointerDown(double px, double py) => false;

        private bool VillageLayoutPointerDrag(double px, double py) => false;

        private bool DeleteSelectedBuilding() => false;

        // Рисунок деревни на холсте (при крупном масштабе) поверх её клетки.
        private void DrawVillageBuildings(Rect local)
        {
            if (Event.current.type != EventType.Repaint)
                return;
            WorldMapHexGrid g = Data.Grid;
            float hexPx = local.width / Mathf.Max(1, Data.Columns);
            if (hexPx <= 10f)
                return;
            EnsureVillageProps();
            foreach (AuthoredVillage village in Data.Villages)
            {
                if (village == null)
                    continue;
                MapLabArtEntry e = FindVillageProp(village.Prop);
                if (e == null && string.IsNullOrWhiteSpace(village.Prop))
                    foreach (string option in MapLabRegionPlan.VillageVisual(new GeneratedMapSite
                             {
                                 SettlementProfileId = village.ProfileId ?? string.Empty,
                                 Size = village.Size,
                                 Variant = unchecked(g.IndexOf(new WorldMapHexCell(village.Column, village.Row)) * 7919)
                             }).Split('|'))
                        if ((e = FindVillageProp(option)) != null)
                            break;
                if (e?.Texture == null)
                    continue;
                g.CellCenter(new WorldMapHexCell(village.Column, village.Row), out double cx, out double cy);
                Vector2 p = CanvasToLocal(local, g, (float)cx, (float)cy);
                float side = hexPx * 2.6f;
                GUI.DrawTexture(new Rect(p.x - side * 0.5f, p.y - side * 0.75f, side, side), e.Texture, ScaleMode.ScaleToFit, true);
            }
        }
    }
}
