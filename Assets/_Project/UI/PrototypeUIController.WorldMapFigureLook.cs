using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

// 12У-H: фигуры на живой карте.
// - Тень: мягкий тёмный овал под ногами героя и групп (свет карты слева
//   сверху — тень чуть вправо).
// - Лес: герой проходит за деревьями — заливка почти скрыта, виден светлый
//   контур фигуры. Контур строится один раз на кадр рисунка (кэш).
public partial class PrototypeUIController
{
    private readonly Dictionary<string, VisualElement> worldMapGroupShadows = new Dictionary<string, VisualElement>();
    private static readonly Dictionary<Texture2D, Texture2D> figureOutlines = new Dictionary<Texture2D, Texture2D>();
    private static readonly Color FigureOutlineColor = new Color(1f, 0.93f, 0.72f, 1f);

    private static VisualElement MakeFigureShadow(string name)
    {
        VisualElement shadow = new VisualElement { name = name, pickingMode = PickingMode.Ignore };
        shadow.style.position = Position.Absolute;
        shadow.style.left = 0f;
        shadow.style.top = 0f;
        shadow.style.backgroundColor = new Color(0.12f, 0.1f, 0.07f, 0.34f);
        shadow.style.borderTopLeftRadius = new Length(50f, LengthUnit.Percent);
        shadow.style.borderTopRightRadius = new Length(50f, LengthUnit.Percent);
        shadow.style.borderBottomLeftRadius = new Length(50f, LengthUnit.Percent);
        shadow.style.borderBottomRightRadius = new Length(50f, LengthUnit.Percent);
        return shadow;
    }

    // ground — точка опоры фигуры (пиксели полотна), height — рост фигуры.
    private static void PlaceFigureShadow(VisualElement shadow, Vector2 ground, float height, bool visible)
    {
        if (shadow == null)
            return;
        shadow.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        if (!visible)
            return;
        float w = height * 0.46f, h = height * 0.12f;
        shadow.style.width = w;
        shadow.style.height = h;
        shadow.style.translate = new Translate(ground.x - w * 0.4f, ground.y - h * 0.55f);
    }

    // Тень группы — в слое групп под всеми фигурами.
    private void PlaceGroupShadow(string actorId, float left, float top, float figureHeight, bool visible)
    {
        if (worldMapGroupLayer == null)
            return;
        if (!worldMapGroupShadows.TryGetValue(actorId, out VisualElement shadow) || shadow.parent != worldMapGroupLayer)
        {
            shadow = MakeFigureShadow("world-map-group-shadow-" + actorId);
            worldMapGroupLayer.Insert(0, shadow);
            worldMapGroupShadows[actorId] = shadow;
        }
        PlaceFigureShadow(shadow, new Vector2(left + figureHeight * 0.5f, top + figureHeight * 0.97f), figureHeight, visible);
    }

    // Светлый контур вокруг силуэта рисунка (снаружи, толщина ~2% высоты).
    private static Texture2D FigureOutline(Texture2D source)
    {
        if (source == null)
            return null;
        if (figureOutlines.TryGetValue(source, out Texture2D cached))
            return cached;
        // Пока считается (асинхронно) — без контура; потом — из кэша.
        RequestFigureOutline(source, Vector2.one, Vector2.zero, source.width, source.height, source.name, t => figureOutlines[source] = t, () => figureOutlines.Remove(source));
        return figureOutlines.TryGetValue(source, out cached) ? cached : null;
    }

    // Контуры кадров анимации (кадры лежат в атласах): по прямоугольнику кадра
    // и в уменьшенном разрешении — контуру полный размер не нужен.
    private static readonly Dictionary<Sprite, Texture2D> frameOutlines = new Dictionary<Sprite, Texture2D>();
    private const int FrameOutlineMaxHeight = 256;

    private static Texture2D FrameOutline(Sprite sprite)
    {
        if (sprite == null || sprite.texture == null)
            return null;
        if (frameOutlines.TryGetValue(sprite, out Texture2D cached))
            return cached;
        Texture2D atlas = sprite.texture;
        // Холст кадра — sprite.rect (textureRect обрезан по прозрачным полям).
        Rect r = sprite.rect;
        float k = Mathf.Min(1f, FrameOutlineMaxHeight / Mathf.Max(1f, r.height));
        int w = Mathf.Max(8, Mathf.RoundToInt(r.width * k)), h = Mathf.Max(8, Mathf.RoundToInt(r.height * k));
        Vector2 scale = new Vector2(r.width / atlas.width, r.height / atlas.height);
        Vector2 offset = new Vector2(r.x / atlas.width, r.y / atlas.height);
        RequestFigureOutline(atlas, scale, offset, w, h, sprite.name, t => frameOutlines[sprite] = t, () => frameOutlines.Remove(sprite));
        return frameOutlines.TryGetValue(sprite, out cached) ? cached : null;
    }

