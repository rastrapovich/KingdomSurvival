using System.Collections.Generic;
using KingdomSurvival.UILayout;
using UnityEngine;
using UnityEngine.UIElements;

// Канон §13.2 v1.72: экипировка Командира — девять ячеек поверх рисунка
// героя (панель 3:4). Рисунок статичен, экипировка меняет только иконки
// ячеек. Геометрия — из «UI Конструктора» (экран «Экран героя», элементы
// «Панель экипировки» и девять «Ячеек экипировки»): панель вписывается в свой
// контейнер с сохранением пропорции, ячейки ставятся долями панели, поэтому
// превью конструктора и игра совпадают при равном размере контейнера.
//
// Ввод: щелчок — выбрать ячейку (цель для вещи из сумки), ПКМ — сведения о
// надетой вещи, двойной щелчок — снять. Перетаскивание из сумки в ячейку,
// из ячейки в ячейку и из ячейки в сумку начинается после небольшого порога
// движения. Подсветка цели и отпускание проверяются одним
// ItemService.PlanEquip — интерфейс не держит своих правил. Esc, уход курсора
// из захвата, закрытие экрана, смена вкладки или человека отменяют
// перетаскивание без изменений. У бойца остаются три ячейки (HeroItems.cs).
public partial class PrototypeUIController
{
    private const string HeroScreenLayoutId = "hero-screen";
    private const string HeroEquipmentPanelId = "hero-screen-equipment-panel";
    private const string HeroEquipmentSlotPrefix = "hero-screen-equipment-";
    private const string HeroEquipmentResources = "HeroEquipment/";
    private const float HeroEquipmentDragThreshold = 6f;
    private const float HeroEquipmentArtWidth = 1086f;
    private const float HeroEquipmentArtHeight = 1448f;
    private const float HeroEquipmentDefaultSlotSize = 144f;

    private sealed class HeroEquipmentSlotView
    {
        public ItemSlot Slot;
        public VisualElement Root;
        public VisualElement Icon;
        public Label Caption;
        public Sprite Placeholder;
    }

    // Цель перетаскивания: ячейка героя, ячейка бойца или сумка.
    private sealed class HeroDropTarget
    {
        public VisualElement Element;
        public ItemSlot Slot;
        public bool IsBag;
    }

    private VisualElement heroEquipmentHost;
    private VisualElement heroEquipmentPanel;
    private Label heroEquipmentHint;
    private VisualElement heroInventoryPanel;
    private readonly List<HeroEquipmentSlotView> heroEquipmentSlots = new List<HeroEquipmentSlotView>();
    private Sprite heroEquipmentFrame;
    private ItemSlot heroEquipmentSelectedSlot = ItemSlot.None;
    private ItemSlot heroEquipmentFlashSlot = ItemSlot.None;

    private string heroDragInstanceId;
    private ItemSlot heroDragSourceSlot = ItemSlot.None;
    private Vector2 heroDragStart;
    private int heroDragPointerId = -1;
    private bool heroDragging;
    private VisualElement heroDragGhost;
    private HeroDropTarget heroDragHover;

    private bool IsHeroEquipmentDragActive => heroDragPointerId >= 0;

