using System.Collections.Generic;
using UnityEngine;

namespace KingdomSurvival.MapLab
{
    // v1.78: край над бездной — фон бездны, стены среза, дымка и водопады
    // (MapLabVoidEdge). Строится после скал, если у данных есть пустота.
    public sealed partial class MapLabView
    {
        public Shader VoidShader;
        public Shader WaterfallShader;
        public MapLabVoidEdge.Stats VoidStats { get; private set; } = new MapLabVoidEdge.Stats();
        // Спрайты у кромки (обломки, трещины, пена) — в план мелочи при сборке объектов.
        private List<MapLabVoidEdge.Decor> edgeDecor;

        // Цвет фона камеры: при пустоте — цвет бездны, иначе бумага.
        public Color BackgroundColor => data != null && data.HasVoid && Settings != null ? Settings.Void.VoidBottom : Palette.Paper;

        private void BuildVoid()
        {
            DestroyGroup("Void");
            edgeDecor = null;
            VoidStats = new MapLabVoidEdge.Stats();
            if (data == null || !data.HasVoid)
                return;
            if (VoidShader == null) VoidShader = Shader.Find("Kingdom Survival/MapLab/Void");
            if (WaterfallShader == null) WaterfallShader = Shader.Find("Kingdom Survival/MapLab/Waterfall");
            GameObject group = Group("Void");
            MapLabVoidSettings vs = Settings.Void;

            if (VoidShader != null)
            {
                Material bg = Own(new Material(VoidShader) { name = "MapLab Void" });
                bg.SetColor("_Top", vs.VoidTop);
                bg.SetColor("_Bottom", vs.VoidBottom);
                bg.SetColor("_LightColor", vs.LightColor);
                bg.SetFloat("_Lights", vs.Lights);
                ConfigureBackdrop(bg, vs);
                AddRenderer(group, "Void Background", MapLabVoidEdge.BackgroundMesh(data, Settings), bg);
            }

            MapLabVoidEdge.Kit kit = MapLabVoidEdge.KitOf(ResolvedArtSetEdge, ResolvedArtSet06, ResolvedArtSet05, ResolvedArtSetPoi);
            MapLabVoidEdge.Result edge = MapLabVoidEdge.Build(data, Settings, kit);
            VoidStats = edge.Stats;
            edgeDecor = edge.Decor;
            if (CliffShader != null)
            {
                List<string> keys = new List<string>(edge.Walls.Keys);
                keys.Sort(string.CompareOrdinal);
                foreach (string key in keys)
                {
                    Material m;
                    if (edge.Entries.TryGetValue(key, out MapLabArtEntry entry))
                    {
                        m = Own(new Material(CliffShader) { name = "MapLab Edge " + key });
                        ConfigureCliffMaterial(m, entry);
                        // Подошвы у среза нет: тушь подошвы и растворение под ней выключены.
                        m.SetFloat("_BaseV", 0f);
                        // Корни — после стен: мягкая кайма рисунка смешивается со
                        // стеной, а не с фоном (иначе светлый ореол — кайма пишет глубину).
                        if (entry.Role == "edge_roots")
                        {
                            m.renderQueue = m.shader.renderQueue + 1;
                            m.SetFloat("_AlphaFloor", 0.55f);
                        }
                    }
                    else
                    {
                        bool fresh = key == MapLabVoidEdge.PlaceholderFresh;
                        m = Own(new Material(CliffShader) { name = "MapLab Edge " + key });
                        m.SetTexture("_MainTex", Own(MapLabVoidEdge.PlaceholderWallTexture(fresh, data.Seed)));
                        m.SetTexture("_ShadeTex", Texture2D.whiteTexture);
                        m.SetFloat("_MapSize", data.Size);
                        m.SetVector("_LightDir", Settings.LightDirection);
                        m.SetFloat("_Saturation", Settings.PainterlyStyle.Saturation);
                        m.SetFloat("_BaseV", 0f);
                    }
                    // Тень рельефа под кромкой берётся в бездне — для стены её нет.
                    m.SetFloat("_GroundShade", 0f);
                    AddRenderer(group, "Edge " + key, edge.Walls[key].ToMesh("MapLab Edge " + key), m);
                }
            }
            if (WaterfallShader != null)
            {
                if (edge.Haze.Positions.Count > 0)
                {
                    Material haze = Own(new Material(WaterfallShader) { name = "MapLab Edge Haze" });
                    haze.SetTexture("_MainTex", Own(MapLabVoidEdge.HazeTexture(vs.Haze)));
                    haze.SetFloat("_Speed", 0f);
                    // Туман медленно плывёт вдоль среза.
                    haze.SetFloat("_Drift", 0.012f);
                    AddRenderer(group, "Edge Haze", edge.Haze.ToMesh("MapLab Edge Haze"), haze);
                }
                if (edge.Falls.Positions.Count > 0)
                {
                    Material fall = Own(new Material(WaterfallShader) { name = "MapLab Waterfall" });
                    fall.SetTexture("_MainTex", kit.FallBody != null ? ArtTexture(kit.FallBody) : Own(MapLabVoidEdge.WaterfallTexture()));
                    fall.SetFloat("_Speed", vs.WaterfallSpeed);
                    fall.SetFloat("_SeamFix", 1f);
                    fall.SetFloat("_Opacity", 3f);
                    // Глубина струи ближе к камере на 3 ед. (место на экране то же):
                    // её не закрывает кусок стены в загибе устья (уступ сбоку от струи).
                    fall.SetFloat("_DepthPull", 3f);
                    // Цвет реки этапа 05 — для ленты на воде и перегиба.
                    if (waterMaterial != null && waterMaterial.HasProperty("_Base"))
                        fall.SetColor("_River", waterMaterial.GetColor("_Base"));
                    AddRenderer(group, "Waterfalls", edge.Falls.ToMesh("MapLab Waterfalls"), fall);
                    Material mist = Own(new Material(WaterfallShader) { name = "MapLab Waterfall Mist" });
                    mist.SetTexture("_MainTex", kit.FallMist != null ? ArtTexture(kit.FallMist) : Own(MapLabVoidEdge.MistTexture()));
                    // Брызги тоже движутся: две фазы рисунка сползают вниз и
                    // перетекают одна в другую (без шва на зажатом рисунке).
                    mist.SetFloat("_Speed", vs.WaterfallSpeed * 0.45f);
                    mist.SetFloat("_Flow", 1f);
                    mist.renderQueue = mist.shader.renderQueue + 1;
                    mist.SetFloat("_DepthPull", 3f);
                    AddRenderer(group, "Waterfall Mist", edge.Mist.ToMesh("MapLab Waterfall Mist"), mist);
                }
            }
            ApplyBackgroundColor();
        }

