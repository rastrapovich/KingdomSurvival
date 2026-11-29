using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

// «Полигон исследования» (бриф 30.11.2026, §8): отдельная сцена
// ExplorationSandbox по образцу Battle Sandbox. В ней тот же контроллер и тот
// же runtime-экран исследования, а полигон даёт только выбор места из базы,
// запуск, возврат и сброс. Тестовая сессия — новая партия с минимальным
// боеспособным отрядом у входа в Старую шахту; сохранения пишутся во
// временную папку (обычные слоты и ассеты локаций не меняются). Новые места
// с текстовой схемой появляются в списке из базы без правки сцены и кода.
public partial class PrototypeUIController
{
    public const string ExplorationSandboxSceneName = "ExplorationSandbox";

    // Стартовый набор полигона: бойцы и свита из заготовок персонажей.
    private static readonly string[] SandboxFighters = { "garrick", "torvin", "agnessa" };
    private const string SandboxRetinue = "ostafiy";

    private VisualElement sandboxScreen;
    private ScrollView sandboxList;
    private Label sandboxHint;
    private Label sandboxStatus;
    private bool sandboxBound;
    private string sandboxSelectedSchemeId;
    private VisualTreeAsset sandboxRowTemplate;

    private bool IsExplorationSandbox => SceneManager.GetActiveScene().name == ExplorationSandboxSceneName;
    private bool IsExplorationSandboxShown => sandboxScreen != null && sandboxScreen.style.display == DisplayStyle.Flex;

    private void BindExplorationSandboxUi()
    {
        if (sandboxBound || interfaceRoot == null)
            return;
        const string screen = "Полигон исследования";
        sandboxScreen = BindRequiredElement<VisualElement>(interfaceRoot, screen, "exploration-sandbox-screen");
        sandboxList = BindRequiredElement<ScrollView>(interfaceRoot, screen, "exploration-sandbox-list");
        sandboxHint = BindRequiredElement<Label>(interfaceRoot, screen, "exploration-sandbox-hint");
        sandboxStatus = BindRequiredElement<Label>(interfaceRoot, screen, "exploration-sandbox-status");
        Button explore = BindRequiredElement<Button>(interfaceRoot, screen, "exploration-sandbox-explore-button");
        Button reset = BindRequiredElement<Button>(interfaceRoot, screen, "exploration-sandbox-reset-button");
        if (sandboxScreen == null || sandboxList == null || sandboxHint == null || sandboxStatus == null || explore == null || reset == null)
            return;
        explore.clicked += OnSandboxExploreClicked;
        reset.clicked += OnSandboxResetClicked;
        sandboxHint.text = "Выберите место и нажмите «Исследовать». Отряд: герой, Гаррик, Торвин, Агнесса и Остафий в свите. " +
                           "Результаты сохраняются до «Начать заново»; обычные сохранения не меняются.";
        sandboxBound = true;
    }

    // Из StartOrResumeSession: в сцене полигона вместо главного меню — список мест.
    private bool TryStartExplorationSandbox()
    {
        if (!IsExplorationSandbox)
            return false;
        CampaignSaveStore.DirectoryOverride = Path.Combine(Application.temporaryCachePath, "exploration-sandbox-saves");
        if (CampaignSession.HasActive)
            CampaignSession.End();
        gameState = null;
        CloseMainScreen();
        ShowExplorationSandbox();
        return true;
    }

    private void TickExplorationSandbox()
    {
        if (!IsExplorationSandbox)
            return;
        BindExplorationSandboxUi();
        // Окончательное поражение в полигоне — обратно к списку мест.
        if (gameState == null && !IsExplorationSandboxShown)
        {
            HideMainMenu();
            ShowExplorationSandbox("Отряд разбит. Нажмите «Начать заново».");
        }
    }

    private void ShowExplorationSandbox(string status = null)
    {
        BindExplorationSandboxUi();
        if (!sandboxBound)
            return;
        HideMainMenu();
        RefreshExplorationSandboxList();
        sandboxStatus.text = status ?? (gameState == null ? "Тестовая сессия ещё не создана." : "Тестовая сессия идёт.");
        sandboxScreen.style.display = DisplayStyle.Flex;
        sandboxScreen.BringToFront();
    }

    private void HideExplorationSandbox()
    {
        if (sandboxScreen != null)
            sandboxScreen.style.display = DisplayStyle.None;
    }

