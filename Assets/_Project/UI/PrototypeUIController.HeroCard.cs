using System.Collections.Generic;
using System.Linq;
using KingdomSurvival.UnitDatabase;
using UnityEngine;
using UnityEngine.UIElements;

// Рабочее место человека на экране героя (hero-screen-unit-card) — общее
// для вкладок «Снаряжение» и «Развитие»: полоса людей отряда слева
// (HeroScreenTabs.cs), портрет, уровень, опыт и состояние выбранного;
// на «Снаряжении» — собранные боевые характеристики и теги, три слота,
// сумка и кладовая (HeroItems.cs); на «Развитии» — выбор развития карточками
// с фильтром по группе, особенности и следы, компетенции с порядком
// (канон v1.48 §27). Открывается только вкладкой; человек выбирается в
// полосе слева. Качества — только у Командира, на вкладке «Герой».
// Структура — Prototype_Main.uxml, стиль — HeroScreen.uss.
public partial class PrototypeUIController
{
    private enum HeroGrowthFilter
    {
        All,
        Personal,
        Learn,
        Neutral
    }

    private enum HeroCompetencySort
    {
        Rank,
        Practice,
        Name
    }

    private sealed class HeroCompetencyEntry
    {
        public string Id;
        public string Name;
        public bool Mastered;
        public string QualityLabel;
    }

    private string heroCardPersonId;
    private string heroCardMessage = string.Empty;

    private Label heroCardSubtitle;
    private Label heroCardLevel;
    private Label heroCardExperienceLabel;
    private VisualElement heroCardExperienceFill;
    private Label heroCardCondition;
    private VisualElement heroCardHealthFill;
    private Label heroCardMessageLabel;
    private VisualElement heroCardChoice;
    private VisualElement heroCardCompetencies;
    private VisualElement heroCardFeatures;
    private VisualElement heroGrowthChoicePanel;
    private VisualElement heroGrowthFeaturesPanel;
    private Label heroGrowthChoiceTitle;
    private ScrollView heroGrowthChoiceScroll;
    private Label heroHeroGrowthLabel;
    private VisualElement heroHeroGrowthList;
    private HeroToggleGroup<HeroGrowthFilter> heroGrowthFilter;
    private HeroToggleGroup<HeroCompetencySort> heroCompetencySort;
    private readonly string[] heroCardStatExplanations = new string[7];

    private bool IsHeroCardOpen =>
        heroScreenUnitCard != null && heroScreenUnitCard.style.display == DisplayStyle.Flex;

