using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// The game's sound, synthesised at startup.
///
/// The project shipped no audio at all: no clips, no AudioSource. Rather than wait for
/// sound assets, every cue is built here from a few oscillators and envelopes, which keeps
/// the no-imported-assets rule and gives the verbs (warp, dash, substitution, kunai, lamps)
/// and the guards' state changes an audible identity.
///
/// World events play from a small pool of 3D sources; menu cues play dry.
/// </summary>
[DisallowMultipleComponent]
public class ShinobiAudio : MonoBehaviour
{
    const int SampleRate = 44100;
    const int VoiceCount = 8;

    static ShinobiAudio instance;

    readonly AudioSource[] voices = new AudioSource[VoiceCount];
    AudioSource ui;
    int nextVoice;

    AudioClip step, warp, dash, poof, throwClip, impact, glass, alert, spotted, win, lose;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => instance = null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (FindFirstObjectByType<ShinobiAudio>() != null) return;

        var go = new GameObject("Game Audio");
        DontDestroyOnLoad(go);
        go.AddComponent<ShinobiAudio>();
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

        for (int i = 0; i < voices.Length; i++)
        {
            AudioSource source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 2f;
            source.maxDistance = 26f;
            source.dopplerLevel = 0f;
            voices[i] = source;
        }

        ui = gameObject.AddComponent<AudioSource>();
        ui.playOnAwake = false;
        ui.spatialBlend = 0f;
        ui.dopplerLevel = 0f;

        Build();
        GameOptions.Apply();   // Start at the saved master volume

