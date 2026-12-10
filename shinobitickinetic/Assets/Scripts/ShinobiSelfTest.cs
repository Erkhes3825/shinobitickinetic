using System.Collections;
using System.Collections.Generic;
using System.IO;
using Unity.Cinemachine;
using UnityEngine;

/// <summary>
/// Automated smoke test and screenshot run for a built player.
///
/// Verification used to mean copying the project to a throwaway folder and reading
/// screenshots by hand. This runs the same checks every time: that the runtime systems
/// initialised, that the camera collision and audio exist, that bindings and options work,
/// that the cones, hints and result screens draw, and that the menu pages appear. It can
/// also save screenshots of each screen, then exits with a pass/fail code.
///
/// Run the player with:
///   -shinobicapture &lt;dir&gt;          save screenshots
///   -shinobi-selftest &lt;file.txt&gt;    write a pass/fail report
/// </summary>
[DisallowMultipleComponent]
public class ShinobiSelfTest : MonoBehaviour
{
    string reportPath = "";
    string captureDir = "";
    Vector3 safeSpot;
    Quaternion safeRotation = Quaternion.identity;
    readonly List<string> lines = new List<string>();
    int failures;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        string[] args = System.Environment.GetCommandLineArgs();
        string report = Argument(args, "-shinobi-selftest");
        string capture = Argument(args, "-shinobicapture");
        string language = Argument(args, "-shinobi-language");

        if (string.IsNullOrEmpty(report) && string.IsNullOrEmpty(capture)) return;

        // Lets the captures show the other interface language without touching the settings.
        if (language != null)
            GameOptions.Language = language.StartsWith("j") ? GameLanguage.Japanese : GameLanguage.English;

        var go = new GameObject("Self Test");
        DontDestroyOnLoad(go);

