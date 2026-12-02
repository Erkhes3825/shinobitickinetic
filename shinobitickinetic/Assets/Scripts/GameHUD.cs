using UnityEngine;

/// <summary>
/// The in-game HUD, drawn with IMGUI through GameUI (no Canvas, sprites or fonts to import).
/// Created automatically at play time and kept across scene loads, like GameManager.
///
/// Shows the objective and its distance, the guards' detection level with one pip per
/// guard, whether the player is hidden in shadow, and whether each ability is ready.
/// The detection readout and the warning banner are two lines of the same classification,
/// so they always name the same thing. Control hints are not repeated here:
/// GameManager.ControlsHint is the one place they are written. Nothing is drawn on the
/// result screen or while paused, and a missing gameplay script leaves its row out
/// instead of failing.
/// </summary>
[DisallowMultipleComponent]
public class GameHUD : MonoBehaviour
{
    // ---- tuning ----
    const float ScanInterval = 0.5f;          // Seconds between scene scans
    const float SuspiciousAwareness = 0.3f;   // Awareness that reads as suspicious
    const float AlertAwareness = 0.65f;       // Awareness that reads as an alert

    // ---- layout, in 1080p design pixels ----
    const float Margin = 26f;
    const float ObjectiveWidth = 340f;
    const float ObjectiveHeight = 86f;
    const float DetectionWidth = 300f;
    const float DetectionHeight = 106f;
    const float AbilityWidth = 330f;
    const float AbilityHeight = 132f;
    const float AbilityKeyColumn = 62f;       // Key column width, so ability names line up

    static readonly Readout NoAbility = new Readout("--", GameUI.Muted);

    /// <summary>A piece of text with the color it is drawn in.</summary>
    readonly struct Readout
    {
        public readonly string Label;
        public readonly Color Color;

        public Readout(string label, Color color)
        {
            Label = label;
            Color = color;
        }
    }

    /// <summary>How loud the guard situation is.</summary>
    enum Threat { Hidden, Suspicious, Searching, Alert, Spotted }

    /// <summary>The words for one threat level: the detection readout, the banner and the
    /// colour both of them use. An empty banner means the HUD shows no banner.</summary>
    readonly struct ThreatReadout
    {
        public readonly string Label;
        public readonly string Banner;
        public readonly Color Color;
        public readonly bool Urgent;

        public ThreatReadout(string label, string banner, Color color, bool urgent)
        {
            Label = label;
            Banner = banner;
            Color = color;
            Urgent = urgent;
        }
    }

    static ThreatReadout Describe(Threat threat)
    {
        switch (threat)
        {
            case Threat.Spotted:
                return new ThreatReadout("SPOTTED", "SPOTTED  -  BREAK LINE OF SIGHT", GameUI.Vermilion, true);
            case Threat.Alert:
                return new ThreatReadout("ALERT", "A GUARD IS ABOUT TO SPOT YOU", GameUI.Vermilion, true);
            case Threat.Searching:
                return new ThreatReadout("SEARCHING", "A GUARD IS SEARCHING", GameUI.Gold, false);
            case Threat.Suspicious:
                return new ThreatReadout("SUSPICIOUS", "A GUARD IS GETTING SUSPICIOUS", GameUI.Gold, false);
            default:
                return new ThreatReadout("HIDDEN", "", GameUI.Jade, false);
        }
    }

    static GameHUD instance;

    // Reset on every play, even when Domain Reload is disabled
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => instance = null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoCreate()
    {
        if (FindFirstObjectByType<GameHUD>() == null)
            new GameObject("Game HUD").AddComponent<GameHUD>();
    }

    // ---- scene references, rescanned a few times per second ----
    ShinobiPlayerController player;
    ShadowStepAbility shadowStep;
    KunaiThrower kunai;
    GoalZone goal;
    EnemyAI[] guards = System.Array.Empty<EnemyAI>();
    LayerMask shadowMask;
    float nextScanTime;

    // ---- what the last refresh found; drawing only reads these ----
    float awareness;
    ThreatReadout threat = Describe(Threat.Hidden);
    Readout stance = new Readout("IN SHADOW", GameUI.Azure);
    Readout kunaiState = NoAbility;
    Readout stepState = NoAbility;
    Readout dashState = NoAbility;
    string objectiveTitle = "";
    string objectiveDistance = "";
    int goalMeters = -1;