    private bool BindHeroCard()
    {
        heroCardSubtitle = BindRequiredElement<Label>(interfaceRoot, HeroScreenName, "hero-screen-unit-card-subtitle");
        heroCardLevel = BindRequiredElement<Label>(interfaceRoot, HeroScreenName, "hero-screen-unit-card-level");
        heroCardExperienceLabel = BindRequiredElement<Label>(interfaceRoot, HeroScreenName, "hero-screen-unit-card-experience-label");
        heroCardExperienceFill = BindRequiredElement<VisualElement>(interfaceRoot, HeroScreenName, "hero-screen-unit-card-experience-fill");
        heroCardCondition = BindRequiredElement<Label>(interfaceRoot, HeroScreenName, "hero-screen-unit-card-condition");
        heroCardHealthFill = BindRequiredElement<VisualElement>(interfaceRoot, HeroScreenName, "hero-screen-unit-card-portrait-healthbar-fill");
        heroCardMessageLabel = BindRequiredElement<Label>(interfaceRoot, HeroScreenName, "hero-screen-unit-card-message");
        heroCardChoice = BindRequiredElement<VisualElement>(interfaceRoot, HeroScreenName, "hero-screen-unit-card-choice");
        heroCardCompetencies = BindRequiredElement<VisualElement>(interfaceRoot, HeroScreenName, "hero-screen-unit-card-competencies");
        heroCardFeatures = BindRequiredElement<VisualElement>(interfaceRoot, HeroScreenName, "hero-screen-unit-card-features");
        heroGrowthChoicePanel = BindRequiredElement<VisualElement>(interfaceRoot, HeroScreenName, "hero-screen-growth-choice-panel");
        heroGrowthFeaturesPanel = BindRequiredElement<VisualElement>(interfaceRoot, HeroScreenName, "hero-screen-growth-features-panel");
        heroGrowthChoiceTitle = BindRequiredElement<Label>(interfaceRoot, HeroScreenName, "hero-screen-growth-choice-title");
        heroGrowthChoiceScroll = BindRequiredElement<ScrollView>(interfaceRoot, HeroScreenName, "hero-screen-growth-choice-scroll");
        heroHeroGrowthLabel = BindRequiredElement<Label>(interfaceRoot, HeroScreenName, "hero-screen-hero-growth-label");
        heroHeroGrowthList = BindRequiredElement<VisualElement>(interfaceRoot, HeroScreenName, "hero-screen-hero-growth-list");

        bool ok = heroHeroGrowthLabel != null && heroHeroGrowthList != null &&
heroCardSubtitle != null && heroCardLevel != null && heroCardExperienceLabel != null &&
                  heroCardExperienceFill != null && heroCardCondition != null && heroCardHealthFill != null &&
                  heroCardMessageLabel != null && heroCardChoice != null && heroCardCompetencies != null &&
                  heroCardFeatures != null && heroGrowthChoicePanel != null && heroGrowthFeaturesPanel != null &&
                  heroGrowthChoiceTitle != null && heroGrowthChoiceScroll != null;

        heroGrowthFilter = new HeroToggleGroup<HeroGrowthFilter>(HeroGrowthFilter.All, () =>
        {
            heroGrowthChoiceScroll.scrollOffset = Vector2.zero;
            RefreshHeroScreen();
        });
        heroCompetencySort = new HeroToggleGroup<HeroCompetencySort>(HeroCompetencySort.Rank, RefreshHeroScreen);
        ok &= heroGrowthFilter.Add(BindHeroToggle("hero-screen-growth-filter-all"), HeroGrowthFilter.All);
        ok &= heroGrowthFilter.Add(BindHeroToggle("hero-screen-growth-filter-personal"), HeroGrowthFilter.Personal);
        ok &= heroGrowthFilter.Add(BindHeroToggle("hero-screen-growth-filter-learn"), HeroGrowthFilter.Learn);
        ok &= heroGrowthFilter.Add(BindHeroToggle("hero-screen-growth-filter-neutral"), HeroGrowthFilter.Neutral);
        ok &= heroCompetencySort.Add(BindHeroToggle("hero-screen-growth-sort-rank"), HeroCompetencySort.Rank);
        ok &= heroCompetencySort.Add(BindHeroToggle("hero-screen-growth-sort-practice"), HeroCompetencySort.Practice);
        ok &= heroCompetencySort.Add(BindHeroToggle("hero-screen-growth-sort-name"), HeroCompetencySort.Name);

        // Портрет добавлен в слот после полосы здоровья — полоса поверх него.
        if (ok && heroScreenUnitCardPortraitHealthBar != null)
            heroScreenUnitCardPortraitHealthBar.BringToFront();
        return ok;
    }

