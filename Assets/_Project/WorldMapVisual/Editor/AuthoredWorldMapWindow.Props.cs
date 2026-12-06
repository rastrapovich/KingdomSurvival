using System.Collections.Generic;
using KingdomSurvival.MapLab;
using KingdomSurvival.MapLabBridge;
using UnityEditor;
using UnityEngine;

namespace KingdomSurvival.WorldMapVisual.Editor
{
    // 06.12.2026: места, детали мест и деревни на схеме — рисунками пропсов
    // MapLab в масштабе игры (ширина и высота рисунка в единицах мира, ракурс
    // рисунка MapLabPlaceEntrance.ArtPitch), «Схема» — прежние кружки.
    // У рисунка — точка входа (MapLabArtEntry.Entrance): маркер на рисунке,
    // правка кликом, проверка «конец дороги приходит ко входу».
    public sealed partial class AuthoredWorldMapWindow
    {
        private bool schemeMarkers;
        private string entranceEditArt;
        private Dictionary<string, (MapLabArtSet Set, MapLabArtEntry Entry)> artEntries;
        private readonly List<(int Column, int Row, string Text)> entranceProblems = new List<(int, int, string)>();
        private readonly HashSet<string> entranceBadKeys = new HashSet<string>();

        private static GUIStyle propLabelStyle, propLabelBoldStyle;
        private static GUIStyle PropLabel => propLabelStyle ??= new GUIStyle(EditorStyles.whiteMiniLabel) { alignment = TextAnchor.UpperCenter };
        private static GUIStyle PropLabelBold => propLabelBoldStyle ??= new GUIStyle(EditorStyles.whiteMiniLabel) { alignment = TextAnchor.UpperCenter, fontStyle = FontStyle.Bold };

        private (MapLabArtSet Set, MapLabArtEntry Entry) FindArt(string id)
        {
            if (artEntries == null)
            {
                artEntries = new Dictionary<string, (MapLabArtSet, MapLabArtEntry)>();
                foreach (string guid in AssetDatabase.FindAssets("t:MapLabArtSet"))
                {
                    MapLabArtSet set = AssetDatabase.LoadAssetAtPath<MapLabArtSet>(AssetDatabase.GUIDToAssetPath(guid));
                    if (set?.Entries == null)
                        continue;
                    foreach (MapLabArtEntry e in set.Entries)
                        if (e != null && !string.IsNullOrEmpty(e.Id) && e.Texture != null && !artEntries.ContainsKey(e.Id))
                            artEntries[e.Id] = (set, e);
                }
            }
            return id != null && artEntries.TryGetValue(id, out (MapLabArtSet, MapLabArtEntry) found) ? found : (null, null);
        }

        // Главный рисунок записи вида «A|B», «A+B*2»: первый вариант с готовым
        // рисунком, в нём — первая часть.
        private (MapLabArtSet Set, MapLabArtEntry Entry) MainArt(string visual)
        {
            if (string.IsNullOrWhiteSpace(visual))
                return (null, null);
            foreach (string option in visual.Split('|'))
            {
                string first = option.Split('+')[0].Trim();
                int star = first.IndexOf('*');
                if (star >= 0)
                    first = first.Substring(0, star).Trim();
                (MapLabArtSet set, MapLabArtEntry entry) = FindArt(first);
                if (entry != null)
                    return (set, entry);
            }
            return (null, null);
        }

        private static string PlaceVisual(AuthoredPlace place) =>
            !string.IsNullOrWhiteSpace(place.Visual) ? place.Visual : MapLabRegionPlan.DefaultPlaceVisual(AuthoredWorldMapPlaces.Kind(place));

        private string VillageVisualOf(AuthoredVillage v, int index)
        {
            WorldMapHexGrid g = Data.Grid;
            int cell = g.IsInside(new WorldMapHexCell(v.Column, v.Row)) ? g.IndexOf(new WorldMapHexCell(v.Column, v.Row)) : index;
            return MapLabRegionPlan.VillageVisual(new GeneratedMapSite
            {
                Size = Mathf.Clamp(v.Size, 1, 3),
                Variant = unchecked(cell * 7919),
                SettlementProfileId = v.ProfileId ?? string.Empty,
                Visual = v.Prop ?? string.Empty
            });
        }

        // Пиксели полотна карты на единицу мира.
        private float CanvasPerUnit => (float)Data.Grid.HexWidth / MapLabRegionPlan.UnitsPerHex;

        private static float ArtHeight(MapLabArtEntry e) => Mathf.Max(0.1f, e.WorldHeight * e.HeightCorrection);

        private static float ArtWidth(MapLabArtEntry e) => ArtHeight(e) * e.Texture.width / Mathf.Max(1f, e.Texture.height);

