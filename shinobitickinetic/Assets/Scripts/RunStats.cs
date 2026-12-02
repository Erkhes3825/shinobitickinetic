using UnityEngine;

/// <summary>
/// The numbers a run is judged by, collected once and read by the result screen.
///
/// Clearing the stage used to show a single word, so there was no reason to replay it and
/// no way to see what went wrong. These counters turn the run into a small report card:
/// time, how often the patrol spotted you, how much of the lighting you changed.
/// </summary>
public static class RunStats
{
    public static float Elapsed { get; private set; }
    public static int Detections { get; private set; }     // Times a guard entered a chase
    public static int LampsBroken { get; private set; }
    public static int LampsTotal { get; private set; }
    public static int Guards { get; private set; }

    static float nextScan;
    static bool counting;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Reset();

    public static void Reset()
    {
        Elapsed = 0f;
        Detections = 0;
        LampsBroken = 0;
        LampsTotal = 0;
        Guards = 0;
        counting = false;
        nextScan = 0f;
    }

    public static void Begin()
    {
        counting = true;
        nextScan = 0f;
    }

    /// <summary>Slow, cheap poll: time accumulates and the light count refreshes once a second.</summary>
    public static void Tick()
    {
        if (!counting) return;

        if (Time.timeScale > 0.01f && GameManager.Playing)
            Elapsed += Time.deltaTime;

        if (Time.unscaledTime < nextScan) return;
        nextScan = Time.unscaledTime + 1f;

        BreakableLight[] lamps = Object.FindObjectsByType<BreakableLight>(FindObjectsSortMode.None);
        int broken = 0;
        for (int i = 0; i < lamps.Length; i++)
            if (lamps[i] != null && lamps[i].IsBroken) broken++;

        LampsTotal = lamps.Length;
        LampsBroken = broken;
        Guards = Object.FindObjectsByType<EnemyAI>(FindObjectsSortMode.None).Length;
    }

    public static void Spotted() => Detections++;

    /// <summary>Letter rank for the cleared run: unseen and quick is S.</summary>
    public static string Rank
    {
        get
        {
            if (Detections == 0 && Elapsed <= 180f) return "S";
            if (Detections <= 1) return "A";
            if (Detections <= 3) return "B";
            return "C";
        }
    }

    public static string RankTitle
    {
        get
        {
            switch (Rank)
            {
                case "S": return "UNSEEN";
                case "A": return "QUIET";
                case "B": return "LOUD";
                default: return "RECKLESS";
            }
        }
    }

    public static string Clock
    {
        get
        {
            int total = Mathf.FloorToInt(Elapsed);
            return $"{total / 60}:{total % 60:00}";
        }
    }
}