    private void RefreshHeroPersonCard()
    {
        if (!heroScreenUiBound || !IsHeroCardOpen || gameState == null)
            return;

        string personId = heroCardPersonId;
        ResidentState resident = PeopleService.Find(gameState, personId);
        if (resident == null || !resident.IsAlive || !IsHeroItemsCandidate(resident))
        {
            // Человек выбыл из отряда (погиб, остался дома) — к Командиру.
            heroCardPersonId = null;
            EnsureHeroPersonSelected();
            personId = heroCardPersonId;
            resident = PeopleService.Find(gameState, personId);
            if (resident == null)
                return;
        }

        CommanderData commander = gameState.GetSelectedCommander();
        bool isCommander = commander != null && commander.Id == personId;
        FighterData fighter = isCommander ? commander : gameState.FindFighter(personId);
        // Боевая основа — та же, что уходит в бой (у героя пока ополчение);
        // облик героя не подменяется портретом ополченца.
        string unitTypeId = isCommander
            ? (string.IsNullOrWhiteSpace(commander.UnitTypeId) ? CampaignBattleBridge.HeroFallbackUnitTypeId : commander.UnitTypeId)
            : resident.UnitTypeId;
        UnitDefinitionData unit = heroScreenUnits != null && !string.IsNullOrEmpty(unitTypeId)
            ? heroScreenUnits.FindById(unitTypeId)
            : null;
        if (unit == null)
            unit = ResolveHeroScreenUnit(fighter);
        UnitDefinitionData portraitUnit = isCommander ? ResolveHeroScreenUnit(commander) : unit;

        heroScreenUnitCardTitle.text = resident.DisplayName.ToUpperInvariant();
        string role = isCommander ? "Командир" : fighter != null ? fighter.Role : resident.RoleLabel;
        heroCardSubtitle.text = role + (unit != null ? " · " + HeroScreenRoleLabel(unit) : string.Empty);
        ApplyHeroScreenPortrait(heroScreenUnitCardPortrait, portraitUnit);

        FillHeroCardProfile(resident);
        FillHeroCardStats(personId, unit, resident);
        FillHeroCardTags(unit);

        ItemService.EnsureInventory(gameState);
        for (int i = 0; i < HeroItemSlots.Length; i++)
            FillHeroItemSlot(i, personId, HeroItemSlots[i]);
        // Канон §13.2 v1.72: у Командира девять ячеек поверх рисунка.
        RefreshHeroEquipment(personId, isCommander);
        heroCardMessageLabel.text = heroCardMessage;

        RefreshHeroCardDevelopment(personId);
    }

    // Уровень, опыт и состояние словами — под портретом.
    private void FillHeroCardProfile(ResidentState resident)
    {
        PersonProgressionData record = CharacterProgressionService.Get(gameState, resident.PersonId);
        if (record != null)
        {
            CharacterProgressionService.GetLevelProgress(gameState, record, out int current, out int required);
            heroCardLevel.text = "УР. " + record.Level;
            heroCardExperienceLabel.text = required > 0 ? current + " / " + required + " опыта" : "предел пути";
            float percent = required > 0 ? Mathf.Clamp01((float)current / required) * 100f : 100f;
            heroCardExperienceFill.style.width = Length.Percent(percent);
        }
        else
        {
            heroCardLevel.text = string.Empty;
            heroCardExperienceLabel.text = string.Empty;
            heroCardExperienceFill.style.width = Length.Percent(0f);
        }

        float health = resident.HasCombatState && resident.MaxHitPoints > 0
            ? Mathf.Clamp01((float)resident.CurrentHitPoints / resident.MaxHitPoints) * 100f
            : 100f;
        heroCardHealthFill.style.width = Length.Percent(health);
        heroCardCondition.text = DescribeCondition(resident);
    }

    // Те же собранные числа, что уходят в бой; по наведению — из чего сложилось.
    private void FillHeroCardStats(string personId, UnitDefinitionData unit, ResidentState resident)
    {
        AssembledCombatStats stats = CombatStatsAssembler.Compute(gameState, personId);
        UnitCombatStats final;
        UnitCombatStats template;
        List<string> sources = new List<string>();
        if (stats.HasTemplate)
        {
            final = stats.Final;
            template = stats.Template;
            sources.AddRange(stats.Sources);
        }
        else if (unit != null)
        {
            final = new UnitCombatStats
            {
                MaxHitPoints = unit.MaxHitPoints, Attack = unit.Attack, Defense = unit.Defense, Damage = unit.Damage,
                Movement = unit.Movement, Initiative = unit.Initiative, AttackRange = unit.AttackRange
            };
            template = final;
        }
        else
        {
            for (int i = 0; i < heroScreenUnitCardStatValues.Length; i++)
            {
                heroScreenUnitCardStatValues[i].text = "—";
                heroCardStatExplanations[i] = HeroScreenUnitCardStatExplanations[i];
            }
            return;
        }

        heroScreenUnitCardStatValues[0].text = resident != null && resident.HasCombatState
            ? resident.CurrentHitPoints + " / " + final.MaxHitPoints
            : final.MaxHitPoints.ToString();
        heroScreenUnitCardStatValues[1].text = final.Attack.ToString();
        heroScreenUnitCardStatValues[2].text = final.Defense.ToString();
        heroScreenUnitCardStatValues[3].text = final.Damage.ToString();
        heroScreenUnitCardStatValues[4].text = final.Movement.ToString();
        heroScreenUnitCardStatValues[5].text = final.Initiative.ToString();
        heroScreenUnitCardStatValues[6].text = final.AttackRange.ToString();

        // Бриф правок (19 пунктов) п. 7: подсказка показателя — база и только
        // его вклады («Меч: +1 к атаке»); показатель, который сейчас усиливает
        // надетая вещь, подсвечен зелёным. Всё — из текущего расчёта, без
        // накопленных разниц прошлых действий.
        int[] baseValues = { template.MaxHitPoints, template.Attack, template.Defense, template.Damage, template.Movement, template.Initiative, template.AttackRange };
        for (int i = 0; i < heroCardStatExplanations.Length; i++)
        {
            List<string> lines = new List<string>();
            bool boostedByItem = false;
            if (stats.HasTemplate)
            {
                foreach (StatContribution contribution in stats.For((CombatStat)i))
                {
                    lines.Add(contribution.Source + ": " + (contribution.Amount > 0 ? "+" : "−") + System.Math.Abs(contribution.Amount));
                    boostedByItem |= contribution.FromItem && contribution.Amount > 0;
                }
            }
            heroCardStatExplanations[i] = HeroScreenUnitCardStatExplanations[i] + "\nОснова: " + baseValues[i] +
                                          (lines.Count > 0 ? "\n" + string.Join("\n", lines) : string.Empty);
            heroScreenUnitCardStatValues[i].EnableInClassList("hero-stat-value--boosted", boostedByItem);
        }
    }

