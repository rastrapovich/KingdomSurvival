using KingdomSurvival.SettlementDatabase;
using NUnit.Framework;
using UnityEngine;

// 12Х (канон v1.76): точки зданий на изображении экрана деревни. Один расчёт
// для окна «Базы поселений» и экрана игры: точка изображения → кадр и обратно
// при любом кадрировании; без записи — место по умолчанию.
public sealed class SettlementPointsTests
{
    [Test]
    public void ImageToFrame_AndBack_MatchForCoverAndContain()
    {
        foreach (bool cover in new[] { true, false })
        {
            Rect uv = SettlementImageMath.VisibleUv(2560f, 1440f, 1280f, 900f, cover, new Vector2(0.6f, 0.4f), 1.3f, out Rect draw);
            Vector2 image = new Vector2(0.55f, 0.45f);
            Assert.IsTrue(SettlementImageMath.ImageToFrame(image, uv, draw, out Vector2 frame), "Точка у фокуса видна.");
            Vector2 back = SettlementImageMath.FrameToImage(frame, uv, draw);
            Assert.AreEqual(image.x, back.x, 1e-4f);
            Assert.AreEqual(image.y, back.y, 1e-4f);
        }
    }

    [Test]
    public void ImageToFrame_WholeImage_IsIdentity()
    {
        Rect uv = SettlementImageMath.VisibleUv(1920f, 1080f, 1920f, 1080f, true, new Vector2(0.5f, 0.5f), 1f, out Rect draw);
        Assert.IsTrue(SettlementImageMath.ImageToFrame(new Vector2(0.25f, 0.8f), uv, draw, out Vector2 frame));
        Assert.AreEqual(0.25f, frame.x, 1e-4f);
        Assert.AreEqual(0.8f, frame.y, 1e-4f, "y — сверху вниз и в изображении, и в кадре.");
        Assert.IsFalse(SettlementImageMath.ImageToFrame(new Vector2(0.1f, 0.5f),
            SettlementImageMath.VisibleUv(1920f, 1080f, 500f, 1080f, true, new Vector2(0.9f, 0.5f), 1f, out Rect narrow), narrow, out _),
            "Срезанная кадрированием точка не видна.");
    }

    [Test]
    public void Points_AuthoredOrDefault()
    {
        SettlementArt art = new SettlementArt();
        art.Points.Add(new SettlementPointArt { ActionId = "action.tavern", Position = new Vector2(0.7f, 0.3f) });
        Assert.IsTrue(art.TryGetPoint("action.tavern", out Vector2 at));
        Assert.AreEqual(new Vector2(0.7f, 0.3f), at);
        Assert.IsFalse(art.TryGetPoint("action.shop", out _));
        for (int i = 0; i < 5; i++)
        {
            Vector2 p = SettlementImageMath.DefaultPoint(i, 5);
            Assert.Greater(p.x, 0.4f, "Правее текстовой панели.");
            Assert.Less(p.x, 0.95f);
            Assert.That(p.y, Is.InRange(0.4f, 0.8f));
        }
    }
}
