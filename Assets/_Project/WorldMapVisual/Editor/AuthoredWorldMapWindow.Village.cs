using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace KingdomSurvival.WorldMapVisual.Editor
{
    // «Деревни» → ручная планировка: автор сам ставит избы, амбары, колодец и
    // здания услуг, двигает их, выбирает ракурс и услугу. Деревня двигается
    // вместе со своими зданиями.
    public sealed partial class AuthoredWorldMapWindow
    {
        private static readonly (string Key, string Title)[] BuildingPalette =
        {
            ("house:0", "Изба (солома)"), ("house:1", "Изба (тёс)"), ("barn", "Амбар"), ("well", "Колодец"),
            ("role:tavern", "Корчма"), ("role:merchant", "Лавка"), ("role:board", "Доска"),
            ("role:healer", "Знахарка"), ("role:elder", "Староста"), ("role:smithy", "Кузница")
        };

        private static readonly string[] ViewTitles = { "↙ спереди слева", "↘ спереди справа", "↖ сзади слева", "↗ сзади справа" };

        private string buildingBrush;
        private int selectedBuilding = -1;
        private bool draggingBuilding;

        private AuthoredVillage SelectedVillage =>
            selectedVillage >= 0 && selectedVillage < Data.Villages.Count ? Data.Villages[selectedVillage] : null;

        private bool EditingBuildings => tool == Tool.Villages && SelectedVillage?.ManualLayout == true;

        // Услуги профиля деревни (по действиям Базы поселений).
        private List<string> ProfileRoles(AuthoredVillage village)
        {
            List<string> roles = new List<string>();
            if (string.IsNullOrEmpty(village.ProfileId))
                return roles;
            EnsureProfiles();
            SettlementProfileDefinition profile = SettlementCatalog.Current.FindProfile(village.ProfileId);
            if (profile?.Actions == null)
                return roles;
            foreach (SettlementActionDefinition action in profile.Actions)
            {
                string role = action == null ? null : RoleOfAction(action.Type);
                if (role != null && !roles.Contains(role))
                    roles.Add(role);
            }
            return roles;
        }

        private static string RoleOfAction(SettlementActionType type)
        {
            switch (type)
            {
                case SettlementActionType.Tavern: return "tavern";
                case SettlementActionType.Trade: return "merchant";
                case SettlementActionType.NoticeBoard: return "board";
                case SettlementActionType.Healer: return "healer";
                case SettlementActionType.Dialogue: return "elder";
                default: return null;
            }
        }

        private void DrawVillageLayout(AuthoredVillage village)
        {
            Header("Планировка");
            EditorGUI.BeginChangeCheck();
            bool manual = GUILayout.Toolbar(village.ManualLayout ? 1 : 0, new[] { "Сама (MapLab)", "Вручную" }) == 1;
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(asset, "Редактор карты: планировка деревни");
                village.ManualLayout = manual;
                if (manual && village.Buildings.Count == 0)
                    AuthoredWorldMapVillage.FillTemplate(Data, village, ProfileRoles(village));
                selectedBuilding = -1;
                MarkChanged(true);
            }
            if (!village.ManualLayout)
                return;

            Header("Поставить здание");
            for (int i = 0; i < BuildingPalette.Length; i += 2)
            {
                EditorGUILayout.BeginHorizontal();
                for (int j = i; j < Mathf.Min(BuildingPalette.Length, i + 2); j++)
                {
                    bool on = buildingBrush == BuildingPalette[j].Key;
                    if (GUILayout.Toggle(on, BuildingPalette[j].Title, "Button") != on)
                    {
                        buildingBrush = on ? null : BuildingPalette[j].Key;
                        selectedBuilding = -1;
                    }
                }
                EditorGUILayout.EndHorizontal();
            }
            EditorGUILayout.HelpBox(buildingBrush != null
                ? "Клик по карте — поставить. Ещё раз по кнопке — снять выбор."
                : "Клик по зданию — выбрать, тянуть — двигать, Del — удалить. Клик по пустому месту — выбрать деревню или поставить новую.", MessageType.None);
            if (GUILayout.Button(new GUIContent("Шаблон по размеру", "Колодец и избы вокруг; услуги профиля — ближе к колодцу. Текущие здания заменятся.")) &&
                (village.Buildings.Count == 0 || EditorUtility.DisplayDialog("Шаблон деревни", "Заменить здания деревни шаблоном? Отменить можно Ctrl+Z.", "Заменить", "Отмена")))
            {
                Undo.RecordObject(asset, "Редактор карты: шаблон деревни");
                AuthoredWorldMapVillage.FillTemplate(Data, village, ProfileRoles(village));
                selectedBuilding = -1;
                MarkChanged(true);
            }

            Header("Здания: " + village.Buildings.Count);
            List<string> roles = ProfileRoles(village);
            for (int i = 0; i < village.Buildings.Count; i++)
            {
                AuthoredBuilding b = village.Buildings[i];
                string title = AuthoredWorldMapVillage.KindTitle(b);
                if (!string.IsNullOrEmpty(b.Role) && !string.IsNullOrEmpty(village.ProfileId) && !roles.Contains(b.Role))
                    title += "  ⚠ нет в профиле";
                if (GUILayout.Toggle(selectedBuilding == i, title, "Button") && selectedBuilding != i)
                {
                    selectedBuilding = i;
                    buildingBrush = null;
                }
            }
            if (!string.IsNullOrEmpty(village.ProfileId))
            {
                List<string> missing = new List<string>();
                foreach (string need in roles)
                    if (!village.Buildings.Exists(b => b.Role == need))
                        missing.Add(AuthoredWorldMapVillage.RoleTitle(need));
                if (missing.Count > 0)
                    EditorGUILayout.HelpBox("Услуги профиля без здания (в игре — в общем экране поселения): " + string.Join(", ", missing), MessageType.None);
            }

            if (selectedBuilding < 0 || selectedBuilding >= village.Buildings.Count)
                return;
            AuthoredBuilding sel = village.Buildings[selectedBuilding];
            Header("Выбранное здание");
            EditorGUI.BeginChangeCheck();
            string[] kinds = { "Изба", "Амбар", "Колодец" };
            int kind = sel.Kind == AuthoredBuilding.Barn ? 1 : sel.Kind == AuthoredBuilding.Well ? 2 : 0;
            kind = GUILayout.Toolbar(kind, kinds);
            string role = sel.Role;
            int variant = sel.Variant, view = sel.View;
            if (kind == 0)
            {
                string[] roleTitles = new string[AuthoredWorldMapVillage.Roles.Length + 1];
                roleTitles[0] = "Жилая";
                for (int r = 0; r < AuthoredWorldMapVillage.Roles.Length; r++)
                    roleTitles[r + 1] = AuthoredWorldMapVillage.RoleTitle(AuthoredWorldMapVillage.Roles[r]);
                int roleIndex = string.IsNullOrEmpty(role) ? 0 : System.Array.IndexOf(AuthoredWorldMapVillage.Roles, role) + 1;
                roleIndex = EditorGUILayout.Popup(new GUIContent("Услуга", "Здание услуги рисуется своим рисунком; в игре клик по нему открывает услугу"), Mathf.Max(0, roleIndex), roleTitles);
                role = roleIndex == 0 ? string.Empty : AuthoredWorldMapVillage.Roles[roleIndex - 1];
                if (string.IsNullOrEmpty(role))
                    variant = GUILayout.Toolbar(Mathf.Clamp(variant, 0, 1), new[] { "Солома", "Тёс" });
            }
            if (kind != 2)
            {
                EditorGUILayout.LabelField(new GUIContent("Ракурс", "Куда смотрит вход избы на рисунке"));
                view = GUILayout.SelectionGrid(Mathf.Clamp(view, 0, 3), ViewTitles, 2);
            }
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(asset, "Редактор карты: здание");
                sel.Kind = kind == 1 ? AuthoredBuilding.Barn : kind == 2 ? AuthoredBuilding.Well : AuthoredBuilding.House;
                sel.Role = kind == 0 ? role : string.Empty;
                sel.Variant = variant;
                sel.View = view;
                MarkChanged(true);
            }
            if (GUILayout.Button("Удалить здание (Del)"))
                DeleteSelectedBuilding();
        }

        private bool VillageLayoutPointerDown(double px, double py)
        {
            AuthoredVillage village = SelectedVillage;
            if (village == null || !village.ManualLayout)
                return false;
            double pick = PickPixels * 1.4 * CanvasPerScreenPixel;
            if (buildingBrush == null)
            {
                for (int i = village.Buildings.Count - 1; i >= 0; i--)
                {
                    AuthoredBuilding b = village.Buildings[i];
                    if (AuthoredWorldMapLines.Dist(px, py, b.At.X, b.At.Y) <= pick)
                    {
                        selectedBuilding = i;
                        draggingBuilding = true;
                        Repaint();
                        return true;
                    }
                }
                selectedBuilding = -1;
                return false;
            }
            Undo.RecordObject(asset, "Редактор карты: новое здание");
            AuthoredBuilding added = new AuthoredBuilding { At = new AuthoredPoint(px, py) };
            if (buildingBrush.StartsWith("house:"))
                added.Variant = buildingBrush.EndsWith("1") ? 1 : 0;
            else if (buildingBrush == "barn")
                added.Kind = AuthoredBuilding.Barn;
            else if (buildingBrush == "well")
                added.Kind = AuthoredBuilding.Well;
            else if (buildingBrush.StartsWith("role:"))
                added.Role = buildingBrush.Substring(5);
            village.Buildings.Add(added);
            selectedBuilding = village.Buildings.Count - 1;
            draggingBuilding = true;
            MarkChanged(true);
            return true;
        }

        private bool VillageLayoutPointerDrag(double px, double py)
        {
            AuthoredVillage village = SelectedVillage;
            if (!draggingBuilding || village == null || selectedBuilding < 0 || selectedBuilding >= village.Buildings.Count)
                return false;
            Undo.RecordObject(asset, "Редактор карты: двигать здание");
            village.Buildings[selectedBuilding].At.X = (float)px;
            village.Buildings[selectedBuilding].At.Y = (float)py;
            MarkChanged(true);
            return true;
        }

        private bool DeleteSelectedBuilding()
        {
            AuthoredVillage village = SelectedVillage;
            if (village == null || selectedBuilding < 0 || selectedBuilding >= village.Buildings.Count)
                return false;
            Undo.RecordObject(asset, "Редактор карты: удалить здание");
            village.Buildings.RemoveAt(selectedBuilding);
            selectedBuilding = -1;
            MarkChanged(true);
            return true;
        }

        private void DrawVillageBuildings(Rect local)
        {
            WorldMapHexGrid g = Data.Grid;
            float hexPx = local.width / Mathf.Max(1, Data.Columns);
            GUIStyle label = new GUIStyle(EditorStyles.whiteMiniLabel) { alignment = TextAnchor.UpperCenter };
            for (int v = 0; v < Data.Villages.Count; v++)
            {
                AuthoredVillage village = Data.Villages[v];
                if (!village.ManualLayout || village.Buildings == null)
                    continue;
                bool mine = tool == Tool.Villages && v == selectedVillage;
                for (int i = 0; i < village.Buildings.Count; i++)
                {
                    AuthoredBuilding b = village.Buildings[i];
                    Vector2 p = CanvasToLocal(local, g, b.At.X, b.At.Y);
                    float size = Mathf.Max(5f, hexPx * (b.Kind == AuthoredBuilding.Barn ? 0.55f : 0.45f));
                    Color fill = b.Kind == AuthoredBuilding.Well ? new Color(0.35f, 0.6f, 0.9f)
                        : b.Kind == AuthoredBuilding.Barn ? new Color(0.55f, 0.5f, 0.45f)
                        : string.IsNullOrEmpty(b.Role) ? new Color(0.8f, 0.6f, 0.4f) : new Color(1f, 0.8f, 0.3f);
                    if (Event.current.type == EventType.Repaint)
                    {
                        if (b.Kind == AuthoredBuilding.Well)
                        {
                            Disc(p, size * 0.5f + 1.5f, new Color(0f, 0f, 0f, 0.85f));
                            Disc(p, size * 0.5f, fill);
                        }
                        else
                        {
                            EditorGUI.DrawRect(new Rect(p.x - size * 0.5f - 1.5f, p.y - size * 0.4f - 1.5f, size + 3f, size * 0.8f + 3f), new Color(0f, 0f, 0f, 0.85f));
                            EditorGUI.DrawRect(new Rect(p.x - size * 0.5f, p.y - size * 0.4f, size, size * 0.8f), fill);
                            // Метка входа по ракурсу: снизу — «спереди», сверху — «сзади».
                            float ex = (b.View % 2 == 0 ? -1f : 1f) * size * 0.35f, ey = (b.View < 2 ? 1f : -1f) * size * 0.45f;
                            Disc(p + new Vector2(ex, ey), Mathf.Max(1.5f, size * 0.12f), new Color(0.15f, 0.1f, 0.05f));
                        }
                    }
                    if (mine && selectedBuilding == i)
                        Ring(p, size * 0.9f, new Color(1f, 0.95f, 0.4f));
                    if (mine && hexPx > 14f && !string.IsNullOrEmpty(b.Role))
                        GUI.Label(new Rect(p.x - 60f, p.y + size * 0.45f, 120f, 14f), AuthoredWorldMapVillage.RoleTitle(b.Role), label);
                }
            }
        }
    }
}