    private void FillHeroCardTags(UnitDefinitionData unit)
    {
        heroScreenUnitCardTagsRow.Clear();
        if (heroScreenUnits == null || unit == null)
            return;
        for (int i = 0; i < unit.TagIds.Count; i++)
        {
            UnitTagDefinition tag = heroScreenUnits.FindTag(unit.TagIds[i]);
            if (tag != null)
                AddHeroScreenChip(heroScreenUnitCardTagsRow, tag.DisplayLabel, tag.Color, tag.Description);
        }
    }

    // Развитие: выбор каждые 3 уровня (§27.1.1) — карточками в сетке с
    // фильтром по группе (показ растёт с 3 до 35 карточек, 12Е-3);
    // особенности и следы; компетенции Командира «освоено / нет»
    // (канон v1.77 §27.12). Награда уровня — по таблице Базы развития.
    private void RefreshHeroCardDevelopment(string personId)
    {
        heroCardChoice.Clear();
        heroCardCompetencies.Clear();
        heroCardFeatures.Clear();
        PersonProgressionData record = CharacterProgressionService.Get(gameState, personId);
        int pending = record != null ? CharacterProgressionService.PendingChoices(gameState, personId) : 0;
        SetHeroGrowthChoiceOpen(pending > 0);

        if (record == null)
        {
            heroGrowthChoiceTitle.text = "ВЫБОР РАЗВИТИЯ";
            heroCardChoice.Add(CreateHeroItemRow("Не развивается", "Уровень есть у Командира и постоянных бойцов; компетенции — только у Командира."));
            AddHeroScreenHint(heroCardCompetencies, "Компетенций нет.");
            return;
        }

        if (pending > 0)
        {
            LevelReward reward = CharacterProgressionService.PendingReward(gameState, personId);
            int choiceLevel = CharacterProgressionService.PendingChoiceLevel(gameState, personId);
            heroGrowthChoiceTitle.text = "ВЫБОР РАЗВИТИЯ" + (pending > 1 ? " — ждёт " + pending : string.Empty) +
                                         (reward != LevelReward.None
                                             ? "  ·  уровень " + choiceLevel + ": " + CharacterProgressionService.RewardLabel(reward).ToUpperInvariant()
                                             : "  ·  кем становится человек: из пережитого или новое направление");
            List<DevelopmentOption> options = CharacterProgressionService.GetChoicePresentation(gameState, personId);
            // Закрытые — в конце своей группы.
            options.Sort((a, b) => a.Locked.CompareTo(b.Locked));
            heroGrowthFilter.SetCount(HeroGrowthFilter.All, options.Count);
            heroGrowthFilter.SetCount(HeroGrowthFilter.Personal, options.FindAll(o => GetHeroGrowthGroup(o) == HeroGrowthFilter.Personal).Count);
            heroGrowthFilter.SetCount(HeroGrowthFilter.Learn, options.FindAll(o => GetHeroGrowthGroup(o) == HeroGrowthFilter.Learn).Count);
            heroGrowthFilter.SetCount(HeroGrowthFilter.Neutral, options.FindAll(o => GetHeroGrowthGroup(o) == HeroGrowthFilter.Neutral).Count);

            // Группы по смыслу, внутри — как предложил сервис.
            options = options.OrderBy(o => GetHeroGrowthGroup(o)).ThenBy(o => o.Locked).ToList();
            foreach (DevelopmentOption option in options)
            {
                HeroGrowthFilter group = GetHeroGrowthGroup(option);
                if (heroGrowthFilter.Value != HeroGrowthFilter.All && heroGrowthFilter.Value != group)
                    continue;
                heroCardChoice.Add(CreateHeroGrowthCard(personId, option, group));
            }

            if (heroCardChoice.childCount == 0)
                AddHeroScreenHint(heroCardChoice, "В этой группе вариантов нет — выберите «Все».");
        }
        else
        {
            heroGrowthChoiceTitle.text = "ВЫБОР РАЗВИТИЯ";
            int nextChoiceLevel = CharacterProgressionService.ProfileFor(gameState, personId).NextChoiceLevel(record.Level);
            heroCardChoice.Add(CreateHeroItemRow(
                nextChoiceLevel > 0
                    ? "Следующий выбор — на уровне " + nextChoiceLevel + RewardSuffix(personId, nextChoiceLevel)
                    : "Выборов развития больше нет",
                "Опыт — за новое и значимое: бои, места, встречи. Повтор одного и того же почти ничему не учит; уровень сам сил не прибавляет."));
        }

        RefreshHeroCardFeatures(personId);
        RefreshHeroCardCompetencies(personId, record);
    }

