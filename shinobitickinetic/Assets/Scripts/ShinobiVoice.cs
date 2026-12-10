using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Threading;
using UnityEngine;

/// <summary>The action a spoken phrase stands for.</summary>
public enum VoiceCommand { None, Step, Kunai, Dash, Substitute }

/// <summary>
/// Hands-free control: a few spoken phrases fire the same actions as the keys.
///
/// Recognition uses the Windows speech engine (System.Speech), which ships with the OS but is
/// not part of Unity's API surface, so it is loaded by name at runtime instead of being
/// referenced by the compiler. The recogniser only accepts phrases written in the language it
/// was installed for, so the phrase list follows its language and falls back to English.
///
/// When the engine cannot be loaded (a non-Windows build, a PC with no speech recogniser, or
/// the microphone switched off) the game keeps running normally and the options screen says
/// the feature is unavailable.
///
/// The recogniser runs on its own thread and only queues the phrases it hears; the abilities
/// are fired from Update on the main thread, never from the recognition loop.
///
/// Created automatically at play time and kept across scene loads, like GameManager.
/// </summary>
[DisallowMultipleComponent]
public class ShinobiVoice : MonoBehaviour
{
    /// <summary>One phrase the recogniser listens for and the action it stands for.</summary>
    readonly struct Phrase
    {
        public readonly string Language;   // Two-letter code of the language it is spoken in
        public readonly string Text;
        public readonly VoiceCommand Command;

        public Phrase(string language, string text, VoiceCommand command)
        {
            Language = language;
            Text = text;
            Command = command;
        }
    }

    /// <summary>Spoken phrases per language. A fixed grammar of short phrases is far more
    /// reliable than free speech, and it cannot trigger on unrelated talking.</summary>
    static readonly Phrase[] Phrases =
    {
        new Phrase("en", "shadow step", VoiceCommand.Step),
        new Phrase("en", "shadow", VoiceCommand.Step),
        new Phrase("en", "step", VoiceCommand.Step),
        new Phrase("en", "warp", VoiceCommand.Step),
        new Phrase("en", "kunai", VoiceCommand.Kunai),
        new Phrase("en", "throw", VoiceCommand.Kunai),
        new Phrase("en", "shuriken", VoiceCommand.Kunai),
        new Phrase("en", "dash", VoiceCommand.Dash),
        new Phrase("en", "rush", VoiceCommand.Dash),
        new Phrase("en", "substitute", VoiceCommand.Substitute),
        new Phrase("en", "substitution", VoiceCommand.Substitute),

        new Phrase("ja", "シャドウステップ", VoiceCommand.Step),
        new Phrase("ja", "影", VoiceCommand.Step),
        new Phrase("ja", "ステップ", VoiceCommand.Step),
        new Phrase("ja", "ワープ", VoiceCommand.Step),
        new Phrase("ja", "クナイ", VoiceCommand.Kunai),
        new Phrase("ja", "投げる", VoiceCommand.Kunai),
        new Phrase("ja", "手裏剣", VoiceCommand.Kunai),
        new Phrase("ja", "ダッシュ", VoiceCommand.Dash),
        new Phrase("ja", "急げ", VoiceCommand.Dash),
        new Phrase("ja", "身代わり", VoiceCommand.Substitute),
        new Phrase("ja", "身代わり術", VoiceCommand.Substitute),
    };

    const string FallbackLanguage = "en";
    const float MinConfidence = 0.55f;       // Below this the word was probably not said
    const float PhraseTimeout = 0.4f;        // How long one recognition call listens
    const float OptionsPoll = 0.5f;          // Seconds between checks of the options toggle

    static ShinobiVoice instance;
    static bool supported;

    /// <summary>"off", "listening (en-US)", or why the engine is unavailable.</summary>
    public static string Status { get; private set; } = "off";

    /// <summary>True once the speech engine answered and the phrase grammar was loaded.</summary>
    public static bool Supported => supported;

    /// <summary>The language the live recogniser listens for ("en", "ja", ...).</summary>
    public static string Language { get; private set; } = FallbackLanguage;

    /// <summary>The recogniser's full culture name ("ja-JP"), for the options screen.</summary>
    public static string RecognizerCultureName { get; private set; } = "";

    /// <summary>True while the worker thread is running, so the HUD does not promise a hint
    /// before the engine has actually answered.</summary>
    public static bool Listening => instance != null && instance.running;