    private bool BindHeroEquipment()
    {
        heroEquipmentHost = BindRequiredElement<VisualElement>(interfaceRoot, HeroScreenName, "hero-screen-equipment-host");
        heroEquipmentPanel = BindRequiredElement<VisualElement>(interfaceRoot, HeroScreenName, HeroEquipmentPanelId);
        heroEquipmentHint = BindRequiredElement<Label>(interfaceRoot, HeroScreenName, "hero-screen-equipment-hint");
        heroInventoryPanel = interfaceRoot.Q<VisualElement>("hero-screen-inventory");
        if (heroEquipmentHost == null || heroEquipmentPanel == null || heroEquipmentHint == null)
            return false;

        heroEquipmentFrame = Resources.Load<Sprite>(HeroEquipmentResources + "Slot_Frame");
        heroEquipmentSlots.Clear();
        List<Label> captions = new List<Label>();
        foreach (ItemSlot slot in EquipmentSlots.HeroSlots)
        {
            VisualElement root = BindRequiredElement<VisualElement>(interfaceRoot, HeroScreenName, HeroEquipmentSlotPrefix + EquipmentSlots.LayoutId(slot));
            if (root == null)
                return false;
            root.Clear();
            VisualElement icon = new VisualElement { name = root.name + "-icon", pickingMode = PickingMode.Ignore };
            icon.AddToClassList("hero-equipment-slot-icon");
            root.Add(icon);
            Label caption = new Label(EquipmentSlots.Caption(slot, true)) { name = root.name + "-caption", pickingMode = PickingMode.Ignore };
            caption.AddToClassList("hero-equipment-slot-caption");
            // Подписи — отдельным слоем над всеми ячейками (добавляются в
            // панель после цикла), чтобы соседняя ячейка их не закрывала.
            captions.Add(caption);

            HeroEquipmentSlotView view = new HeroEquipmentSlotView
            {
                Slot = slot,
                Root = root,
                Icon = icon,
                Caption = caption,
                Placeholder = Resources.Load<Sprite>(HeroEquipmentResources + HeroEquipmentPlaceholderName(slot))
            };
            heroEquipmentSlots.Add(view);
            root.RegisterCallback<PointerDownEvent>(evt => OnHeroEquipmentSlotPointerDown(evt, view));
            root.RegisterCallback<PointerEnterEvent>(_ =>
            {
                if (!heroDragging)
                    ShowHeroEquipmentHint(DescribeHeroEquipmentSlot(view.Slot));
            });
            root.RegisterCallback<PointerLeaveEvent>(_ =>
            {
                if (!heroDragging)
                    ShowHeroEquipmentHint(null);
            });
        }
        foreach (Label caption in captions)
            heroEquipmentPanel.Add(caption);

        heroEquipmentHost.RegisterCallback<GeometryChangedEvent>(_ => ApplyHeroEquipmentLayout());
        if (heroScreenUnitCard != null)
        {
            heroScreenUnitCard.RegisterCallback<PointerMoveEvent>(OnHeroEquipmentPointerMove);
            heroScreenUnitCard.RegisterCallback<PointerUpEvent>(OnHeroEquipmentPointerUp);
            heroScreenUnitCard.RegisterCallback<PointerCaptureOutEvent>(_ => CancelHeroEquipmentDrag());
        }
        return true;
    }

    private static string HeroEquipmentPlaceholderName(ItemSlot slot)
    {
        switch (slot)
        {
            case ItemSlot.Helmet: return "Slot_Helmet";
            case ItemSlot.Weapon: return "Slot_MainHand";
            case ItemSlot.Weapon2: return "Slot_OffHand";
            case ItemSlot.Boots: return "Slot_Boots";
            case ItemSlot.Cloak: return "Slot_Cloak";
            case ItemSlot.Protection: return "Slot_Torso";
            case ItemSlot.Ring1: return "Slot_Ring1";
            case ItemSlot.Ring2: return "Slot_Ring2";
            case ItemSlot.Amulet: return "Slot_Amulet";
            default: return "Slot_Frame";
        }
    }

    // Исходная раскладка (Slot_Layout.json) — если в базе конструктора нет
    // записи ячейки: центр и размер в пикселях рисунка 1086 × 1448.
    private static Vector3 HeroEquipmentDefaultCenter(ItemSlot slot)
    {
        switch (slot)
        {
            case ItemSlot.Helmet: return new Vector3(543f, 113f, HeroEquipmentDefaultSlotSize);
            case ItemSlot.Cloak: return new Vector3(386f, 438f, HeroEquipmentDefaultSlotSize);
            case ItemSlot.Amulet: return new Vector3(609f, 487f, HeroEquipmentDefaultSlotSize);
            case ItemSlot.Protection: return new Vector3(543f, 647f, HeroEquipmentDefaultSlotSize);
            case ItemSlot.Weapon: return new Vector3(320f, 787f, HeroEquipmentDefaultSlotSize);
            case ItemSlot.Weapon2: return new Vector3(793f, 778f, HeroEquipmentDefaultSlotSize);
            case ItemSlot.Ring1: return new Vector3(220f, 934f, HeroEquipmentDefaultSlotSize);
            case ItemSlot.Ring2: return new Vector3(890f, 934f, HeroEquipmentDefaultSlotSize);
            default: return new Vector3(449f, 1219f, HeroEquipmentDefaultSlotSize);
        }
    }

