using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

public enum GameState { Playing, Won, Lost }

/// <summary>
/// Handles winning, losing, and the run's bookkeeping.
/// - Win() / Lose() stop the game and show the result screen
/// - A lost run can continue from the last shadow you warped into (SetCheckpoint)
/// - The result screen is a report card: time, detections, lamps, rank
/// - Press R to retry, C to continue from cover
/// Created automatically at play time when the scene has none.
/// </summary>
public class GameManager : MonoBehaviour
{
    public static GameManager Instance { get; private set; }

    public GameState State { get; private set; } = GameState.Playing;
    public bool IsPlaying => State == GameState.Playing;

    /// <summary>True while a run is in progress. A scene without a manager counts as
    /// playing, so the HUD and pause menu never depend on it existing.</summary>
    public static bool Playing => Instance == null || Instance.IsPlaying;

    [SerializeField] bool showControls = true;   // Show the control line in the corner of the HUD

    const float Margin = 26f;   // 1080p design pixels

    string message = "";

    Vector3 checkpointPosition;
    Quaternion checkpointRotation = Quaternion.identity;
    bool hasCheckpoint;

    /// <summary>True when a lost run has somewhere to return to.</summary>
    public bool CanContinue => State == GameState.Lost && hasCheckpoint;

    /// <summary>
    /// The control list, built from the live bindings so a rebind or a gamepad changes
    /// every prompt at once. The HUD prints it in the corner and the pause menu splits this
    /// same line into key/action rows.
    /// </summary>
    static string cachedHint = "";
    static int cachedBindings = -1;
    static bool cachedPad;

    public static string ControlsHint
    {
        get
        {
            bool pad = ShinobiInputDevice.UsingGamepad;
            int version = ShinobiBindings.Version;

            // Rebuilt only when a key changes or the device in hand does, not every frame.
            if (!string.IsNullOrEmpty(cachedHint) && cachedPad == pad && cachedBindings == version)
                return cachedHint;

            string move = pad ? "L-STICK" : "WASD";
            cachedPad = pad;
            cachedBindings = version;
            cachedHint = $"{move} Move | {ShinobiBindings.Key("jump")} Jump | {ShinobiBindings.Key("lockon")} Lock-on | "
                       + $"{ShinobiBindings.Key("dash")} Dash | {ShinobiBindings.Key("substitute")} Substitute | "
                       + $"{ShinobiBindings.Key("step")} Shadow Step | {ShinobiBindings.Key("throw")} Kunai";

            return cachedHint;
        }
    }

