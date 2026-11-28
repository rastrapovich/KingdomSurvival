using System;
using System.Collections.Generic;
using System.Linq;

// 12Ф-6 (канон v1.71 §9.9.1): генератор остаётся для частного наполнения
// поверх авторской карты. Здесь — запуск стадий групп сторон и населения
// (звери, необычные обитатели, банды, дозоры, обозы) на уже собранной
// карте автора: география не меняется, меняются только Actors и
// PopulationSources. Поставленные автором логова и лагеря встают точно в
// его точки; остальное распределяет генератор от seed партии.
public sealed class AuthoredGroupPlacement
{
    public string PresetId = string.Empty;
    public string Name = string.Empty;
    public int Cell;
    // 0 — радиус территории из пресета.
    public float RadiusHexes;
}

public static partial class WorldMapGenerator
{
    public static void PopulateAuthored(
        GeneratedWorldMap map, WorldMapGenerationSettings settings, int seed,
        bool automatic, IList<AuthoredGroupPlacement> placements)
    {
        if (map == null || !map.IsValid)
            return;
        WorldMapGenerationSettings safe = (settings ?? WorldMapGenerationSettings.CreateDefault()).Clone();
        safe.Sanitize();
        // Сетка — ровно сетка карты автора (после Sanitize, который её не знает).
        safe.CanvasWidth = map.CanvasWidth;
        safe.CanvasHeight = map.CanvasHeight;
        safe.HexesAcross = map.HexesAcross;
        Builder builder = new Builder(safe, seed, map);
        builder.RunAuthoredPopulation(automatic, placements);
    }

    private sealed partial class Builder
    {
        // Строитель на готовой карте: клетки, высоты, вода, мосты и старт —
        // из карты автора; результат пишется в неё же.
        public Builder(WorldMapGenerationSettings settings, int seed, GeneratedWorldMap existing) : this(settings, seed)
        {
            result = existing;
            byte[] cells = existing.CreateTerrainLayer().CopyCells();
            Array.Copy(cells, terrain, Math.Min(cells.Length, terrain.Length));
            float[] heights = existing.AuthoredElevation();
            if (heights != null)
                Array.Copy(heights, elevation, Math.Min(heights.Length, elevation.Length));
            if (existing.LakeCells != null)
                foreach (int cell in existing.LakeCells)
                    if (cell >= 0 && cell < count)
                        lake[cell] = true;
            if (existing.RiverCells != null)
                foreach (int cell in existing.RiverCells)
                    if (cell >= 0 && cell < count)
                        riverId[cell] = 0;
            if (existing.BridgeSpans != null)
                for (int i = 0; i + 1 < existing.BridgeSpans.Count; i += 2)
                    bridgeSpans.Add((
                        grid.IndexOf(grid.CellAtPercent(existing.BridgeSpans[i].XPercent, existing.BridgeSpans[i].YPercent)),
                        grid.IndexOf(grid.CellAtPercent(existing.BridgeSpans[i + 1].XPercent, existing.BridgeSpans[i + 1].YPercent))));
            startCell = grid.IndexOf(grid.CellAtPercent(existing.StartXPercent, existing.StartYPercent));
            // Края карты автор заполняет сам — запасной кромки генератора нет.
            edgeBand = 1;
            WorldMapHexCell start = grid.CellAt(startCell);
            for (int i = 0; i < count; i++)
                protectedStart[i] = grid.CellAt(i).DistanceTo(start) <= settings.StartClearRadiusHexes;
            waterDistance = DistanceField(i => terrain[i] == Water, 8);
        }

