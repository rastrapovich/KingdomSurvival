using System.Collections.Generic;
using NUnit.Framework;

// 12Ф-6 «Истории и группы мира»: якоря, тайник пилота на якоре автора,
// группы автора и заселение генератором поверх авторской карты.
public sealed class AuthoredWorldMapStoriesTests
{
    // Как роль тайника пилота (FreePlayCacheStory.CacheRole).
    private static readonly StoryRoleSpec CacheRole = new StoryRoleSpec
    {
        StoryId = "freeplay.cache",
        RoleId = "cache",
        AnchorId = AuthoredWorldMapStories.CacheAnchorId,
        MinTravelHours = 0.0,
        MaxTravelHours = 40.0,
        Terrains = new List<WorldMapGameplayTerrainType> { WorldMapGameplayTerrainType.OpenGround }
    };

    private static AuthoredPoint At(AuthoredWorldMapData data, int column, int row)
    {
        data.Grid.CellCenter(new WorldMapHexCell(column, row), out double x, out double y);
        return new AuthoredPoint(x, y);
    }

    [Test]
    public void Anchor_ReachesCampaignMap_AndBindsStoryRole()
    {
        AuthoredWorldMapData data = AuthoredWorldMapData.CreateDefault(50, 30);
        AuthoredPoint at = At(data, 8, 24);
        data.Anchors.Add(new AuthoredAnchor { Id = AuthoredWorldMapStories.CacheAnchorId, Name = "Тайник", At = at, RadiusHexes = 1.5f });
        GeneratedWorldMap map = AuthoredWorldMapBuilder.Build(data, 5);
        Assert.IsNotNull(map.FindAnchor(AuthoredWorldMapStories.CacheAnchorId));

        GameState state = new CampaignSetup { WorldSeed = 5, MapHexesAcross = map.HexesAcross }.CreateCampaign(generatedMap: map);
        StoryRoleBindingData binding = WorldMapStoryBinder.Bind(state, CacheRole, 50f, 50f);
        Assert.IsTrue(binding.Bound);
        WorldMapHexGrid g = map.CreateGrid();
        Assert.AreEqual(g.PixelToPercentX(at.X), binding.XPercent, 0.01f, "Тайник — на якоре автора.");
        StringAssert.Contains(AuthoredWorldMapStories.CacheAnchorId, binding.Reason);

        GeneratedWorldMap loaded = UnityEngine.JsonUtility.FromJson<GeneratedWorldMap>(UnityEngine.JsonUtility.ToJson(map));
        Assert.AreEqual(1.5f, loaded.FindAnchor(AuthoredWorldMapStories.CacheAnchorId).RadiusHexes, 1e-4f, "Якорь переживает сохранение.");
    }

    [Test]
    public void WithoutAnchor_StoryStillChoosesItsOwnPlace()
    {
        AuthoredWorldMapData data = AuthoredWorldMapData.CreateDefault(50, 30);
        GeneratedWorldMap map = AuthoredWorldMapBuilder.Build(data, 5);
        GameState state = new CampaignSetup { WorldSeed = 5, MapHexesAcross = map.HexesAcross }.CreateCampaign(generatedMap: map);
        StoryRoleBindingData binding = WorldMapStoryBinder.Bind(state, CacheRole, map.StartXPercent, map.StartYPercent);
        Assert.IsNotNull(binding);
        StringAssert.DoesNotContain("Якорь автора", binding.Reason);
    }

    [Test]
    public void Validation_AnchorIdAndDuplicates()
    {
        AuthoredWorldMapData data = AuthoredWorldMapData.CreateDefault(40, 30);
        data.Anchors.Add(new AuthoredAnchor { Id = "Плохой ID", At = At(data, 5, 5) });
        data.Anchors.Add(new AuthoredAnchor { Id = "same", At = At(data, 10, 5) });
        data.Anchors.Add(new AuthoredAnchor { Id = "same", At = At(data, 12, 5) });
        List<AuthoredWorldMapValidation.Problem> problems = AuthoredWorldMapValidation.Check(data, new WorldMapMovementRules());
        Assert.IsTrue(problems.Exists(p => p.IsError && p.Text.Contains("латиницей")));
        Assert.IsTrue(problems.Exists(p => p.IsError && p.Text.Contains("повторяется")));
        Assert.IsTrue(AuthoredWorldMapStories.IsValidId(AuthoredWorldMapStories.NewId(data)));
    }