    // Геометрия и рисунки — из базы UI Конструктора при каждом показе
    // карточки: правки автора в Play Mode видны после переоткрытия экрана.
    private void ApplyHeroEquipmentLayout()
    {
        if (heroEquipmentHost == null || heroEquipmentPanel == null)
            return;

        UILayoutDatabaseAsset database = UILayoutRuntimeApplier.LoadDefaultDatabase();
        UILayoutScreenDefinition screen = database != null ? database.FindScreen(HeroScreenLayoutId) : null;
        UILayoutElementDefinition panel = screen?.FindElement(HeroEquipmentPanelId);
        float aspect = UILayoutEquipmentPanel.Aspect(panel, HeroEquipmentArtWidth / HeroEquipmentArtHeight);
        UILayoutEquipmentPanel.ApplyPanel(heroEquipmentHost, heroEquipmentPanel, aspect);

        Sprite background = panel != null && panel.Sprite != null
            ? panel.Sprite
            : Resources.Load<Sprite>(HeroEquipmentResources + "Hero_Equipment_Background");
        heroEquipmentPanel.style.backgroundImage = background != null ? new StyleBackground(background) : new StyleBackground(StyleKeyword.None);

        foreach (HeroEquipmentSlotView view in heroEquipmentSlots)
        {
            UILayoutElementDefinition slot = screen?.FindElement(view.Root.name);
            Rect normalized;
            if (panel != null && slot != null)
            {
                normalized = UILayoutEquipmentPanel.Normalized(panel, slot);
                if (slot.Sprite != null)
                    view.Placeholder = slot.Sprite;
            }
            else
            {
                Vector3 c = HeroEquipmentDefaultCenter(view.Slot);
                normalized = new Rect((c.x - c.z * 0.5f) / HeroEquipmentArtWidth, (c.y - c.z * 0.5f) / HeroEquipmentArtHeight,
                    c.z / HeroEquipmentArtWidth, c.z / HeroEquipmentArtHeight);
            }
            UILayoutEquipmentPanel.ApplySlot(view.Root, normalized);
            // Подпись — под ячейкой, по её центру, шире самой ячейки.
            UILayoutEquipmentPanel.ApplySlot(view.Caption, new Rect(normalized.center.x - 0.16f, normalized.yMax, 0.32f, 0.03f));
            view.Caption.style.height = StyleKeyword.Auto;
        }
    }

    // Карточка Командира: девять ячеек; у бойца — прежние три (HeroItems.cs).
    private void RefreshHeroEquipment(string personId, bool isCommander)
    {
        if (heroScreenUnitCard == null || heroEquipmentPanel == null)
            return;
        heroScreenUnitCard.EnableInClassList("hero-screen-unit-card--commander", isCommander);
        heroScreenUnitCard.EnableInClassList("hero-screen-unit-card--fighter", !isCommander);
        if (!isCommander)
        {
            heroEquipmentSelectedSlot = ItemSlot.None;
            return;
        }

        ApplyHeroEquipmentLayout();
        bool twoHandedMain = IsTwoHandedInMainHand(personId);
        foreach (HeroEquipmentSlotView view in heroEquipmentSlots)
        {
            // Двуручное в первой руке занимает и вторую.
            view.Root.EnableInClassList("hero-equipment-slot--blocked", twoHandedMain && view.Slot == ItemSlot.Weapon2);
            ItemInstanceData item = ItemService.Equipped(gameState, personId, view.Slot);
            ItemDefinition definition = item != null ? ItemCatalog.Find(item.ItemId) : null;
            bool filled = definition != null;
            view.Root.EnableInClassList("hero-equipment-slot--empty", !filled);
            view.Root.EnableInClassList("hero-equipment-slot--filled", filled);
            view.Root.EnableInClassList("hero-equipment-slot--selected", heroEquipmentSelectedSlot == view.Slot);
            view.Root.EnableInClassList("hero-equipment-slot--inert", filled && !EquipmentSlots.AddsCombatStats(view.Slot));
            view.Root.EnableInClassList("hero-equipment-slot--placed", heroEquipmentFlashSlot == view.Slot);
            Sprite frame = filled ? heroEquipmentFrame : view.Placeholder;
            view.Root.style.backgroundImage = frame != null ? new StyleBackground(frame) : new StyleBackground(StyleKeyword.None);
            view.Icon.style.display = filled ? DisplayStyle.Flex : DisplayStyle.None;
            SetHeroItemIcon(view.Icon, definition);
            view.Root.tooltip = DescribeHeroEquipmentSlot(view.Slot) + "\nЛКМ — выбрать ячейку, ПКМ — сведения, двойной щелчок — снять.";
        }
        if (!heroDragging)
            ShowHeroEquipmentHint(null);
    }