        SceneManager.sceneLoaded += OnSceneLoaded;
        AttachFootsteps();
    }

    void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        if (instance == this) instance = null;
    }

    void OnSceneLoaded(Scene scene, LoadSceneMode mode) => AttachFootsteps();

    /// <summary>True once the audio system exists (used by the smoke test).</summary>
    public static bool Ready => instance != null;

    /// <summary>How many cues were synthesised at startup (used by the smoke test).</summary>
    public static int CueCount
    {
        get
        {
            ShinobiAudio audio = instance;
            if (audio == null) return 0;

            AudioClip[] clips =
            {
                audio.step, audio.warp, audio.dash, audio.poof, audio.throwClip,
                audio.impact, audio.glass, audio.alert, audio.spotted, audio.win, audio.lose
            };

            int count = 0;
            for (int i = 0; i < clips.Length; i++)
                if (clips[i] != null) count++;

            return count;
        }
    }

    // The player's footsteps are an audio concern, so they are added here for every scene.
    static void AttachFootsteps()
    {
        ShinobiPlayerController player = FindFirstObjectByType<ShinobiPlayerController>();
        if (player == null) return;
        if (player.GetComponent<PlayerFootsteps>() == null)
            player.gameObject.AddComponent<PlayerFootsteps>();
    }

    // ------------------------------ events ------------------------------

    /// <summary>A soft step from the ninja's feet.</summary>
    public static void Step(Vector3 position)
    {
        ShinobiAudio audio = instance;
        if (audio == null) return;
        audio.PlayWorld(audio.step, position, Random.Range(0.92f, 1.09f), 0.35f);
    }

    /// <summary>The warp out and back in of Shadow Step.</summary>
    public static void Warp(Vector3 position)
    {
        ShinobiAudio audio = instance;
        if (audio == null) return;
        audio.PlayWorld(audio.warp, position, Random.Range(0.98f, 1.04f), 0.75f);
    }

    public static void Dash(Vector3 position)
    {
        ShinobiAudio audio = instance;
        if (audio == null) return;
        audio.PlayWorld(audio.dash, position, Random.Range(0.95f, 1.05f), 0.6f);
    }

    public static void Substitute(Vector3 position)
    {
        ShinobiAudio audio = instance;
        if (audio == null) return;
        audio.PlayWorld(audio.poof, position, Random.Range(0.95f, 1.05f), 0.8f);
    }

    public static void Throw(Vector3 position)
    {
        ShinobiAudio audio = instance;
        if (audio == null) return;
        audio.PlayWorld(audio.throwClip, position, Random.Range(0.96f, 1.06f), 0.45f);
    }

    public static void Impact(Vector3 position)
    {
        ShinobiAudio audio = instance;
        if (audio == null) return;
        audio.PlayWorld(audio.impact, position, Random.Range(0.9f, 1.1f), 0.55f);
    }

    public static void Glass(Vector3 position)
    {
        ShinobiAudio audio = instance;
        if (audio == null) return;
        audio.PlayWorld(audio.glass, position, Random.Range(0.96f, 1.05f), 0.8f);
    }

    public static void Alert(Vector3 position)
    {
        ShinobiAudio audio = instance;
        if (audio == null) return;
        audio.PlayWorld(audio.alert, position, 1f, 0.5f);
    }

    public static void Spotted(Vector3 position)
    {
        ShinobiAudio audio = instance;
        if (audio == null) return;
        audio.PlayWorld(audio.spotted, position, 1f, 0.9f);
    }

    public static void Win()
    {
        ShinobiAudio audio = instance;
        if (audio == null) return;
        audio.PlayUi(audio.win, 0.9f);
    }

    public static void Lose()
    {
        ShinobiAudio audio = instance;
        if (audio == null) return;
        audio.PlayUi(audio.lose, 0.9f);
    }

    // ------------------------------ playback ------------------------------

    void PlayWorld(AudioClip clip, Vector3 position, float pitch, float gain)
    {
        if (clip == null) return;

        AudioSource source = voices[nextVoice];
        nextVoice = (nextVoice + 1) % voices.Length;

        source.transform.position = position;
        source.clip = clip;
        source.pitch = pitch;
        source.volume = gain;
        source.Play();
    }

    void PlayUi(AudioClip clip, float gain)
    {
        if (clip == null) return;

        ui.clip = clip;
        ui.volume = gain;
        ui.pitch = 1f;
        ui.Play();
    }

    // ------------------------------ synthesis ------------------------------

    void Build()
    {
        step = Make("Step", 0.14f, t =>
            Thump(t, 95f, 0.05f) * 0.55f + Noise(t) * 0.10f * Env(t, 0.001f, 0.02f));

        warp = Make("Warp", 0.36f, t =>
            Sweep(t, 220f, 1300f, 0.36f) * 0.30f * Env(t, 0.02f, 0.13f)
            + Noise(t) * 0.14f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / 0.36f)));

        dash = Make("Dash", 0.22f, t =>
            Noise(t) * 0.28f * Env(t, 0.008f, 0.055f)
            + Sweep(t, 900f, 320f, 0.22f) * 0.10f * Env(t, 0.01f, 0.06f));

        poof = Make("Substitute", 0.45f, t =>
            Noise(t) * 0.26f * Env(t, 0.002f, 0.10f) + Thump(t, 115f, 0.12f) * 0.45f);

        throwClip = Make("Throw", 0.16f, t =>
            Noise(t) * 0.20f * Env(t, 0.002f, 0.045f) + Sine(t, 1100f) * 0.07f * Env(t, 0.002f, 0.05f));

        impact = Make("Impact", 0.18f, t =>
            Thump(t, 210f, 0.05f) * 0.45f + Noise(t) * 0.22f * Env(t, 0.001f, 0.02f));

        glass = Make("Glass", 0.5f, t =>
            (Sine(t, 2350f) + Sine(t, 2980f) + Sine(t, 3610f) + Sine(t, 4350f)) * 0.055f * Env(t, 0.001f, 0.09f)
            + Noise(t) * 0.16f * Env(t, 0.001f, 0.035f));

        alert = Make("Alert", 0.3f, t =>
        {
            float local = t < 0.13f ? t : t - 0.13f;
            float hz = t < 0.13f ? 720f : 980f;
            return Sine(local, hz) * 0.22f * Env(local, 0.004f, 0.05f);
        });

        spotted = Make("Spotted", 0.7f, t =>
            Sine(t, 110f) * 0.36f * Env(t, 0.01f, 0.26f)
            + Sine(t, 165f) * 0.22f * Env(t, 0.01f, 0.22f)
            + Noise(t) * 0.10f * Env(t, 0.002f, 0.06f));

        win = Make("Win", 1.05f, t =>
        {
            float a = t < 0.16f ? 0f : t - 0.16f;
            float b = Sine(a, 523f) * (t < 0.16f ? 1f : 0f);
            if (t >= 0.16f) b = Sine(a, 659f) * Env(a, 0.01f, 0.13f);
            if (t >= 0.34f) { float c = t - 0.34f; b = Sine(c, 784f) * Env(c, 0.01f, 0.28f); }
            return b * 0.24f;
        });

        lose = Make("Lose", 0.85f, t =>
            Sweep(t, 240f, 85f, 0.85f) * 0.38f * Env(t, 0.01f, 0.32f));
    }

    static AudioClip Make(string name, float seconds, System.Func<float, float> sample)
    {
        int count = Mathf.Max(1, Mathf.RoundToInt(seconds * SampleRate));
        var data = new float[count];

        for (int i = 0; i < count; i++)
            data[i] = Mathf.Clamp(sample((float)i / SampleRate), -1f, 1f);

        AudioClip clip = AudioClip.Create(name, count, 1, SampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }

    static float Sine(float t, float hz) => Mathf.Sin(t * hz * 2f * Mathf.PI);

    /// <summary>A tone gliding from one pitch to another (phase integrated, no clicks).</summary>
    static float Sweep(float t, float from, float to, float length)
    {
        float span = Mathf.Max(0.0001f, length);
        float k = Mathf.Clamp01(t / span);
        float phase = from * t + (to - from) * t * k * 0.5f;
        return Mathf.Sin(phase * 2f * Mathf.PI);
    }

    /// <summary>A low body hit: a sine that dies away quickly.</summary>
    static float Thump(float t, float hz, float decay) => Sine(t, hz) * Env(t, 0.004f, decay);

    static float Env(float t, float attack, float decay)
    {
        if (t < attack) return attack <= 0f ? 1f : t / attack;
        return Mathf.Exp(-(t - attack) / Mathf.Max(0.0001f, decay));
    }

    /// <summary>Deterministic noise, so a cue sounds the same every run.</summary>
    static float Noise(float t)
    {
        float x = Mathf.Sin(t * 12345.678f) * 43758.5453f;
        return (x - Mathf.Floor(x)) * 2f - 1f;
    }
}