        public void RunAuthoredPopulation(bool automatic, IList<AuthoredGroupPlacement> placements)
        {
            result.Actors.Clear();
            result.PopulationSources.Clear();
            result.PopulationReport = new GeneratedPopulationReport();
            if (automatic)
            {
                BuildFactions();
                BuildPopulation();
            }
            if (placements == null)
                return;
            WorldPopulationSettings pop = settings.Population ?? WorldPopulationSettings.CreateDefault();
            Dictionary<string, int> numbers = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (AuthoredGroupPlacement placement in placements)
            {
                WorldPopulationPreset preset = placement == null ? null : pop.Find(placement.PresetId);
                if (preset == null)
                {
                    Note(result.PopulationReport, placement?.PresetId ?? string.Empty, false, "Группа автора: нет пресета «" + placement?.PresetId + "».");
                    continue;
                }
                numbers.TryGetValue(preset.Id, out int n);
                numbers[preset.Id] = n + 1;
                PlaceAuthoredTerritory(preset, placement, "author-" + preset.Id + "-" + (n + 1));
            }
        }

        private void PlaceAuthoredTerritory(WorldPopulationPreset preset, AuthoredGroupPlacement placement, string actorId)
        {
            int center = Math.Max(0, Math.Min(count - 1, placement.Cell));
            float radiusHexes = placement.RadiusHexes > 0.1f ? placement.RadiusHexes : preset.TerritoryRadiusHexes;
            List<int> route = TerritoryRoute(center, (int)Math.Ceiling(radiusHexes), actorId);
            if (route.Count < 2)
            {
                Note(result.PopulationReport, preset.Id, false, $"«{preset.Name}» автора: у клетки {center} нет проходимой территории.");
                return;
            }
            if (!WorldPopulationCatalog.CheckUnits(preset, out string why))
                Note(result.PopulationReport, preset.Id, false, $"«{preset.Name}» автора: состав не собран — {why}; группа идёт без боевого состава.");
            grid.CellCenter(grid.CellAt(center), out double cx, out double cy);
            string name = string.IsNullOrWhiteSpace(placement.Name) ? preset.Name : placement.Name;
            bool camp = preset.Role == WorldMapGroupRule.Band;
            GeneratedMapActor actor = new GeneratedMapActor
            {
                ActorId = actorId,
                RuleId = preset.Id,
                Role = preset.Role,
                Name = name,
                FigureSet = preset.FigureSet ?? string.Empty,
                Description = preset.Description ?? string.Empty,
                HomeId = "territory-" + actorId,
                HomeXPercent = grid.PixelToPercentX(cx),
                HomeYPercent = grid.PixelToPercentY(cy),
                RouteCells = route,
                Route = ToPercent(CellPoints(route)),
                Loop = true,
                WaitHours = preset.RestHours,
                PhaseHours = (float)(new Random(StreamSeed(seed, "population.phase." + actorId)).NextDouble() * 24.0),
                SourceId = "territory-" + actorId,
                PresetId = preset.Id,
                Behavior = preset.Behavior,
                Members = WorldPopulationCatalog.CheckUnits(preset, out _) ? RollMembers(preset, actorId) : new List<GeneratedActorMember>(),
                TerritoryXPercent = grid.PixelToPercentX(cx),
                TerritoryYPercent = grid.PixelToPercentY(cy),
                TerritoryRadiusHexes = radiusHexes,
                Strong = preset.Budget == WorldPopulationPreset.Strong
            };
            actor.UnitArtId = actor.Members.Count > 0 ? actor.Members[0].UnitTypeId : string.Empty;
            result.Actors.Add(actor);
            result.PopulationSources.Add(new GeneratedPopulationSource
            {
                SourceId = actor.SourceId,
                Kind = camp ? GeneratedPopulationSource.BandCamp : GeneratedPopulationSource.Territory,
                PresetId = preset.Id,
                Name = name,
                Cell = center,
                XPercent = actor.HomeXPercent,
                YPercent = actor.HomeYPercent,
                RadiusHexes = radiusHexes,
                Biome = preset.Biome,
                Reserve = camp ? (settings.Population?.BandReserve ?? 0) : preset.Reserve,
                Strong = actor.Strong,
                Signs = preset.Signs ?? string.Empty,
                ActorIds = new List<string> { actorId }
            });
            Note(result.PopulationReport, preset.Id, true, $"«{name}» автора ({actorId}): клетка {center}, радиус {radiusHexes:0.#} кл.");
        }
    }
}