    private bool IsTwoHandedInMainHand(string personId)
    {
        ItemInstanceData main = ItemService.Equipped(gameState, personId, ItemSlot.Weapon);
        ItemDefinition definition = main != null ? ItemCatalog.Find(main.ItemId) : null;
        return definition != null && definition.TwoHanded;
    }

    private string HeroEquipmentDefaultHint()
    {
        string selected = heroEquipmentSelectedSlot != ItemSlot.None
            ? "Выбрана ячейка «" + EquipmentSlots.Caption(heroEquipmentSelectedSlot, true) + "» — выберите для неё вещь в сумке. "
            : string.Empty;
        return selected + "Перетащите вещь из сумки в подходящую ячейку или выберите ячейку и вещь. «Оружие 2» пока без боевых чисел.";
    }

    private void ShowHeroEquipmentHint(string text, string state = null)
    {
        if (heroEquipmentHint == null)
            return;
        heroEquipmentHint.text = string.IsNullOrEmpty(text) ? HeroEquipmentDefaultHint() : text;
        heroEquipmentHint.EnableInClassList("hero-equipment-hint--ok", state == "ok");
        heroEquipmentHint.EnableInClassList("hero-equipment-hint--bad", state == "bad");
    }

    // Что в ячейке и что она принимает — для подсказки по наведению.
    private string DescribeHeroEquipmentSlot(ItemSlot slot)
    {
        string caption = EquipmentSlots.Caption(slot, true);
        CommanderData commander = gameState?.GetSelectedCommander();
        ItemInstanceData item = commander != null ? ItemService.Equipped(gameState, commander.Id, slot) : null;
        ItemDefinition definition = item != null ? ItemCatalog.Find(item.ItemId) : null;
        string inert = slot == ItemSlot.Weapon2 ? " Пока без боевых чисел: в бою действует «Оружие 1»." : string.Empty;
        if (definition == null && slot == ItemSlot.Weapon2 && commander != null && IsTwoHandedInMainHand(commander.Id))
            return caption + " — занята: в первой руке двуручное оружие.";
        if (definition == null)
            return caption + " — пусто. Принимает " + EquipmentSlots.AcceptsLabel(slot) + "." + inert;
        string effect = EffectText(definition);
        return caption + ": " + definition.Name + (effect.Length > 0 ? " (" + effect + ")" : string.Empty) + "." + inert;
    }

    // ------------------------------------------------------------------
    // Щелчки по ячейкам
    // ------------------------------------------------------------------

    private void OnHeroEquipmentSlotPointerDown(PointerDownEvent evt, HeroEquipmentSlotView view)
    {
        evt.StopPropagation();
        CommanderData commander = gameState?.GetSelectedCommander();
        if (commander == null)
            return;
        ItemInstanceData item = ItemService.Equipped(gameState, commander.Id, view.Slot);

        if (evt.button == 1)
        {
            if (item != null)
                ShowHeroItemPopup(item);
            return;
        }
        if (evt.button != 0)
            return;

        if (evt.clickCount >= 2 && item != null)
        {
            heroEquipmentSelectedSlot = view.Slot;
            RunHeroCardCommand(ItemService.TryUnequip(gameState, item.InstanceId, out string message), message);
            return;
        }

        // Выбранная в сумке подходящая вещь остаётся выбранной — ячейка
        // становится её целью; иначе показываем саму ячейку.
        ItemInstanceData bagItem = string.IsNullOrEmpty(heroBagSelectedId) || heroBagSelectedId == HeroSuppliesCellId
            ? null
            : ItemService.Find(gameState, heroBagSelectedId);
        ItemDefinition bagDefinition = bagItem != null ? ItemCatalog.Find(bagItem.ItemId) : null;
        if (bagDefinition == null || !EquipmentSlots.Accepts(view.Slot, bagDefinition))
            heroBagSelectedId = null;
        heroEquipmentSelectedSlot = view.Slot;
        heroItemsMessage = string.Empty;

        if (item != null)
            BeginHeroEquipmentDragCandidate(evt, item.InstanceId, view.Slot);
        RefreshHeroScreen();
    }

