using System.Collections.Generic;
using UnityEngine;

/// <summary>The interface language.</summary>
public enum GameLanguage { English = 0, Japanese = 1 }

/// <summary>
/// Every word the game puts on screen, in each language it speaks.
///
/// The interface used to carry its English inline, which made a second language impossible
/// without touching every screen. Here each string has one key and both translations, and the
/// screens ask for the key; a missing key falls back to English rather than to a blank line.
///
/// Japanese needs a different font as well: Unity's built-in GUI font has no kana or kanji,
/// so the game takes a CJK font from the operating system when that language is chosen.
/// </summary>
public static class ShinobiText
{
    /// <summary>The keys. Constants, so a typo is a compile error instead of a blank label.</summary>
    public static class K
    {
        // menus
        public const string Paused = "paused";
        public const string Resume = "resume";
        public const string Options = "options";
        public const string Controls = "controls";
        public const string Settings = "settings";
        public const string RestartStage = "restart";
        public const string TitleButton = "title";
        public const string Quit = "quit";
        public const string Back = "back";
        public const string Reset = "reset";
        public const string On = "on";
        public const string Off = "off";

        // options
        public const string LookSensitivity = "sensitivity";
        public const string InvertVertical = "invert";
        public const string Volume = "volume";
        public const string AimAssist = "aimAssist";
        public const string VoiceCommands = "voice";
        public const string VoiceUnavailable = "voiceUnavailable";
        public const string VoiceListening = "voiceListening";
        public const string Hints = "hints";
        public const string Language = "language";
        public const string LanguageEnglish = "languageEnglish";
        public const string LanguageJapanese = "languageJapanese";

        // bindings
        public const string Bindings = "bindings";
        public const string PressAKey = "pressAKey";
        public const string BindingHelp = "bindingHelp";
        public const string ResetBindings = "resetBindings";
        public const string Move = "move";
        public const string Jump = "jump";
        public const string LockOn = "lockon";
        public const string Dash = "dash";
        public const string Substitute = "substitute";

        // title
        public const string Start = "start";
        public const string EnterStart = "enterStart";

        // HUD
        public const string Objective = "objective";
        public const string MetresToGoal = "metresToGoal";
        public const string Detection = "detection";
        public const string Hidden = "hidden";
        public const string Suspicious = "suspicious";
        public const string Searching = "searching";
        public const string Alert = "alert";
        public const string Spotted = "spotted";
        public const string BannerSpotted = "bannerSpotted";
        public const string BannerAlert = "bannerAlert";
        public const string BannerSearching = "bannerSearching";
        public const string BannerSuspicious = "bannerSuspicious";
        public const string InShadow = "inShadow";
        public const string Exposed = "exposed";
        public const string Abilities = "abilities";
        public const string AbilityKunai = "abilityKunai";
        public const string AbilityShadowStep = "abilityStep";
        public const string AbilityDash = "abilityDash";
        public const string AbilitySubstitute = "abilitySubstitute";
        public const string Ready = "ready";
        public const string NoTarget = "noTarget";
        public const string NeedLockOn = "needLockOn";
        public const string VoiceLine = "voiceLine";
        public const string VoiceHint = "voiceHint";

        // notes
        public const string NoteShadows = "noteShadows";
        public const string NoteStepNeedsShadow = "noteStepNeedsShadow";
        public const string NoteVoice = "noteVoice";

        // objective
        public const string ObjectiveReachShrine = "objectiveShrine";

        // result
        public const string MissionComplete = "missionComplete";
        public const string MissionFailed = "missionFailed";
        public const string Cleared = "cleared";
        public const string Caught = "caught";
        public const string ShrineBehind = "shrineBehind";
        public const string PatrolCaught = "patrolCaught";
        public const string Time = "time";
        public const string SpottedCount = "spottedCount";
        public const string LampsOut = "lampsOut";
        public const string Guards = "guards";
        public const string Rank = "rank";
        public const string RankHintWin = "rankHintWin";
        public const string RankHintLose = "rankHintLose";
        public const string RankUnseen = "rankUnseen";
        public const string RankQuiet = "rankQuiet";
        public const string RankLoud = "rankLoud";
        public const string RankReckless = "rankReckless";
        public const string Retry = "retry";
        public const string Continue = "continue";
        public const string TitleScreenButton = "titleScreen";
        public const string KeyRetry = "keyRetry";
        public const string KeyRetryContinue = "keyRetryContinue";