    // Выбора нет — панель выбора короткая, особенности забирают высоту
    // (USS не знает соседнего селектора, поэтому два класса).
    private void SetHeroGrowthChoiceOpen(bool open)
    {
        heroGrowthChoicePanel.EnableInClassList("hero-screen-growth-choice-panel--idle", !open);
        heroGrowthFeaturesPanel.EnableInClassList("hero-screen-growth-features-panel--tall", !open);
    }

    private static HeroGrowthFilter GetHeroGrowthGroup(DevelopmentOption option)
    {
        if (option.IsPersonal)
            return HeroGrowthFilter.Personal;
        return option.Kind == DevelopmentOptionKind.Learn ? HeroGrowthFilter.Learn : HeroGrowthFilter.Neutral;
    }

    private VisualElement CreateHeroGrowthCard(string personId, DevelopmentOption option, HeroGrowthFilter group)
    {
        VisualElement card = CreateHeroItemRow(option.Title, option.Description);
        card.AddToClassList("hero-growth-card");
        card.AddToClassList(group == HeroGrowthFilter.Personal ? "hero-growth-card--personal"
            : group == HeroGrowthFilter.Learn ? "hero-growth-card--learn"
            : "hero-growth-card--neutral");
        Label groupLabel = new Label(group == HeroGrowthFilter.Personal ? "ИЗ ПЕРЕЖИТОГО"
            : group == HeroGrowthFilter.Learn ? "НОВОЕ ДЕЛО"
            : "НЕЙТРАЛЬНОЕ");
        groupLabel.AddToClassList("hero-growth-card-group");
        card.Insert(0, groupLabel);

        if (option.Locked)
        {
            // Канон v1.77 §27.12.8: закрытая — с причиной и числами.
            card.AddToClassList("hero-growth-card--locked");
            card.SetEnabled(false);
            Label reason = new Label("Закрыто: " + option.BlockReason);
            reason.AddToClassList("hero-competency-note");
            card.Add(reason);
            return card;
        }

        string optionId = option.Id;
        VisualElement actions = new VisualElement();
        actions.AddToClassList("hero-item-actions");
        AddHeroItemButton(actions, "Выбрать", () =>
            RunHeroCardCommand(CharacterProgressionService.TryApplyChoice(gameState, personId, optionId, out string message), message))
            .AddToClassList("hero-item-button--primary");
        card.Add(actions);
        return card;
    }