        var test = go.AddComponent<ShinobiSelfTest>();
        test.reportPath = report ?? "";
        test.captureDir = capture ?? "";
        test.StartCoroutine(test.Run());
    }

    static string Argument(string[] args, string flag)
    {
        for (int i = 0; i < args.Length - 1; i++)
            if (args[i] == flag) return args[i + 1];

        return null;
    }

    IEnumerator Run()
    {
        yield return new WaitForSecondsRealtime(1.5f);

        if (!string.IsNullOrEmpty(captureDir)) yield return Shot("01_title");

        TitleScreen.Begin();
        yield return new WaitForSecondsRealtime(1.2f);

        // Remember where the run started, so the capture pass can leave a guard's cone.
        ShinobiPlayerController startPlayer = FindFirstObjectByType<ShinobiPlayerController>();
        if (startPlayer != null)
        {
            safeSpot = startPlayer.transform.position;
            safeRotation = startPlayer.transform.rotation;
        }

        RunChecks();

        // The smoke puff is short lived, so it is checked right after it spawns.
        ShinobiVfx.Smoke(transform.position, 0.2f, 4);
        yield return null;
        Check("vfx", ShinobiVfx.LiveCount > 0, $"{ShinobiVfx.LiveCount} live particles");

        if (!string.IsNullOrEmpty(captureDir))
        {
            yield return new WaitForSecondsRealtime(1.6f);
            yield return Shot("02_hud_hint");

            yield return MoveToGuard();
            yield return Shot("03_guard_cone");

            ReturnToStart();
            yield return new WaitForSecondsRealtime(0.4f);

            PauseMenu.OpenMain();
            yield return Shot("04_pause");

            PauseMenu.OpenOptions();
            yield return Shot("05_options");

            PauseMenu.OpenControls();
            yield return Shot("06_controls");

            PauseMenu.Close();
            yield return new WaitForSecondsRealtime(0.3f);

            GameManager.Instance.Win();
            yield return Shot("07_won");

            GameManager.Instance.Restart();
            yield return new WaitForSecondsRealtime(2.0f);
            TitleScreen.Begin();
            yield return new WaitForSecondsRealtime(0.4f);

            GameManager.Instance.Lose();
            yield return Shot("08_lost");
        }

        WriteReport();
        yield return new WaitForSecondsRealtime(0.3f);

        Application.Quit(failures > 0 ? 1 : 0);
    }

    void RunChecks()
    {
        Check("title dismissed", !TitleScreen.IsOpen, "run started");

        CinemachineCamera camera = FindFirstObjectByType<CinemachineCamera>();
        Check("camera", camera != null, "Cinemachine camera in scene");

        CinemachineDeoccluder deoccluder = camera != null ? camera.GetComponent<CinemachineDeoccluder>() : null;
        Check("camera collision", deoccluder != null && deoccluder.AvoidObstacles.Enabled,
              "deoccluder attached at runtime");

        Check("audio system", ShinobiAudio.Ready, "synthesised audio component");
        Check("audio cues", ShinobiAudio.CueCount >= 10, $"{ShinobiAudio.CueCount} cues built");

        Check("bindings", BindingsOk(), $"{ShinobiBindings.All.Count} rebindable actions");
        Check("rebinding", RebindingOk(), "interactive rebind starts and cancels cleanly");
        Check("options", OptionsOk(), "sensitivity round trip");

        Check("tutorial hint", !string.IsNullOrEmpty(ShinobiTutorial.HintTitle),
              string.IsNullOrEmpty(ShinobiTutorial.HintTitle) ? "no hint shown" : ShinobiTutorial.HintTitle);

        Check("vision cones", ConesOk(), "every guard has a cone mesh");

        EnemyAI[] guards = FindObjectsByType<EnemyAI>(FindObjectsSortMode.None);
        Check("guards", guards.Length > 0, $"{guards.Length} guards");

        ShadowStepAbility step = FindFirstObjectByType<ShadowStepAbility>();
        Check("shadow step", step != null, "ability present");

        Check("manager", GameManager.Instance != null, "game manager alive");
        Check("stats", RunStats.LampsTotal > 0 && RunStats.Guards > 0,
              $"{RunStats.LampsBroken}/{RunStats.LampsTotal} lamps, {RunStats.Guards} guards");

        // Not a pass/fail check: whether speech recognition can start depends on the PC's
        // Windows speech packs and microphone, not on the game.
        Note("voice", ShinobiVoice.Status + (ShinobiVoice.Supported ? "" : " (optional)"));
    }

    static bool BindingsOk()
    {
        IReadOnlyList<ShinobiBindings.Entry> all = ShinobiBindings.All;
        if (all.Count < 6) return false;

        for (int i = 0; i < all.Count; i++)
        {
            if (string.IsNullOrEmpty(all[i].Label)) return false;

            string key = ShinobiBindings.Key(all[i]);
            if (string.IsNullOrEmpty(key) || key == "?") return false;
        }

        return true;
    }

    // Starts a rebind and cancels it: proves the rebinding path does not leave an action
    // disabled or an operation dangling (the interactive part still needs a human).
    static bool RebindingOk()
    {
        ShinobiBindings.Entry dash = ShinobiBindings.Find("dash");
        if (dash == null) return false;

        ShinobiBindings.Rebind(dash);
        bool started = ShinobiBindings.IsRebinding;
        ShinobiBindings.Cancel();

        return started && !ShinobiBindings.IsRebinding;
    }

    static bool OptionsOk()
    {
        float original = GameOptions.Sensitivity;
        GameOptions.Sensitivity = 1.25f;

        bool ok = Mathf.Abs(GameOptions.Sensitivity - 1.25f) < 0.001f
               && Mathf.Abs(GameOptions.Volume - Mathf.Clamp01(GameOptions.Volume)) < 0.001f;

        GameOptions.Sensitivity = original;
        return ok;
    }

    static bool ConesOk()
    {
        EnemyAI[] guards = FindObjectsByType<EnemyAI>(FindObjectsSortMode.None);
        if (guards.Length == 0) return false;

        for (int i = 0; i < guards.Length; i++)
        {
            GuardVisionCone cone = guards[i].GetComponent<GuardVisionCone>();
            if (cone == null) return false;

            MeshFilter filter = cone.GetComponentInChildren<MeshFilter>();
            if (filter == null || filter.sharedMesh == null || filter.sharedMesh.vertexCount < 3) return false;
        }

        return true;
    }

    // Puts the player behind a guard so the cone and the detection HUD are in frame.
    IEnumerator MoveToGuard()
    {
        ShinobiPlayerController player = FindFirstObjectByType<ShinobiPlayerController>();
        EnemyAI[] guards = FindObjectsByType<EnemyAI>(FindObjectsSortMode.None);
        if (player == null || guards.Length == 0) yield break;

        // Pick a guard whose 8 m forward spot is actually open, so the capture cannot end up
        // inside a building (the alley guard faces a wall).
        EnemyAI guard = null;
        Vector3 spot = Vector3.zero;

        for (int i = 0; i < guards.Length; i++)
        {
            Vector3 candidate = guards[i].transform.position + guards[i].transform.forward * 8f;
            bool blocked = Physics.CheckCapsule(candidate + Vector3.up * 0.5f, candidate + Vector3.up * 1.7f,
                                                0.4f, ShadowUtility.DefaultOccluders(), QueryTriggerInteraction.Ignore);
            if (blocked) continue;

            guard = guards[i];
            spot = candidate;
            break;
        }

        if (guard == null)
        {
            guard = guards[0];
            spot = guard.transform.position + guard.transform.forward * 6f;
        }
        CharacterController controller = player.GetComponent<CharacterController>();

        if (controller != null) controller.enabled = false;
        player.transform.position = spot + Vector3.up * 1.1f;
        player.transform.rotation = Quaternion.LookRotation(guard.transform.position - spot + Vector3.up * 1.1f);
        if (controller != null) controller.enabled = true;

        TiltCamera(48f);
        yield return new WaitForSecondsRealtime(0.45f);
    }

    // Points the orbit down so the ground, and the cone drawn on it, fill the frame.
    static void TiltCamera(float pitch)
    {
        var orbit = FindFirstObjectByType<CinemachineOrbitalFollow>();
        if (orbit == null) return;

        var vertical = orbit.VerticalAxis;
        vertical.Value = pitch;
        orbit.VerticalAxis = vertical;
    }

    // Puts the player back on the spawn and sends the patrols home, so the menu captures
    // are not interrupted by a chase.
    void ReturnToStart()
    {
        ShinobiPlayerController player = FindFirstObjectByType<ShinobiPlayerController>();
        if (player != null)
        {
            CharacterController controller = player.GetComponent<CharacterController>();
            if (controller != null) controller.enabled = false;
            player.transform.SetPositionAndRotation(safeSpot, safeRotation);
            if (controller != null) controller.enabled = true;
        }

        EnemyAI[] guards = FindObjectsByType<EnemyAI>(FindObjectsSortMode.None);
        for (int i = 0; i < guards.Length; i++) guards[i].ResetGuard();

        TiltCamera(18f);
    }

    IEnumerator Shot(string name)
    {
        if (string.IsNullOrEmpty(captureDir)) yield break;

        Directory.CreateDirectory(captureDir);
        ScreenCapture.CaptureScreenshot(Path.Combine(captureDir, name + ".png"));

        yield return new WaitForEndOfFrame();
        yield return new WaitForSecondsRealtime(0.2f);
    }

    void Check(string name, bool ok, string detail = "")
    {
        if (!ok) failures++;

        string line = $"{(ok ? "PASS" : "FAIL")}  {name}{(string.IsNullOrEmpty(detail) ? "" : "  -  " + detail)}";
        lines.Add(line);
        Debug.Log("[SelfTest] " + line);
    }

    // Reported but never counted as a failure: machine-dependent information.
    void Note(string name, string detail)
    {
        string line = $"INFO  {name}{(string.IsNullOrEmpty(detail) ? "" : "  -  " + detail)}";
        lines.Add(line);
        Debug.Log("[SelfTest] " + line);
    }

    void WriteReport()
    {
        string header = $"Shinobi smoke test {System.DateTime.Now:yyyy-MM-dd HH:mm:ss}\nfailures: {failures}\n";
        Debug.Log("[SelfTest]\n" + header + string.Join("\n", lines));

        if (string.IsNullOrEmpty(reportPath)) return;

        try
        {
            string full = Path.GetFullPath(reportPath);
            string folder = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
            File.WriteAllText(full, header + string.Join("\n", lines) + "\n");
        }
        catch (System.Exception e)
        {
            Debug.LogError("[SelfTest] Could not write the report: " + e.Message);
        }
    }
}
