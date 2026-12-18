using System;
using System.Collections.Generic;
using UnityEngine;

namespace ONITrainerMod
{
    public struct ModColorStop
    {
        public float Value;
        public byte R, G, B;

        public ModColorStop(float value, byte r, byte g, byte b)
        {
            Value = value;
            R = r;
            G = g;
            B = b;
        }
    }

    public static class ModOverlayScales
    {
        public static readonly ModColorStop[] Pressure = new ModColorStop[]
        {
            new ModColorStop(0.00f,  18,  26,  54),
            new ModColorStop(0.20f,  38,  88, 198),
            new ModColorStop(1.00f,  46, 186, 162),
            new ModColorStop(2.00f,  88, 218, 110),
            new ModColorStop(3.50f, 234, 214,  70),
            new ModColorStop(5.00f, 245, 148,  50),
            new ModColorStop(10.0f, 240,  68,  70),
        };

        public static readonly ModColorStop[] Temperature = new ModColorStop[]
        {
            new ModColorStop(-80f,   28,  38, 118),
            new ModColorStop(-40f,   48, 118, 230),
            new ModColorStop(0f,     58, 198, 220),
            new ModColorStop(22f,    80, 224, 120),
            new ModColorStop(45f,   234, 214,  70),
            new ModColorStop(80f,   245, 148,  50),
            new ModColorStop(150f,  240,  80,  70),
            new ModColorStop(400f,  188,  40,  60),
            new ModColorStop(1400f, 118,  20,  50),
        };

        public static readonly ModColorStop[] Oxygen = new ModColorStop[]
        {
            new ModColorStop(0.00f,  88,  24,  34),
            new ModColorStop(0.20f, 198,  58,  60),
            new ModColorStop(1.00f, 234, 214,  70),
            new ModColorStop(2.00f,  80, 224, 120),
            new ModColorStop(4.00f,  58, 198, 240),
        };

        public static Color32 EvalColor32(ModColorStop[] stops, float v)
        {
            if (stops == null || stops.Length == 0) return new Color32(128, 128, 128, 255);
            if (v <= stops[0].Value) return new Color32(stops[0].R, stops[0].G, stops[0].B, 255);
            for (int i = 1; i < stops.Length; i++)
            {
                if (v <= stops[i].Value)
                {
                    ModColorStop a = stops[i - 1];
                    ModColorStop b = stops[i];
                    float span = b.Value - a.Value;
                    float k = span > 1e-6f ? (v - a.Value) / span : 0f;
                    if (k < 0f) k = 0f;
                    if (k > 1f) k = 1f;
                    return new Color32(
                        (byte)(a.R + (b.R - a.R) * k),
                        (byte)(a.G + (b.G - a.G) * k),
                        (byte)(a.B + (b.B - a.B) * k),
                        255);
                }
            }
            ModColorStop last = stops[stops.Length - 1];
            return new Color32(last.R, last.G, last.B, 255);
        }

        public static Texture2D BuildGradientTexture(ModColorStop[] stops)
        {
            Texture2D tex = new Texture2D(128, 2, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.wrapMode = TextureWrapMode.Clamp;
            Color32[] px = new Color32[256];
            float min = stops[0].Value;
            float max = stops[stops.Length - 1].Value;
            float span = Math.Max(1e-4f, max - min);
            for (int x = 0; x < 128; x++)
            {
                float v = min + span * (x / 127f);
                Color32 c = EvalColor32(stops, v);
                px[x] = c;
                px[128 + x] = c;
            }
            tex.SetPixels32(px);
            tex.Apply(false, false);
            return tex;
        }
    }

    public static class ModUiTheme
    {
        public static readonly Color Bg = Hex(0x111318);
        public static readonly Color Card = Hex(0x1B1F28);
        public static readonly Color CardDark = Hex(0x151921);
        public static readonly Color Input = Hex(0x252B36);
        public static readonly Color Acc = Hex(0x36D6A4);
        public static readonly Color AccHover = Hex(0x59E5B8);
        public static readonly Color Txt = Hex(0xF2F5F8);
        public static readonly Color Sub = Hex(0x99A3B2);
        public static readonly Color Warn = Hex(0xF2C45B);
        public static readonly Color Err = Hex(0xF0747B);
        public static readonly Color Border = Hex(0x2D3546);

        public static bool FontLoadedFromOs { get; private set; }
        static Font s_font;
        static bool s_fontInitAttempted;
        static readonly List<Texture2D> s_ownedTextures = new List<Texture2D>();
        static Texture2D s_whiteTex;
        static Texture2D s_txBg, s_txBgAlpha, s_txCard, s_txCardHead, s_txInput, s_txInputFocus;
        static Texture2D s_txBtn, s_txBtnHover, s_txBtnActive;
        static Texture2D s_txAcc, s_txAccHover, s_txWarn, s_txErr;

