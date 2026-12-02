using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

/// <summary>
/// Pause overlay with three pages: the pause buttons, the options, and the bindings.
///
/// The menu used to be a read-only control list. Now it owns the settings that used to be
/// hard-coded (look sensitivity, inversion, volume, the shadow-step assist and the hints)
/// and it can rebind the actions themselves, which all live in code.
///
/// Created automatically at play time and kept across scene loads, like GameManager.
/// Never opens on the result screen, where GameManager owns the interface.
/// </summary>
[DisallowMultipleComponent]
public class PauseMenu : MonoBehaviour
{
    public enum Page { Main, Options, Controls }

    public static bool IsOpen { get; private set; }

    static PauseMenu instance;
    static Page page = Page.Main;

    static readonly List<KeyValuePair<string, string>> controlRows = new List<KeyValuePair<string, string>>();
    static string parsedHint = "";
    static int parsedVersion = -1;

    float resumeTimeScale = 1f;
    string stageObjective = "Stage 01";
    string rebindingId = "";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        instance = null;
        IsOpen = false;
        page = Page.Main;
        parsedHint = "";
        parsedVersion = -1;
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
        page = Page.Main;
        rebindingId = "";
        parsedHint = "";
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

        bool escape = Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
        bool start = Gamepad.current != null && Gamepad.current.startButton.wasPressedThisFrame;

        if (!IsOpen)
        {
            if (escape || start) Toggle();
            return;
        }

        // START closes the menu again on a pad, like ESC on the keyboard.
        if (start && !ShinobiBindings.IsRebinding)
        {
            Resume();
            return;
        }

