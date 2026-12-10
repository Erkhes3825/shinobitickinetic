using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The visual language of the game's interface: ink-black panels, paper text, a vermilion
/// accent, and the marks of a ninja scroll - washi grain, dry brush strokes, an ensō ring
/// and shuriken. HUD, pause menu, title and result screens all draw through here so a single
/// palette and set of marks keeps every screen looking like the same game.
///
/// Everything is drawn with IMGUI, untextured rectangles and a grain texture generated in
/// code at first use, so the project stays free of imported fonts, sprites and Canvas setup.
/// Every size passed in is a design pixel for a 1080p screen; Scale converts it for the
/// current resolution.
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

    static Texture2D grain;
    static Font baseFont;
    static bool baseFontCaptured;
    static int appliedLanguage = -1;

    /// <summary>Design-to-screen factor for a 1080p layout.</summary>
    public static float Scale => Mathf.Clamp(Screen.height / 1080f, 0.6f, 2.2f);

    /// <summary>The built-in interface font has no kana or kanji, so Japanese swaps the skin
    /// font for one taken from the OS. The cached styles hold the old font, so they are dropped.</summary>
    static void SyncFont()
    {
        int language = (int)GameOptions.Language;
        if (language == appliedLanguage && Styles.Count > 0) return;

        if (!baseFontCaptured)
        {
            baseFont = GUI.skin.font;
            baseFontCaptured = true;
        }

        appliedLanguage = language;
        GUI.skin.font = language == (int)GameLanguage.Japanese ? ShinobiText.JapaneseFont : baseFont;
        Styles.Clear();
    }

    /// <summary>A label style, cached per pixel size, weight and alignment.</summary>
    public static GUIStyle Style(int designSize, FontStyle weight, TextAnchor anchor)
    {
        SyncFont();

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

    // ------------------------------ ink and paper ------------------------------

    /// <summary>A stable pseudo-random value in 0..1, so a stroke keeps the same ragged edge
    /// every frame instead of crawling.</summary>
    static float Hash(int index, float seed)
    {
        float value = Mathf.Sin((index + 1) * 12.9898f + seed * 78.233f) * 43758.5453f;
        return value - Mathf.Floor(value);
    }

    /// <summary>A brush stroke: bands of slightly different length and strength, so the ends
    /// are ragged and the ink runs dry towards the far end. Works as a rule, an underline or
    /// a panel edge; a tall, narrow rect draws a vertical stroke.</summary>
    public static void Brush(Rect rect, Color color, float k, float seed = 0f)
    {
        bool vertical = rect.height > rect.width * 2f;
        int bands = Mathf.Clamp(Mathf.RoundToInt((vertical ? rect.width : rect.height) / Mathf.Max(1f, 1.3f * k)), 4, 9);
        float bandSize = (vertical ? rect.width : rect.height) / bands;

        for (int i = 0; i < bands; i++)
        {
            float t = (i + 0.5f) / bands;
            float wobble = Hash(i, seed) - 0.5f;
            float inset = Mathf.Abs(wobble) * bandSize * 2.2f;
            float length = (vertical ? rect.height : rect.width) * (1f - Mathf.Abs(wobble) * 0.22f);
            float alpha = color.a * Mathf.Lerp(1f, 0.45f, t * t) * (0.72f + 0.28f * Hash(i + 9, seed));

            Color band = new Color(color.r, color.g, color.b, alpha);
            Rect cell = vertical
                ? new Rect(rect.x + bandSize * i, rect.y + inset, bandSize + 0.3f, Mathf.Max(1f, length - inset * 2f))
                : new Rect(rect.x + inset, rect.y + bandSize * i, Mathf.Max(1f, length - inset * 2f), bandSize + 0.3f);

            Fill(cell, band);
        }
    }

    /// <summary>Washi fibres: a faint speckle tiled across a panel, so ink never sits flat.</summary>
    public static void Grain(Rect rect, float k, float strength, float seed = 0f)
    {
        Texture2D texture = GrainTexture();
        float tile = 170f * k;

        Color previous = GUI.color;
        GUI.color = new Color(Paper.r, Paper.g, Paper.b, strength);
        GUI.DrawTextureWithTexCoords(rect, texture, new Rect(seed, seed, rect.width / tile, rect.height / tile));
        GUI.color = previous;
    }

    static Texture2D GrainTexture()
    {
        if (grain != null) return grain;

        const int size = 96;
        grain = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Bilinear,
            hideFlags = HideFlags.HideAndDontSave,
            name = "Shinobi Washi Grain"
        };

        var random = new System.Random(11);
        var pixels = new Color32[size * size];

        for (int i = 0; i < pixels.Length; i++)
        {
            // Mostly transparent: only a few fibres catch the light.
            byte alpha = random.Next(0, 100) < 9 ? (byte)random.Next(14, 44) : (byte)0;
            byte value = (byte)random.Next(140, 255);
            pixels[i] = new Color32(value, value, value, alpha);
        }

        grain.SetPixels32(pixels);
        grain.Apply();
        return grain;
    }

    /// <summary>An ensō: one brush circle, thick where the stroke starts and running dry
    /// towards an open gap. Drawn from a bristled texture made once, so the edge feathers
    /// like ink on paper instead of stepping like a ring of quads.</summary>
    public static void Enso(Vector2 center, float radius, Color color)
    {
        float size = radius / EnsoRingRadius;
        Rect rect = new Rect(center.x - size * 0.5f, center.y - size * 0.5f, size, size);

        Color previous = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(rect, EnsoTexture(), ScaleMode.StretchToFill, true);
        GUI.color = previous;
    }

    // Where the ring sits inside its square texture, as a fraction of the texture size.
    const float EnsoRingRadius = 0.42f;
    static Texture2D ensoTexture;

    static Texture2D EnsoTexture()
    {
        if (ensoTexture != null) return ensoTexture;

        const int size = 512;
        const float start = -0.5f * Mathf.PI - 0.35f;
        const float sweep = 1.82f * Mathf.PI;

        ensoTexture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
            hideFlags = HideFlags.HideAndDontSave,
            name = "Shinobi Enso"
        };

        var pixels = new Color32[size * size];
        float half = size * 0.5f;
        float radius = size * EnsoRingRadius;
        float maxThickness = size * 0.028f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x + 0.5f - half;
                float dy = y + 0.5f - half;
                float distance = Mathf.Sqrt(dx * dx + dy * dy);
                float t = Mathf.Repeat(Mathf.Atan2(dy, dx) - start, Mathf.PI * 2f) / sweep;

                float alpha = 0f;
                if (t <= 1f)
                {
                    // Thick where the brush lands, thin where it lifts.
                    float thickness = maxThickness * Mathf.Lerp(1.4f, 0.3f, t);
                    float edge = Mathf.Abs(distance - radius) / Mathf.Max(0.5f, thickness);

                    if (edge < 1f)
                    {
                        // Soft ink edge, paper bite in the middle, and a stroke that runs dry.
                        float body = Mathf.SmoothStep(1f, 0f, Mathf.Pow(edge, 1.8f));
                        float bite = 0.86f + 0.14f * Hash(x * 31 + y, 5.7f);
                        float dryness = Mathf.Lerp(1f, 0.34f, t * t);
                        alpha = Mathf.Clamp01(body * bite * dryness);
                    }
                }

                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
            }
        }

        ensoTexture.SetPixels32(pixels);
        ensoTexture.Apply();
        return ensoTexture;
    }

    /// <summary>A four-bladed shuriken, used as the bullet of a section label and as the
    /// guard pips on the detection card.</summary>
    public static void Shuriken(Vector2 center, float radius, Color color, float rotation = 0f)
    {
        Matrix4x4 previous = GUI.matrix;
        GUIUtility.RotateAroundPivot(rotation, center);

        for (int blade = 0; blade < 4; blade++)
        {
            Matrix4x4 before = GUI.matrix;
            GUIUtility.RotateAroundPivot(blade * 90f, center);

            // Three tapering steps read as a blade at small sizes.
            Fill(new Rect(center.x - radius * 0.17f, center.y - radius, radius * 0.34f, radius * 0.55f), color);
            Fill(new Rect(center.x - radius * 0.12f, center.y - radius * 0.55f, radius * 0.24f, radius * 0.35f), color);
            Fill(new Rect(center.x - radius * 0.06f, center.y - radius * 0.28f, radius * 0.12f, radius * 0.24f), color);

            GUI.matrix = before;
        }

        Fill(new Rect(center.x - radius * 0.16f, center.y - radius * 0.16f, radius * 0.32f, radius * 0.32f), color);
        GUI.matrix = previous;
    }

    /// <summary>A scatter of ink drops, for the air around a panel.</summary>
    public static void Splatter(Vector2 center, float radius, Color color, float k, float seed = 0f)
    {
        const int drops = 18;

        for (int i = 0; i < drops; i++)
        {
            float angle = Hash(i, seed) * Mathf.PI * 2f;
            float distance = Mathf.Sqrt(Hash(i + 21, seed)) * radius;
            float size = Mathf.Lerp(1f, 5.5f, Hash(i + 41, seed) * Hash(i + 51, seed)) * k;
            float alpha = color.a * Mathf.Lerp(1f, 0.3f, distance / radius) * (0.55f + 0.45f * Hash(i + 61, seed));

            Fill(new Rect(center.x + Mathf.Cos(angle) * distance,
                          center.y + Mathf.Sin(angle) * distance,
                          size, size * 0.85f),
                 new Color(color.r, color.g, color.b, alpha));
        }
    }

    // ------------------------------ panels ------------------------------

    /// <summary>An ink panel with a thin brush rule along the top and a blade of the state
    /// colour down its edge, running dry towards the bottom.</summary>
    public static void Panel(Rect rect, Color accent, float k)
    {
        Fill(rect, Ink);
        Grain(rect, k, 0.11f, 0.37f);
        Brush(new Rect(rect.x, rect.y, rect.width, Mathf.Max(1f, 1.2f * k)), Hairline, k, 2.1f);
        Brush(new Rect(rect.x, rect.y, 2.4f * k, rect.height), accent, k, 5.3f);
    }

    /// <summary>The dim layer a modal panel sits on, over the frozen scene.</summary>
    public static void Scrim(float alpha)
    {
        Fill(new Rect(0f, 0f, Screen.width, Screen.height),
             new Color(0.008f, 0.013f, 0.018f, alpha));
    }

    /// <summary>The deep panel the title, pause and result screens share: ink fill, washi
    /// grain, a brush rule along the top and cut corner brackets instead of a box.</summary>
    public static void ModalPanel(Rect rect, Color accent, float k)
    {
        Fill(rect, InkDeep);
        Grain(rect, k, 0.13f, 0.11f);
        Outline(rect, PanelLine, 1f * k);
        Brush(new Rect(rect.x, rect.y, rect.width, 3f * k), accent, k, 1.3f);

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

    /// <summary>Small overline heading with a shuriken mark, left or right aligned by the style.</summary>
    public static void SectionLabel(Rect rect, string text, Color accent, GUIStyle style, float k)
    {
        bool right = style.alignment == TextAnchor.MiddleRight || style.alignment == TextAnchor.UpperRight;
        float mark = 4.6f * k;

        if (right)
        {
            Shuriken(new Vector2(rect.xMax - mark, rect.center.y), mark, accent, 14f);
            Label(new Rect(rect.x, rect.y, rect.width - mark * 2f - 7f * k, rect.height), text, style, Muted);
        }
        else
        {
            Shuriken(new Vector2(rect.x + mark, rect.center.y), mark, accent, 14f);
            Label(new Rect(rect.x + mark * 2f + 7f * k, rect.y, rect.width - mark * 2f - 7f * k, rect.height), text, style, Muted);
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

    /// <summary>A key glyph for control hints, drawn as a small painted cap.
    /// Starts at rect.x and grows to fit the label.</summary>
    public static void Keycap(Rect rect, string key, float k)
    {
        int size = Mathf.Max(9, Mathf.RoundToInt(rect.height * 0.46f / Scale));
        GUIStyle style = Style(size, FontStyle.Bold, TextAnchor.MiddleCenter);

        float width = Mathf.Max(rect.height * 1.2f, style.CalcSize(new GUIContent(key)).x + 10f * k);
        Rect box = new Rect(rect.x, rect.y, width, rect.height);

        Fill(box, new Color(1f, 1f, 1f, 0.10f));
        Grain(box, k, 0.09f, 0.6f);
        Outline(box, new Color(1f, 1f, 1f, 0.22f), 1f * k);
        Brush(new Rect(box.x, box.yMax - 2f * k, box.width, 2f * k), new Color(1f, 1f, 1f, 0.40f), k, 7.7f);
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

    /// <summary>A hanko seal: a vermilion stamp with a paper frame, and a brush mark when
    /// it is large enough to read.</summary>
    public static void Seal(Rect rect, Color color, float k)
    {
        Fill(rect, color);
        Grain(rect, k, 0.22f, 0.9f);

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
            Grain(rect, k, 0.11f, 4.4f);
            Fill(new Rect(rect.x, rect.yMax - 3f * k, rect.width, 3f * k), new Color(0f, 0f, 0f, 0.25f));
            Label(rect, label, style, new Color(0.04f, 0.05f, 0.06f, 1f));
        }
        else
        {
            Fill(rect, new Color(1f, 1f, 1f, hover ? 0.12f : 0.05f));
            Grain(rect, k, 0.10f, 4.9f);
            Outline(rect, new Color(1f, 1f, 1f, hover ? 0.32f : 0.15f), 1f * k);
            Label(rect, label, style, hover ? Paper : Muted);
        }

        return GUI.Button(rect, GUIContent.none, GUIStyle.none);
    }
}