    // Reset the state on every play, even when Domain Reload is disabled
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        Instance = null;
        cachedHint = "";
        cachedBindings = -1;
    }

    // Create one automatically when the scene has none (forget-proofing)
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoCreate()
    {
        if (FindFirstObjectByType<GameManager>() == null)
            new GameObject("GameManager").AddComponent<GameManager>();
    }

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject);   // Keep it alive across scene reloads

        // The manager is created after the first scene has loaded, so it never receives
        // that scene's sceneLoaded callback: initialise the run here as well.
        RunStats.Reset();
        RunStats.Begin();
        RememberSpawn();
    }

    void OnEnable() { SceneManager.sceneLoaded += OnSceneLoaded; }
    void OnDisable() { SceneManager.sceneLoaded -= OnSceneLoaded; }

    void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        // Back to the initial state after a scene reload
        State = GameState.Playing;
        message = "";
        Time.timeScale = 1f;

        RunStats.Reset();
        RunStats.Begin();
        RememberSpawn();
    }

    // A fresh attempt starts on the spawn, before any shadow has been visited.
    void RememberSpawn()
    {
        ShinobiPlayerController player = FindFirstObjectByType<ShinobiPlayerController>();
        if (player != null)
            SetCheckpoint(player.transform.position, player.transform.rotation);
        else
            hasCheckpoint = false;
    }

    public void Win(string msg = "CLEAR!") => End(GameState.Won, msg);

    public void Lose(string msg = "CAUGHT!") => End(GameState.Lost, msg);

    void End(GameState result, string msg)
    {
        if (!IsPlaying) return;   // Only the first call counts

        if (result == GameState.Won) ShinobiAudio.Win();
        else ShinobiAudio.Lose();

        State = result;
        message = msg;
        Time.timeScale = 0f;      // Stop the game
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        Debug.Log($"[GameManager] {result}: {msg} ({RunStats.Clock}, spotted {RunStats.Detections})");
    }

    /// <summary>Remember the last safe spot: the spawn, or where Shadow Step landed.</summary>
    public void SetCheckpoint(Vector3 position, Quaternion rotation)
    {
        checkpointPosition = position;
        checkpointRotation = rotation;
        hasCheckpoint = true;
    }

    /// <summary>Resume a lost run at the last cover, with the patrols reset.</summary>
    public void ContinueFromCover()
    {
        if (State != GameState.Lost || !hasCheckpoint) return;

        ShinobiPlayerController player = FindFirstObjectByType<ShinobiPlayerController>();
        if (player == null) return;

        var controller = player.GetComponent<CharacterController>();
        if (controller != null) controller.enabled = false;
        player.transform.SetPositionAndRotation(checkpointPosition, checkpointRotation);
        if (controller != null) controller.enabled = true;
        player.ResetVerticalVelocity();

        // Guards go back to patrol. Broken lamps stay broken: the world you changed is yours.
        EnemyAI[] guards = FindObjectsByType<EnemyAI>(FindObjectsSortMode.None);
        for (int i = 0; i < guards.Length; i++)
            if (guards[i] != null) guards[i].ResetGuard();

        State = GameState.Playing;
        message = "";
        Time.timeScale = 1f;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    void Update()
    {
        if (IsPlaying)
        {
            RunStats.Tick();
            return;
        }

        // Keep time frozen so substitution slow-motion cannot unfreeze it
        Time.timeScale = 0f;

        bool restart = (Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame)
                    || (Gamepad.current != null && Gamepad.current.startButton.wasPressedThisFrame);

        bool cont = (Keyboard.current != null && Keyboard.current.cKey.wasPressedThisFrame)
                 || (Gamepad.current != null && Gamepad.current.buttonWest.wasPressedThisFrame);

        if (restart) Restart();
        else if (cont && CanContinue) ContinueFromCover();
    }

    public void Restart()
    {
        Time.timeScale = 1f;

        int index = SceneManager.GetActiveScene().buildIndex;
        if (index < 0)
        {
            Debug.LogError("[GameManager] The current scene is not in Build Settings." +
                           " Open File > Build Profiles (Build Settings) and press Add Open Scenes.");
            return;
        }
        SceneManager.LoadScene(index);
    }

    /// <summary>Leave play mode / close the game. The pause menu and the result screen share this.</summary>
    public static void QuitToDesktop()
    {
        Time.timeScale = 1f;
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    // ---- On-screen UI (IMGUI through GameUI, no Canvas setup needed) ----
    void OnGUI()
    {
        // The title screen and the pause menu dim the screen: nothing from gameplay
        // may draw over them.
        if (PauseMenu.IsOpen || TitleScreen.IsOpen) return;

        float k = GameUI.Scale;

        if (IsPlaying)
        {
            if (showControls)
                GameUI.Label(new Rect(Margin * k, Screen.height - 34f * k, Screen.width - Margin * 2f * k, 18f * k),
                             ControlsHint,
                             GameUI.Style(11, FontStyle.Normal, TextAnchor.MiddleRight), GameUI.Muted);
            return;
        }

        DrawResult(k);
    }

    void DrawResult(float k)
    {
        float panelWidth = 780f * k;
        float panelHeight = 424f * k;
        Rect panel = new Rect((Screen.width - panelWidth) * 0.5f,
                              (Screen.height - panelHeight) * 0.5f,
                              panelWidth, panelHeight);

        bool won = State == GameState.Won;
        Color accent = won ? GameUI.Jade : GameUI.Vermilion;

        GameUI.Scrim(0.80f);
        GameUI.ModalPanel(panel, accent, k);

        float pad = 36f * k;
        float inner = panel.width - pad * 2f;
        float y = panel.y + pad;

        GameUI.Label(new Rect(panel.x + pad, y, inner, 18f * k),
                     won ? "MISSION COMPLETE" : "MISSION FAILED",
                     GameUI.Style(10, FontStyle.Bold, TextAnchor.MiddleLeft), accent);

        GameUI.Label(new Rect(panel.x + pad, y + 24f * k, inner * 0.7f, 62f * k),
                     message,
                     GameUI.Style(40, FontStyle.Bold, TextAnchor.MiddleLeft), accent);

        GameUI.Label(new Rect(panel.x + pad, y + 90f * k, inner * 0.7f, 22f * k),
                     won ? "The shrine gate is behind you."
                         : "The patrol caught you in the dark.",
                     GameUI.Style(13, FontStyle.Normal, TextAnchor.MiddleLeft), GameUI.Paper);

        DrawStats(panel, pad, k, y + 128f * k);

        GameUI.Label(new Rect(panel.x + pad, y + 200f * k, inner, 18f * k),
                     won ? "A quick, unseen run raises the rank."
                         : "CONTINUE returns you to the last shadow you warped into.",
                     GameUI.Style(11, FontStyle.Normal, TextAnchor.MiddleLeft), GameUI.Muted);

        if (won) DrawRank(panel, pad, k);

        DrawResultButtons(panel, pad, k);
    }

    void DrawStats(Rect panel, float pad, float k, float top)
    {
        float columnWidth = 300f * k;
        float rowHeight = 30f * k;

        StatRow(panel.x + pad, top, columnWidth, k, "TIME", RunStats.Clock);
        StatRow(panel.x + pad, top + rowHeight, columnWidth, k, "SPOTTED", RunStats.Detections.ToString());

        StatRow(panel.x + pad + columnWidth + 24f * k, top, columnWidth, k,
                "LAMPS OUT", $"{RunStats.LampsBroken} / {RunStats.LampsTotal}");
        StatRow(panel.x + pad + columnWidth + 24f * k, top + rowHeight, columnWidth, k,
                "GUARDS", RunStats.Guards.ToString());
    }

    void StatRow(float x, float y, float width, float k, string label, string value)
    {
        float height = 22f * k;
        GameUI.Label(new Rect(x, y, width, height), label,
                     GameUI.Style(10, FontStyle.Bold, TextAnchor.MiddleLeft), GameUI.Muted);
        GameUI.Label(new Rect(x, y, width, height), value,
                     GameUI.Style(13, FontStyle.Bold, TextAnchor.MiddleRight), GameUI.Paper);
        GameUI.Fill(new Rect(x, y + height + 2f * k, width, 1f * k), GameUI.PanelLine);
    }

    // The rank is the one big flourish on the win screen.
    void DrawRank(Rect panel, float pad, float k)
    {
        float width = 170f * k;
        float right = panel.xMax - pad;
        float top = panel.y + pad + 6f * k;

        GameUI.SectionLabel(new Rect(right - width, top, width, 16f * k),
                            "RANK", GameUI.Jade,
                            GameUI.Style(10, FontStyle.Bold, TextAnchor.MiddleRight), k);

        GameUI.Label(new Rect(right - width, top + 18f * k, width, 86f * k),
                     RunStats.Rank,
                     GameUI.Style(72, FontStyle.Bold, TextAnchor.MiddleRight), GameUI.Jade);

        GameUI.Label(new Rect(right - width, top + 104f * k, width, 18f * k),
                     RunStats.RankTitle,
                     GameUI.Style(11, FontStyle.Bold, TextAnchor.MiddleRight), GameUI.Paper);
    }

    void DrawResultButtons(Rect panel, float pad, float k)
    {
        float buttonY = panel.yMax - pad - 50f * k;
        float buttonHeight = 46f * k;
        float gap = 12f * k;

        bool won = State == GameState.Won;
        bool canContinue = CanContinue;

        int count = canContinue ? (won ? 3 : 4) : 3;
        float width = count == 4 ? 158f * k : 180f * k;
        float total = width * count + gap * (count - 1f);
        float x = panel.center.x - total * 0.5f;

        GameUI.Label(new Rect(panel.x + pad, buttonY - 24f * k, panel.width - pad * 2f, 16f * k),
                     canContinue ? "R  RETRY FROM START      C  CONTINUE FROM COVER" : "R  RETRY",
                     GameUI.Style(10, FontStyle.Normal, TextAnchor.MiddleCenter), GameUI.Muted);

        if (canContinue)
        {
            if (GameUI.Button(new Rect(x, buttonY, width, buttonHeight), "CONTINUE",
                              GameUI.Style(12, FontStyle.Bold, TextAnchor.MiddleCenter), true, k))
                ContinueFromCover();

            x += width + gap;
        }
        else
        {
            if (GameUI.Button(new Rect(x, buttonY, width, buttonHeight), "RETRY",
                              GameUI.Style(12, FontStyle.Bold, TextAnchor.MiddleCenter), true, k))
                Restart();

            x += width + gap;
        }

        if (canContinue)
        {
            if (GameUI.Button(new Rect(x, buttonY, width, buttonHeight), "RETRY",
                              GameUI.Style(12, FontStyle.Bold, TextAnchor.MiddleCenter), false, k))
                Restart();

            x += width + gap;
        }

        if (GameUI.Button(new Rect(x, buttonY, width, buttonHeight), "TITLE SCREEN",
                          GameUI.Style(12, FontStyle.Bold, TextAnchor.MiddleCenter), false, k))
            TitleScreen.ReturnToTitle();

        x += width + gap;

        if (GameUI.Button(new Rect(x, buttonY, width, buttonHeight), "QUIT",
                          GameUI.Style(12, FontStyle.Bold, TextAnchor.MiddleCenter), false, k))
            QuitToDesktop();
    }
}
