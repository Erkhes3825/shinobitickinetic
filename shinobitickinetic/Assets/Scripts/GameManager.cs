using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

public enum GameState { Playing, Won, Lost }

/// <summary>
/// Handles winning and losing.
/// - Win() / Lose() stop the game and show the result screen
/// - Press R (or Start on a gamepad) on the result screen to retry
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

    // The one place the control list is written. The HUD only reports ability state,
    // and the pause menu splits this same line into key/action rows.
    public const string ControlsHint =
        "WASD Move | Space Jump | Tab Lock-on | Shift/E Dash | Q Substitute | F Shadow Step | LMB Kunai";

    const float Margin = 26f;   // 1080p design pixels

    string message = "";

    // Reset the state on every play, even when Domain Reload is disabled
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Instance = null;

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
    }

    void OnEnable() { SceneManager.sceneLoaded += OnSceneLoaded; }
    void OnDisable() { SceneManager.sceneLoaded -= OnSceneLoaded; }

    void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        // Back to the initial state after a scene reload
        State = GameState.Playing;
        message = "";
        Time.timeScale = 1f;
    }

    public void Win(string msg = "CLEAR!") => End(GameState.Won, msg);
    public void Lose(string msg = "CAUGHT!") => End(GameState.Lost, msg);

    void End(GameState result, string msg)
    {
        if (!IsPlaying) return;   // Only the first call counts
        State = result;
        message = msg;
        Time.timeScale = 0f;      // Stop the game
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        Debug.Log($"[GameManager] {result}: {msg}");
    }

    void Update()
    {
        if (IsPlaying) return;

        // Keep time frozen so substitution slow-motion cannot unfreeze it
        Time.timeScale = 0f;

        bool restart = (Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame)
                    || (Gamepad.current != null && Gamepad.current.startButton.wasPressedThisFrame);
        if (restart) Restart();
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

        float panelWidth = 700f * k;
        float panelHeight = 268f * k;
        Rect panel = new Rect((Screen.width - panelWidth) * 0.5f,
                              (Screen.height - panelHeight) * 0.5f,
                              panelWidth, panelHeight);

        bool won = State == GameState.Won;
        Color accent = won ? GameUI.Jade : GameUI.Vermilion;

        GameUI.Scrim(0.78f);
        GameUI.ModalPanel(panel, accent, k);

        float pad = 36f * k;
        float innerWidth = panel.width - pad * 2f;

        GameUI.Label(new Rect(panel.x + pad, panel.y + pad, innerWidth, 18f * k),
                     won ? "MISSION COMPLETE" : "MISSION FAILED",
                     GameUI.Style(10, FontStyle.Bold, TextAnchor.MiddleCenter), accent);

        GameUI.Label(new Rect(panel.x + pad, panel.y + pad + 24f * k, innerWidth, 64f * k),
                     message,
                     GameUI.Style(44, FontStyle.Bold, TextAnchor.MiddleCenter), accent);

        GameUI.Label(new Rect(panel.x + pad, panel.y + pad + 92f * k, innerWidth, 24f * k),
                     won ? "The shrine gate is behind you."
                         : "The patrol caught you in the dark.",
                     GameUI.Style(14, FontStyle.Normal, TextAnchor.MiddleCenter), GameUI.Paper);

        float buttonWidth = 190f * k;
        float buttonGap = 14f * k;
        float buttonY = panel.y + pad + 148f * k;
        float step = buttonWidth + buttonGap;
        float buttonX = panel.center.x - (step * 3f - buttonGap) * 0.5f;

        if (GameUI.Button(new Rect(buttonX, buttonY, buttonWidth, 46f * k), "RETRY",
                          GameUI.Style(12, FontStyle.Bold, TextAnchor.MiddleCenter), true, k))
            Restart();

        if (GameUI.Button(new Rect(buttonX + step, buttonY, buttonWidth, 46f * k), "TITLE SCREEN",
                          GameUI.Style(12, FontStyle.Bold, TextAnchor.MiddleCenter), false, k))
            TitleScreen.ReturnToTitle();

        if (GameUI.Button(new Rect(buttonX + step * 2f, buttonY, buttonWidth, 46f * k), "QUIT",
                          GameUI.Style(12, FontStyle.Bold, TextAnchor.MiddleCenter), false, k))
            QuitToDesktop();

        GameUI.Label(new Rect(panel.x + pad, panel.y + pad + 124f * k, innerWidth, 16f * k),
                     "R  RETRY",
                     GameUI.Style(10, FontStyle.Normal, TextAnchor.MiddleCenter), GameUI.Muted);
    }
}