    /// <summary>One phrase worth showing on screen, in the recogniser's language.</summary>
    public static string ExamplePhrase
    {
        get
        {
            string[] words = PhrasesFor(Language);
            return words.Length > 0 ? words[0] : "";
        }
    }

    /// <summary>A few example phrases for the controls page, in the recogniser's language.</summary>
    public static string ExamplePhrases
    {
        get
        {
            string[] words = PhrasesFor(Language);
            var shown = new List<string>(4);
            var seen = new HashSet<VoiceCommand>();

            for (int i = 0; i < words.Length && shown.Count < 4; i++)
            {
                VoiceCommand command = CommandFor(words[i], Language);
                if (command == VoiceCommand.None || !seen.Add(command)) continue;
                shown.Add("\"" + words[i] + "\"");
            }

            return string.Join(", ", shown.ToArray());
        }
    }

    /// <summary>The last phrase that fired an ability, for the HUD feedback line.</summary>
    public static string LastPhrase { get; private set; } = "";
    public static float LastPhraseTime { get; private set; }
    public static bool LastPhraseFired { get; private set; }

    readonly ConcurrentQueue<VoiceCommand> heard = new ConcurrentQueue<VoiceCommand>();

    Thread worker;
    volatile bool running;
    float nextOptionsCheck;

    ShinobiPlayerController player;
    ShadowStepAbility step;
    KunaiThrower kunai;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        instance = null;
        supported = false;
        Status = "off";
        Language = FallbackLanguage;
        RecognizerCultureName = "";
        LastPhrase = "";
        LastPhraseTime = 0f;
        LastPhraseFired = false;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (FindFirstObjectByType<ShinobiVoice>() != null) return;