    // Подробности выбранной ячейки — в блоке под сумкой.
    private bool RenderHeroEquipmentSlotDetails()
    {
        CommanderData commander = gameState.GetSelectedCommander();
        if (heroEquipmentSelectedSlot == ItemSlot.None || commander == null || HeroItemsTargetPersonId != commander.Id)
            return false;

        ItemSlot slot = heroEquipmentSelectedSlot;
        ItemInstanceData item = ItemService.Equipped(gameState, commander.Id, slot);
        ItemDefinition definition = item != null ? ItemCatalog.Find(item.ItemId) : null;
        string caption = EquipmentSlots.Caption(slot, true);
        string inert = slot == ItemSlot.Weapon2 ? " Пока без боевых чисел: в бою действует «Оружие 1»." : string.Empty;
        if (definition == null)
        {
            heroBagDetailsName.text = caption + " — пусто";
            heroBagDetailsText.text = "Принимает " + EquipmentSlots.AcceptsLabel(slot) + ". Выберите вещь в сумке — она наденется сюда, или перетащите её в ячейку." + inert;
            return true;
        }

        heroBagDetailsName.text = caption + ": " + definition.Name;
        heroBagDetailsText.text = Join(HeroItemKindLabel(definition) + ". " + EffectText(definition), inert.Trim());
        string instanceId = item.InstanceId;
        AddHeroItemButton(heroBagDetailsActions, "Снять", () =>
            RunHeroCardCommand(ItemService.TryUnequip(gameState, instanceId, out string message), message));
        return true;
    }

    // Надеть с явной целью: кнопка на каждую подходящую ячейку человека
    // (две — для колец и оружия), выбранная ячейка — первой.
    private void AddHeroEquipTargetButtons(VisualElement parent, ItemInstanceData item, ItemDefinition definition, string personId)
    {
        List<ItemSlot> slots = EquipmentSlots.CompatibleSlots(gameState, personId, definition);
        if (slots.Count == 0)
            return;
        if (slots.Remove(heroEquipmentSelectedSlot))
            slots.Insert(0, heroEquipmentSelectedSlot);

        bool commander = EquipmentSlots.IsCommander(gameState, personId);
        string instanceId = item.InstanceId;
        for (int i = 0; i < slots.Count; i++)
        {
            ItemSlot slot = slots[i];
            ItemService.EquipPlan plan = ItemService.PlanEquip(gameState, instanceId, personId, slot);
            string caption = EquipmentSlots.Caption(slot, commander);
            string text = slots.Count == 1 ? "Надеть" : "В «" + caption + "»";
            Button button = AddHeroItemButton(parent, text, () =>
                RunHeroEquipCommand(instanceId, personId, slot));
            if (i == 0)
                button.AddToClassList("hero-item-button--primary");
            button.SetEnabled(plan.Allowed);
            button.tooltip = DescribeHeroEquipPlan(plan, caption);
        }
    }

    private static string DescribeHeroEquipPlan(ItemService.EquipPlan plan, string caption)
    {
        if (!plan.Allowed)
            return plan.Reason;
        if (plan.AlreadyThere)
            return "Уже в «" + caption + "».";
        string text = "Надеть в «" + caption + "»";
        if (plan.Replaced != null && plan.ReplacedDefinition != null)
            text += ": заменит «" + plan.ReplacedDefinition.Name + "» (она — " + plan.ReplacedDestination + ")";
        else
            text += ": ячейка свободна";
        if (plan.FreedOffHand != null && plan.FreedOffHandDefinition != null)
            text += "; двуручное — «" + plan.FreedOffHandDefinition.Name + "» из второй руки уйдёт в сумку";
        if (plan.Slot == ItemSlot.Weapon2)
            text += ". Во второй руке пока без боевых чисел";
        return text + ".";
    }

    private void RunHeroEquipCommand(string instanceId, string personId, ItemSlot slot)
    {
        bool ok = ItemService.TryEquip(gameState, instanceId, personId, slot, out string message);
        if (ok && EquipmentSlots.IsCommander(gameState, personId))
        {
            heroEquipmentSelectedSlot = slot;
            FlashHeroEquipmentSlot(slot);
        }
        if (ok)
            heroBagSelectedId = null;
        RunHeroCardCommand(ok, message);
    }