    [Test]
    public void AuthorGroup_StandsAtAuthorPoint_WithTerritory()
    {
        AuthoredWorldMapData data = AuthoredWorldMapData.CreateDefault(50, 34);
        data.AutoPopulation = false;
        WorldMapGenerationSettings settings = WorldMapGenerationSettings.CreateDefault();
        string presetId = settings.Population.Presets.Find(p => p.Role == WorldMapGroupRule.Beast).Id;
        AuthoredPoint lair = At(data, 40, 8);
        data.Groups.Add(new AuthoredGroup { PresetId = presetId, Name = "Волки у брода", At = lair, RadiusHexes = 2f });

        GeneratedWorldMap map = AuthoredWorldMapStories.BuildPopulated(data, 9, settings);
        Assert.AreEqual(1, map.Actors.Count, "Без заселения — только группа автора.");
        GeneratedMapActor actor = map.Actors[0];
        Assert.AreEqual("Волки у брода", actor.Name);
        WorldMapHexGrid g = map.CreateGrid();
        Assert.Less(g.DistanceHexes(actor.HomeXPercent, actor.HomeYPercent, g.PixelToPercentX(lair.X), g.PixelToPercentY(lair.Y)), 0.6);
        Assert.Greater(actor.RouteCells.Count, 1, "Бродит по территории.");
        Assert.AreEqual(1, map.PopulationSources.Count);
        Assert.AreEqual(2f, map.PopulationSources[0].RadiusHexes, 1e-4f);
    }

    [Test]
    public void AutoPopulation_FillsAuthoredMap_GeographyUnchanged()
    {
        AuthoredWorldMapData data = AuthoredWorldMapData.CreateDefault(80, 54);
        data.Villages.Add(new AuthoredVillage { Column = 70, Row = 44, Size = 2 });
        AuthoredPoint c = At(data, 15, 40);
        foreach ((int index, float _) in AuthoredWorldMapEditing.CellsInBrush(data, c.X, c.Y, 8f, 0f))
            data.Terrain[index] = (byte)WorldMapGameplayTerrainType.Forest;
        AuthoredWorldMapRoads.ConnectVillages(data, 0.3f, 1, false, 0.3f);
        data.Commit();

        GeneratedWorldMap plain = AuthoredWorldMapBuilder.Build(data, 21);
        GeneratedWorldMap map = AuthoredWorldMapStories.BuildPopulated(data, 21, WorldMapGenerationSettings.CreateDefault());
        Assert.AreEqual(plain.TerrainCells, map.TerrainCells, "Генератор не меняет географию.");
        Assert.AreEqual(plain.Villages.Count, map.Villages.Count);
        Assert.Greater(map.Actors.Count, 0, "Генератор заселил карту.");

        GameState state = new CampaignSetup { WorldSeed = 21, MapHexesAcross = map.HexesAcross }.CreateCampaign(generatedMap: map);
        Assert.AreEqual(map.Actors.Count, state.GeneratedMap.Actors.Count);
    }

    [Test]
    public void Resize_MovesAnchorsAndGroups()
    {
        AuthoredWorldMapData data = AuthoredWorldMapData.CreateDefault(30, 20);
        data.Anchors.Add(new AuthoredAnchor { Id = "a", At = At(data, 5, 5) });
        data.Groups.Add(new AuthoredGroup { PresetId = "x", At = At(data, 6, 6) });
        AuthoredWorldMapEditing.Resize(data, 2, 0, 2, 0);
        Assert.AreEqual(At(data, 7, 7).X, data.Anchors[0].At.X, 0.01f);
        Assert.AreEqual(At(data, 8, 8).Y, data.Groups[0].At.Y, 0.01f);
    }
}