        public static GUIStyle WindowStyle;
        public static GUIStyle FloatingWindowStyle;
        public static GUIStyle CapsuleStyle;
        public static GUIStyle CardStyle;
        public static GUIStyle HeaderBarStyle;
        public static GUIStyle LabelStyle;
        public static GUIStyle BoldLabelStyle;
        public static GUIStyle CapsuleLabelStyle;
        public static GUIStyle DragGripStyle;
        public static GUIStyle SubLabelStyle;
        public static GUIStyle TitleStyle;
        public static GUIStyle ButtonStyle;
        public static GUIStyle AccButtonStyle;
        public static GUIStyle DangerButtonStyle;
        public static GUIStyle ChipOffStyle;
        public static GUIStyle ChipOnStyle;
        public static GUIStyle TextFieldStyle;
        public static GUIStyle BadgeOkStyle;
        public static GUIStyle BadgeWarnStyle;
        public static GUIStyle BadgeErrStyle;
        public static GUIStyle ToastOkStyle;
        public static GUIStyle ToastErrStyle;

        static bool s_stylesBuilt;

        public static Color Hex(int rgb)
        {
            return new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, 1f);
        }

        public static float GetEffectiveScale()
        {
            float s = ModStorage.UiScale;
            if (s <= 0.1f)
            {
                s = Screen.height / 1080f;
                if (s < 0.95f) s = 0.95f;
                if (s > 1.50f) s = 1.50f;
            }
            else
            {
                if (s < 0.80f) s = 0.80f;
                if (s > 1.75f) s = 1.75f;
            }
            return s;
        }

        public static float VirtualWidth { get { return Screen.width / GetEffectiveScale(); } }
        public static float VirtualHeight { get { return Screen.height / GetEffectiveScale(); } }

        public static Vector2 ScreenToVirtual(Vector2 screenPt)
        {
            float s = GetEffectiveScale();
            return new Vector2(screenPt.x / s, screenPt.y / s);
        }

        static Texture2D MakeTex(Color fill, Color border)
        {
            Texture2D t = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            t.hideFlags = HideFlags.HideAndDontSave;
            Color32 f32 = fill;
            Color32 b32 = border;
            Color32[] px = new Color32[16];
            for (int y = 0; y < 4; y++)
            {
                for (int x = 0; x < 4; x++)
                {
                    bool edge = (x == 0 || y == 0 || x == 3 || y == 3);
                    px[y * 4 + x] = edge ? b32 : f32;
                }
            }
            t.SetPixels32(px);
            t.Apply(false, false);
            s_ownedTextures.Add(t);
            return t;
        }

        static Texture2D MakeFlatTex(Color fill)
        {
            Texture2D t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            t.hideFlags = HideFlags.HideAndDontSave;
            Color32 c = fill;
            t.SetPixels32(new Color32[] { c, c, c, c });
            t.Apply(false, false);
            s_ownedTextures.Add(t);
            return t;
        }

