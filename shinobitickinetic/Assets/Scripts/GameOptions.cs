using UnityEngine;

/// <summary>
/// The player's settings, stored in PlayerPrefs and shared by the look controls, the
/// shadow step and the audio.
///
/// The look sensitivity used to be a serialized field on a component that is created at
/// runtime, so nobody could tune it without editing code. Here every value has a default,
/// survives a restart and is applied the moment it changes.
/// </summary>
public static class GameOptions
{
    const string Prefix = "shinobi.opt.";

    public const float MinSensitivity = 0.2f;
    public const float MaxSensitivity = 3.0f;
    public const float SensitivityStep = 0.05f;
    public const float VolumeStep = 0.05f;

    const float DefaultSensitivity = 1f;
    const float DefaultVolume = 0.8f;
    const bool DefaultVoice = true;

    static bool loaded;

    // ---- values ----

    /// <summary>Multiplier on the look sensitivity (1 = the tuned default).</summary>
    public static float Sensitivity
    {
        get { EnsureLoaded(); return sensitivity; }
        set
        {
            EnsureLoaded();
            sensitivity = Mathf.Clamp(value, MinSensitivity, MaxSensitivity);
            PlayerPrefs.SetFloat(Prefix + "sensitivity", sensitivity);
            PlayerPrefs.Save();
        }
    }

    public static bool InvertY
    {
        get { EnsureLoaded(); return invertY; }
        set { EnsureLoaded(); invertY = value; PlayerPrefs.SetInt(Prefix + "invertY", value ? 1 : 0); PlayerPrefs.Save(); }
    }

    /// <summary>Master volume, applied to the whole game through AudioListener.</summary>
    public static float Volume
    {
        get { EnsureLoaded(); return volume; }
        set
        {
            EnsureLoaded();
            volume = Mathf.Clamp01(value);
            PlayerPrefs.SetFloat(Prefix + "volume", volume);
            Apply();
            PlayerPrefs.Save();
        }
    }

    /// <summary>Whether Shadow Step may snap to a shadow near the reticle.</summary>
    public static bool AimAssist
    {
        get { EnsureLoaded(); return aimAssist; }
        set { EnsureLoaded(); aimAssist = value; PlayerPrefs.SetInt(Prefix + "aimAssist", value ? 1 : 0); PlayerPrefs.Save(); }
    }

    /// <summary>The interface language (see ShinobiText).</summary>
    public static GameLanguage Language
    {
        get { EnsureLoaded(); return language; }
        set
        {
            EnsureLoaded();
            if (language == value) return;

            language = value;
            PlayerPrefs.SetInt(Prefix + "language", (int)language);
            PlayerPrefs.Save();
        }
    }

    /// <summary>Whether spoken phrases fire abilities (see ShinobiVoice).</summary>
    public static bool Voice
    {
        get { EnsureLoaded(); return voice; }
        set { EnsureLoaded(); voice = value; PlayerPrefs.SetInt(Prefix + "voice", value ? 1 : 0); PlayerPrefs.Save(); }
    }

    /// <summary>Whether the first-run hints are shown at all.</summary>
    public static bool Hints
    {
        get { EnsureLoaded(); return hints; }
        set { EnsureLoaded(); hints = value; PlayerPrefs.SetInt(Prefix + "hints", value ? 1 : 0); PlayerPrefs.Save(); }
    }

    /// <summary>Whether the one-time voice hint has already been shown on the HUD.</summary>
    public static bool VoiceHintShown
    {
        get { EnsureLoaded(); return voiceHintShown; }
        set
        {
            EnsureLoaded();
            if (voiceHintShown == value) return;

            voiceHintShown = value;
            PlayerPrefs.SetInt(Prefix + "voiceHint", value ? 1 : 0);
            PlayerPrefs.Save();
        }
    }

    // ---- storage ----

    static float sensitivity = DefaultSensitivity;
    static float volume = DefaultVolume;
    static bool invertY;
    static bool aimAssist = true;
    static bool voice = DefaultVoice;
    static GameLanguage language = GameLanguage.English;
    static bool hints = true;
    static bool voiceHintShown;

    static void EnsureLoaded()
    {
        if (loaded) return;
        loaded = true;

        sensitivity = Mathf.Clamp(PlayerPrefs.GetFloat(Prefix + "sensitivity", DefaultSensitivity),
                                  MinSensitivity, MaxSensitivity);
        volume = Mathf.Clamp01(PlayerPrefs.GetFloat(Prefix + "volume", DefaultVolume));
        invertY = PlayerPrefs.GetInt(Prefix + "invertY", 0) != 0;
        aimAssist = PlayerPrefs.GetInt(Prefix + "aimAssist", 1) != 0;
        voice = PlayerPrefs.GetInt(Prefix + "voice", DefaultVoice ? 1 : 0) != 0;
        language = (GameLanguage)Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "language", 0), 0, 1);
        hints = PlayerPrefs.GetInt(Prefix + "hints", 1) != 0;
        voiceHintShown = PlayerPrefs.GetInt(Prefix + "voiceHint", 0) != 0;

        Apply();
    }

    /// <summary>Push the values that live outside PlayerPrefs (the master volume).</summary>
    public static void Apply()
    {
        EnsureLoaded();
        AudioListener.volume = Mathf.Clamp01(volume);
    }

    /// <summary>Back to the shipped defaults (the options screen has a RESET ROW).</summary>
    public static void ResetToDefaults()
    {
        EnsureLoaded();
        sensitivity = DefaultSensitivity;
        volume = DefaultVolume;
        invertY = false;
        aimAssist = true;
        voice = DefaultVoice;
        language = GameLanguage.English;
        hints = true;
        voiceHintShown = false;

        PlayerPrefs.SetFloat(Prefix + "sensitivity", sensitivity);
        PlayerPrefs.SetFloat(Prefix + "volume", volume);
        PlayerPrefs.SetInt(Prefix + "invertY", 0);
        PlayerPrefs.SetInt(Prefix + "aimAssist", 1);
        PlayerPrefs.SetInt(Prefix + "voice", DefaultVoice ? 1 : 0);
        PlayerPrefs.SetInt(Prefix + "language", 0);
        PlayerPrefs.SetInt(Prefix + "hints", 1);
        PlayerPrefs.SetInt(Prefix + "voiceHint", 0);

        Apply();
        PlayerPrefs.Save();
    }
}