    // Короткая подсветка ячейки после успешного размещения.
    private void FlashHeroEquipmentSlot(ItemSlot slot)
    {
        heroEquipmentFlashSlot = slot;
        heroEquipmentPanel?.schedule.Execute(() =>
        {
            heroEquipmentFlashSlot = ItemSlot.None;
            foreach (HeroEquipmentSlotView view in heroEquipmentSlots)
                view.Root.RemoveFromClassList("hero-equipment-slot--placed");
        }).ExecuteLater(450);
    }

    // ------------------------------------------------------------------
    // Перетаскивание
    // ------------------------------------------------------------------

    // Нажатие на вещь: кандидат на перетаскивание; клик и двойной клик
    // работают как прежде, пока курсор не сдвинулся дальше порога.
    private void BeginHeroEquipmentDragCandidate(PointerDownEvent evt, string instanceId, ItemSlot sourceSlot)
    {
        if (heroScreenUnitCard == null || string.IsNullOrEmpty(instanceId))
            return;
        CancelHeroEquipmentDrag();
        heroDragInstanceId = instanceId;
        heroDragSourceSlot = sourceSlot;
        heroDragStart = evt.position;
        heroDragPointerId = evt.pointerId;
        heroDragging = false;
        heroScreenUnitCard.CapturePointer(evt.pointerId);
    }

    private List<HeroDropTarget> HeroDropTargets()
    {
        List<HeroDropTarget> targets = new List<HeroDropTarget>();
        string personId = HeroItemsTargetPersonId;
        if (EquipmentSlots.IsCommander(gameState, personId))
        {
            foreach (HeroEquipmentSlotView view in heroEquipmentSlots)
                targets.Add(new HeroDropTarget { Element = view.Root, Slot = view.Slot });
        }
        else
        {
            for (int i = 0; i < HeroItemSlots.Length; i++)
            {
                if (heroItemSlotRoots[i] != null)
                    targets.Add(new HeroDropTarget { Element = heroItemSlotRoots[i], Slot = HeroItemSlots[i] });
            }
        }
        if (heroInventoryPanel != null && heroDragSourceSlot != ItemSlot.None)
            targets.Add(new HeroDropTarget { Element = heroInventoryPanel, IsBag = true });
        return targets;
    }

    private HeroDropTarget FindHeroDropTarget(Vector2 position)
    {
        foreach (HeroDropTarget target in HeroDropTargets())
        {
            if (target.Element.resolvedStyle.display != DisplayStyle.None && target.Element.worldBound.Contains(position))
                return target;
        }
        return null;
    }

    private void OnHeroEquipmentPointerMove(PointerMoveEvent evt)
    {
        if (!IsHeroEquipmentDragActive || evt.pointerId != heroDragPointerId)
            return;
        Vector2 position = evt.position;
        if (!heroDragging)
        {
            if ((position - heroDragStart).sqrMagnitude < HeroEquipmentDragThreshold * HeroEquipmentDragThreshold)
                return;
            StartHeroEquipmentDrag();
        }
        MoveHeroDragGhost(position);
        UpdateHeroDropHover(FindHeroDropTarget(position));
        evt.StopPropagation();
    }

    private void StartHeroEquipmentDrag()
    {
        heroDragging = true;
        HideHeroItemPopup();
        ItemInstanceData item = ItemService.Find(gameState, heroDragInstanceId);
        ItemDefinition definition = item != null ? ItemCatalog.Find(item.ItemId) : null;
        heroDragGhost = new VisualElement { name = "hero-equipment-drag-ghost", pickingMode = PickingMode.Ignore };
        heroDragGhost.AddToClassList("hero-equipment-drag-ghost");
        SetHeroItemIcon(heroDragGhost, definition);
        VisualElement layer = heroScreenOverlay ?? heroScreenUnitCard;
        layer.Add(heroDragGhost);
        heroDragGhost.BringToFront();

        // Подходящие цели видны сразу: та же проверка, что при отпускании.
        string personId = HeroItemsTargetPersonId;
        foreach (HeroDropTarget target in HeroDropTargets())
        {
            if (target.IsBag)
            {
                target.Element.AddToClassList("hero-bag-drop");
                continue;
            }
            bool allowed = ItemService.PlanEquip(gameState, heroDragInstanceId, personId, target.Slot).Allowed;
            target.Element.EnableInClassList("hero-equipment-slot--can-drop", allowed);
        }
    }