        // Пакет 08: слои фона бездны (земля внизу, тучи, искры, дымка) с параллаксом.
        // Нет пакета или выключено — прежние градиент и огоньки.
        private void ConfigureBackdrop(Material bg, MapLabVoidSettings vs)
        {
            MapLabVoidBackdrop pack = ResolvedVoidBackdrop;
            bool on = vs.Backdrop && pack != null && pack.HasAny;
            bg.SetFloat("_Backdrop", on ? 1f : 0f);
            if (!on)
                return;
            Texture2D land = pack.Land(vs.LandVariant);
            if (land != null) bg.SetTexture("_LandTex", land);
            if (pack.Clouds != null) bg.SetTexture("_CloudTex", pack.Clouds);
            if (pack.SparksFar != null) bg.SetTexture("_SparkFarTex", pack.SparksFar);
            if (pack.SparksNear != null) bg.SetTexture("_SparkNearTex", pack.SparksNear);
            if (pack.Haze != null) bg.SetTexture("_HazeTex", pack.Haze);
            bg.SetVector("_Has", new Vector4(land != null ? 1f : 0f, pack.Clouds != null ? 1f : 0f, pack.SparksFar != null ? 1f : 0f, pack.SparksNear != null ? 1f : 0f));
            bg.SetFloat("_HasHaze", pack.Haze != null ? 1f : 0f);
            Rect play = data.PlayRect.width > 0f ? data.PlayRect : new Rect(0f, 0f, data.Size, data.Size);
            bg.SetVector("_MapArea", new Vector4(play.center.x, play.center.y, Mathf.Max(1f, play.width * 0.5f), Mathf.Max(1f, play.height * 0.5f)));
            bg.SetFloat("_MapY", data.MinHeight);
            bg.SetFloat("_LandCover", vs.LandCover);
            bg.SetFloat("_LandParallax", vs.LandParallax);
            bg.SetFloat("_Brightness", vs.BackdropBrightness);
            bg.SetVector("_Parallax", new Vector4(vs.CloudParallax, vs.SparkFarParallax, vs.SparkNearParallax, vs.HazeParallax));
            bg.SetVector("_Opacity", new Vector4(vs.CloudOpacity, vs.HazeOpacity, 0f, 0f));
        }

        // Камера сцены — под цвет бездны (за краем данных тоже бездна).
        private void ApplyBackgroundColor()
        {
            Camera cam = GetComponentInChildren<Camera>();
            if (cam == null)
                cam = Camera.main;
            if (cam != null && cam.clearFlags == CameraClearFlags.SolidColor)
                cam.backgroundColor = BackgroundColor;
        }
    }
}