    bool KunaiReady => kunai != null && kunai.ThrowReady;

    void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        DontDestroyOnLoad(gameObject);
        shadowMask = ShadowUtility.DefaultOccluders();
    }

    void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    void Update()
    {
        // The title screen and the pause menu freeze the game; the HUD is hidden,
        // so there is nothing to refresh.
        if (PauseMenu.IsOpen || TitleScreen.IsOpen) return;

        if (Time.unscaledTime >= nextScanTime)
        {
            nextScanTime = Time.unscaledTime + ScanInterval;
            Rescan();
        }

        if (player != null && GameManager.Playing)
            RefreshReadouts();
    }

    void Rescan()
    {
        if (player == null) player = FindFirstObjectByType<ShinobiPlayerController>();

        if (player != null)
        {
            if (shadowStep == null) shadowStep = player.GetComponent<ShadowStepAbility>();
            if (kunai == null) kunai = player.GetComponent<KunaiThrower>();
        }

        guards = FindObjectsByType<EnemyAI>(FindObjectsSortMode.None);
        if (goal == null) goal = FindFirstObjectByType<GoalZone>();
    }

    // ------------------------------ state ------------------------------

    void RefreshReadouts()
    {
        RefreshGuards();
        RefreshStance();
        RefreshObjective();
        RefreshAbilities();
    }

    void RefreshGuards()
    {
        awareness = 0f;
        bool chasing = false;
        bool searching = false;

        for (int i = 0; i < guards.Length; i++)
        {
            EnemyAI guard = guards[i];
            if (guard == null) continue;

            awareness = Mathf.Max(awareness, guard.Awareness);
            chasing |= guard.IsChasing;
            searching |= guard.IsSuspicious;
        }

        // One classification: the readout word and the banner below both come from it.
        Threat level;
        if (chasing) level = Threat.Spotted;
        else if (awareness >= AlertAwareness) level = Threat.Alert;
        else if (searching) level = Threat.Searching;
        else if (awareness >= SuspiciousAwareness) level = Threat.Suspicious;
        else level = Threat.Hidden;

        threat = Describe(level);
    }

    void RefreshStance()
    {
        Vector3 probe = player.transform.position + Vector3.up * 1f;
        bool inShadow = ShadowUtility.IsInShadow(probe, LightRegistry.All, shadowMask);

        stance = inShadow
            ? new Readout("IN SHADOW", GameUI.Azure)
            : new Readout("EXPOSED", GameUI.Gold);
    }

    // The objective is authored on the goal itself, so a new stage only needs a
    // GoalZone with its text set instead of a HUD change.
    void RefreshObjective()
    {
        if (goal == null)
        {
            objectiveTitle = "";
            objectiveDistance = "";
            goalMeters = -1;
            return;
        }

        objectiveTitle = goal.Objective;

        // Rebuild the label only when the whole metre changes, not every frame.
        int meters = Mathf.RoundToInt(Vector3.Distance(player.transform.position, goal.transform.position));
        if (meters == goalMeters) return;

        goalMeters = meters;
        objectiveDistance = $"{meters} m to the goal";
    }

    void RefreshAbilities()
    {
        if (kunai == null) kunaiState = NoAbility;
        else if (kunai.ThrowReady) kunaiState = new Readout("READY", GameUI.Jade);
        else kunaiState = new Readout($"{kunai.ThrowCooldown:0.0}s", GameUI.Muted);

        if (shadowStep == null) stepState = NoAbility;
        else if (shadowStep.StepReady) stepState = new Readout("READY", GameUI.Azure);
        else stepState = new Readout("NO TARGET", GameUI.Muted);

        // The dash needs a locked-on enemy.
        dashState = player.HasLockOnTarget
            ? new Readout("READY", GameUI.Jade)
            : new Readout("LOCK ON", GameUI.Muted);
    }

    // ------------------------------ drawing ------------------------------

    void OnGUI()
    {
        if (player == null || !GameManager.Playing || PauseMenu.IsOpen || TitleScreen.IsOpen) return;

        float k = GameUI.Scale;
        float width = Screen.width;
        float height = Screen.height;

        DrawReticle(width * 0.5f, height * 0.5f, k);
        DrawObjective(Margin * k, Margin * k, k);
        DrawDetection(width - Margin * k, Margin * k, k);
        DrawBanner(width, k);
        DrawStance(width, height, k);
        DrawAbilities(Margin * k, height - Margin * k, k);
    }

    void DrawReticle(float cx, float cy, float k)
    {
        Color color = KunaiReady ? GameUI.Paper : new Color(GameUI.Paper.r, GameUI.Paper.g, GameUI.Paper.b, 0.40f);

        // The centre mark reports Shadow Step, so a warp can be read at the aim point
        // without looking away to the abilities card.
        bool warpReady = shadowStep != null && shadowStep.StepReady;

        float gap = 6f * k;
        float length = 10f * k;
        float thickness = 1.5f * k;

        GameUI.Fill(new Rect(cx - gap - length, cy - thickness * 0.5f, length, thickness), color);
        GameUI.Fill(new Rect(cx + gap, cy - thickness * 0.5f, length, thickness), color);
        GameUI.Fill(new Rect(cx - thickness * 0.5f, cy - gap - length, thickness, length), color);
        GameUI.Fill(new Rect(cx - thickness * 0.5f, cy + gap, thickness, length), color);
        // A small crisp mark: a drawn star aliases to a blob at this size, which makes aiming worse.
        Color centre = warpReady ? GameUI.Vermilion : new Color(GameUI.Paper.r, GameUI.Paper.g, GameUI.Paper.b, 0.30f);
        GameUI.Diamond(new Vector2(cx, cy), (warpReady ? 3.1f : 2.4f) * k, centre);
    }

    void DrawObjective(float x, float y, float k)
    {
        if (string.IsNullOrEmpty(objectiveTitle)) return;

        Rect card = new Rect(x, y, ObjectiveWidth * k, ObjectiveHeight * k);
        GameUI.Panel(card, GameUI.Vermilion, k);

        float pad = 16f * k;
        GameUI.SectionLabel(new Rect(card.x + pad, card.y + 11f * k, card.width - pad * 2f, 16f * k),
                            "OBJECTIVE", GameUI.Vermilion,
                            GameUI.Style(10, FontStyle.Bold, TextAnchor.MiddleLeft), k);

        GameUI.Label(new Rect(card.x + pad, card.y + 30f * k, card.width - pad * 2f, 24f * k),
                     objectiveTitle,
                     GameUI.Style(17, FontStyle.Bold, TextAnchor.UpperLeft), GameUI.Paper);

        if (!string.IsNullOrEmpty(objectiveDistance))
            GameUI.Label(new Rect(card.x + pad, card.y + 58f * k, card.width - pad * 2f, 18f * k),
                         objectiveDistance,
                         GameUI.Style(12, FontStyle.Normal, TextAnchor.UpperLeft), GameUI.Muted);
    }

    void DrawDetection(float right, float y, float k)
    {
        Rect card = new Rect(right - DetectionWidth * k, y, DetectionWidth * k, DetectionHeight * k);
        GameUI.Panel(card, threat.Color, k);

        float pad = 16f * k;
        float innerWidth = card.width - pad * 2f;

        GameUI.SectionLabel(new Rect(card.x + pad, card.y + 11f * k, innerWidth, 16f * k),
                            "DETECTION", GameUI.Muted,
                            GameUI.Style(10, FontStyle.Bold, TextAnchor.MiddleRight), k);

        GameUI.Label(new Rect(card.x + pad, card.y + 28f * k, innerWidth, 26f * k),
                     threat.Label,
                     GameUI.Style(19, FontStyle.Bold, TextAnchor.MiddleRight), threat.Color);

        Rect meter = new Rect(card.x + pad, card.y + 62f * k, innerWidth, 6f * k);
        GameUI.Meter(meter, awareness, threat.Color, k, 20);

        // One diamond per guard, right aligned under the meter. Pips stay dim until a
        // guard notices something, so the card is calm while you are unseen.
        int shown = Mathf.Min(guards.Length, 8);
        float pip = 8f * k;
        for (int i = 0; i < shown; i++)
        {
            EnemyAI guard = guards[i];
            Color pipColor = GameUI.PipIdle;

            if (guard != null)
            {
                if (guard.IsChasing) pipColor = GameUI.Vermilion;
                else if (guard.IsSuspicious) pipColor = GameUI.Gold;
                else pipColor = Color.Lerp(GameUI.PipIdle, GameUI.Jade, guard.Awareness);
            }

            // Diamonds: a shuriken drawn this small reads as an X, not a star.
            GameUI.Diamond(new Vector2(card.xMax - pad - pip - i * (pip + 6f * k), card.y + 84f * k), pip * 0.5f, pipColor);
        }
    }

    void DrawBanner(float width, float k)
    {
        if (string.IsNullOrEmpty(threat.Banner)) return;

        Rect rect = new Rect((width - 560f * k) * 0.5f, 150f * k, 560f * k, 32f * k);
        float alpha = threat.Urgent ? Mathf.Lerp(0.85f, 1f, Mathf.PingPong(Time.unscaledTime * 2.4f, 1f)) : 1f;
        Color accent = new Color(threat.Color.r, threat.Color.g, threat.Color.b, alpha);

        GameUI.Fill(rect, GameUI.Ink);
        GameUI.Fill(new Rect(rect.x, rect.y, 3f * k, rect.height), accent);
        GameUI.Label(rect, threat.Banner, GameUI.Style(12, FontStyle.Bold, TextAnchor.MiddleCenter), accent);
    }

    void DrawStance(float width, float height, float k)
    {
        Rect rect = new Rect((width - 210f * k) * 0.5f, height - 78f * k, 210f * k, 30f * k);

        GameUI.Fill(rect, GameUI.Ink);
        GameUI.Fill(new Rect(rect.x, rect.y, 2f * k, rect.height), stance.Color);
        GameUI.Diamond(new Vector2(rect.x + 18f * k, rect.center.y), 4f * k, stance.Color);
        GameUI.Label(new Rect(rect.x + 30f * k, rect.y, rect.width - 38f * k, rect.height),
                     stance.Label,
                     GameUI.Style(11, FontStyle.Bold, TextAnchor.MiddleLeft), stance.Color);
    }

    void DrawAbilities(float x, float bottom, float k)
    {
        Rect card = new Rect(x, bottom - AbilityHeight * k, AbilityWidth * k, AbilityHeight * k);
        GameUI.Panel(card, new Color(1f, 1f, 1f, 0.25f), k);

        float pad = 16f * k;
        GameUI.SectionLabel(new Rect(card.x + pad, card.y + 11f * k, card.width - pad * 2f, 16f * k),
                            "ABILITIES", GameUI.Muted,
                            GameUI.Style(10, FontStyle.Bold, TextAnchor.MiddleLeft), k);

        float rowWidth = card.width - pad * 2f;

        // The keys come from the live bindings, so a rebind or a gamepad updates the HUD.
        AbilityRow(card.x + pad, card.y + 38f * k, rowWidth, k, ShinobiBindings.Key("throw"), "KUNAI", kunaiState);
        AbilityRow(card.x + pad, card.y + 68f * k, rowWidth, k, ShinobiBindings.Key("step"), "SHADOW STEP", stepState);
        AbilityRow(card.x + pad, card.y + 98f * k, rowWidth, k, ShinobiBindings.Key("dash"), "DASH", dashState);
    }

    // Names start at a fixed column so the three rows read as a table.
    void AbilityRow(float x, float y, float width, float k, string key, string name, Readout state)
    {
        float height = GameUI.KeycapSize * k;
        GameUI.Keycap(new Rect(x, y, height, height), key, k);

        float labelX = x + AbilityKeyColumn * k;
        float labelWidth = width - AbilityKeyColumn * k;

        GameUI.Label(new Rect(labelX, y, labelWidth, height),
                     name, GameUI.Style(11, FontStyle.Bold, TextAnchor.MiddleLeft), GameUI.Paper);

        GameUI.Label(new Rect(labelX, y, labelWidth, height),
                     state.Label, GameUI.Style(11, FontStyle.Normal, TextAnchor.MiddleRight), state.Color);
    }
}
