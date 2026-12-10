using UnityEngine;

/// <summary>
/// First-run hints, shown one at a time in the lower middle of the screen.
///
/// The shadow-step landing marker was removed to keep the aim clear, which left the core
/// verb invisible: nothing in the game said that a warp needs darkness, or that a lamp can
/// be broken to make some. The one-line controls row at the bottom of the HUD is a
/// reference, not a teacher, so this walks a new player through the verbs that matter,
/// advancing on what they actually do rather than on a timer.
///
/// Every hint is skippable, times out, and is switched off entirely by the HINTS option.
/// </summary>
[DisallowMultipleComponent]
public class ShinobiTutorial : MonoBehaviour
{
    enum Step { Move, Look, Light, Warp, Dash, Done }

    const float CardWidth = 620f;
    const float CardHeight = 96f;
    const float StartDelay = 2.0f;
    const float StepTimeout = 26f;

    static ShinobiTutorial instance;

    Step step = Step.Move;
    float stepSince;
    float delayUntil;
    float nextScan;

    ShinobiPlayerController player;
    ShadowStepAbility shadowStep;
    Camera view;
    BreakableLight[] lamps = System.Array.Empty<BreakableLight>();

    Vector3 startPosition;
    float lastYaw;
    float turned;
    int warps;
    int dashes;

    string title = "";
    string body = "";
    GUIStyle bodyStyle;
    float bodyStyleScale = -1f;
    GameLanguage bodyStyleLanguage = (GameLanguage)(-1);

    /// <summary>Title of the hint on screen right now, for tests and screenshots.</summary>
    public static string HintTitle
    {
        get
        {
            if (instance == null) return "";
            return instance.step == Step.Done ? "" : instance.title;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => instance = null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (FindFirstObjectByType<ShinobiTutorial>() != null) return;

        var go = new GameObject("Tutorial");
        DontDestroyOnLoad(go);
        go.AddComponent<ShinobiTutorial>();
    }

    void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        DontDestroyOnLoad(gameObject);
    }

    void Update()
    {
        if (step == Step.Done) return;
        if (!GameOptions.Hints) return;
        if (PauseMenu.IsOpen || TitleScreen.IsOpen || !GameManager.Playing) return;

        if (player == null) Begin();

        if (player == null) return;

        AdvanceOnPlayerActions();
        RefreshText();
    }

    // Find the run's actors and remember where the hint chain starts.
    void Begin()
    {
        player = FindFirstObjectByType<ShinobiPlayerController>();
        if (player == null) return;

        shadowStep = player.GetComponent<ShadowStepAbility>();
        view = Camera.main;

        startPosition = player.transform.position;
        lastYaw = view != null ? view.transform.eulerAngles.y : 0f;
        warps = shadowStep != null ? shadowStep.StepsTaken : 0;
        dashes = player.Dashes;

        stepSince = Time.unscaledTime;
        delayUntil = Time.unscaledTime + StartDelay;

        lamps = FindObjectsByType<BreakableLight>(FindObjectsSortMode.None);

        if (lamps.Length == 0) step = Step.Warp;   // No lamp to teach with
    }

    void AdvanceOnPlayerActions()
    {
        if (Time.unscaledTime < nextScan) return;
        nextScan = Time.unscaledTime + 0.25f;

        switch (step)
        {
            case Step.Move:
                if (Vector3.Distance(player.transform.position, startPosition) > 3.5f) Advance();
                break;

            case Step.Look:
                if (view != null)
                {
                    float yaw = view.transform.eulerAngles.y;
                    turned += Mathf.Abs(Mathf.DeltaAngle(lastYaw, yaw));
                    lastYaw = yaw;
                    if (turned > 45f) Advance();
                }
                break;

            case Step.Light:
                if (AnyLampBroken()) Advance();
                break;

            case Step.Warp:
                if (shadowStep != null && shadowStep.StepsTaken > warps) Advance();
                break;

            case Step.Dash:
                if (player.HasLockOnTarget || player.Dashes > dashes) Advance();
                break;
        }

        if (step != Step.Done && Time.unscaledTime - stepSince > StepTimeout)
            Advance();
    }

