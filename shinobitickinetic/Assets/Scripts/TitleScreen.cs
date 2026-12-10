using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

/// <summary>
/// The front door: a title panel over the first frame of the stage, drawn in the same
/// ink and vermilion as the pause menu. The game is frozen behind it, so nothing moves
/// until START. It is created automatically at play time and kept across scene loads.
///
/// Only the first scene of a session gets one: restarting the stage from the pause menu
/// or the result screen goes straight back into play, not back through the title.
/// Nothing about the stage or the HUD changes; they are simply not drawn over the panel.
/// </summary>
[DisallowMultipleComponent]
public class TitleScreen : MonoBehaviour
{
    public static bool IsOpen { get; private set; }

    // Panel size, in 1080p design pixels.
    const float PanelWidth = 640f;
    const float PanelHeight = 314f;

    static TitleScreen instance;
    static bool shown;                 // Once per play session
    static bool showOnLoad;            // A run was abandoned: show again after the reload

    string objective = "";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        instance = null;
        IsOpen = false;
        shown = false;
        showOnLoad = false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoCreate()
    {
        if (FindFirstObjectByType<TitleScreen>() == null)
            new GameObject("Title Screen").AddComponent<TitleScreen>();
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

        if (!shown) Show();
    }

    void OnEnable() { SceneManager.sceneLoaded += OnSceneLoaded; }
    void OnDisable() { SceneManager.sceneLoaded -= OnSceneLoaded; }

    // A run abandoned from the pause menu reloads the stage and comes back through here.
    void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (showOnLoad) Show();
    }

    void Show()
    {
        shown = true;
        showOnLoad = false;
        IsOpen = true;
        Time.timeScale = 0f;

        // The stage's own objective, so the front door names what this run is about.
        GoalZone goal = FindFirstObjectByType<GoalZone>();
        objective = goal != null ? goal.Objective : GoalZone.DefaultObjective;
    }

    void Update()
    {
        if (!IsOpen) return;

        HoldFrozen();

        if (Keyboard.current != null && Keyboard.current.enterKey.wasPressedThisFrame)
            StartGame();
    }

    // Re-asserted every frame: the player locks the cursor for mouse look in its Start(),
    // and the scene's manager resets the time scale when a run reloads.
    void HoldFrozen()
    {
        Time.timeScale = 0f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    void StartGame()
    {
        IsOpen = false;
        Time.timeScale = 1f;

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    /// <summary>Dismiss the front door and begin the run (the START button and the smoke test).</summary>
    public static void Begin()
    {
        if (instance != null) instance.StartGame();
    }

    /// <summary>Abandon the run and go back to the front door. The stage reloads, so the
    /// next START begins a fresh attempt instead of resuming the abandoned one.</summary>
    public static void ReturnToTitle()
    {
        if (SceneManager.GetActiveScene().buildIndex < 0)
        {
            // Not in Build Settings, so there is nothing to reload into: freeze here.
            if (instance != null) instance.Show();
            return;
        }

        showOnLoad = true;

        if (GameManager.Instance != null) GameManager.Instance.Restart();
        else SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    // ------------------------------ drawing ------------------------------

    void OnGUI()
    {
        if (!IsOpen) return;

        float k = GameUI.Scale;

        GameUI.Scrim(0.82f);

        float panelWidth = PanelWidth * k;
        float panelHeight = PanelHeight * k;
        Rect panel = new Rect((Screen.width - panelWidth) * 0.5f,
                              (Screen.height - panelHeight) * 0.5f,
                              panelWidth, panelHeight);

        // A pair of brush circles frame the panel like an ensō drawn round a verse, with ink
        // drops thrown off at the corners.
        float ring = Mathf.Max(panel.width, panel.height) * 0.56f;
        GameUI.Enso(panel.center, ring,
                    new Color(GameUI.Vermilion.r, GameUI.Vermilion.g, GameUI.Vermilion.b, 0.42f));

        GameUI.Splatter(new Vector2(panel.x - 54f * k, panel.y + 58f * k), 96f * k,
                        new Color(GameUI.Paper.r, GameUI.Paper.g, GameUI.Paper.b, 0.12f), k, 3.4f);
        GameUI.Splatter(new Vector2(panel.xMax + 42f * k, panel.yMax - 44f * k), 84f * k,
                        new Color(GameUI.Vermilion.r, GameUI.Vermilion.g, GameUI.Vermilion.b, 0.18f), k, 8.1f);

        GameUI.ModalPanel(panel, GameUI.Vermilion, k);

        float pad = 36f * k;
        float innerWidth = panel.width - pad * 2f;

        // The stamp above the title is the front door's one flourish.
        float seal = 48f * k;
        GameUI.Seal(new Rect(panel.center.x - seal * 0.5f, panel.y + pad, seal, seal), GameUI.Vermilion, k);

        GameUI.Label(new Rect(panel.x + pad, panel.y + pad + 56f * k, innerWidth, 56f * k),
                     "SHINOBI",
                     GameUI.Style(44, FontStyle.Bold, TextAnchor.MiddleCenter), GameUI.Paper);

        // One dry brush stroke under the title.
        GameUI.Brush(new Rect(panel.center.x - 150f * k, panel.y + pad + 112f * k, 300f * k, 4f * k),
                     new Color(GameUI.Vermilion.r, GameUI.Vermilion.g, GameUI.Vermilion.b, 0.85f), k, 2.6f);

        GameUI.Label(new Rect(panel.x + pad, panel.y + pad + 116f * k, innerWidth, 24f * k),
                     ShinobiText.Objective(objective),
                     GameUI.Style(14, FontStyle.Normal, TextAnchor.MiddleCenter), GameUI.Paper);

        GameUI.Label(new Rect(panel.x + pad, panel.y + pad + 144f * k, innerWidth, 16f * k),
                     ShinobiText.T(ShinobiText.K.NoteShadows),
                     GameUI.Style(11, FontStyle.Normal, TextAnchor.MiddleCenter), GameUI.Muted);

        GameUI.Label(new Rect(panel.x + pad, panel.y + pad + 172f * k, innerWidth, 16f * k),
                     ShinobiText.T(ShinobiText.K.EnterStart),
                     GameUI.Style(10, FontStyle.Normal, TextAnchor.MiddleCenter), GameUI.Muted);

        float buttonWidth = 190f * k;
        float buttonGap = 14f * k;
        float buttonY = panel.y + pad + 196f * k;
        float buttonX = panel.center.x - buttonWidth - buttonGap * 0.5f;

        if (GameUI.Button(new Rect(buttonX, buttonY, buttonWidth, 46f * k), ShinobiText.T(ShinobiText.K.Start),
                          GameUI.Style(12, FontStyle.Bold, TextAnchor.MiddleCenter), true, k))
            StartGame();

        if (GameUI.Button(new Rect(buttonX + buttonWidth + buttonGap, buttonY, buttonWidth, 46f * k),
                          ShinobiText.T(ShinobiText.K.Quit),
                          GameUI.Style(12, FontStyle.Bold, TextAnchor.MiddleCenter), false, k))
            GameManager.QuitToDesktop();
    }
}