        // hints
        public const string Hint = "hint";
        public const string HintMoveTitle = "hintMoveTitle";
        public const string HintMoveKeys = "hintMoveKeys";
        public const string HintMovePad = "hintMovePad";
        public const string HintLookTitle = "hintLookTitle";
        public const string HintLookMouse = "hintLookMouse";
        public const string HintLookPad = "hintLookPad";
        public const string HintLightTitle = "hintLightTitle";
        public const string HintLightBody = "hintLightBody";
        public const string HintWarpTitle = "hintWarpTitle";
        public const string HintWarpBody = "hintWarpBody";
        public const string HintDashTitle = "hintDashTitle";
        public const string HintDashBody = "hintDashBody";
    }

    static readonly Dictionary<string, string> English = new Dictionary<string, string>();
    static readonly Dictionary<string, string> Japanese = new Dictionary<string, string>();

    /// <summary>The language the interface is drawn in, from the options screen.</summary>
    public static GameLanguage Current => GameOptions.Language;

    static ShinobiText()
    {
        // ---- menus ----
        Add(K.Paused, "PAUSED", "一時停止");
        Add(K.Resume, "RESUME", "再開");
        Add(K.Options, "OPTIONS", "設定");
        Add(K.Controls, "CONTROLS", "操作");
        Add(K.Settings, "SETTINGS", "設定");
        Add(K.RestartStage, "RESTART STAGE", "ステージをやり直す");
        Add(K.TitleButton, "TITLE", "タイトル");
        Add(K.Quit, "QUIT", "終了");
        Add(K.Back, "BACK", "戻る");
        Add(K.Reset, "RESET", "リセット");
        Add(K.On, "ON", "オン");
        Add(K.Off, "OFF", "オフ");

        // ---- options ----
        Add(K.LookSensitivity, "LOOK SENSITIVITY", "視点の感度");
        Add(K.InvertVertical, "INVERT LOOK VERTICAL", "上下の反転");
        Add(K.Volume, "VOLUME", "音量");
        Add(K.AimAssist, "SHADOW STEP AIM ASSIST", "影走りの照準補助");
        Add(K.VoiceCommands, "VOICE COMMANDS", "音声コマンド");
        Add(K.VoiceUnavailable, "VOICE COMMANDS  -  UNAVAILABLE", "音声コマンド  -  利用不可");
        Add(K.VoiceListening, "Listening in {0}  ({1})", "認識言語: {0}  ({1})");
        Add(K.Hints, "FIRST-RUN HINTS", "初回のヒント");
        Add(K.Language, "LANGUAGE", "言語");
        Add(K.LanguageEnglish, "ENGLISH", "英語");
        Add(K.LanguageJapanese, "日本語", "日本語");

        // ---- bindings ----
        Add(K.Bindings, "BINDINGS", "キー設定");
        Add(K.PressAKey, "PRESS A KEY", "キーを押す");
        Add(K.BindingHelp, "Pick a row, then press the key or button you want. ESC cancels.",
                        "行を選んで、割り当てたいキーやボタンを押してください。ESCで中止します。");
        Add(K.ResetBindings, "RESET BINDINGS", "初期設定に戻す");
        Add(K.Move, "Move", "移動");
        Add(K.Jump, "Jump", "ジャンプ");
        Add(K.LockOn, "Lock-on", "ロックオン");
        Add(K.Dash, "Dash", "ダッシュ");
        Add(K.Substitute, "Substitute", "身代わり");

        // ---- title ----
        Add(K.Start, "START", "スタート");
        Add(K.EnterStart, "ENTER  START", "ENTER  スタート");

        // ---- HUD ----
        Add(K.Objective, "OBJECTIVE", "目的");
        Add(K.MetresToGoal, "{0} m to the goal", "ゴールまで {0} m");
        Add(K.Detection, "DETECTION", "警戒");
        Add(K.Hidden, "HIDDEN", "発見なし");
        Add(K.Suspicious, "SUSPICIOUS", "不審");
        Add(K.Searching, "SEARCHING", "捜索中");
        Add(K.Alert, "ALERT", "警戒中");
        Add(K.Spotted, "SPOTTED", "発見");
        Add(K.BannerSpotted, "SPOTTED  -  BREAK LINE OF SIGHT", "発見  -  視線を切れ");
        Add(K.BannerAlert, "A GUARD IS ABOUT TO SPOT YOU", "衛兵に見つかりそうだ");
        Add(K.BannerSearching, "A GUARD IS SEARCHING", "衛兵が捜索している");
        Add(K.BannerSuspicious, "A GUARD IS GETTING SUSPICIOUS", "衛兵が不審がっている");
        Add(K.InShadow, "IN SHADOW", "影の中");
        Add(K.Exposed, "EXPOSED", "明るみ");
        Add(K.Abilities, "ABILITIES", "能力");
        Add(K.AbilityKunai, "KUNAI", "クナイ");
        Add(K.AbilityShadowStep, "SHADOW STEP", "影走り");
        Add(K.AbilityDash, "DASH", "ダッシュ");
        Add(K.AbilitySubstitute, "SUBSTITUTE", "身代わり");
        Add(K.Ready, "READY", "使用可");
        Add(K.NoTarget, "NO TARGET", "対象なし");
        Add(K.NeedLockOn, "LOCK ON", "ロックオン");
        Add(K.VoiceLine, "VOICE  {0}", "音声  {0}");
        Add(K.VoiceHint, "Voice is on - say \"{0}\" to use an ability.",
                         "音声は有効です。「{0}」と話すと技が出ます。");

        // ---- notes ----
        Add(K.NoteShadows, "Guards cannot see you in shadow.", "衛兵は影の中のあなたを見つけられません。");
        Add(K.NoteStepNeedsShadow, "Shadow Step needs a shadowed landing spot.",
                                    "影走りは影になった着地点が必要です。");
        Add(K.NoteVoice, "Voice: {0}.", "音声: {0}。");

        // ---- objective ----
        Add(K.ObjectiveReachShrine, "Reach the shrine gate", "神社の門へ向かえ");

        // ---- result ----
        Add(K.MissionComplete, "MISSION COMPLETE", "任務完了");
        Add(K.MissionFailed, "MISSION FAILED", "任務失敗");
        Add(K.Cleared, "CLEAR!", "成功");
        Add(K.Caught, "CAUGHT!", "捕まった");
        Add(K.ShrineBehind, "The shrine gate is behind you.", "神社の門はもう目の前です。");
        Add(K.PatrolCaught, "The patrol caught you in the dark.", "闇の中で衛兵に捕まりました。");
        Add(K.Time, "TIME", "タイム");
        Add(K.SpottedCount, "SPOTTED", "発見回数");
        Add(K.LampsOut, "LAMPS OUT", "消した灯り");
        Add(K.Guards, "GUARDS", "衛兵");
        Add(K.Rank, "RANK", "評価");
        Add(K.RankHintWin, "A quick, unseen run raises the rank.", "見つからず素早く抜ければ評価が上がります。");
        Add(K.RankHintLose, "CONTINUE returns you to the last shadow you warped into.",
                            "継続すると、最後に移った影へ戻ります。");
        Add(K.RankUnseen, "UNSEEN", "完全潜行");
        Add(K.RankQuiet, "QUIET", "静寂");
        Add(K.RankLoud, "LOUD", "騒然");
        Add(K.RankReckless, "RECKLESS", "無謀");
        Add(K.Retry, "RETRY", "やり直す");
        Add(K.Continue, "CONTINUE", "継続");
        Add(K.TitleScreenButton, "TITLE SCREEN", "タイトルへ");
        Add(K.KeyRetry, "R  RETRY", "R  やり直す");
        Add(K.KeyRetryContinue, "R  RETRY FROM START      C  CONTINUE FROM COVER",
                                 "R  最初からやり直す      C  影から継続");

        // ---- hints ----
        Add(K.Hint, "HINT", "ヒント");
        Add(K.HintMoveTitle, "MOVE", "移動");
        Add(K.HintMoveKeys, "WASD walks. Stay out of the lamplight: guards only see what is lit.",
                            "WASDで歩きます。灯りの外を進みましょう。衛兵は明るい場所しか見えません。");
        Add(K.HintMovePad, "Left stick walks. Stay out of the lamplight: guards only see what is lit.",
                           "左スティックで歩きます。灯りの外を進みましょう。衛兵は明るい場所しか見えません。");
        Add(K.HintLookTitle, "LOOK", "視点");
        Add(K.HintLookMouse, "Move the mouse to look around. The reticle is what you aim with.",
                             "マウスで見回します。照準が狙う位置です。");
        Add(K.HintLookPad, "Right stick looks around. The reticle is what you aim with.",
                           "右スティックで見回します。照準が狙う位置です。");
        Add(K.HintLightTitle, "MAKE SHADOW", "影を作る");
        Add(K.HintLightBody, "Press {0} at a lamp to throw a kunai into it. A broken lamp leaves dark ground to hide in.",
                             "灯りに向けて{0}でクナイを投げます。壊れた灯りの下は暗くなり、身を隠せます。");
        Add(K.HintWarpTitle, "SHADOW STEP", "影走り");
        Add(K.HintWarpBody, "Aim at that dark ground and press {0}. You can only warp where it is shadowed.",
                            "暗い地面を狙って{0}。影の中にしか移れません。");
        Add(K.HintDashTitle, "LOCK ON AND DASH", "ロックオンとダッシュ");
        Add(K.HintDashBody, "Press {0} to lock on to a guard, then {1} to dash at him.",
                            "{0}で衛兵をロックオンし、{1}で突進します。");
    }