    bool AnyLampBroken()
    {
        for (int i = 0; i < lamps.Length; i++)
            if (lamps[i] != null && lamps[i].IsBroken) return true;

        return false;
    }

    void Advance()
    {
        step = (Step)((int)step + 1);
        stepSince = Time.unscaledTime;
        delayUntil = Time.unscaledTime + 0.8f;

        warps = shadowStep != null ? shadowStep.StepsTaken : 0;
        dashes = player != null ? player.Dashes : 0;
        lastYaw = view != null ? view.transform.eulerAngles.y : 0f;
        turned = 0f;

        title = "";
        body = "";
    }

    void RefreshText()
    {
        bool pad = ShinobiInputDevice.UsingGamepad;

        switch (step)
        {
            case Step.Move:
                title = ShinobiText.T(ShinobiText.K.HintMoveTitle);
                body = ShinobiText.T(pad ? ShinobiText.K.HintMovePad : ShinobiText.K.HintMoveKeys);
                break;

            case Step.Look:
                title = ShinobiText.T(ShinobiText.K.HintLookTitle);
                body = ShinobiText.T(pad ? ShinobiText.K.HintLookPad : ShinobiText.K.HintLookMouse);
                break;

            case Step.Light:
                title = ShinobiText.T(ShinobiText.K.HintLightTitle);
                body = ShinobiText.T(ShinobiText.K.HintLightBody, ShinobiBindings.Key("throw"));
                break;

            case Step.Warp:
                title = ShinobiText.T(ShinobiText.K.HintWarpTitle);
                body = ShinobiText.T(ShinobiText.K.HintWarpBody, ShinobiBindings.Key("step"));
                break;

            case Step.Dash:
                title = ShinobiText.T(ShinobiText.K.HintDashTitle);
                body = ShinobiText.T(ShinobiText.K.HintDashBody,
                                     ShinobiBindings.Key("lockon"), ShinobiBindings.Key("dash"));
                break;
        }
    }

    // ------------------------------ drawing ------------------------------

    void OnGUI()
    {
        if (step == Step.Done || !GameOptions.Hints) return;
        if (!GameManager.Playing || PauseMenu.IsOpen || TitleScreen.IsOpen) return;
        if (Time.unscaledTime < delayUntil || string.IsNullOrEmpty(title)) return;

        float k = GameUI.Scale;
        float width = CardWidth * k;
        float height = CardHeight * k;
        Rect card = new Rect((Screen.width - width) * 0.5f,
                             Screen.height - 210f * k - height,
                             width, height);

        GameUI.Panel(card, GameUI.Azure, k);

        float pad = 18f * k;
        float inner = card.width - pad * 2f;

        GameUI.SectionLabel(new Rect(card.x + pad, card.y + 10f * k, inner, 16f * k),
                            ShinobiText.T(ShinobiText.K.Hint), GameUI.Azure,
                            GameUI.Style(10, FontStyle.Bold, TextAnchor.MiddleLeft), k);

        GameUI.Label(new Rect(card.x + pad, card.y + 28f * k, inner, 20f * k),
                     title,
                     GameUI.Style(14, FontStyle.Bold, TextAnchor.MiddleLeft), GameUI.Paper);

        GameUI.Label(new Rect(card.x + pad, card.y + 52f * k, inner, 36f * k),
                     body, BodyStyle(), GameUI.Muted);
    }

    // Word-wrapped body copy, rebuilt when the resolution scale changes.
    GUIStyle BodyStyle()
    {
        if (bodyStyle == null || !Mathf.Approximately(bodyStyleScale, GameUI.Scale)
            || bodyStyleLanguage != GameOptions.Language)
        {
            bodyStyle = new GUIStyle(GameUI.Style(12, FontStyle.Normal, TextAnchor.UpperLeft))
            {
                wordWrap = true
            };
            bodyStyleScale = GameUI.Scale;
            bodyStyleLanguage = GameOptions.Language;
        }

        return bodyStyle;
    }
}