    // " (освоение компетенции)" — награда будущего уровня Командира.
    private string RewardSuffix(string personId, int level)
    {
        CommanderData commander = gameState.GetSelectedCommander();
        if (commander == null || commander.Id != personId)
            return string.Empty;
        LevelReward reward = CharacterProgressionService.ProfileFor(gameState, personId).RewardAt(level);
        return reward == LevelReward.None ? string.Empty : " (" + CharacterProgressionService.RewardLabel(reward).ToLowerInvariant() + ")";
    }

    // Особенности человека (12Е-2): название с рангом, что даёт и откуда взялась.
    private void RefreshHeroCardFeatures(string personId)
    {
        List<OwnedFeature> features = CharacterFeatureService.GetFeatures(gameState, personId);
        foreach (OwnedFeature owned in features)
        {
            string effect = string.Empty;
            if (owned.Entry != null)
            {
                List<string> ranks = new List<string>();
                for (int rank = 1; rank <= Mathf.Min(owned.Rank, owned.Entry.Ranks.Count); rank++)
                    ranks.Add(owned.Entry.Ranks[rank - 1].Effect);
                effect = ranks.Count > 0 ? string.Join(" ", ranks) : owned.Entry.Description;
            }
            AddHeroGrowthFeature(owned.Title, Join(effect, "откуда: " + FeatureLabels.Sources(owned.Source)));
        }

        if (features.Count == 0)
            AddHeroGrowthFeature("Пока нет", "Особенности приходят из выбора развития, биографии, историй и от учителей.");

        // 12Е-8: следы развития — только след и ступень; что он откроет,
        // карточка не говорит (решение автора 28.09.2026).
        foreach (KeyValuePair<TraceDefinition, TraceStage> trace in ProgressionTraces.Visible(gameState, personId))
            AddHeroGrowthFeature("След: " + trace.Key.Name, ProgressionTraces.StageLabel(trace.Value));
    }

    private void AddHeroGrowthFeature(string title, string description)
    {
        VisualElement row = CreateHeroItemRow(title, description);
        row.AddToClassList("hero-growth-feature");
        heroCardFeatures.Add(row);
    }

    // Компетенции (канон v1.77 §27.12.2): у Командира весь перечень —
    // «Освоено» / «Не освоено», чем помогает и как освоить; у бойцов их нет.
    private void RefreshHeroCardCompetencies(string personId, PersonProgressionData record)
    {
        List<HeroCompetencyEntry> entries = BuildHeroCompetencyEntries(personId);
        if (entries == null)
        {
            AddHeroScreenHint(heroCardCompetencies, "У бойцов компетенций нет — они растут уровнями и особенностями.");
            return;
        }

        HeroCompetencySort sort = heroCompetencySort.Value;
        entries.Sort((a, b) =>
        {
            int result = 0;
            if (sort == HeroCompetencySort.Rank)
                result = b.Mastered.CompareTo(a.Mastered);
            else if (sort == HeroCompetencySort.Practice)
                result = string.Compare(a.QualityLabel, b.QualityLabel, System.StringComparison.CurrentCulture);
            return result != 0 ? result : string.Compare(a.Name, b.Name, System.StringComparison.CurrentCulture);
        });

        foreach (HeroCompetencyEntry entry in entries)
            heroCardCompetencies.Add(CreateHeroCompetencyRow(entry));
        AddHeroScreenHint(heroCardCompetencies, NarrativeCompetencyLabels.AcquisitionText);
    }

    // Все компетенции каталога для Командира; null — человек не Командир.
    private List<HeroCompetencyEntry> BuildHeroCompetencyEntries(string personId)
    {
        CommanderData commander = gameState.GetSelectedCommander();
        if (commander == null || commander.Id != personId)
            return null;
        List<HeroCompetencyEntry> entries = new List<HeroCompetencyEntry>();
        foreach (string competencyId in NarrativeCompetencyIds.Known)
        {
            CompetencyCatalogEntry catalog = ProgressionCatalog.Current.FindCompetency(competencyId);
            entries.Add(new HeroCompetencyEntry
            {
                Id = competencyId,
                Name = NarrativeCompetencyLabels.GetLabel(competencyId),
                Mastered = CharacterProgressionService.IsCompetencyMastered(gameState, personId, competencyId),
                QualityLabel = catalog != null ? NarrativeQualityLabels.GetLabel(catalog.Quality) : string.Empty
            });
        }
        return entries;
    }