    static void Add(string key, string english, string japanese)
    {
        English[key] = english;
        Japanese[key] = japanese;
    }

    /// <summary>The text for a key in the current language.</summary>
    public static string T(string key)
    {
        Dictionary<string, string> table = Current == GameLanguage.Japanese ? Japanese : English;
        if (table.TryGetValue(key, out string text)) return text;

        // Never show a blank line: an untranslated key reads in English.
        return English.TryGetValue(key, out string fallback) ? fallback : key;
    }

    /// <summary>The text for a key, with its placeholders filled in.</summary>
    public static string T(string key, params object[] args) => string.Format(T(key), args);

    /// <summary>Switches between the two languages, for the options row.</summary>
    public static void CycleLanguage() =>
        GameOptions.Language = Current == GameLanguage.Japanese ? GameLanguage.English : GameLanguage.Japanese;

    /// <summary>The name of a language, written in that language.</summary>
    public static string LanguageName(GameLanguage language) =>
        language == GameLanguage.Japanese ? T(K.LanguageJapanese) : T(K.LanguageEnglish);

    /// <summary>The name of a language from its two-letter code, for a recogniser that may be
    /// neither of the interface languages.</summary>
    public static string LanguageName(string twoLetter)
    {
        if (twoLetter == "ja") return T(K.LanguageJapanese);
        if (twoLetter == "en") return T(K.LanguageEnglish);
        return string.IsNullOrEmpty(twoLetter) ? "" : twoLetter.ToUpperInvariant();
    }

