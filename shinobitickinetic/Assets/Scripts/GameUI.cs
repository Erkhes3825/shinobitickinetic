using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The visual language of the game's interface: ink-black panels, paper text and a
/// vermilion accent. HUD, pause menu and result screen all draw through here so a
/// single palette and set of rules keeps every screen looking like the same game.
///
/// Everything is drawn with IMGUI and untextured rectangles, so the project stays
/// free of imported fonts, sprites and Canvas setup (the same rule the HUD already
/// followed). Every size passed in is a design pixel for a 1080p screen; Scale
/// converts it for the current resolution.
/// </summary>
public static class GameUI
{
    // ---- palette ----
    public static readonly Color Paper = new Color(0.94f, 0.92f, 0.86f, 1f);       // Warm off-white
    public static readonly Color Muted = new Color(0.58f, 0.63f, 0.67f, 1f);       // Secondary copy
    public static readonly Color Ink = new Color(0.035f, 0.045f, 0.055f, 0.82f);   // Panel over the scene
    public static readonly Color InkDeep = new Color(0.02f, 0.026f, 0.032f, 0.94f); // Menu panel
    public static readonly Color Vermilion = new Color(0.90f, 0.27f, 0.22f, 1f);   // Seal red: danger, accent
    public static readonly Color Gold = new Color(0.95f, 0.77f, 0.35f, 1f);        // Suspicion
    public static readonly Color Jade = new Color(0.40f, 0.90f, 0.62f, 1f);        // Safe, success
    public static readonly Color Azure = new Color(0.44f, 0.80f, 1f, 1f);          // Shadow, ready ability
    public static readonly Color Hairline = new Color(1f, 1f, 1f, 0.13f);
    public static readonly Color PanelLine = new Color(1f, 1f, 1f, 0.09f);
    public static readonly Color Track = new Color(1f, 1f, 1f, 0.14f);
    public static readonly Color PipIdle = new Color(1f, 1f, 1f, 0.28f);
    public static readonly Color Shade = new Color(0f, 0f, 0f, 0.55f);

    /// <summary>Height of a key glyph cap, in design pixels. Its label needs the room
    /// for a descender above the cap's bottom edge.</summary>
    public const float KeycapSize = 20f;

    static readonly Dictionary<int, GUIStyle> Styles = new Dictionary<int, GUIStyle>();

    /// <summary>Design-to-screen factor for a 1080p layout.</summary>
    public static float Scale => Mathf.Clamp(Screen.height / 1080f, 0.6f, 2.2f);

    /// <summary>A label style, cached per pixel size, weight and alignment.</summary>
    public static GUIStyle Style(int designSize, FontStyle weight, TextAnchor anchor)
    {
        int pixel = Mathf.Max(8, Mathf.RoundToInt(designSize * Scale));
        int key = pixel * 100 + (int)weight * 10 + (int)anchor;

        if (Styles.TryGetValue(key, out GUIStyle cached)) return cached;

        var style = new GUIStyle(GUI.skin.label)
        {
            fontSize = pixel,
            fontStyle = weight,
            alignment = anchor,
            wordWrap = false,
            clipping = TextClipping.Clip,
            richText = false
        };

        style.normal.textColor = Color.white;
        style.hover.textColor = Color.white;
        style.active.textColor = Color.white;

        Styles[key] = style;
        return style;
    }

    public static void Fill(Rect rect, Color color)
    {
        Color previous = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = previous;
    }

    public static void Outline(Rect rect, Color color, float thickness)
    {
        Fill(new Rect(rect.x, rect.y, rect.width, thickness), color);
        Fill(new Rect(rect.x, rect.yMax - thickness, rect.width, thickness), color);
        Fill(new Rect(rect.x, rect.y, thickness, rect.height), color);
        Fill(new Rect(rect.xMax - thickness, rect.y, thickness, rect.height), color);
    }