        public static void EnsureInitialized()
        {
            if (!s_fontInitAttempted)
            {
                s_fontInitAttempted = true;
                try
                {
                    s_font = Font.CreateDynamicFontFromOSFont(new string[]
                    {
                        "Microsoft YaHei UI", "Microsoft YaHei", "SimHei", "Noto Sans CJK SC", "PingFang SC", "Segoe UI", "Arial"
                    }, 13);
                    FontLoadedFromOs = (s_font != null);
                }
                catch
                {
                    s_font = null;
                }
            }

            if (s_stylesBuilt) return;
            s_stylesBuilt = true;

            Font font = s_font ?? (GUI.skin != null ? GUI.skin.font : null);

            s_whiteTex = MakeFlatTex(Color.white);
            s_txBg = MakeTex(new Color(0.067f, 0.075f, 0.094f, 0.97f), new Color(0.21f, 0.84f, 0.64f, 0.48f));
            s_txBgAlpha = MakeTex(new Color(0.067f, 0.075f, 0.094f, 0.92f), new Color(0.21f, 0.84f, 0.64f, 0.38f));
            s_txCard = MakeTex(Card, Border);
            s_txCardHead = MakeFlatTex(Hex(0x182529));
            s_txInput = MakeTex(Input, new Color(0.25f, 0.30f, 0.39f, 1f));
            s_txInputFocus = MakeTex(Hex(0x2B3340), Acc);
            s_txBtn = MakeTex(Hex(0x232936), new Color(0.28f, 0.34f, 0.45f, 1f));
            s_txBtnHover = MakeTex(Hex(0x2D3546), new Color(0.21f, 0.84f, 0.64f, 0.8f));
            s_txBtnActive = MakeTex(Hex(0x1B2029), Acc);
            s_txAcc = MakeFlatTex(Acc);
            s_txAccHover = MakeFlatTex(AccHover);
            s_txWarn = MakeFlatTex(Hex(0x523E18));
            s_txErr = MakeFlatTex(Hex(0x572227));

            WindowStyle = new GUIStyle(GUI.skin.window);
            WindowStyle.font = font;
            WindowStyle.fontSize = 13;
            WindowStyle.fontStyle = FontStyle.Bold;
            WindowStyle.normal.background = s_txBg;
            WindowStyle.onNormal.background = s_txBg;
            WindowStyle.normal.textColor = Acc;
            WindowStyle.onNormal.textColor = Acc;
            WindowStyle.border = new RectOffset(2, 2, 2, 2);
            WindowStyle.padding = new RectOffset(10, 10, 26, 10);
            WindowStyle.contentOffset = new Vector2(0f, -19f);

            FloatingWindowStyle = new GUIStyle(WindowStyle);
            FloatingWindowStyle.normal.background = s_txBgAlpha;
            FloatingWindowStyle.onNormal.background = s_txBgAlpha;
            FloatingWindowStyle.padding = new RectOffset(8, 8, 24, 8);
            FloatingWindowStyle.contentOffset = new Vector2(0f, -17f);

            CapsuleStyle = new GUIStyle(GUI.skin.box);
            CapsuleStyle.font = font;
            CapsuleStyle.fontSize = 12;
            CapsuleStyle.normal.background = s_txBgAlpha;
            CapsuleStyle.normal.textColor = Txt;
            CapsuleStyle.border = new RectOffset(2, 2, 2, 2);
            CapsuleStyle.padding = new RectOffset(8, 8, 5, 5);

            CardStyle = new GUIStyle(GUI.skin.box);
            CardStyle.font = font;
            CardStyle.normal.background = s_txCard;
            CardStyle.normal.textColor = Txt;
            CardStyle.border = new RectOffset(2, 2, 2, 2);
            CardStyle.padding = new RectOffset(10, 10, 8, 8);
            CardStyle.margin = new RectOffset(4, 4, 4, 6);

            HeaderBarStyle = new GUIStyle(GUI.skin.label);
            HeaderBarStyle.font = font;
            HeaderBarStyle.fontSize = 13;
            HeaderBarStyle.fontStyle = FontStyle.Bold;
            HeaderBarStyle.normal.background = s_txCardHead;
            HeaderBarStyle.normal.textColor = Acc;
            HeaderBarStyle.padding = new RectOffset(8, 8, 4, 4);

            LabelStyle = new GUIStyle(GUI.skin.label);
            LabelStyle.font = font;
            LabelStyle.fontSize = 12;
            LabelStyle.normal.textColor = Txt;
            LabelStyle.wordWrap = true;

            BoldLabelStyle = new GUIStyle(LabelStyle);
            BoldLabelStyle.fontStyle = FontStyle.Bold;

            CapsuleLabelStyle = new GUIStyle(BoldLabelStyle);
            CapsuleLabelStyle.wordWrap = false;
            CapsuleLabelStyle.alignment = TextAnchor.MiddleLeft;
            CapsuleLabelStyle.clipping = TextClipping.Clip;
            CapsuleLabelStyle.margin = new RectOffset(2, 4, 0, 0);

            DragGripStyle = new GUIStyle(SubLabelStyle != null ? SubLabelStyle : LabelStyle);
            DragGripStyle.font = font;
            DragGripStyle.wordWrap = false;
            DragGripStyle.alignment = TextAnchor.MiddleCenter;
            DragGripStyle.fontSize = 12;
            DragGripStyle.normal.textColor = Sub;
            DragGripStyle.margin = new RectOffset(0, 2, 0, 0);

            SubLabelStyle = new GUIStyle(LabelStyle);
            SubLabelStyle.fontSize = 11;
            SubLabelStyle.normal.textColor = Sub;

            TitleStyle = new GUIStyle(LabelStyle);
            TitleStyle.fontSize = 14;
            TitleStyle.fontStyle = FontStyle.Bold;
            TitleStyle.normal.textColor = Acc;

            ButtonStyle = new GUIStyle(GUI.skin.button);
            ButtonStyle.font = font;
            ButtonStyle.fontSize = 12;
            ButtonStyle.normal.background = s_txBtn;
            ButtonStyle.hover.background = s_txBtnHover;
            ButtonStyle.active.background = s_txBtnActive;
            ButtonStyle.normal.textColor = Txt;
            ButtonStyle.hover.textColor = Color.white;
            ButtonStyle.active.textColor = Acc;
            ButtonStyle.border = new RectOffset(2, 2, 2, 2);
            ButtonStyle.padding = new RectOffset(8, 8, 4, 4);

            AccButtonStyle = new GUIStyle(ButtonStyle);
            AccButtonStyle.fontStyle = FontStyle.Bold;
            AccButtonStyle.normal.background = s_txAcc;
            AccButtonStyle.hover.background = s_txAccHover;
            AccButtonStyle.active.background = s_txAcc;
            AccButtonStyle.normal.textColor = Hex(0x091310);
            AccButtonStyle.hover.textColor = Hex(0x091310);
            AccButtonStyle.active.textColor = Hex(0x091310);

            DangerButtonStyle = new GUIStyle(ButtonStyle);
            DangerButtonStyle.normal.background = s_txErr;
            DangerButtonStyle.hover.background = MakeFlatTex(Err);
            DangerButtonStyle.normal.textColor = Txt;
            DangerButtonStyle.hover.textColor = Color.black;

            ChipOffStyle = new GUIStyle(ButtonStyle);
            ChipOffStyle.fontSize = 11;
            ChipOffStyle.padding = new RectOffset(6, 6, 3, 3);

            ChipOnStyle = new GUIStyle(AccButtonStyle);
            ChipOnStyle.fontSize = 11;
            ChipOnStyle.padding = new RectOffset(6, 6, 3, 3);

            TextFieldStyle = new GUIStyle(GUI.skin.textField);
            TextFieldStyle.font = font;
            TextFieldStyle.fontSize = 12;
            TextFieldStyle.normal.background = s_txInput;
            TextFieldStyle.focused.background = s_txInputFocus;
            TextFieldStyle.hover.background = s_txInput;
            TextFieldStyle.normal.textColor = Txt;
            TextFieldStyle.focused.textColor = Color.white;
            TextFieldStyle.border = new RectOffset(2, 2, 2, 2);
            TextFieldStyle.padding = new RectOffset(6, 6, 4, 4);

            BadgeOkStyle = new GUIStyle(LabelStyle);
            BadgeOkStyle.fontSize = 11;
            BadgeOkStyle.fontStyle = FontStyle.Bold;
            BadgeOkStyle.normal.background = MakeFlatTex(Hex(0x16382E));
            BadgeOkStyle.normal.textColor = Acc;
            BadgeOkStyle.padding = new RectOffset(6, 6, 2, 2);

            BadgeWarnStyle = new GUIStyle(BadgeOkStyle);
            BadgeWarnStyle.normal.background = s_txWarn;
            BadgeWarnStyle.normal.textColor = Warn;

            BadgeErrStyle = new GUIStyle(BadgeOkStyle);
            BadgeErrStyle.normal.background = s_txErr;
            BadgeErrStyle.normal.textColor = Err;

            ToastOkStyle = new GUIStyle(CapsuleStyle);
            ToastOkStyle.normal.textColor = Acc;
            ToastErrStyle = new GUIStyle(CapsuleStyle);
            ToastErrStyle.normal.textColor = Err;
        }