    private void MoveHeroDragGhost(Vector2 position)
    {
        if (heroDragGhost?.parent == null)
            return;
        Vector2 local = position - heroDragGhost.parent.worldBound.position;
        heroDragGhost.style.left = local.x - 28f;
        heroDragGhost.style.top = local.y - 28f;
    }

    private void UpdateHeroDropHover(HeroDropTarget target)
    {
        if (heroDragHover != null)
        {
            heroDragHover.Element.RemoveFromClassList("hero-equipment-slot--drop-ok");
            heroDragHover.Element.RemoveFromClassList("hero-equipment-slot--drop-bad");
            heroDragHover.Element.RemoveFromClassList("hero-bag-drop--hover");
        }
        heroDragHover = target;
        if (target == null)
        {
            ShowHeroEquipmentHint("Отпустите над подходящей ячейкой. Мимо — вещь останется на месте.");
            return;
        }

        if (target.IsBag)
        {
            bool room = ItemService.HeroPackCount(gameState) < ItemService.HeroPackSize;
            target.Element.AddToClassList("hero-bag-drop--hover");
            ShowHeroEquipmentHint(room ? "Отпустите — снять в сумку." : "Сумка героя полна: снять некуда.", room ? "ok" : "bad");
            return;
        }

        string personId = HeroItemsTargetPersonId;
        ItemService.EquipPlan plan = ItemService.PlanEquip(gameState, heroDragInstanceId, personId, target.Slot);
        string caption = EquipmentSlots.Caption(gameState, personId, target.Slot);
        target.Element.AddToClassList(plan.Allowed ? "hero-equipment-slot--drop-ok" : "hero-equipment-slot--drop-bad");
        ShowHeroEquipmentHint(DescribeHeroEquipPlan(plan, caption), plan.Allowed ? "ok" : "bad");
    }

    private void OnHeroEquipmentPointerUp(PointerUpEvent evt)
    {
        if (!IsHeroEquipmentDragActive || evt.pointerId != heroDragPointerId)
            return;
        bool dragged = heroDragging;
        string instanceId = heroDragInstanceId;
        ItemSlot source = heroDragSourceSlot;
        HeroDropTarget target = dragged ? FindHeroDropTarget(evt.position) : null;
        CancelHeroEquipmentDrag();
        evt.StopPropagation();
        if (!dragged)
            return;

        if (target == null)
        {
            RefreshHeroScreen();
            return;
        }
        if (target.IsBag)
        {
            if (source != ItemSlot.None)
                RunHeroCardCommand(ItemService.TryUnequip(gameState, instanceId, out string message), message);
            return;
        }
        // Повторная проверка при отпускании — внутри TryEquip.
        RunHeroEquipCommand(instanceId, HeroItemsTargetPersonId, target.Slot);
    }

    // Отмена: вещи остаются на местах, подсветка убирается.
    private void CancelHeroEquipmentDrag()
    {
        if (!IsHeroEquipmentDragActive)
            return;
        int pointer = heroDragPointerId;
        bool wasDragging = heroDragging;
        heroDragPointerId = -1;
        heroDragging = false;
        heroDragInstanceId = null;
        heroDragSourceSlot = ItemSlot.None;
        heroDragGhost?.RemoveFromHierarchy();
        heroDragGhost = null;
        heroDragHover = null;
        foreach (HeroEquipmentSlotView view in heroEquipmentSlots)
        {
            view.Root.RemoveFromClassList("hero-equipment-slot--can-drop");
            view.Root.RemoveFromClassList("hero-equipment-slot--drop-ok");
            view.Root.RemoveFromClassList("hero-equipment-slot--drop-bad");
        }
        foreach (VisualElement root in heroItemSlotRoots)
        {
            root?.RemoveFromClassList("hero-equipment-slot--can-drop");
            root?.RemoveFromClassList("hero-equipment-slot--drop-ok");
            root?.RemoveFromClassList("hero-equipment-slot--drop-bad");
        }
        heroInventoryPanel?.RemoveFromClassList("hero-bag-drop");
        heroInventoryPanel?.RemoveFromClassList("hero-bag-drop--hover");
        if (heroScreenUnitCard != null && pointer >= 0 && heroScreenUnitCard.HasPointerCapture(pointer))
            heroScreenUnitCard.ReleasePointer(pointer);
        if (wasDragging)
            ShowHeroEquipmentHint(null);
    }
}