    /// <summary>An ink panel with a thin top rule and a blade of the state colour down its
    /// edge. The blade fades towards the bottom, like a brush stroke running dry.</summary>
    public static void Panel(Rect rect, Color accent, float k)
    {
        Fill(rect, Ink);
        Fill(new Rect(rect.x, rect.y, rect.width, 1f * k), Hairline);

        const int steps = 8;
        float segment = rect.height / steps;

        for (int i = 0; i < steps; i++)
        {
            float t = (i + 0.5f) / steps;
            float alpha = accent.a * Mathf.Lerp(1f, 0.25f, t * t);
            Fill(new Rect(rect.x, rect.y + segment * i, 2f * k, segment),
                 new Color(accent.r, accent.g, accent.b, alpha));
        }
    }

    /// <summary>The dim layer a modal panel sits on, over the frozen scene.</summary>
    public static void Scrim(float alpha)
    {
        Fill(new Rect(0f, 0f, Screen.width, Screen.height),
             new Color(0.008f, 0.013f, 0.018f, alpha));
    }

    /// <summary>The deep panel the title, pause and result screens share: ink fill, a
    /// full-width accent rule along the top and cut corner brackets instead of a box.</summary>
    public static void ModalPanel(Rect rect, Color accent, float k)
    {
        Fill(rect, InkDeep);
        Outline(rect, PanelLine, 1f * k);
        Fill(new Rect(rect.x, rect.y, rect.width, 3f * k), accent);

        // An inset bracket frame, so the panel reads as a mounted scroll rather than a box.
        float inset = 9f * k;
        float arm = 20f * k;
        float thickness = 2f * k;
        Color bracket = new Color(accent.r, accent.g, accent.b, 0.45f);

        float left = rect.x + inset;
        float right = rect.xMax - inset;
        float top = rect.y + inset;
        float bottom = rect.yMax - inset;

        Fill(new Rect(left, top, arm, thickness), bracket);
        Fill(new Rect(left, top, thickness, arm), bracket);
        Fill(new Rect(right - arm, top, arm, thickness), bracket);
        Fill(new Rect(right - thickness, top, thickness, arm), bracket);

        Fill(new Rect(left, bottom - thickness, arm, thickness), bracket);
        Fill(new Rect(left, bottom - arm, thickness, arm), bracket);
        Fill(new Rect(right - arm, bottom - thickness, arm, thickness), bracket);
        Fill(new Rect(right - thickness, bottom - arm, thickness, arm), bracket);
    }

    /// <summary>Small overline heading with a coloured square, left or right aligned by the style.</summary>
    public static void SectionLabel(Rect rect, string text, Color accent, GUIStyle style, float k)
    {
        bool right = style.alignment == TextAnchor.MiddleRight || style.alignment == TextAnchor.UpperRight;
        float mark = 5f * k;

        if (right)
        {
            Fill(new Rect(rect.xMax - mark, rect.center.y - mark * 0.5f, mark, mark), accent);
            Label(new Rect(rect.x, rect.y, rect.width - mark - 7f * k, rect.height), text, style, Muted);
        }
        else
        {
            Fill(new Rect(rect.x, rect.center.y - mark * 0.5f, mark, mark), accent);
            Label(new Rect(rect.x + mark + 7f * k, rect.y, rect.width - mark - 7f * k, rect.height), text, style, Muted);
        }
    }

    /// <summary>Text with a soft drop shadow so it stays readable over the lit street.</summary>
    public static void Label(Rect rect, string text, GUIStyle style, Color color)
    {
        if (string.IsNullOrEmpty(text)) return;

        float shadow = Mathf.Max(1f, style.fontSize * 0.06f);
        Color previous = GUI.color;

        GUI.color = Shade;
        GUI.Label(new Rect(rect.x + shadow, rect.y + shadow, rect.width, rect.height), text, style);

        GUI.color = color;
        GUI.Label(rect, text, style);

        GUI.color = previous;
    }

    /// <summary>A segmented meter: soft track, smooth fill, tick gaps between segments.</summary>
    public static void Meter(Rect rect, float value, Color color, float k, int segments = 20)
    {
        value = Mathf.Clamp01(value);
        float gap = 2f * k;
        float segment = (rect.width - gap * (segments - 1)) / segments;

        for (int i = 0; i < segments; i++)
        {
            Rect cell = new Rect(rect.x + i * (segment + gap), rect.y, segment, rect.height);
            Fill(cell, Track);

            float fill = Mathf.Clamp01(value * segments - i);
            if (fill > 0f)
                Fill(new Rect(cell.x, cell.y, cell.width * fill, cell.height), color);
        }
    }