        public static void BeginCard(string title)
        {
            GUILayout.BeginVertical(CardStyle);
            if (!string.IsNullOrEmpty(title))
            {
                GUILayout.Label(title, HeaderBarStyle);
                GUILayout.Space(4f);
            }
        }

        public static void EndCard()
        {
            GUILayout.EndVertical();
        }

        public static void DrawSolidRect(Rect r, Color c)
        {
            if (s_whiteTex == null) return;
            Color prev = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, s_whiteTex);
            GUI.color = prev;
        }

        public static bool ToggleButton(string text, bool active, params GUILayoutOption[] opts)
        {
            return GUILayout.Button(text, active ? ChipOnStyle : ChipOffStyle, opts);
        }

        public static string LabeledInput(string label, string value, float labelW, float fieldW)
        {
            GUILayout.Label(label, SubLabelStyle, GUILayout.Width(labelW));
            return GUILayout.TextField(value ?? "", TextFieldStyle, GUILayout.Width(fieldW));
        }

        public static void DrawLegendBar(Texture2D gradTex, string leftText, string midText, string rightText)
        {
            if (gradTex == null) return;
            Rect r = GUILayoutUtility.GetRect(120f, 12f, GUILayout.ExpandWidth(true));
            GUI.DrawTexture(r, gradTex, ScaleMode.StretchToFill);
            GUILayout.BeginHorizontal();
            GUILayout.Label(leftText, SubLabelStyle);
            GUILayout.FlexibleSpace();
            GUILayout.Label(midText, SubLabelStyle);
            GUILayout.FlexibleSpace();
            GUILayout.Label(rightText, SubLabelStyle);
            GUILayout.EndHorizontal();
        }

        public static void DisposeResources()
        {
            for (int i = 0; i < s_ownedTextures.Count; i++)
            {
                if (s_ownedTextures[i] != null) UnityEngine.Object.Destroy(s_ownedTextures[i]);
            }
            s_ownedTextures.Clear();
            s_whiteTex = null;
            s_stylesBuilt = false;
        }
    }
}
