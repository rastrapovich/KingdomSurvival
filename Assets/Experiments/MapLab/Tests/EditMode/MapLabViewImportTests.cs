using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using KingdomSurvival.MapLab.Editor;

namespace KingdomSurvival.MapLab.Tests
{
    // Редактор карты: ракурс рисунка подгружается одной PNG — новая запись того
    // же набора по образцу (категория, вид, размер в мире), с группой и ракурсом.
    public sealed class MapLabViewImportTests
    {
        private const string Folder = "Assets/_TmpViewImportTest";

        [TearDown]
        public void TearDown()
        {
            AssetDatabase.DeleteAsset(Folder);
            string outside = Path.GetFullPath("Temp/ViewImportTest");
            if (Directory.Exists(outside))
                Directory.Delete(outside, true);
        }

        private static byte[] Png(int width, int height, Color color)
        {
            Texture2D t = new Texture2D(width, height, TextureFormat.RGBA32, false);
            Color32[] pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    bool solid = x > width / 4 && x < width * 3 / 4 && y > 2 && y < height * 3 / 4;
                    pixels[y * width + x] = solid ? (Color32)color : new Color32(0, 0, 0, 0);
                }
            t.SetPixels32(pixels);
            byte[] bytes = t.EncodeToPNG();
            Object.DestroyImmediate(t);
            return bytes;
        }

        [Test]
        public void AddView_CreatesEntryOfSameGroup_FromSample()
        {
            Directory.CreateDirectory(Path.GetFullPath(Folder));
            File.WriteAllBytes(Path.GetFullPath(Folder + "/Shed_A_FrontRight.png"), Png(64, 64, Color.red));
            AssetDatabase.ImportAsset(Folder + "/Shed_A_FrontRight.png", ImportAssetOptions.ForceSynchronousImport);
            MapLabArtSet set = ScriptableObject.CreateInstance<MapLabArtSet>();
            MapLabArtEntry sample = new MapLabArtEntry
            {
                Id = "Shed_A_FrontRight", Category = MapLabArtCategory.Building, Kind = MapLabObjectKind.House, WorldHeight = 5.5f,
                Texture = AssetDatabase.LoadAssetAtPath<Texture2D>(Folder + "/Shed_A_FrontRight.png"), Width = 64, Height = 64,
            };
            set.Entries.Add(sample);
            AssetDatabase.CreateAsset(set, Folder + "/Set.asset");

            Assert.AreEqual("Shed_A", MapLabViewImport.GroupOf(sample));
            Assert.AreEqual("FrontRight", MapLabViewImport.TagOf(sample));
            Assert.AreEqual(1, MapLabViewImport.Views(set, sample).Count);

            string outside = Path.GetFullPath("Temp/ViewImportTest");
            Directory.CreateDirectory(outside);
            string png = Path.Combine(outside, "any name.png");
            File.WriteAllBytes(png, Png(80, 60, Color.blue));
            MapLabArtEntry added = MapLabViewImport.AddView(set, sample, "BackLeft", png, out string error);

            Assert.IsNotNull(added, error);
            Assert.AreEqual("Shed_A_BackLeft", added.Id);
            Assert.AreEqual("Shed_A", added.VariantGroup);
            Assert.AreEqual("BackLeft", added.ViewTag);
            Assert.AreEqual(MapLabArtCategory.Building, added.Category);
            Assert.AreEqual(5.5f, added.WorldHeight, 1e-4f, "Размер в мире — как у образца.");
            Assert.AreEqual(80, added.Width);
            Assert.IsNotNull(added.Texture);
            StringAssert.StartsWith(Folder + "/Views/", AssetDatabase.GetAssetPath(added.Texture), "PNG — рядом с образцом.");
            Assert.AreSame(added, set.Find("Shed_A_BackLeft"), "Запись — в том же наборе.");
            Assert.AreEqual(2, MapLabViewImport.Views(set, sample).Count);
            Assert.AreEqual(2, MapLabViewImport.Views(set, added).Count, "Группа видна и от нового ракурса.");

            // Повторная подгрузка того же ракурса заменяет картинку, а не плодит записи.
            File.WriteAllBytes(png, Png(40, 40, Color.green));
            MapLabViewImport.AddView(set, sample, "BackLeft", png, out _);
            Assert.AreEqual(2, set.Entries.Count);
            Assert.AreEqual(40, set.Find("Shed_A_BackLeft").Width);
        }
    }
}