        // Прямоугольник рисунка в пикселях полотна: ширина — как в игре,
        // высота — глубина земли под рисунком (высота / tan ракурса), опора — в точке.
        private Rect PropCanvasRect(float x, float y, MapLabArtEntry e)
        {
            float k = CanvasPerUnit;
            float w = ArtWidth(e) * k;
            float h = ArtHeight(e) / Mathf.Tan(MapLabPlaceEntrance.ArtPitch * Mathf.Deg2Rad) * k;
            return new Rect(x - e.Pivot.x * w, y - (1f - e.Pivot.y) * h, w, h);
        }

        // Точка входа на земле (пиксели полотна); без заданного входа — опора.
        private Vector2 EntranceCanvas(float x, float y, MapLabArtEntry e)
        {
            Vector2 offset = MapLabPlaceEntrance.GroundOffset(e, ArtWidth(e), ArtHeight(e)) * CanvasPerUnit;
            return new Vector2(x + offset.x, y - offset.y);
        }

        private Rect LocalRect(Rect local, WorldMapHexGrid g, Rect canvas)
        {
            Vector2 a = CanvasToLocal(local, g, canvas.xMin, canvas.yMin);
            Vector2 b = CanvasToLocal(local, g, canvas.xMax, canvas.yMax);
            return Rect.MinMaxRect(a.x, a.y, b.x, b.y);
        }

        // Нарисовать рисунок места; false — рисунка нет (рисуется кружок).
        private bool DrawProp(Rect local, WorldMapHexGrid g, float x, float y, string visual, bool selected, string label, string key)
        {
            if (schemeMarkers)
                return false;
            (MapLabArtSet _, MapLabArtEntry e) = MainArt(visual);
            if (e == null)
                return false;
            Rect r = LocalRect(local, g, PropCanvasRect(x, y, e));
            bool bad = key != null && entranceBadKeys.Contains(key);
            if (Event.current.type == EventType.Repaint)
            {
                if (selected || bad)
                    EditorGUI.DrawRect(new Rect(r.x - 2f, r.y - 2f, r.width + 4f, r.height + 4f), bad ? new Color(0.9f, 0.15f, 0.1f, 0.35f) : new Color(1f, 0.85f, 0.3f, 0.25f));
                GUI.DrawTexture(r, e.Texture, ScaleMode.StretchToFill);
            }
            Vector2 door = CanvasToLocal(local, g, EntranceCanvas(x, y, e).x, EntranceCanvas(x, y, e).y);
            float dr = Mathf.Clamp(r.width * 0.04f, 3f, 6f);
            Disc(door, dr + 1.5f, new Color(0f, 0f, 0f, 0.85f));
            Disc(door, dr, e.HasEntrance ? (bad ? new Color(1f, 0.25f, 0.2f) : new Color(0.3f, 0.95f, 0.9f)) : new Color(0.7f, 0.7f, 0.7f));
            if (!string.IsNullOrEmpty(label) && r.width > 18f)
                GUI.Label(new Rect(r.center.x - 80f, r.yMax + 1f, 160f, 16f), label, selected ? PropLabelBold : PropLabel);
            return true;
        }

        // Попадание по рисунку места (пиксели полотна).
        private bool HitProp(double px, double py, float x, float y, string visual)
        {
            if (schemeMarkers)
                return false;
            (MapLabArtSet _, MapLabArtEntry e) = MainArt(visual);
            return e != null && PropCanvasRect(x, y, e).Contains(new Vector2((float)px, (float)py));
        }

        // ---------------- Вход рисунка ----------------

        private void DrawEntranceInspector(string visual)
        {
            (MapLabArtSet set, MapLabArtEntry e) = MainArt(visual);
            if (e == null)
                return;
            Header("Вход рисунка " + e.Id);
            EditorGUILayout.LabelField(e.HasEntrance ? $"Задан: {e.Entrance.x:0.00} × {e.Entrance.y:0.00} (общий для всех копий рисунка)" : "Не задан — вход у опоры рисунка", EditorStyles.miniLabel);
            EditorGUILayout.BeginHorizontal();
            bool editing = entranceEditArt == e.Id;
            bool next = GUILayout.Toggle(editing, new GUIContent(editing ? "Кликните по рисунку…" : "Указать вход на холсте", "Клик по рисунку на холсте ставит точку входа: дверь, устье, ворота. Сюда должна прийти дорога; тут встаёт герой."), "Button");
            if (next != editing)
                entranceEditArt = next ? e.Id : null;
            if (e.HasEntrance && GUILayout.Button("Сбросить", GUILayout.Width(80f)))
            {
                Undo.RecordObject(set, "Редактор карты: вход рисунка");
                e.Entrance = new Vector2(-1f, -1f);
                EditorUtility.SetDirty(set);
                RecheckEntrances();
            }
            EditorGUILayout.EndHorizontal();
        }