    // Контур — асинхронным чтением с видеокарты: синхронный ReadPixels на
    // каждом новом кадре анимации героя и групп давал рывки при ходьбе и
    // повороте. Пока ответа нет, в кэше null (контура нет пару кадров); не
    // больше OutlineRequestsPerFrame новых запросов за кадр. Без поддержки
    // асинхронного чтения — прежний синхронный расчёт.
    private const int OutlineRequestsPerFrame = 4;
    private static int outlineRequestFrame = -1, outlineRequestsThisFrame;

    private static void RequestFigureOutline(Texture2D source, Vector2 uvScale, Vector2 uvOffset, int w, int h, string name,
        System.Action<Texture2D> store, System.Action forget)
    {
        if (!SystemInfo.supportsAsyncGPUReadback)
        {
            store(BuildFigureOutline(source, uvScale, uvOffset, w, h, name));
            return;
        }
        if (outlineRequestFrame != Time.frameCount)
        {
            outlineRequestFrame = Time.frameCount;
            outlineRequestsThisFrame = 0;
        }
        if (outlineRequestsThisFrame >= OutlineRequestsPerFrame)
            return;
        outlineRequestsThisFrame++;
        store(null);
        RenderTexture rt = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32) { name = name + " · контур (чтение)" };
        Graphics.Blit(source, rt, uvScale, uvOffset);
        UnityEngine.Rendering.AsyncGPUReadback.Request(rt, 0, TextureFormat.RGBA32, request =>
        {
            try
            {
                if (request.hasError)
                {
                    forget();
                    return;
                }
                Color32[] pixels = request.GetData<Color32>().ToArray();
                store(OutlineFromPixels(pixels, w, h, name));
            }
            catch (System.Exception)
            {
                forget();
            }
            finally
            {
                rt.Release();
                Object.Destroy(rt);
            }
        });
    }

    // Светлый контур силуэта области (uvScale, uvOffset) текстуры source в
    // картинке w × h. Читаемость исходной текстуры не нужна (Blit).
    private static Texture2D BuildFigureOutline(Texture2D source, Vector2 uvScale, Vector2 uvOffset, int w, int h, string name)
    {
        RenderTexture rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32);
        RenderTexture keep = RenderTexture.active;
        Graphics.Blit(source, rt, uvScale, uvOffset);
        RenderTexture.active = rt;
        Texture2D readable = new Texture2D(w, h, TextureFormat.RGBA32, false);
        readable.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        readable.Apply();
        RenderTexture.active = keep;
        RenderTexture.ReleaseTemporary(rt);
        Color32[] pixels = readable.GetPixels32();
        Object.Destroy(readable);
        return OutlineFromPixels(pixels, w, h, name);
    }

    private static Texture2D OutlineFromPixels(Color32[] pixels, int w, int h, string name)
    {

        bool[] mask = new bool[w * h];
        for (int i = 0; i < mask.Length; i++)
            mask[i] = pixels[i].a > 90;
        int r = Mathf.Max(2, Mathf.RoundToInt(h * 0.018f));
        // Расширение маски: по строкам, затем по столбцам (квадратное ядро).
        bool[] rows = new bool[w * h];
        for (int y = 0; y < h; y++)
        {
            int last = -100000;
            for (int x = 0; x < w; x++)
                if (mask[y * w + x])
                    last = x;
                else if (x - last <= r)
                    rows[y * w + x] = true;
            last = 100000;
            for (int x = w - 1; x >= 0; x--)
                if (mask[y * w + x])
                    last = x;
                else if (last - x <= r)
                    rows[y * w + x] = true;
            for (int x = 0; x < w; x++)
                rows[y * w + x] |= mask[y * w + x];
        }
        bool[] grown = new bool[w * h];
        for (int x = 0; x < w; x++)
        {
            int last = -100000;
            for (int y = 0; y < h; y++)
                if (rows[y * w + x])
                    last = y;
                else if (y - last <= r)
                    grown[y * w + x] = true;
            last = 100000;
            for (int y = h - 1; y >= 0; y--)
                if (rows[y * w + x])
                    last = y;
                else if (last - y <= r)
                    grown[y * w + x] = true;
            for (int y = 0; y < h; y++)
                grown[y * w + x] |= rows[y * w + x];
        }
        Color32 line = FigureOutlineColor;
        Color32 clear = new Color32(0, 0, 0, 0);
        Color32[] result = new Color32[w * h];
        for (int i = 0; i < result.Length; i++)
            result[i] = grown[i] && !mask[i] ? line : clear;
        Texture2D outline = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = name + " · контур", wrapMode = TextureWrapMode.Clamp };
        outline.SetPixels32(result);
        outline.Apply(false, true);
        return outline;
    }
}