    // Вкладка «Герой»: ждёт ли Командир выбора и что он уже освоил;
    // подробности и выбор — на «Развитии».
    private void RefreshHeroGrowthSummary()
    {
        heroHeroGrowthList.Clear();
        CommanderData commander = gameState.GetSelectedCommander();
        PersonProgressionData record = commander != null ? CharacterProgressionService.Get(gameState, commander.Id) : null;
        if (record == null)
        {
            heroHeroGrowthLabel.text = "Командир пока не развивается.";
            return;
        }

        int pending = CharacterProgressionService.PendingChoices(gameState, commander.Id);
        int next = CharacterProgressionService.ProfileFor(gameState, commander.Id).NextChoiceLevel(record.Level);
        heroHeroGrowthLabel.text = pending > 0
            ? "Ждёт выбор развития" + (pending > 1 ? ": " + pending : string.Empty) + " — вкладка «Развитие»."
            : next > 0 ? "Следующая награда уровня — на уровне " + next + "." : "Наград уровней больше нет.";

        List<HeroCompetencyEntry> entries = BuildHeroCompetencyEntries(commander.Id) ?? new List<HeroCompetencyEntry>();
        entries.RemoveAll(entry => !entry.Mastered);
        entries.Sort((a, b) => string.Compare(a.Name, b.Name, System.StringComparison.CurrentCulture));
        foreach (HeroCompetencyEntry entry in entries)
            heroHeroGrowthList.Add(CreateHeroCompetencyRow(entry));
        if (entries.Count == 0)
            AddHeroScreenHint(heroHeroGrowthList, "Пока ничего не освоено. " + NarrativeCompetencyLabels.AcquisitionText);
    }

    private VisualElement CreateHeroCompetencyRow(HeroCompetencyEntry entry)
    {
        VisualElement row = new VisualElement();
        row.AddToClassList("hero-competency-row");
        row.EnableInClassList("hero-competency-row--capped", !entry.Mastered);

        VisualElement head = new VisualElement();
        head.AddToClassList("hero-competency-head");
        Label name = new Label(entry.Name.ToUpperInvariant());
        name.AddToClassList("hero-competency-name");
        head.Add(name);
        VisualElement pips = new VisualElement();
        pips.AddToClassList("hero-competency-pips");
        VisualElement pip = new VisualElement();
        pip.AddToClassList("hero-competency-pip");
        pip.EnableInClassList("hero-competency-pip--filled", entry.Mastered);
        pips.Add(pip);
        head.Add(pips);
        row.Add(head);

        string effect = NarrativeCompetencyLabels.GetEffect(entry.Id);
        string state = entry.Mastered ? "Освоено" : "Не освоено";
        string quality = string.IsNullOrEmpty(entry.QualityLabel) ? string.Empty : " · " + entry.QualityLabel;
        Label note = new Label(state + quality + (entry.Mastered ? ". " + effect : "."));
        note.AddToClassList("hero-competency-note");
        row.Add(note);

        string title = entry.Name.ToUpperInvariant();
        string explanation = NarrativeCompetencyLabels.GetDescription(entry.Id) + "\n" + state + ". " + effect +
                             (entry.Mastered ? string.Empty : "\n" + NarrativeCompetencyLabels.AcquisitionText);
        row.RegisterCallback<PointerEnterEvent>(_ => ShowHeroScreenStatTooltip(row, title, explanation));
        row.RegisterCallback<PointerLeaveEvent>(_ => HideHeroScreenStatTooltip());
        return row;
    }

    private void RunHeroCardCommand(bool ok, string message)
    {
        heroCardMessage = message ?? string.Empty;
        RunHeroItemCommand(ok, message);
    }

    private static string Join(string first, string second)
    {
        if (string.IsNullOrEmpty(first))
            return second ?? string.Empty;
        return string.IsNullOrEmpty(second) ? first : first + " · " + second;
    }
}