    private void RefreshExplorationSandboxList()
    {
        sandboxList.Clear();
        sandboxRowTemplate ??= Resources.Load<VisualTreeAsset>("Templates/ExplorationSandboxRow");
        List<ExplorationSchemeDefinition> schemes = new List<ExplorationSchemeDefinition>(ExplorationCatalog.Schemes);
        if (string.IsNullOrEmpty(sandboxSelectedSchemeId) && schemes.Count > 0)
            sandboxSelectedSchemeId = schemes[0].Id;
        foreach (ExplorationSchemeDefinition scheme in schemes)
        {
            if (scheme == null)
                continue;
            Button row = InstantiateFlatTemplate<Button>(sandboxRowTemplate, "exploration-sandbox-row");
            if (row == null)
                continue;
            string schemeId = scheme.Id;
            row.name = "exploration-sandbox-row-" + scheme.Id;
            row.Q<Label>("exploration-sandbox-row-name").text = scheme.DisplayName;
            row.Q<Label>("exploration-sandbox-row-state").text = gameState != null
                ? "исследовано " + Mathf.RoundToInt(ExplorationService.Progress(gameState, scheme) * 100f) + "%"
                : (scheme.SandboxOnly ? "пример полигона" : "место карты");
            row.EnableInClassList("exploration-sandbox-row--selected", scheme.Id == sandboxSelectedSchemeId);
            row.clicked += () =>
            {
                sandboxSelectedSchemeId = schemeId;
                RefreshExplorationSandboxList();
            };
            sandboxList.Add(row);
        }
    }

    // Тестовая сессия: действующее создание партии и приёма людей, отряд
    // стоит у входа в Старую шахту (там же — поле её боя).
    private bool StartExplorationSandboxSession(out string message)
    {
        message = string.Empty;
        StartNewGame(new CampaignSetup());
        HideMainMenu();
        if (gameState == null)
        {
            message = "Партия не создалась.";
            return false;
        }
        foreach (string id in SandboxFighters)
            PeopleService.AdmitFromTemplate(gameState, id);
        PeopleService.AdmitFromTemplate(gameState, SandboxRetinue);
        gameState.ArmySupply = 30;
        if (gameState.Narrative == null)
            gameState.Narrative = new NarrativeStateData();
        gameState.Narrative.SetFlag(KingdomSurvival.FreePlay.FreePlayMineStory.Flags.Known);
        CampaignContent.Refresh(gameState);

        string hostId = KingdomSurvival.FreePlay.FreePlayMineStory.LocationId;
        LocationData host = gameState.FindLocation(hostId);
        List<string> fighters = new List<string>();
        foreach (string id in SandboxFighters)
        {
            if (gameState.FindFighter(id) != null)
                fighters.Add(id);
        }
        if (host == null || !gameState.TryStartExpedition(hostId, fighters, out message, SandboxRetinue))
        {
            message = "Не удалось поставить отряд у входа: " + message;
            return false;
        }
        ExpeditionData expedition = gameState.ActiveExpedition;
        expedition.LocationId = host.Id;
        expedition.CurrentMapXPercent = host.MapXPercent;
        expedition.CurrentMapYPercent = host.MapYPercent;
        expedition.Phase = CommanderState.AtLocation;
        expedition.Route.Clear();
        RefreshInterface();
        return true;
    }

    private void OnSandboxExploreClicked()
    {
        ExplorationSchemeDefinition scheme = ExplorationCatalog.FindScheme(sandboxSelectedSchemeId);
        if (scheme == null)
        {
            sandboxStatus.text = "Место не выбрано.";
            return;
        }
        if (gameState == null && !StartExplorationSandboxSession(out string message))
        {
            sandboxStatus.text = message;
            return;
        }
        HideExplorationSandbox();
        if (ExplorationService.IsActive(gameState))
            ExplorationService.Exit(gameState);
        EnterTextExploration(scheme, true);
        if (!ExplorationService.IsActive(gameState))
            ShowExplorationSandbox("Место не открылось — подробности в донесениях и консоли.");
    }

    private void OnSandboxResetClicked()
    {
        if (IsTextExplorationOpen)
            CloseTextExplorationScreen();
        if (CampaignSession.HasActive)
            CampaignSession.End();
        gameState = null;
        if (StartExplorationSandboxSession(out string message))
            ShowExplorationSandbox("Чистая тестовая сессия создана.");
        else
            ShowExplorationSandbox(message);
    }
}
