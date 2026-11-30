using System.IO;
using KingdomSurvival.ItemDatabase.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

// Рисунок вещи перетаскиванием файла с диска: копия в Icons/Catalog под ID
// вещи и импорт как спрайт иконки.
public sealed class ItemIconDropTests
{
    private const string ItemId = "item.test_icon_drop";
    private string externalFile;
    private string createdAsset;

    [TearDown]
    public void TearDown()
    {
        if (!string.IsNullOrEmpty(createdAsset))
            AssetDatabase.DeleteAsset(createdAsset);
        if (!string.IsNullOrEmpty(externalFile) && File.Exists(externalFile))
            File.Delete(externalFile);
    }

    [Test]
    public void DroppingPngFromDisk_CopiesIntoCatalogFolder_AsSprite()
    {
        Texture2D texture = new Texture2D(8, 8, TextureFormat.RGBA32, false);
        externalFile = Path.Combine(Path.GetTempPath(), "ks_item_icon_drop_test.png");
        File.WriteAllBytes(externalFile, texture.EncodeToPNG());
        Object.DestroyImmediate(texture);

        Sprite sprite = ItemIconDrop.FromFile(externalFile, ItemId, out string error);
        createdAsset = sprite != null ? AssetDatabase.GetAssetPath(sprite) : null;

        Assert.IsNull(error, error);
        Assert.IsNotNull(sprite);
        StringAssert.StartsWith(ItemCatalogImport.IconFolder + "/" + ItemId, createdAsset);
        TextureImporter importer = (TextureImporter)AssetImporter.GetAtPath(createdAsset);
        Assert.AreEqual(TextureImporterType.Sprite, importer.textureType);
        Assert.IsTrue(importer.alphaIsTransparency);
    }

    [Test]
    public void OnlyImageFilesAreAccepted()
    {
        Assert.IsTrue(ItemIconDrop.IsImageFile("C:/art/bag.PNG"));
        Assert.IsTrue(ItemIconDrop.IsImageFile("bag.jpg"));
        Assert.IsFalse(ItemIconDrop.IsImageFile("notes.txt"));
        Assert.IsFalse(ItemIconDrop.IsImageFile(null));
    }
}