        var go = new GameObject("Voice Control");
        DontDestroyOnLoad(go);
        go.AddComponent<ShinobiVoice>();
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
        Apply();
    }

    void OnDestroy()
    {
        running = false;
        if (instance == this) instance = null;
    }

    /// <summary>Start or stop listening, following the options screen.</summary>
    public static void Refresh()
    {
        if (instance != null) instance.Apply();
    }

    void Apply()
    {
        if (GameOptions.Voice) StartListening();
        else StopListening();
    }

    void Update()
    {
        // Picks up a change made on the options screen (or by its RESET button).
        if (Time.unscaledTime >= nextOptionsCheck)
        {
            nextOptionsCheck = Time.unscaledTime + OptionsPoll;
            Apply();
        }

        while (heard.TryDequeue(out VoiceCommand command))
            Fire(command);
    }

    // ------------------------------ listening ------------------------------

    void StartListening()
    {
        // The old thread may still be releasing the microphone, so a fresh engine would be
        // refused the device; wait for it to finish instead.
        if (worker != null && worker.IsAlive) return;

        running = true;
        worker = new Thread(Worker) { IsBackground = true, Name = "Shinobi Voice" };
        worker.Start();
    }

    void StopListening()
    {
        if (!running) return;

        running = false;    // The thread sees the flag, disposes the engine and ends.
        Status = "off";
    }

    void Worker()
    {
        object engine = null;

        try
        {
            Assembly speech = LoadSpeechAssembly();
            if (speech == null)
            {
                Status = "unavailable - no speech engine";
                Debug.LogWarning("[Voice] " + Status);
                return;
            }

            Type resultType = speech.GetType("System.Speech.Recognition.RecognitionResult");
            CultureInfo culture;
            engine = CreateEngine(speech, out culture);

            MethodInfo recognize = engine.GetType().GetMethod("Recognize", new[] { typeof(TimeSpan) });
            PropertyInfo text = resultType != null ? resultType.GetProperty("Text") : null;
            PropertyInfo confidence = resultType != null ? resultType.GetProperty("Confidence") : null;

            supported = true;
            Language = culture.TwoLetterISOLanguageName;
            RecognizerCultureName = culture.Name;
            Status = "listening (" + culture.Name + ")";
            Debug.Log($"[Voice] {Status} - {PhrasesFor(Language).Length} phrases");

            int waitMs = (int)(PhraseTimeout * 1000f);

            while (running)
            {
                object result;
                try
                {
                    result = recognize.Invoke(engine, new object[] { TimeSpan.FromMilliseconds(waitMs) });
                }
                catch (TargetInvocationException)
                {
                    continue;   // One bad utterance (or a device hiccup); keep listening.
                }

                if (result == null) continue;   // Nothing was said within the wait.

                float score = confidence != null ? Convert.ToSingle(confidence.GetValue(result)) : 1f;
                if (score < MinConfidence) continue;

                string said = text != null ? text.GetValue(result) as string : null;
                VoiceCommand command = CommandFor((said ?? "").Trim().ToLowerInvariant(), Language);
                if (command != VoiceCommand.None) heard.Enqueue(command);
            }
        }
        catch (ThreadAbortException)
        {
            // The player is quitting and the runtime is tearing the thread down.
        }
        catch (Exception e)
        {
            supported = false;
            Status = "unavailable - " + RootMessage(e);
            Debug.LogWarning("[Voice] " + Status);
        }
        finally
        {
            if (engine is IDisposable disposable)
            {
                try { disposable.Dispose(); } catch { }
            }
        }
    }

    // ------------------------------ engine ------------------------------

    /// <summary>The Windows copy of the speech engine, loaded from disk: Unity does not
    /// reference it and its API is not available through the normal compiler references.</summary>
    static Assembly LoadSpeechAssembly()
    {
        foreach (string path in SpeechAssemblyPaths())
        {
            if (!File.Exists(path)) continue;

            // Loaded from bytes: LoadFrom is not part of the .NET Standard profile Unity builds against.
            try
            {
                Assembly loaded = Assembly.Load(File.ReadAllBytes(path));
                Debug.Log("[Voice] Loaded " + path);
                return loaded;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Voice] Could not load {path}: {RootMessage(e)}");
            }
        }

        try { return Assembly.Load("System.Speech"); }
        catch { return null; }
    }

    // Windows 10/11 keep System.Speech in the GAC; older installs have it beside the .NET
    // runtime. Both layouts are tried, because which one a PC has depends on the OS build.
    static IEnumerable<string> SpeechAssemblyPaths()
    {
        string windows = WindowsFolder();

        yield return Path.Combine(windows, @"Microsoft.NET\Framework64\v4.0.30319\System.Speech.dll");
        yield return Path.Combine(windows, @"Microsoft.NET\Framework\v4.0.30319\System.Speech.dll");

        string[] families = { "GAC_MSIL", "GAC_64", "GAC_32" };
        string root = Path.Combine(windows, @"Microsoft.NET\assembly");

        for (int i = 0; i < families.Length; i++)
        {
            string family = Path.Combine(root, families[i], "System.Speech");
            if (!Directory.Exists(family)) continue;

            string[] versions;
            try { versions = Directory.GetDirectories(family); }
            catch { continue; }

            for (int v = 0; v < versions.Length; v++)
            {
                string dll = Path.Combine(versions[v], "System.Speech.dll");
                if (File.Exists(dll)) yield return dll;
            }
        }
    }

    static string WindowsFolder()
    {
        string windows = Environment.GetEnvironmentVariable("WINDIR");
        if (!string.IsNullOrEmpty(windows)) return windows;

        windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        return string.IsNullOrEmpty(windows) ? @"C:\Windows" : windows;
    }

    static object CreateEngine(Assembly speech, out CultureInfo culture)
    {
        Type engineType = speech.GetType("System.Speech.Recognition.SpeechRecognitionEngine");
        if (engineType == null) throw new InvalidOperationException("engine type missing");

        // English if the PC has it, otherwise whatever recogniser is installed.
        object recognizer = PreferredRecognizer(engineType);
        object engine = recognizer != null
            ? Activator.CreateInstance(engineType, new[] { recognizer })
            : Activator.CreateInstance(engineType);

        culture = RecognizerCulture(engine) ?? CultureInfo.CurrentUICulture;
        LoadPhrases(speech, engineType, engine, culture);
        engineType.GetMethod("SetInputToDefaultAudioDevice").Invoke(engine, null);
        return engine;
    }

    static object PreferredRecognizer(Type engineType)
    {
        try
        {
            MethodInfo installed = engineType.GetMethod("InstalledRecognizers", BindingFlags.Public | BindingFlags.Static);
            if (installed == null) return null;

            object first = null;
            foreach (object info in (IEnumerable)installed.Invoke(null, null))
            {
                if (first == null) first = info;

                PropertyInfo property = info.GetType().GetProperty("Culture");
                CultureInfo value = property != null ? property.GetValue(info) as CultureInfo : null;
                if (value != null && value.TwoLetterISOLanguageName == "en") return info;
            }

            return first;
        }
        catch
        {
            return null;   // Fall back to the engine's own default recogniser
        }
    }

    static CultureInfo RecognizerCulture(object engine)
    {
        try
        {
            object info = engine.GetType().GetProperty("RecognizerInfo")?.GetValue(engine);
            return info?.GetType().GetProperty("Culture")?.GetValue(info) as CultureInfo;
        }
        catch
        {
            return null;
        }
    }

    static void LoadPhrases(Assembly speech, Type engineType, object engine, CultureInfo culture)
    {
        Type choicesType = speech.GetType("System.Speech.Recognition.Choices");
        Type builderType = speech.GetType("System.Speech.Recognition.GrammarBuilder");
        Type grammarType = speech.GetType("System.Speech.Recognition.Grammar");
        if (choicesType == null || builderType == null || grammarType == null)
            throw new InvalidOperationException("grammar types missing");

        string language = culture.TwoLetterISOLanguageName;
        string[] phrases = PhrasesFor(language);
        if (phrases.Length == 0) phrases = PhrasesFor(FallbackLanguage);

        object choices = Activator.CreateInstance(choicesType, new object[] { phrases });
        object builder = Activator.CreateInstance(builderType, new object[] { choices });

        // A grammar in one language is refused by a recogniser installed for another, so the
        // phrases and the grammar both follow the recogniser's language.
        builderType.GetProperty("Culture")?.SetValue(builder, culture);

        object grammar = Activator.CreateInstance(grammarType, new object[] { builder });
        engineType.GetMethod("LoadGrammar").Invoke(engine, new[] { grammar });
    }

    static string RootMessage(Exception e)
    {
        while (e is TargetInvocationException && e.InnerException != null) e = e.InnerException;
        return e.Message;
    }

    // ------------------------------ dispatch ------------------------------

    /// <summary>The phrases the recogniser is listening for in the given language.</summary>
    static string[] PhrasesFor(string language)
    {
        var words = new List<string>(16);
        for (int i = 0; i < Phrases.Length; i++)
            if (Phrases[i].Language == language) words.Add(Phrases[i].Text);

        return words.ToArray();
    }

    /// <summary>Maps a recognised phrase to the action it stands for.</summary>
    public static VoiceCommand CommandFor(string phrase) => CommandFor(phrase, Language);

    /// <summary>Maps a recognised phrase to the action it stands for, in one language.</summary>
    public static VoiceCommand CommandFor(string phrase, string language)
    {
        for (int i = 0; i < Phrases.Length; i++)
            if (Phrases[i].Language == language && Phrases[i].Text == phrase) return Phrases[i].Command;

        for (int i = 0; i < Phrases.Length; i++)
            if (Phrases[i].Text == phrase) return Phrases[i].Command;

        return VoiceCommand.None;
    }

    static string Label(VoiceCommand command)
    {
        switch (command)
        {
            case VoiceCommand.Step: return ShinobiText.T(ShinobiText.K.AbilityShadowStep);
            case VoiceCommand.Kunai: return ShinobiText.T(ShinobiText.K.AbilityKunai);
            case VoiceCommand.Dash: return ShinobiText.T(ShinobiText.K.AbilityDash);
            case VoiceCommand.Substitute: return ShinobiText.T(ShinobiText.K.AbilitySubstitute);
            default: return "";
        }
    }

    void Fire(VoiceCommand command)
    {
        bool fired = false;

        // A spoken phrase never interrupts the menus; the HUD still shows that it was heard.
        if (GameManager.Playing && !PauseMenu.IsOpen && !TitleScreen.IsOpen)
        {
            if (player == null) player = FindFirstObjectByType<ShinobiPlayerController>();

            if (player != null)
            {
                if (step == null) step = player.GetComponent<ShadowStepAbility>();
                if (kunai == null) kunai = player.GetComponent<KunaiThrower>();

                switch (command)
                {
                    case VoiceCommand.Step: fired = step != null && step.TryStep(); break;
                    case VoiceCommand.Kunai: fired = kunai != null && kunai.TryThrow(); break;
                    case VoiceCommand.Dash: fired = player.TryDash(); break;
                    case VoiceCommand.Substitute: fired = player.TrySubstitute(); break;
                }
            }
        }

        LastPhrase = Label(command);
        LastPhraseFired = fired;
        LastPhraseTime = Time.unscaledTime;
    }
}
