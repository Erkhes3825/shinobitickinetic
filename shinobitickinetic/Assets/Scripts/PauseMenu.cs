using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

/// <summary>
/// Pause overlay. ESC freezes the game and offers resume, restart and quit, with the
/// control list taken from GameManager.ControlsHint (still the one place it is written).
/// Created automatically at play time and kept across scene loads, like GameManager.
/// Never opens on the result screen, where GameManager owns the interface.
/// </summary>
[DisallowMultipleComponent]
public class PauseMenu : MonoBehaviour
{
    public static bool IsOpen { get; private set; }

    static PauseMenu instance;

    static readonly List<KeyValuePair<string, string>> controlRows = new List<KeyValuePair<string, string>>();
    static bool controlsParsed;

    float resumeTimeScale = 1f;
    string stageObjective = "Stage 01";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        instance = null;
        IsOpen = false;
        controlsParsed = false;
        controlRows.Clear();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoCreate()
    {
        if (FindFirstObjectByType<PauseMenu>() == null)
            new GameObject("Pause Menu").AddComponent<PauseMenu>();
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

    void OnEnable() { SceneManager.sceneLoaded += OnSceneLoaded; }

    void OnDisable()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        Dismiss();
    }

    // A reload starts a fresh run: drop the overlay without touching the new time scale.
    void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        Dismiss();
        resumeTimeScale = 1f;
    }

    void Update()
    {
        // The title screen owns the front door; ESC does nothing until it is dismissed.
        if (TitleScreen.IsOpen) return;

        if (!GameManager.Playing)
        {
            if (IsOpen) Dismiss();
            return;
        }

        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            Toggle();
    }

    void Toggle()
    {
        if (IsOpen) Resume();
        else Pause();
    }

    void Pause()
    {
        IsOpen = true;

        // Remember the current speed so substitution slow motion resumes correctly.
        resumeTimeScale = Time.timeScale > 0.01f ? Time.timeScale : 1f;
        Time.timeScale = 0f;

        // Read the stage objective once per pause instead of every frame in OnGUI.
        GoalZone goal = FindFirstObjectByType<GoalZone>();
        stageObjective = goal != null ? goal.Objective : "Stage 01";

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    void Resume()
    {
        IsOpen = false;
        Time.timeScale = Mathf.Max(0.01f, resumeTimeScale);

        if (GameManager.Playing)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    // Close without resuming play: the result screen has taken over.
    void Dismiss()
    {
        IsOpen = false;
    }

    void Restart()
    {
        Dismiss();

        if (GameManager.Instance != null)
        {
            GameManager.Instance.Restart();
            return;
        }

        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    void Quit()
    {
        Dismiss();
        GameManager.QuitToDesktop();
    }

    // Abandon the run: the title screen reloads the stage and takes over from there.
    void ToTitle()
    {
        Dismiss();
        TitleScreen.ReturnToTitle();
    }

    // ------------------------------ drawing ------------------------------

    void OnGUI()
    {
        if (!IsOpen) return;

        float k = GameUI.Scale;
        float width = Screen.width;
        float height = Screen.height;

        GameUI.Scrim(0.74f);

        float panelWidth = 720f * k;
        float panelHeight = 372f * k;
        Rect panel = new Rect((width - panelWidth) * 0.5f, (height - panelHeight) * 0.5f, panelWidth, panelHeight);

        GameUI.ModalPanel(panel, GameUI.Vermilion, k);

        float pad = 32f * k;
        float leftWidth = 260f * k;
        float leftX = panel.x + pad;

        GameUI.SectionLabel(new Rect(leftX, panel.y + pad, leftWidth, 16f * k),
                            "SHINOBI", GameUI.Vermilion,
                            GameUI.Style(10, FontStyle.Bold, TextAnchor.MiddleLeft), k);

        GameUI.Label(new Rect(leftX, panel.y + pad + 22f * k, leftWidth, 54f * k),
                     "PAUSED",
                     GameUI.Style(42, FontStyle.Bold, TextAnchor.MiddleLeft), GameUI.Paper);

        GameUI.Label(new Rect(leftX, panel.y + pad + 80f * k, leftWidth, 18f * k),
                     stageObjective,
                     GameUI.Style(12, FontStyle.Normal, TextAnchor.MiddleLeft), GameUI.Muted);

        float buttonY = panel.y + pad + 122f * k;
        float buttonHeight = 42f * k;
        float buttonGap = 10f * k;

        if (GameUI.Button(new Rect(leftX, buttonY, leftWidth, buttonHeight), "RESUME",
                          GameUI.Style(12, FontStyle.Bold, TextAnchor.MiddleCenter), true, k))
            Resume();

        if (GameUI.Button(new Rect(leftX, buttonY + buttonHeight + buttonGap, leftWidth, buttonHeight), "RESTART STAGE",
                          GameUI.Style(12, FontStyle.Bold, TextAnchor.MiddleCenter), false, k))
            Restart();

        // The two ways out of the game share the last row, so the panel keeps its height.
        float exitY = buttonY + (buttonHeight + buttonGap) * 2f;
        float halfWidth = (leftWidth - buttonGap) * 0.5f;

        if (GameUI.Button(new Rect(leftX, exitY, halfWidth, buttonHeight), "TITLE SCREEN",
                          GameUI.Style(12, FontStyle.Bold, TextAnchor.MiddleCenter), false, k))
            ToTitle();

        if (GameUI.Button(new Rect(leftX + halfWidth + buttonGap, exitY, halfWidth, buttonHeight), "QUIT",
                          GameUI.Style(12, FontStyle.Bold, TextAnchor.MiddleCenter), false, k))
            Quit();

        GameUI.Label(new Rect(leftX, panel.yMax - pad - 14f * k, leftWidth, 16f * k),
                     "ESC  RESUME",
                     GameUI.Style(10, FontStyle.Normal, TextAnchor.MiddleLeft), GameUI.Muted);

        DrawControls(panel, pad, leftWidth, k);
    }

    void DrawControls(Rect panel, float pad, float leftWidth, float k)
    {
        float x = panel.x + pad + leftWidth + 40f * k;
        float width = panel.xMax - pad - x;

        GameUI.Fill(new Rect(x - 20f * k, panel.y + pad, 1f * k, panel.height - pad * 2f), GameUI.PanelLine);

        GameUI.SectionLabel(new Rect(x, panel.y + pad, width, 16f * k),
                            "CONTROLS", GameUI.Muted,
                            GameUI.Style(10, FontStyle.Bold, TextAnchor.MiddleLeft), k);

        ParseControls();

        float rowHeight = 26f * k;
        float rowY = panel.y + pad + 26f * k;

        for (int i = 0; i < controlRows.Count; i++)
        {
            KeyValuePair<string, string> row = controlRows[i];
            GameUI.Keycap(new Rect(x, rowY, GameUI.KeycapSize * k, GameUI.KeycapSize * k), row.Key, k);

            GameUI.Label(new Rect(x + 96f * k, rowY, width - 96f * k, GameUI.KeycapSize * k),
                         row.Value,
                         GameUI.Style(11, FontStyle.Normal, TextAnchor.MiddleLeft), GameUI.Paper);

            rowY += rowHeight;
        }

        float noteY = rowY + 14f * k;
        GameUI.Label(new Rect(x, noteY, width, 16f * k),
                     "Guards cannot see you in shadow.",
                     GameUI.Style(11, FontStyle.Normal, TextAnchor.MiddleLeft), GameUI.Muted);
        GameUI.Label(new Rect(x, noteY + 18f * k, width, 16f * k),
                     "Shadow Step needs a shadowed landing spot.",
                     GameUI.Style(11, FontStyle.Normal, TextAnchor.MiddleLeft), GameUI.Muted);
    }

    // GameManager.ControlsHint is the single source: "Key Action | Key Action | ...".
    static void ParseControls()
    {
        if (controlsParsed) return;
        controlsParsed = true;

        string[] entries = GameManager.ControlsHint.Split('|');
        for (int i = 0; i < entries.Length; i++)
        {
            string entry = entries[i].Trim();
            if (entry.Length == 0) continue;

            int split = entry.IndexOf(' ');
            if (split <= 0)
            {
                controlRows.Add(new KeyValuePair<string, string>(entry, ""));
                continue;
            }

            controlRows.Add(new KeyValuePair<string, string>(entry.Substring(0, split), entry.Substring(split + 1).Trim()));
        }
    }

}