    /// <summary>A rebindable action's name. The binding table stores the English label it was
    /// registered with, so the id is what decides the language.</summary>
    public static string Binding(string id, string fallback)
    {
        switch (id)
        {
            case "jump": return T(K.Jump);
            case "lockon": return T(K.LockOn);
            case "dash": return T(K.Dash);
            case "substitute": return T(K.Substitute);
            case "step": return T(K.AbilityShadowStep);
            case "throw": return T(K.AbilityKunai);
            default: return fallback;
        }
    }

    /// <summary>An objective line. Only the shipped objective is translated; a stage with its
    /// own wording keeps it.</summary>
    public static string Objective(string authored)
    {
        if (Current == GameLanguage.Japanese && authored == English[K.ObjectiveReachShrine])
            return T(K.ObjectiveReachShrine);

        return authored;
    }

    /// <summary>The word under a letter rank.</summary>
    public static string RankTitle(string rank)
    {
        switch (rank)
        {
            case "S": return T(K.RankUnseen);
            case "A": return T(K.RankQuiet);
            case "B": return T(K.RankLoud);
            default: return T(K.RankReckless);
        }
    }

    // ---- font ----

    static Font japaneseFont;

    /// <summary>A font with kana and kanji, taken from the operating system. Unity's built-in
    /// interface font has neither, so the Japanese interface would draw empty boxes.</summary>
    public static Font JapaneseFont
    {
        get
        {
            if (japaneseFont != null) return japaneseFont;

            string[] candidates =
            {
                "Yu Gothic UI", "Yu Gothic", "Meiryo UI", "Meiryo", "MS Gothic",
                "Noto Sans CJK JP", "Hiragino Kaku Gothic ProN", "Arial Unicode MS"
            };

            japaneseFont = Font.CreateDynamicFontFromOSFont(candidates, 16);
            return japaneseFont;
        }
    }
}