        // Клик в режиме правки входа: по рисунку с этим ID — новая точка входа.
        private bool TrySetEntrance(double px, double py)
        {
            if (string.IsNullOrEmpty(entranceEditArt))
                return false;
            (MapLabArtSet set, MapLabArtEntry e) = FindArt(entranceEditArt);
            if (e == null)
            {
                entranceEditArt = null;
                return false;
            }
            foreach ((float x, float y, string visual, string _) in PropInstances())
            {
                (MapLabArtSet _, MapLabArtEntry main) = MainArt(visual);
                if (main != e)
                    continue;
                Rect r = PropCanvasRect(x, y, e);
                if (!r.Contains(new Vector2((float)px, (float)py)))
                    continue;
                Undo.RecordObject(set, "Редактор карты: вход рисунка");
                e.Entrance = new Vector2(((float)px - r.x) / r.width, 1f - ((float)py - r.y) / r.height);
                EditorUtility.SetDirty(set);
                entranceEditArt = null;
                RecheckEntrances();
                Repaint();
                return true;
            }
            ShowNotification(new GUIContent("Кликните по рисунку " + e.Id), 1.2);
            return true;
        }

        // Все рисунки мест на карте: точка, запись рисунка, ключ для подсветки.
        private IEnumerable<(float X, float Y, string Visual, string Key)> PropInstances()
        {
            for (int i = 0; i < Data.Places.Count; i++)
                yield return (Data.Places[i].At.X, Data.Places[i].At.Y, PlaceVisual(Data.Places[i]), "p" + i);
            for (int i = 0; i < Data.Features.Count; i++)
                yield return (Data.Features[i].At.X, Data.Features[i].At.Y, Data.Features[i].Visual, "f" + i);
            WorldMapHexGrid g = Data.Grid;
            for (int i = 0; i < Data.Villages.Count; i++)
            {
                AuthoredVillage v = Data.Villages[i];
                g.CellCenter(new WorldMapHexCell(v.Column, v.Row), out double vx, out double vy);
                yield return ((float)vx, (float)vy, VillageVisualOf(v, i), "v" + i);
            }
        }

        // Конец дороги рядом с местом (до 2 клеток) должен прийти ко входу его
        // рисунка (до 0,35 клетки). Дороги, идущие мимо, не проверяются.
        private void RecheckEntrances()
        {
            entranceProblems.Clear();
            entranceBadKeys.Clear();
            if (Data == null)
                return;
            WorldMapHexGrid g = Data.Grid;
            double near = g.HexWidth * 2.0, hit = g.HexWidth * 0.35;
            List<Vector2> ends = new List<Vector2>();
            foreach (AuthoredWorldMapLayout.RoadInfo road in Layout.Roads)
            {
                List<AuthoredPoint> pts = road.Smoothed;
                if (pts == null || pts.Count < 2)
                    continue;
                ends.Add(new Vector2(pts[0].X, pts[0].Y));
                ends.Add(new Vector2(pts[pts.Count - 1].X, pts[pts.Count - 1].Y));
            }
            foreach ((float x, float y, string visual, string key) in PropInstances())
            {
                (MapLabArtSet _, MapLabArtEntry e) = MainArt(visual);
                if (e == null)
                    continue;
                Vector2 door = EntranceCanvas(x, y, e);
                bool anyNear = false, anyHit = false;
                foreach (Vector2 end in ends)
                {
                    if (Vector2.Distance(end, new Vector2(x, y)) > near && Vector2.Distance(end, door) > near)
                        continue;
                    anyNear = true;
                    anyHit |= Vector2.Distance(end, door) <= hit;
                }
                if (!anyNear || anyHit)
                    continue;
                entranceBadKeys.Add(key);
                WorldMapHexCell cell = g.CellAtPixel(door.x, door.y);
                entranceProblems.Add((cell.Column, cell.Row, "Дорога не доходит до входа рисунка " + e.Id));
            }
        }

        private void DrawEntranceProblems()
        {
            if (entranceProblems.Count == 0)
                return;
            Header("Стык дорог и входов: " + entranceProblems.Count);
            foreach ((int column, int row, string text) in entranceProblems)
                if (GUILayout.Button(new GUIContent("⚠ " + text + $" ({column}:{row})", "Показать"), EditorStyles.miniButton))
                    CenterOn(column, row);
        }

        // Подсветка клетки под перетаскиваемым местом.
        private void DrawDragCell(Rect local, float x, float y)
        {
            WorldMapHexGrid g = Data.Grid;
            WorldMapHexCell cell = g.CellAtPixel(x, y);
            Vector2 c = CellToLocal(local, cell.Column, cell.Row);
            float hexPx = local.width / Mathf.Max(1, Data.Columns);
            Ring(c, hexPx * 0.55f, new Color(1f, 0.9f, 0.35f, 0.95f));
        }
    }
}