    /// <summary>A key glyph for control hints, drawn as a small bordered cap.
    /// Starts at rect.x and grows to fit the label.</summary>
    public static void Keycap(Rect rect, string key, float k)
    {
        int size = Mathf.Max(9, Mathf.RoundToInt(rect.height * 0.46f / Scale));
        GUIStyle style = Style(size, FontStyle.Bold, TextAnchor.MiddleCenter);

        float width = Mathf.Max(rect.height * 1.2f, style.CalcSize(new GUIContent(key)).x + 10f * k);
        Rect box = new Rect(rect.x, rect.y, width, rect.height);

        Fill(box, new Color(1f, 1f, 1f, 0.10f));
        Outline(box, new Color(1f, 1f, 1f, 0.22f), 1f * k);
        Fill(new Rect(box.x, box.yMax - 2f * k, box.width, 2f * k), new Color(1f, 1f, 1f, 0.34f));
        Label(box, key, style, Paper);
    }

    /// <summary>A small rotated square, used as a status pip.</summary>
    public static void Diamond(Vector2 center, float radius, Color color)
    {
        Matrix4x4 previous = GUI.matrix;
        GUIUtility.RotateAroundPivot(45f, center);

        float side = radius * 1.41421356f;
        Fill(new Rect(center.x - side * 0.5f, center.y - side * 0.5f, side, side), color);

        GUI.matrix = previous;
    }

    /// <summary>A throwing star: two thin blades crossed at the centre.</summary>
    public static void Shuriken(Vector2 center, float radius, Color color)
    {
        Matrix4x4 previous = GUI.matrix;
        float length = radius * 2.1f;
        float thickness = radius * 0.42f;

        for (int i = 0; i < 2; i++)
        {
            GUI.matrix = previous;
            GUIUtility.RotateAroundPivot(45f + 90f * i, center);
            Fill(new Rect(center.x - length * 0.5f, center.y - thickness * 0.5f, length, thickness), color);
        }

        GUI.matrix = previous;
    }

    /// <summary>A hanko seal: a vermilion stamp with a paper frame, and a brush mark when
    /// it is large enough to read.</summary>
    public static void Seal(Rect rect, Color color, float k)
    {
        Fill(rect, color);

        float inset = Mathf.Max(2f, rect.width * 0.13f);
        Rect frame = new Rect(rect.x + inset, rect.y + inset, rect.width - inset * 2f, rect.height - inset * 2f);
        Color mark = new Color(Paper.r, Paper.g, Paper.b, 0.94f);

        Outline(frame, mark, Mathf.Max(1f, rect.width * 0.05f));

        if (rect.width < 26f * k) return;

        // Two strokes, enough to read as a stamped character without a font.
        float bar = Mathf.Max(1.5f, rect.width * 0.055f);
        Fill(new Rect(frame.x + frame.width * 0.20f, frame.center.y - bar * 0.5f, frame.width * 0.60f, bar), mark);
        Fill(new Rect(frame.center.x - bar * 0.5f, frame.y + frame.height * 0.14f, bar, frame.height * 0.72f), mark);
    }

    /// <summary>A menu button drawn in the game's palette. Returns true on click.</summary>
    public static bool Button(Rect rect, string label, GUIStyle style, bool primary, float k)
    {
        bool hover = rect.Contains(Event.current.mousePosition);

        if (primary)
        {
            Fill(rect, hover ? Vermilion : new Color(0.80f, 0.23f, 0.19f, 1f));
            Fill(new Rect(rect.x, rect.yMax - 3f * k, rect.width, 3f * k), new Color(0f, 0f, 0f, 0.25f));
            Label(rect, label, style, new Color(0.04f, 0.05f, 0.06f, 1f));
        }
        else
        {
            Fill(rect, new Color(1f, 1f, 1f, hover ? 0.12f : 0.05f));
            Outline(rect, new Color(1f, 1f, 1f, hover ? 0.32f : 0.15f), 1f * k);
            Label(rect, label, style, hover ? Paper : Muted);
        }

        return GUI.Button(rect, GUIContent.none, GUIStyle.none);
    }
}
