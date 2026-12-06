using UnityEngine;

// 06.12.2026: настройки появления диалогового окна и вспышки «!» перед
// чрезвычайным событием на карте. Ассет — Resources/DialogueAnimationSettings
// (меню «Kingdom Survival → Анимация диалога» создаёт и выделяет его); без
// ассета — значения по умолчанию.
[CreateAssetMenu(menuName = "Kingdom Survival/Анимация диалога", fileName = "DialogueAnimationSettings")]
public sealed class DialogueAnimationSettings : ScriptableObject
{
    public const string ResourcePath = "DialogueAnimationSettings";

    [Tooltip("Окно выезжает сверху вниз, секунд.")]
    [Range(0.05f, 1.5f)] public float PanelEnterSeconds = 0.35f;

    [Tooltip("Окно уезжает вверх при закрытии, секунд.")]
    [Range(0.05f, 1f)] public float PanelExitSeconds = 0.2f;

    [Tooltip("Портрет падает сверху после окна: задержка после окна, секунд.")]
    [Range(0f, 1f)] public float PortraitDelaySeconds = 0.1f;

    [Tooltip("Падение портрета, секунд.")]
    [Range(0.05f, 1.5f)] public float PortraitDropSeconds = 0.3f;

    [Tooltip("Сила «приземления» портрета: перелёт пружинки (0 — без пружинки).")]
    [Range(0f, 3f)] public float PortraitBounce = 1.4f;

    [Tooltip("Знак «!» над героем перед чрезвычайным событием на карте, секунд (0 — без вспышки).")]
    [Range(0f, 4f)] public float AlertSeconds = 0.9f;

    [Header("Начало новой партии")]
    [Tooltip("Пауза над всей картой перед наездом на героя, секунд.")]
    [Range(0f, 3f)] public float NewGameIntroDelaySeconds = 0.6f;

    [Tooltip("Наезд камеры на героя в начале новой партии, секунд (0 — без заставки).")]
    [Range(0f, 6f)] public float NewGameIntroSeconds = 2.2f;

    [Tooltip("Приближение в конце наезда: 0 — вся карта, 1 — наибольшее приближение.")]
    [Range(0f, 1f)] public float NewGameIntroZoom = 0.75f;

    private static DialogueAnimationSettings cached;
    private static bool loaded;

    public static DialogueAnimationSettings Current
    {
        get
        {
            if (!loaded || cached == null)
            {
                loaded = true;
                cached = Resources.Load<DialogueAnimationSettings>(ResourcePath);
                if (cached == null)
                {
                    cached = CreateInstance<DialogueAnimationSettings>();
                    cached.hideFlags = HideFlags.DontSave;
                }
            }
            return cached;
        }
    }
}