        // Escape cancels a rebind first, then climbs back out of a sub-page.
        if (escape)
        {
            if (ShinobiBindings.IsRebinding)
            {
                ShinobiBindings.Cancel();
                rebindingId = "";
            }
            else if (page != Page.Main)
            {
                page = Page.Main;
            }
            else
            {
                Resume();
            }
        }
    }

    void Toggle()
    {
        if (IsOpen) Resume();
        else Pause();
    }

    void Pause()
    {
        IsOpen = true;
        page = Page.Main;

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
        if (ShinobiBindings.IsRebinding)
        {
            ShinobiBindings.Cancel();
            rebindingId = "";
        }

        IsOpen = false;
        page = Page.Main;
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
        page = Page.Main;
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

    // ---- openings used by the buttons and by the capture/smoke test ----

    /// <summary>Open the pause screen on its main page.</summary>
    public static void OpenMain() => instance?.ShowPage(Page.Main);

    /// <summary>Open the pause screen on the options page.</summary>
    public static void OpenOptions() => instance?.ShowPage(Page.Options);

    /// <summary>Open the pause screen on the bindings page.</summary>
    public static void OpenControls() => instance?.ShowPage(Page.Controls);

    /// <summary>Close the pause screen and resume play.</summary>
    public static void Close() => instance?.Resume();

    void ShowPage(Page target)
    {
        if (!IsOpen) Pause();
        page = target;
    }

    // ------------------------------ drawing ------------------------------

    void OnGUI()
    {
        if (!IsOpen) return;

        float k = GameUI.Scale;
        float width = Screen.width;
        float height = Screen.height;

        GameUI.Scrim(0.74f);

        float panelWidth = 780f * k;
        float panelHeight = 500f * k;
        Rect panel = new Rect((width - panelWidth) * 0.5f, (height - panelHeight) * 0.5f, panelWidth, panelHeight);

        GameUI.ModalPanel(panel, GameUI.Vermilion, k);

        switch (page)
        {
            case Page.Options: DrawOptions(panel, k); break;
            case Page.Controls: DrawBindings(panel, k); break;
            default: DrawMain(panel, k); break;
        }
    }

    void DrawMain(Rect panel, float k)
    {
        float pad = 32f * k;
        float leftWidth = 268f * k;
        float leftX = panel.x + pad;

        GameUI.SectionLabel(new Rect(leftX, panel.y + pad, leftWidth, 16f * k),
                            "SHINOBI", GameUI.Vermilion,
                            GameUI.Style(10, FontStyle.Bold, TextAnchor.MiddleLeft), k);

        GameUI.Label(new Rect(leftX, panel.y + pad + 22f * k, leftWidth, 48f * k),
                     "PAUSED",
                     GameUI.Style(40, FontStyle.Bold, TextAnchor.MiddleLeft), GameUI.Paper);

        GameUI.Label(new Rect(leftX, panel.y + pad + 72f * k, leftWidth, 18f * k),
                     stageObjective,
                     GameUI.Style(12, FontStyle.Normal, TextAnchor.MiddleLeft), GameUI.Muted);

        float buttonY = panel.y + pad + 104f * k;
        float buttonHeight = 38f * k;
        float gap = 8f * k;

        if (GameUI.Button(new Rect(leftX, buttonY, leftWidth, buttonHeight), "RESUME",
                          GameUI.Style(12, FontStyle.Bold, TextAnchor.MiddleCenter), true, k))
            Resume();

        buttonY += buttonHeight + gap;
        if (GameUI.Button(new Rect(leftX, buttonY, leftWidth, buttonHeight), "OPTIONS",
                          GameUI.Style(12, FontStyle.Bold, TextAnchor.MiddleCenter), false, k))
            page = Page.Options;

        buttonY += buttonHeight + gap;
        if (GameUI.Button(new Rect(leftX, buttonY, leftWidth, buttonHeight), "CONTROLS",
                          GameUI.Style(12, FontStyle.Bold, TextAnchor.MiddleCenter), false, k))
            page = Page.Controls;

        buttonY += buttonHeight + gap;
        if (GameUI.Button(new Rect(leftX, buttonY, leftWidth, buttonHeight), "RESTART STAGE",
                          GameUI.Style(12, FontStyle.Bold, TextAnchor.MiddleCenter), false, k))
            Restart();

        buttonY += buttonHeight + gap;
        float halfWidth = (leftWidth - gap) * 0.5f;
        if (GameUI.Button(new Rect(leftX, buttonY, halfWidth, buttonHeight), "TITLE",
                          GameUI.Style(12, FontStyle.Bold, TextAnchor.MiddleCenter), false, k))
            ToTitle();

        if (GameUI.Button(new Rect(leftX + halfWidth + gap, buttonY, halfWidth, buttonHeight), "QUIT",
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

        float noteY = rowY + 12f * k;
        GameUI.Label(new Rect(x, noteY, width, 16f * k),
                     "Guards cannot see you in shadow.",
                     GameUI.Style(11, FontStyle.Normal, TextAnchor.MiddleLeft), GameUI.Muted);
        GameUI.Label(new Rect(x, noteY + 18f * k, width, 16f * k),
                     "Shadow Step needs a shadowed landing spot.",
                     GameUI.Style(11, FontStyle.Normal, TextAnchor.MiddleLeft), GameUI.Muted);
        GameUI.Label(new Rect(x, noteY + 36f * k, width, 16f * k),
                     "Rebind anything on the CONTROLS page.",
                     GameUI.Style(10, FontStyle.Normal, TextAnchor.MiddleLeft), GameUI.Muted);
    }

    void DrawOptions(Rect panel, float k)
    {
        float pad = 36f * k;
        float inner = panel.width - pad * 2f;

        GameUI.SectionLabel(new Rect(panel.x + pad, panel.y + pad, inner, 16f * k),
                            "OPTIONS", GameUI.Vermilion,
                            GameUI.Style(10, FontStyle.Bold, TextAnchor.MiddleLeft), k);

        GameUI.Label(new Rect(panel.x + pad, panel.y + pad + 20f * k, inner, 40f * k),
                     "SETTINGS",
                     GameUI.Style(30, FontStyle.Bold, TextAnchor.MiddleLeft), GameUI.Paper);

        float rowX = panel.x + pad;
        float rowWidth = inner;
        float rowY = panel.y + pad + 74f * k;
        float rowStep = 52f * k;

        Stepper(rowX, rowY, rowWidth, k, "LOOK SENSITIVITY",
                $"{GameOptions.Sensitivity:0.00}x",
                () => GameOptions.Sensitivity -= GameOptions.SensitivityStep,
                () => GameOptions.Sensitivity += GameOptions.SensitivityStep);
        rowY += rowStep;

        Toggle(rowX, rowY, rowWidth, k, "INVERT LOOK VERTICAL", GameOptions.InvertY,
               () => GameOptions.InvertY = !GameOptions.InvertY);
        rowY += rowStep;

        Stepper(rowX, rowY, rowWidth, k, "VOLUME",
                $"{Mathf.RoundToInt(GameOptions.Volume * 100f)}%",
                () => GameOptions.Volume -= GameOptions.VolumeStep,
                () => GameOptions.Volume += GameOptions.VolumeStep);
        rowY += rowStep;

        Toggle(rowX, rowY, rowWidth, k, "SHADOW STEP AIM ASSIST", GameOptions.AimAssist,
               () => GameOptions.AimAssist = !GameOptions.AimAssist);
        rowY += rowStep;

        Toggle(rowX, rowY, rowWidth, k, "FIRST-RUN HINTS", GameOptions.Hints,
               () => GameOptions.Hints = !GameOptions.Hints);

        float buttonY = panel.yMax - pad - 46f * k;
        float buttonWidth = 170f * k;
        float gap = 12f * k;
        float total = buttonWidth * 3f + gap * 2f;
        float x = panel.center.x - total * 0.5f;

        if (GameUI.Button(new Rect(x, buttonY, buttonWidth, 46f * k), "BACK",
                          GameUI.Style(12, FontStyle.Bold, TextAnchor.MiddleCenter), true, k))
            page = Page.Main;

        if (GameUI.Button(new Rect(x + buttonWidth + gap, buttonY, buttonWidth, 46f * k), "CONTROLS",
                          GameUI.Style(12, FontStyle.Bold, TextAnchor.MiddleCenter), false, k))
            page = Page.Controls;

        if (GameUI.Button(new Rect(x + (buttonWidth + gap) * 2f, buttonY, buttonWidth, 46f * k), "RESET",
                          GameUI.Style(12, FontStyle.Bold, TextAnchor.MiddleCenter), false, k))
            GameOptions.ResetToDefaults();
    }

    void DrawBindings(Rect panel, float k)
    {
        float pad = 36f * k;
        float inner = panel.width - pad * 2f;

        GameUI.SectionLabel(new Rect(panel.x + pad, panel.y + pad, inner, 16f * k),
                            "CONTROLS", GameUI.Vermilion,
                            GameUI.Style(10, FontStyle.Bold, TextAnchor.MiddleLeft), k);

        GameUI.Label(new Rect(panel.x + pad, panel.y + pad + 20f * k, inner, 40f * k),
                     "BINDINGS",
                     GameUI.Style(30, FontStyle.Bold, TextAnchor.MiddleLeft), GameUI.Paper);

        IReadOnlyList<ShinobiBindings.Entry> entries = ShinobiBindings.All;

        float rowY = panel.y + pad + 74f * k;
        float rowStep = 40f * k;

        for (int i = 0; i < entries.Count; i++)
        {
            BindingRow(panel.x + pad, rowY, inner, k, entries[i]);
            rowY += rowStep;
        }

        GameUI.Label(new Rect(panel.x + pad, rowY + 4f * k, inner, 16f * k),
                     "Pick a row, then press the key or button you want. ESC cancels.",
                     GameUI.Style(10, FontStyle.Normal, TextAnchor.MiddleLeft), GameUI.Muted);

        float buttonY = panel.yMax - pad - 46f * k;
        float buttonWidth = 190f * k;
        float gap = 12f * k;
        float total = buttonWidth * 2f + gap;
        float x = panel.center.x - total * 0.5f;

        if (GameUI.Button(new Rect(x, buttonY, buttonWidth, 46f * k), "BACK",
                          GameUI.Style(12, FontStyle.Bold, TextAnchor.MiddleCenter), true, k))
            page = Page.Options;

        if (GameUI.Button(new Rect(x + buttonWidth + gap, buttonY, buttonWidth, 46f * k), "RESET BINDINGS",
                          GameUI.Style(12, FontStyle.Bold, TextAnchor.MiddleCenter), false, k))
        {
            ShinobiBindings.ResetAll();
            parsedHint = "";   // Force the summary to re-read the keys
        }
    }

    void BindingRow(float x, float y, float width, float k, ShinobiBindings.Entry entry)
    {
        float height = 32f * k;
        bool listening = ShinobiBindings.IsRebinding && rebindingId == entry.Id;

        GameUI.Label(new Rect(x, y, width - 180f * k, height),
                     entry.Label,
                     GameUI.Style(12, FontStyle.Bold, TextAnchor.MiddleLeft), GameUI.Paper);

        string key = listening ? "PRESS A KEY" : ShinobiBindings.Key(entry);

        if (GameUI.Button(new Rect(x + width - 176f * k, y + 2f * k, 176f * k, height - 4f * k), key,
                          GameUI.Style(11, FontStyle.Bold, TextAnchor.MiddleCenter), listening, k))
        {
            rebindingId = entry.Id;
            ShinobiBindings.Rebind(entry, () =>
            {
                rebindingId = "";
                parsedHint = "";   // The control line and pause rows must show the new key
            });
        }
    }

    // A label, a value, and -/+ buttons. Used for sensitivity and volume.
    void Stepper(float x, float y, float width, float k, string label, string value,
                 System.Action minus, System.Action plus)
    {
        float height = 38f * k;

        GameUI.Label(new Rect(x, y, width * 0.55f, height), label,
                     GameUI.Style(11, FontStyle.Bold, TextAnchor.MiddleLeft), GameUI.Paper);

        float button = 34f * k;
        float valueWidth = 78f * k;
        float plusX = x + width - button;
        float minusX = plusX - button - 8f * k;
        float valueX = minusX - valueWidth - 8f * k;

        GameUI.Label(new Rect(valueX, y, valueWidth, height), value,
                     GameUI.Style(12, FontStyle.Bold, TextAnchor.MiddleRight), GameUI.Paper);

        if (GameUI.Button(new Rect(minusX, y + 4f * k, button, height - 8f * k), "-",
                          GameUI.Style(14, FontStyle.Bold, TextAnchor.MiddleCenter), false, k))
            minus();

        if (GameUI.Button(new Rect(plusX, y + 4f * k, button, height - 8f * k), "+",
                          GameUI.Style(14, FontStyle.Bold, TextAnchor.MiddleCenter), false, k))
            plus();

        GameUI.Fill(new Rect(x, y + height + 4f * k, width, 1f * k), GameUI.PanelLine);
    }

    // A label with an ON/OFF button on the right.
    void Toggle(float x, float y, float width, float k, string label, bool value, System.Action toggle)
    {
        float height = 38f * k;

        GameUI.Label(new Rect(x, y, width * 0.6f, height), label,
                     GameUI.Style(11, FontStyle.Bold, TextAnchor.MiddleLeft), GameUI.Paper);

        if (GameUI.Button(new Rect(x + width - 96f * k, y + 4f * k, 96f * k, height - 8f * k),
                          value ? "ON" : "OFF",
                          GameUI.Style(12, FontStyle.Bold, TextAnchor.MiddleCenter), value, k))
            toggle();

        GameUI.Fill(new Rect(x, y + height + 4f * k, width, 1f * k), GameUI.PanelLine);
    }

    // GameManager.ControlsHint is the single source: "Key Action | Key Action | ...".
    // Re-parsed when the bindings or the device change, so the rows are never stale.
    static void ParseControls()
    {
        string hint = GameManager.ControlsHint;
        if (hint == parsedHint && parsedVersion == ShinobiBindings.Version && controlRows.Count > 0) return;

        parsedHint = hint;
        parsedVersion = ShinobiBindings.Version;
        controlRows.Clear();

        string[] entries = hint.Split('|');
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
