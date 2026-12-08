using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using KingdomSurvival.MapLab;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace KingdomSurvival.MapLabBridge
{
    // 12Ф-8: живописный рисунок карты для Редактора карты. Та же сборка MapLab,
    // что у игры (MapLabRegionPlan → MapLabView), но по шагам: тяжёлые расчёты
    // (данные, покраска, тени, перо) идут в фоновых потоках, окно редактора
    // не замирает. В конце — снимок ортографической камерой сверху под
    // игровым наклоном, плитками в процентах полотна (как MapLabGameMap.Bake),
    // поэтому рисунок ложится ровно под схему редактора.
    //
    // Правила стабильности MapLab на D3D12 (память проекта): в редакторе без
    // MSAA и alpha-to-coverage, своя камера со своим слоем.
    public sealed class MapLabLivePreview
    {
        public const int Layer = 30;

        public readonly List<(Texture2D Texture, Rect Percent)> Tiles = new List<(Texture2D, Rect)>();
        public string Error = string.Empty;
        public string Stage = string.Empty;
        public double BuildMs;
        public bool Done;
        // Покраска этой сборки (пиксели тайлов сохранены) — для следующей.
        public MapLabTiledPainter.Result Paint;
        // Сколько тайлов перекрашено (-1 — полная покраска) и всего тайлов.
        public int RepaintedTiles = -1;
        public int TotalTiles;
        // Этапы сборки MapLab (мс) — для замеров.
        public string Phases = string.Empty;

        private GameObject cameraObject, mapObject;
        private MapLabSettings settings;
        private MapLabView view;
        private IEnumerator pending;
        private Stopwatch watch;
        private float pitch;
        private float texels;
        private int tileSize;

        public float Progress => view != null ? view.BuildProgress : 0f;

        // Плотность покраски предпросмотра (ниже игровой: быстрее полная сборка).
        public const float PaintTexelsPerUnit = 4f;

        // Начать сборку. texelsPerUnit — плотность снимка. reuse — покраска
        // прошлой сборки той же карты: перекрашивается только участок
        // dirtyPercent (проценты полотна карты), прочее копируется. ink —
        // тушевые линии (дольше на ~3,5 с; без неё дороги рисуются краской).
        public static MapLabLivePreview Start(GeneratedWorldMap plan, float texelsPerUnit = 3f,
            MapLabTiledPainter.Result reuse = null, Rect dirtyPercent = default, bool ink = false)
        {
            MapLabLivePreview p = new MapLabLivePreview { watch = Stopwatch.StartNew() };
            MapLabGameAssets assets = MapLabGameAssets.Load();
            if (plan == null || !plan.IsValid || assets == null || assets.Profile == null)
            {
                p.Error = "Нет профиля рисунка игры (MapLabGameAssets) — «Генератор карты» → «Сервис» → подготовить рисунок карты для игры.";
                p.Done = true;
                return p;
            }
            try
            {
                p.settings = Object.Instantiate(assets.Profile);
                p.settings.name = "MapLab Live Preview Profile";
                MapLabRegionPlan.Apply(plan, p.settings);
                // Предпросмотр: сетка 129 (данные в десятки раз быстрее),
                // покраска — обзорной плотности, без alpha-to-coverage.
                p.settings.General.Quality = MapLabQuality.Samples129;
                p.settings.Stage05.AlphaToCoverage = false;
                // Без подгрузки участков: покраска целиком в тайлах, их можно
                // переиспользовать (и подгрузка переживала бы сборку потоками).
                p.settings.Stage05.PaintStreaming = MapLabPaintStreaming.Off;
                p.settings.Stage03.PaintTexelsPerUnit = PaintTexelsPerUnit;
                p.settings.Stage03.Ink = ink;
                p.pitch = Mathf.Clamp(assets.PitchDegrees, 20f, 80f);
                p.texels = Mathf.Clamp(texelsPerUnit, 1f, 8f);
                p.tileSize = Mathf.Clamp(assets.TileSize, 256, 2048) / 4 * 4;

                p.cameraObject = new GameObject("MapLab Live Preview Camera") { hideFlags = HideFlags.HideAndDontSave };
                Camera cam = p.cameraObject.AddComponent<Camera>();
                cam.enabled = false;
                cam.orthographic = true;
                cam.allowMSAA = false;
                cam.allowHDR = false;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.cullingMask = 1 << Layer;
                MapLabCameraRig rig = p.cameraObject.AddComponent<MapLabCameraRig>();
                rig.enabled = false;

                p.mapObject = new GameObject("MapLab Live Preview") { hideFlags = HideFlags.HideAndDontSave };
                p.view = p.mapObject.AddComponent<MapLabView>();
                p.view.GenerateOnLoad = false;
                MapLabMarker marker = p.mapObject.AddComponent<MapLabMarker>();
                marker.AutoPlace = false;
                marker.enabled = false;
                assets.ApplyTo(p.view);
                p.view.CameraRig = rig;
                p.view.Settings = p.settings;
                p.view.KeepTilePixels = true;
                if (reuse != null && dirtyPercent.width > 0f && dirtyPercent.height > 0f)
                {
                    MapLabRegionPlan.Mapping m = MapLabRegionPlan.MappingFor(plan, p.settings);
                    Vector2 a = m.ToWorld(dirtyPercent.xMin, dirtyPercent.yMin);
                    Vector2 b = m.ToWorld(dirtyPercent.xMax, dirtyPercent.yMax);
                    p.view.ReusePaint = reuse;
                    p.view.ReuseDirtyWorld = Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
                }
                p.pending = p.view.GenerateStepwise();
            }
            catch (Exception exception)
            {
                p.Fail(exception);
            }
            return p;
        }

        // Продвинуть сборку (раз в кадр редактора). true — готово или ошибка.
        public bool Advance()
        {
            if (Done)
                return true;
            try
            {
                Stage = view != null ? view.BuildStage : string.Empty;
                if (pending != null && pending.MoveNext())
                    return false;
                pending = null;
                Paint = view.LastTiledPaint;
                RepaintedTiles = view.LastRepaintedTiles;
                TotalTiles = Paint != null ? Paint.Tiles.Count : 0;
                Phases = "пятна " + view.LastWashMs.ToString("0") + "; покраска тайлов " + (Paint != null ? Paint.Milliseconds : 0f).ToString("0") + " (поля " + (Paint != null ? Paint.FieldsMs : 0f).ToString("0") + "); ";
                foreach (System.Collections.Generic.KeyValuePair<string, float> phase in view.Phases)
                    if (phase.Value >= 50f)
                        Phases += phase.Key + " " + phase.Value.ToString("0") + "; ";
                Capture();
            }
            catch (Exception exception)
            {
                Fail(exception);
            }
            Cleanup();
            Done = true;
            BuildMs = watch.Elapsed.TotalMilliseconds;
            return true;
        }

        private void Capture()
        {
            Transform markerRoot = mapObject.transform.Find(MapLabMarker.RootName);
            if (markerRoot != null)
                markerRoot.gameObject.SetActive(false);
            SetLayer(mapObject.transform);

            MapLabData data = view.Data;
            Camera cam = cameraObject.GetComponent<Camera>();
            MapLabCameraRig rig = cameraObject.GetComponent<MapLabCameraRig>();
            Rect play = data.PlayRect.width > 0f ? data.PlayRect : new Rect(0f, 0f, data.Size, data.Size);
            rig.Zoom = 1f;
            Quaternion rotation = Quaternion.Euler(pitch, 0f, 0f);
            float sin = Mathf.Sin(pitch * Mathf.Deg2Rad);
            int width = Mathf.CeilToInt(play.width * texels / 4f) * 4;
            int height = Mathf.CeilToInt(play.height * sin * texels / 4f) * 4;
            float mean = 0f;
            for (int i = 0; i < 16; i++)
                for (int j = 0; j < 16; j++)
                    mean += data.SampleHeight(play.xMin + (i + 0.5f) / 16f * play.width, play.yMin + (j + 0.5f) / 16f * play.height);
            mean /= 256f;
            cam.backgroundColor = view.BackgroundColor;
            float distance = data.Size * 2f + 200f;
            cam.nearClipPlane = Mathf.Max(0.3f, distance - data.Size * 1.6f - 60f);
            cam.farClipPlane = distance + data.Size * 1.6f + 60f;
            for (int top = 0; top < height; top += tileSize)
            {
                for (int left = 0; left < width; left += tileSize)
                {
                    int tw = Mathf.Min(tileSize, width - left), th = Mathf.Min(tileSize, height - top);
                    Vector3 target = new Vector3(play.xMin + (left + tw * 0.5f) / texels, mean, play.yMax - (top + th * 0.5f) / texels / sin);
                    rig.Target = target;
                    cam.aspect = tw / (float)th;
                    cam.orthographicSize = th / texels * 0.5f;
                    cameraObject.transform.SetPositionAndRotation(target - rotation * Vector3.forward * distance, rotation);
                    view.OnCameraChanged();
                    Tiles.Add((RenderTile(cam, tw, th), new Rect(left * 100f / width, top * 100f / height, tw * 100f / width, th * 100f / height)));
                }
            }
        }

        private static void SetLayer(Transform t)
        {
            t.gameObject.layer = Layer;
            for (int i = 0; i < t.childCount; i++)
                SetLayer(t.GetChild(i));
        }

        // Одна постоянная цель рендера на все снимки: создавать и сразу
        // освобождать RenderTexture после MapLab-рендера на D3D12 нельзя
        // (память проекта) — она живёт, пока не понадобится крупнее.
        private static RenderTexture target;

        private static RenderTexture Target(int width, int height)
        {
            if (target != null && target.width >= width && target.height >= height)
                return target;
            int w = Mathf.Max(width, target != null ? target.width : 0);
            int h = Mathf.Max(height, target != null ? target.height : 0);
            // Прежняя цель не освобождается сразу — уходит при выгрузке домена.
            target = new RenderTexture(w, h, 24, GraphicsFormat.R8G8B8A8_SRGB)
            {
                name = "MapLab Live Preview Target",
                antiAliasing = 1,
                hideFlags = HideFlags.HideAndDontSave
            };
            target.Create();
            return target;
        }

        private static Texture2D RenderTile(Camera cam, int width, int height)
        {
            RenderTexture previous = RenderTexture.active;
            RenderTexture rt = Target(width, height);
            try
            {
                cam.targetTexture = rt;
                cam.rect = new Rect(0f, 0f, width / (float)rt.width, height / (float)rt.height);
                Shader.SetGlobalFloat("_MapLabPixelScale", 1f);
                cam.Render();
                RenderTexture.active = rt;
                Texture2D texture = new Texture2D(width, height, TextureFormat.RGBA32, false, false)
                {
                    name = "MapLab Live Preview",
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                    hideFlags = HideFlags.HideAndDontSave
                };
                texture.ReadPixels(new Rect(0, 0, width, height), 0, 0, false);
                texture.Apply(false, false);
                return texture;
            }
            finally
            {
                cam.targetTexture = null;
                cam.rect = new Rect(0f, 0f, 1f, 1f);
                RenderTexture.active = previous;
            }
        }

        private void Fail(Exception exception)
        {
            Error = "MapLab: " + exception.Message;
            Debug.LogException(exception);
            pending = null;
        }

        // Прервать сборку и убрать временные объекты (новая правка или закрытие окна).
        public void Cancel()
        {
            pending = null;
            Cleanup();
            Done = true;
        }

        private void Cleanup()
        {
            if (mapObject != null)
            {
                view?.Clear();
                Object.DestroyImmediate(mapObject);
                mapObject = null;
            }
            if (cameraObject != null)
            {
                Object.DestroyImmediate(cameraObject);
                cameraObject = null;
            }
            if (settings != null)
            {
                Object.DestroyImmediate(settings);
                settings = null;
            }
        }

        public void DestroyTiles()
        {
            foreach ((Texture2D t, Rect _) in Tiles)
                if (t != null)
                    Object.DestroyImmediate(t);
            Tiles.Clear();
        }
    }
}
