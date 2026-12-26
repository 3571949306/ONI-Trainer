using System;
using System.Collections.Generic;
using System.Globalization;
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
        public static readonly Color AccBg = Hex(0x173B33);
        public static readonly Color AccDark = Hex(0x091310);
        public static readonly Color Magic = Hex(0xB88CFF);
        public static readonly Color MagicBg = Hex(0x2C2142);
        public static readonly Color MagicBorder = Hex(0x6F50A6);
        public static readonly Color MagicText = Hex(0xE2D2FF);
        public static readonly Color Txt = Hex(0xF2F5F8);
        public static readonly Color Sub = Hex(0x99A3B2);
        public static readonly Color Warn = Hex(0xF2C45B);
        public static readonly Color Err = Hex(0xF0747B);
        public static readonly Color Border = Hex(0x343C4A);

        public static bool FontLoadedFromOs { get; private set; }
        static Font s_font;
        static bool s_fontInitAttempted;
        static readonly List<Texture2D> s_ownedTextures = new List<Texture2D>();
        static Texture2D s_whiteTex;
        static Texture2D s_circleTex;
        static Texture2D s_txBg, s_txBgAlpha, s_txBgPurple, s_txCard, s_txCardHead, s_txInput, s_txInputFocus;
        static Texture2D s_txBtn, s_txBtnHover, s_txBtnActive;
        static Texture2D s_txAcc, s_txAccHover, s_txErr, s_txErrHover;
        static Texture2D s_txMagic, s_txMagicHover;
        static Texture2D s_txPillOn, s_txPillOff, s_txPillHover;
        static Texture2D s_txSwitchOn, s_txSwitchOff, s_txSwitchDim;
        static Texture2D s_txCheckOn, s_txCheckOff;
        static Texture2D s_txLogBg, s_txTitleBar;

        public static GUIStyle WindowStyle;
        public static GUIStyle FloatingWindowStyle;
        public static GUIStyle FloatingPurpleWindowStyle;
        public static GUIStyle CapsuleStyle;
        public static GUIStyle CardStyle;
        public static GUIStyle HeaderBarStyle;
        public static GUIStyle BrandTitleStyle;
        public static GUIStyle LabelStyle;
        public static GUIStyle BoldLabelStyle;
        public static GUIStyle CapsuleLabelStyle;
        public static GUIStyle DragGripStyle;
        public static GUIStyle SubLabelStyle;
        public static GUIStyle TitleStyle;
        public static GUIStyle ButtonStyle;
        public static GUIStyle AccButtonStyle;
        public static GUIStyle DangerButtonStyle;
        public static GUIStyle MagicButtonStyle;
        public static GUIStyle ChipOffStyle;
        public static GUIStyle ChipOnStyle;
        public static GUIStyle SpeedChipOffStyle;
        public static GUIStyle SpeedChipOnStyle;
        public static GUIStyle SpeedActionOffStyle;
        public static GUIStyle SpeedActionOnStyle;
        public static GUIStyle SpeedActionEnOffStyle;
        public static GUIStyle SpeedActionEnOnStyle;
        public static GUIStyle PillTabOnStyle;
        public static GUIStyle PillTabOffStyle;
        public static GUIStyle TextFieldStyle;
        public static GUIStyle LogBoxStyle;
        public static GUIStyle BadgeNeutralStyle;
        public static GUIStyle BadgeOkStyle;
        public static GUIStyle BadgeWarnStyle;
        public static GUIStyle BadgeErrStyle;
        public static GUIStyle BadgeMagicStyle;
        public static Texture2D MiniIconTex;
        public static Texture2D MiniIconHoverTex;
        public static GUIStyle ToastOkStyle;
        public static GUIStyle ToastErrStyle;
        public static GUIStyle MiniIconWindowStyle;
        public static GUIStyle MiniIconLabelStyle;
        public static GUIStyle TooltipStyle;
        public static GUIStyle NavRailOnStyle;
        public static GUIStyle NavRailOffStyle;
        public static GUIStyle TableHeadStyle;
        public static GUIStyle TableHeadRightStyle;
        public static GUIStyle TableCellStyle;
        public static GUIStyle TableCellBoldStyle;
        public static GUIStyle TableCellRightStyle;
        public static GUIStyle TableCellSubStyle;
        public static GUIStyle QuickSlotStyle;

        static bool s_stylesBuilt;
        static int s_resizeWinId = -1;
        static Vector2 s_resizeStartMouse;
        static Vector2 s_resizeStartSize;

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

        static Texture2D MakeRoundedTex(int size, float radius, Color fill, Color border, float borderThickness)
        {
            Texture2D t = new Texture2D(size, size, TextureFormat.RGBA32, false);
            t.hideFlags = HideFlags.HideAndDontSave;
            t.wrapMode = TextureWrapMode.Clamp;
            t.filterMode = FilterMode.Bilinear;
            Color32[] px = new Color32[size * size];
            float half = size * 0.5f;
            float bx = half - radius - 0.5f;
            float by = half - radius - 0.5f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = Math.Abs(x + 0.5f - half) - bx;
                    float dy = Math.Abs(y + 0.5f - half) - by;
                    float ox = Math.Max(dx, 0f);
                    float oy = Math.Max(dy, 0f);
                    float dist = (float)Math.Sqrt(ox * ox + oy * oy) + Math.Min(Math.Max(dx, dy), 0f) - radius;

                    float outerAlpha = Mathf.Clamp01(0.5f - dist);
                    Color col = fill;
                    if (borderThickness > 0.01f)
                    {
                        float borderMix = Mathf.Clamp01(dist + borderThickness + 0.5f);
                        col = Color.Lerp(fill, border, borderMix);
                    }
                    col.a *= outerAlpha;
                    px[y * size + x] = col;
                }
            }
            t.SetPixels32(px);
            t.Apply(false, false);
            s_ownedTextures.Add(t);
            return t;
        }

        static Texture2D MakeCircleTex(int size)
        {
            Texture2D t = new Texture2D(size, size, TextureFormat.RGBA32, false);
            t.hideFlags = HideFlags.HideAndDontSave;
            t.wrapMode = TextureWrapMode.Clamp;
            t.filterMode = FilterMode.Bilinear;
            Color32[] px = new Color32[size * size];
            float half = size * 0.5f;
            float r = half - 0.7f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x + 0.5f - half;
                    float dy = y + 0.5f - half;
                    float d = (float)Math.Sqrt(dx * dx + dy * dy) - r;
                    float a = Mathf.Clamp01(0.5f - d);
                    px[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }
            t.SetPixels32(px);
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
            RectOffset b8 = new RectOffset(8, 8, 8, 8);
            RectOffset b7 = new RectOffset(7, 7, 7, 7);

            s_whiteTex = MakeFlatTex(Color.white);
            s_circleTex = MakeCircleTex(24);
            s_txBg = MakeRoundedTex(24, 7f, new Color(0.067f, 0.075f, 0.094f, 0.96f), new Color(0.21f, 0.84f, 0.64f, 0.52f), 1.2f);
            s_txBgAlpha = MakeRoundedTex(24, 7f, new Color(0.067f, 0.075f, 0.094f, 0.93f), new Color(0.21f, 0.84f, 0.64f, 0.42f), 1.1f);
            s_txBgPurple = MakeRoundedTex(24, 7f, new Color(0.072f, 0.068f, 0.105f, 0.95f), new Color(0.72f, 0.55f, 1.0f, 0.60f), 1.2f);
            s_txCard = MakeRoundedTex(24, 7f, Card, Border, 1.0f);
            s_txCardHead = MakeRoundedTex(24, 5f, Hex(0x162426), new Color(0.21f, 0.84f, 0.64f, 0.25f), 0.8f);
            s_txTitleBar = MakeFlatTex(Hex(0x181C24));
            s_txLogBg = MakeRoundedTex(24, 5f, Bg, Border, 1.0f);
            s_txInput = MakeRoundedTex(24, 5f, Input, Hex(0x3D4658), 1.0f);
            s_txInputFocus = MakeRoundedTex(24, 5f, Hex(0x2B3340), Acc, 1.2f);
            s_txBtn = MakeRoundedTex(24, 5f, Hex(0x2A3140), Border, 1.0f);
            s_txBtnHover = MakeRoundedTex(24, 5f, Hex(0x363F52), AccHover, 1.1f);
            s_txBtnActive = MakeRoundedTex(24, 5f, Hex(0x1C212C), Acc, 1.2f);
            s_txAcc = MakeRoundedTex(24, 5f, Acc, AccHover, 1.0f);
            s_txAccHover = MakeRoundedTex(24, 5f, AccHover, Color.white, 1.0f);
            s_txErr = MakeRoundedTex(24, 5f, Hex(0x471E24), Err, 1.0f);
            s_txErrHover = MakeRoundedTex(24, 5f, Err, Color.white, 1.0f);
            s_txMagic = MakeRoundedTex(24, 5f, MagicBg, MagicBorder, 1.1f);
            s_txMagicHover = MakeRoundedTex(24, 5f, Hex(0x3C2D5A), Magic, 1.2f);
            s_txPillOn = MakeRoundedTex(24, 6f, Hex(0x16241F), Acc, 1.2f);
            s_txPillOff = MakeRoundedTex(24, 6f, Hex(0x191D24), Hex(0x2A3240), 1.0f);
            s_txPillHover = MakeRoundedTex(24, 6f, Hex(0x212733), Hex(0x3F4B61), 1.0f);
            s_txSwitchOn = MakeRoundedTex(20, 9f, Acc, AccHover, 0.8f);
            s_txSwitchOff = MakeRoundedTex(20, 9f, Hex(0x3A4353), Hex(0x4D586B), 0.8f);
            s_txSwitchDim = MakeRoundedTex(20, 9f, Hex(0x252B36), Hex(0x343C4A), 0.8f);
            s_txCheckOn = MakeRoundedTex(16, 4f, Acc, AccHover, 1.0f);
            s_txCheckOff = MakeRoundedTex(16, 4f, Input, Hex(0x454F61), 1.0f);

            WindowStyle = new GUIStyle(GUI.skin.window);
            WindowStyle.font = font;
            WindowStyle.fontSize = 12;
            WindowStyle.fontStyle = FontStyle.Bold;
            WindowStyle.normal.background = s_txBg;
            WindowStyle.onNormal.background = s_txBg;
            WindowStyle.normal.textColor = Acc;
            WindowStyle.onNormal.textColor = Acc;
            WindowStyle.border = b8;
            WindowStyle.padding = new RectOffset(10, 10, 8, 10);
            WindowStyle.contentOffset = Vector2.zero;

            FloatingWindowStyle = new GUIStyle(WindowStyle);
            FloatingWindowStyle.normal.background = s_txBgAlpha;
            FloatingWindowStyle.onNormal.background = s_txBgAlpha;
            FloatingWindowStyle.padding = new RectOffset(10, 10, 8, 10);

            FloatingPurpleWindowStyle = new GUIStyle(FloatingWindowStyle);
            FloatingPurpleWindowStyle.normal.background = s_txBgPurple;
            FloatingPurpleWindowStyle.onNormal.background = s_txBgPurple;

            CapsuleStyle = new GUIStyle(GUI.skin.box);
            CapsuleStyle.font = font;
            CapsuleStyle.fontSize = 12;
            CapsuleStyle.normal.background = s_txBgAlpha;
            CapsuleStyle.normal.textColor = Txt;
            CapsuleStyle.border = b8;
            CapsuleStyle.padding = new RectOffset(8, 8, 5, 5);

            CardStyle = new GUIStyle(GUI.skin.box);
            CardStyle.font = font;
            CardStyle.normal.background = s_txCard;
            CardStyle.normal.textColor = Txt;
            CardStyle.border = b8;
            CardStyle.padding = new RectOffset(10, 10, 8, 8);
            CardStyle.margin = new RectOffset(3, 3, 3, 5);

            HeaderBarStyle = new GUIStyle(GUI.skin.label);
            HeaderBarStyle.font = font;
            HeaderBarStyle.fontSize = 12;
            HeaderBarStyle.fontStyle = FontStyle.Bold;
            HeaderBarStyle.normal.background = s_txCardHead;
            HeaderBarStyle.normal.textColor = Acc;
            HeaderBarStyle.border = b7;
            HeaderBarStyle.padding = new RectOffset(8, 8, 4, 4);

            LabelStyle = new GUIStyle(GUI.skin.label);
            LabelStyle.font = font;
            LabelStyle.fontSize = 12;
            LabelStyle.normal.textColor = Txt;
            LabelStyle.wordWrap = true;

            BoldLabelStyle = new GUIStyle(LabelStyle);
            BoldLabelStyle.fontStyle = FontStyle.Bold;

            BrandTitleStyle = new GUIStyle(BoldLabelStyle);
            BrandTitleStyle.fontSize = 15;
            BrandTitleStyle.wordWrap = false;
            BrandTitleStyle.normal.textColor = Acc;

            SubLabelStyle = new GUIStyle(LabelStyle);
            SubLabelStyle.fontSize = 11;
            SubLabelStyle.normal.textColor = Sub;

            CapsuleLabelStyle = new GUIStyle(BoldLabelStyle);
            CapsuleLabelStyle.wordWrap = false;
            CapsuleLabelStyle.alignment = TextAnchor.MiddleLeft;
            CapsuleLabelStyle.clipping = TextClipping.Clip;
            CapsuleLabelStyle.margin = new RectOffset(2, 4, 0, 0);

            DragGripStyle = new GUIStyle(SubLabelStyle);
            DragGripStyle.font = font;
            DragGripStyle.wordWrap = false;
            DragGripStyle.alignment = TextAnchor.MiddleCenter;
            DragGripStyle.fontSize = 12;
            DragGripStyle.normal.textColor = Sub;
            DragGripStyle.margin = new RectOffset(0, 2, 0, 0);

            TitleStyle = new GUIStyle(LabelStyle);
            TitleStyle.fontSize = 14;
            TitleStyle.fontStyle = FontStyle.Bold;
            TitleStyle.wordWrap = false;
            TitleStyle.normal.textColor = Acc;

            ButtonStyle = new GUIStyle(GUI.skin.button);
            ButtonStyle.font = font;
            ButtonStyle.fontSize = 12;
            ButtonStyle.fontStyle = FontStyle.Bold;
            ButtonStyle.normal.background = s_txBtn;
            ButtonStyle.hover.background = s_txBtnHover;
            ButtonStyle.active.background = s_txBtnActive;
            ButtonStyle.normal.textColor = Txt;
            ButtonStyle.hover.textColor = Color.white;
            ButtonStyle.active.textColor = Acc;
            ButtonStyle.border = b7;
            ButtonStyle.padding = new RectOffset(9, 9, 4, 4);

            AccButtonStyle = new GUIStyle(ButtonStyle);
            AccButtonStyle.normal.background = s_txAcc;
            AccButtonStyle.hover.background = s_txAccHover;
            AccButtonStyle.active.background = s_txAcc;
            AccButtonStyle.normal.textColor = AccDark;
            AccButtonStyle.hover.textColor = AccDark;
            AccButtonStyle.active.textColor = AccDark;

            DangerButtonStyle = new GUIStyle(ButtonStyle);
            DangerButtonStyle.normal.background = s_txErr;
            DangerButtonStyle.hover.background = s_txErrHover;
            DangerButtonStyle.normal.textColor = Txt;
            DangerButtonStyle.hover.textColor = Color.black;

            MagicButtonStyle = new GUIStyle(ButtonStyle);
            MagicButtonStyle.normal.background = s_txMagic;
            MagicButtonStyle.hover.background = s_txMagicHover;
            MagicButtonStyle.active.background = s_txMagic;
            MagicButtonStyle.normal.textColor = MagicText;
            MagicButtonStyle.hover.textColor = Color.white;
            MagicButtonStyle.active.textColor = Magic;

            ChipOffStyle = new GUIStyle(ButtonStyle);
            ChipOffStyle.fontSize = 11;
            ChipOffStyle.fontStyle = FontStyle.Normal;
            ChipOffStyle.padding = new RectOffset(7, 7, 3, 3);

            ChipOnStyle = new GUIStyle(AccButtonStyle);
            ChipOnStyle.fontSize = 11;
            ChipOnStyle.fontStyle = FontStyle.Bold;
            ChipOnStyle.padding = new RectOffset(7, 7, 3, 3);

            SpeedChipOffStyle = new GUIStyle(ChipOffStyle);
            SpeedChipOffStyle.wordWrap = false;
            SpeedChipOffStyle.padding = new RectOffset(2, 2, 3, 3);
            SpeedChipOffStyle.margin = new RectOffset(1, 1, 2, 2);

            SpeedChipOnStyle = new GUIStyle(ChipOnStyle);
            SpeedChipOnStyle.wordWrap = false;
            SpeedChipOnStyle.padding = new RectOffset(2, 2, 3, 3);
            SpeedChipOnStyle.margin = new RectOffset(1, 1, 2, 2);

            SpeedActionOffStyle = new GUIStyle(ChipOffStyle);
            SpeedActionOffStyle.wordWrap = false;
            SpeedActionOffStyle.padding = new RectOffset(5, 5, 3, 3);
            SpeedActionOffStyle.margin = new RectOffset(2, 2, 2, 2);

            SpeedActionOnStyle = new GUIStyle(ChipOnStyle);
            SpeedActionOnStyle.wordWrap = false;
            SpeedActionOnStyle.padding = new RectOffset(5, 5, 3, 3);
            SpeedActionOnStyle.margin = new RectOffset(2, 2, 2, 2);

            SpeedActionEnOffStyle = new GUIStyle(SpeedActionOffStyle);
            SpeedActionEnOffStyle.fontSize = 10;
            SpeedActionEnOffStyle.padding = new RectOffset(4, 4, 3, 3);

            SpeedActionEnOnStyle = new GUIStyle(SpeedActionOnStyle);
            SpeedActionEnOnStyle.fontSize = 10;
            SpeedActionEnOnStyle.padding = new RectOffset(4, 4, 3, 3);

            PillTabOnStyle = new GUIStyle(ButtonStyle);
            PillTabOnStyle.fontSize = 12;
            PillTabOnStyle.fontStyle = FontStyle.Bold;
            PillTabOnStyle.normal.background = s_txPillOn;
            PillTabOnStyle.hover.background = s_txPillOn;
            PillTabOnStyle.active.background = s_txPillOn;
            PillTabOnStyle.normal.textColor = Acc;
            PillTabOnStyle.hover.textColor = AccHover;
            PillTabOnStyle.active.textColor = Acc;
            PillTabOnStyle.border = b7;

            PillTabOffStyle = new GUIStyle(ButtonStyle);
            PillTabOffStyle.fontSize = 12;
            PillTabOffStyle.fontStyle = FontStyle.Bold;
            PillTabOffStyle.normal.background = s_txPillOff;
            PillTabOffStyle.hover.background = s_txPillHover;
            PillTabOffStyle.active.background = s_txPillOn;
            PillTabOffStyle.normal.textColor = Sub;
            PillTabOffStyle.hover.textColor = Txt;
            PillTabOffStyle.active.textColor = Acc;
            PillTabOffStyle.border = b7;

            TextFieldStyle = new GUIStyle(GUI.skin.textField);
            TextFieldStyle.font = font;
            TextFieldStyle.fontSize = 12;
            TextFieldStyle.normal.background = s_txInput;
            TextFieldStyle.focused.background = s_txInputFocus;
            TextFieldStyle.hover.background = s_txInput;
            TextFieldStyle.normal.textColor = Txt;
            TextFieldStyle.focused.textColor = Color.white;
            TextFieldStyle.border = b7;
            TextFieldStyle.padding = new RectOffset(6, 6, 4, 4);

            LogBoxStyle = new GUIStyle(GUI.skin.box);
            LogBoxStyle.normal.background = s_txLogBg;
            LogBoxStyle.border = b7;
            LogBoxStyle.padding = new RectOffset(6, 6, 4, 4);

            BadgeNeutralStyle = new GUIStyle(LabelStyle);
            BadgeNeutralStyle.fontSize = 11;
            BadgeNeutralStyle.fontStyle = FontStyle.Bold;
            BadgeNeutralStyle.wordWrap = false;
            BadgeNeutralStyle.alignment = TextAnchor.MiddleCenter;
            BadgeNeutralStyle.normal.background = MakeRoundedTex(20, 5f, Input, Border, 1.0f);
            BadgeNeutralStyle.normal.textColor = Sub;
            BadgeNeutralStyle.border = b7;
            BadgeNeutralStyle.padding = new RectOffset(7, 7, 2, 2);

            BadgeOkStyle = new GUIStyle(BadgeNeutralStyle);
            BadgeOkStyle.normal.background = MakeRoundedTex(20, 5f, AccBg, Hex(0x2A6B59), 1.0f);
            BadgeOkStyle.normal.textColor = Acc;

            BadgeWarnStyle = new GUIStyle(BadgeNeutralStyle);
            BadgeWarnStyle.normal.background = MakeRoundedTex(20, 5f, Hex(0x362D16), Hex(0x7A5F22), 1.0f);
            BadgeWarnStyle.normal.textColor = Warn;

            BadgeErrStyle = new GUIStyle(BadgeNeutralStyle);
            BadgeErrStyle.normal.background = MakeRoundedTex(20, 5f, Hex(0x3A1B20), Err, 1.0f);
            BadgeErrStyle.normal.textColor = Err;

            BadgeMagicStyle = new GUIStyle(BadgeNeutralStyle);
            BadgeMagicStyle.normal.background = MakeRoundedTex(20, 5f, MagicBg, MagicBorder, 1.0f);
            BadgeMagicStyle.normal.textColor = MagicText;

            MiniIconTex = MakeRoundedTex(48, 13f, new Color(0.085f, 0.105f, 0.135f, 0.94f), Acc, 1.8f);
            MiniIconHoverTex = MakeRoundedTex(48, 13f, new Color(0.115f, 0.165f, 0.190f, 0.98f), AccHover, 2.2f);

            MiniIconWindowStyle = new GUIStyle();
            MiniIconWindowStyle.padding = new RectOffset(0, 0, 0, 0);
            MiniIconWindowStyle.margin = new RectOffset(0, 0, 0, 0);
            MiniIconWindowStyle.border = new RectOffset(0, 0, 0, 0);

            MiniIconLabelStyle = new GUIStyle(BoldLabelStyle);
            MiniIconLabelStyle.fontSize = 12;
            MiniIconLabelStyle.wordWrap = false;
            MiniIconLabelStyle.alignment = TextAnchor.MiddleCenter;
            MiniIconLabelStyle.normal.textColor = Acc;
            MiniIconLabelStyle.padding = new RectOffset(0, 0, 0, 0);
            MiniIconLabelStyle.margin = new RectOffset(0, 0, 0, 0);

            TooltipStyle = new GUIStyle(CapsuleStyle);
            TooltipStyle.fontSize = 11;
            TooltipStyle.wordWrap = false;
            TooltipStyle.alignment = TextAnchor.MiddleCenter;
            TooltipStyle.normal.textColor = Txt;
            TooltipStyle.padding = new RectOffset(8, 8, 4, 4);

            ToastOkStyle = new GUIStyle(CapsuleStyle);
            ToastOkStyle.normal.textColor = Acc;
            ToastErrStyle = new GUIStyle(CapsuleStyle);
            ToastErrStyle.normal.textColor = Err;

            NavRailOnStyle = new GUIStyle(PillTabOnStyle);
            NavRailOnStyle.alignment = TextAnchor.MiddleLeft;
            NavRailOnStyle.wordWrap = false;
            NavRailOnStyle.padding = new RectOffset(10, 8, 8, 8);

            NavRailOffStyle = new GUIStyle(PillTabOffStyle);
            NavRailOffStyle.alignment = TextAnchor.MiddleLeft;
            NavRailOffStyle.wordWrap = false;
            NavRailOffStyle.padding = new RectOffset(10, 8, 8, 8);

            TableHeadStyle = new GUIStyle(SubLabelStyle);
            TableHeadStyle.fontStyle = FontStyle.Bold;
            TableHeadStyle.wordWrap = false;
            TableHeadStyle.clipping = TextClipping.Clip;
            TableHeadStyle.alignment = TextAnchor.MiddleLeft;

            TableHeadRightStyle = new GUIStyle(TableHeadStyle);
            TableHeadRightStyle.alignment = TextAnchor.MiddleRight;

            TableCellStyle = new GUIStyle(LabelStyle);
            TableCellStyle.fontSize = 12;
            TableCellStyle.wordWrap = false;
            TableCellStyle.clipping = TextClipping.Clip;
            TableCellStyle.alignment = TextAnchor.MiddleLeft;

            TableCellBoldStyle = new GUIStyle(TableCellStyle);
            TableCellBoldStyle.fontStyle = FontStyle.Bold;

            TableCellRightStyle = new GUIStyle(TableCellStyle);
            TableCellRightStyle.fontSize = 11;
            TableCellRightStyle.alignment = TextAnchor.MiddleRight;

            TableCellSubStyle = new GUIStyle(TableCellStyle);
            TableCellSubStyle.fontSize = 11;
            TableCellSubStyle.normal.textColor = Sub;

            QuickSlotStyle = new GUIStyle(ChipOffStyle);
            QuickSlotStyle.wordWrap = false;
            QuickSlotStyle.clipping = TextClipping.Clip;
            QuickSlotStyle.alignment = TextAnchor.MiddleCenter;
            QuickSlotStyle.padding = new RectOffset(4, 4, 3, 3);
            QuickSlotStyle.margin = new RectOffset(2, 2, 2, 2);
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

        public static void DrawCircle(Rect r, Color c)
        {
            Texture2D tx = s_circleTex != null ? s_circleTex : s_whiteTex;
            if (tx == null) return;
            Color prev = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, tx);
            GUI.color = prev;
        }

        public static bool ToggleButton(string text, bool active, params GUILayoutOption[] opts)
        {
            return GUILayout.Button(text, active ? ChipOnStyle : ChipOffStyle, opts);
        }

        public static void DrawBadge(string text, int tone, params GUILayoutOption[] opts)
        {
            GUIStyle st = BadgeNeutralStyle;
            if (tone == 1) st = BadgeOkStyle;
            else if (tone == 2) st = BadgeWarnStyle;
            else if (tone == 3) st = BadgeErrStyle;
            else if (tone == 4) st = BadgeMagicStyle;
            GUILayout.Label(text ?? "", st, opts);
        }

        public static int DrawPillTabs(int selected, string[] tabs, float height)
        {
            if (tabs == null || tabs.Length == 0) return selected;
            int next = selected;
            GUILayout.BeginHorizontal();
            for (int i = 0; i < tabs.Length; i++)
            {
                if (i > 0) GUILayout.Space(4f);
                if (GUILayout.Button(tabs[i], i == selected ? PillTabOnStyle : PillTabOffStyle, GUILayout.Height(height)))
                    next = i;
            }
            GUILayout.EndHorizontal();
            return next;
        }

        public static bool DrawSwitch(bool on, float width, float height)
        {
            Rect r = GUILayoutUtility.GetRect(width, height, GUILayout.Width(width), GUILayout.Height(height));
            Texture2D track = !GUI.enabled ? s_txSwitchDim : (on ? s_txSwitchOn : s_txSwitchOff);
            if (track != null)
                GUI.DrawTexture(r, track, ScaleMode.StretchToFill);
            float knob = Math.Max(8f, height - 6f);
            float inset = 3f;
            float kx = on ? (r.xMax - knob - inset) : (r.x + inset);
            DrawCircle(new Rect(kx, r.y + inset, knob, knob), GUI.enabled ? Hex(0xF7FAFC) : Hex(0xA8B0BC));
            Event ev = Event.current;
            if (GUI.enabled && ev != null && ev.type == EventType.MouseDown && ev.button == 0 && r.Contains(ev.mousePosition))
            {
                ev.Use();
                return !on;
            }
            return on;
        }

        public static bool DrawCheck(bool value, string label, params GUILayoutOption[] opts)
        {
            GUILayout.BeginHorizontal(opts);
            Rect boxR = GUILayoutUtility.GetRect(16f, 22f, GUILayout.Width(16f), GUILayout.Height(22f));
            Rect sq = new Rect(boxR.x, boxR.y + 3f, 16f, 16f);
            Texture2D tx = value ? s_txCheckOn : s_txCheckOff;
            if (tx != null) GUI.DrawTexture(sq, tx);
            if (value)
            {
                Color prev = GUI.contentColor;
                GUI.contentColor = GUI.enabled ? Hex(0x0B221B) : Hex(0x4A5560);
                GUIStyle ck = new GUIStyle(BoldLabelStyle);
                ck.fontSize = 11;
                ck.alignment = TextAnchor.MiddleCenter;
                ck.wordWrap = false;
                ck.padding = new RectOffset(0, 0, 0, 0);
                ck.margin = new RectOffset(0, 0, 0, 0);
                GUI.Label(sq, "✓", ck);
                GUI.contentColor = prev;
            }
            Rect lblR = GUILayoutUtility.GetRect(new GUIContent(label ?? ""), LabelStyle, GUILayout.ExpandWidth(false), GUILayout.Height(22f));
            GUI.Label(lblR, label ?? "", LabelStyle);
            Rect hit = new Rect(sq.x, Math.Min(sq.y, lblR.y), Math.Max(sq.xMax, lblR.xMax) - sq.x, Math.Max(sq.height, lblR.height));
            GUILayout.EndHorizontal();

            Event ev = Event.current;
            if (GUI.enabled && ev != null && ev.type == EventType.MouseDown && ev.button == 0 && hit.Contains(ev.mousePosition))
            {
                ev.Use();
                return !value;
            }
            return value;
        }

        public static float DrawFlatSlider(float value, float min, float max, float width)
        {
            Rect r = width > 0f
                ? GUILayoutUtility.GetRect(width, 22f, GUILayout.Width(width), GUILayout.Height(22f))
                : GUILayoutUtility.GetRect(100f, 22f, GUILayout.ExpandWidth(true), GUILayout.Height(22f));
            int cid = GUIUtility.GetControlID(FocusType.Passive);
            float pad = 7f;
            float trackW = Math.Max(8f, r.width - pad * 2f);
            float cy = r.y + r.height * 0.5f;
            float span = Math.Max(1e-5f, max - min);
            float frac = Mathf.Clamp01((value - min) / span);
            float thumbX = r.x + pad + frac * trackW;

            DrawSolidRect(new Rect(r.x + pad, cy - 2.5f, trackW, 5f), Hex(0x2E323E));
            if (frac > 0.001f)
                DrawSolidRect(new Rect(r.x + pad, cy - 2.5f, Math.Max(2f, thumbX - (r.x + pad)), 5f), GUI.enabled ? Acc : Hex(0x4E5A68));
            DrawCircle(new Rect(thumbX - 6f, cy - 6f, 12f, 12f), GUI.enabled ? AccHover : Sub);

            Event ev = Event.current;
            if (GUI.enabled && ev != null)
            {
                if (ev.type == EventType.MouseDown && ev.button == 0 && r.Contains(ev.mousePosition))
                {
                    GUIUtility.hotControl = cid;
                    frac = Mathf.Clamp01((ev.mousePosition.x - (r.x + pad)) / trackW);
                    value = min + frac * span;
                    ev.Use();
                }
                else if (ev.type == EventType.MouseDrag && GUIUtility.hotControl == cid)
                {
                    frac = Mathf.Clamp01((ev.mousePosition.x - (r.x + pad)) / trackW);
                    value = min + frac * span;
                    ev.Use();
                }
                else if (ev.type == EventType.MouseUp && GUIUtility.hotControl == cid)
                {
                    GUIUtility.hotControl = 0;
                    ev.Use();
                }
            }
            return value;
        }

        public static bool DrawNumStepper(ref string textBuf, float min, float max, float step, string fmt, float fieldW)
        {
            bool changed = false;
            float cur = min;
            if (!float.TryParse((textBuf ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out cur))
                cur = min;
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("−", ChipOffStyle, GUILayout.Width(22f), GUILayout.Height(22f)))
            {
                float nv = Math.Max(min, Math.Min(max, cur - step));
                textBuf = nv.ToString(fmt, CultureInfo.InvariantCulture);
                changed = true;
            }
            string edited = GUILayout.TextField(textBuf ?? "", TextFieldStyle, GUILayout.Width(fieldW), GUILayout.Height(22f));
            if (edited != textBuf)
            {
                textBuf = edited;
                float parsed;
                if (float.TryParse(edited.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out parsed) && parsed >= min && parsed <= max)
                    changed = true;
            }
            if (GUILayout.Button("+", ChipOffStyle, GUILayout.Width(22f), GUILayout.Height(22f)))
            {
                float nv = Math.Max(min, Math.Min(max, cur + step));
                textBuf = nv.ToString(fmt, CultureInfo.InvariantCulture);
                changed = true;
            }
            GUILayout.EndHorizontal();
            return changed;
        }

        public static void DrawFloatingHeader(string title, string subtitle, bool accentPurple, ref bool shaded, out bool closed)
        {
            closed = false;
            Color accent = accentPurple ? Magic : Acc;
            Rect bar = GUILayoutUtility.GetRect(100f, 30f, GUILayout.ExpandWidth(true), GUILayout.Height(30f));
            DrawSolidRect(bar, Hex(0x181C24));
            DrawSolidRect(new Rect(bar.x, bar.y, 4f, bar.height), accent);

            GUIStyle tStyle = new GUIStyle(BoldLabelStyle);
            tStyle.fontSize = 13;
            tStyle.wordWrap = false;
            tStyle.alignment = TextAnchor.MiddleLeft;
            tStyle.normal.textColor = accent;
            float titleW = Math.Min(bar.width - 78f, tStyle.CalcSize(new GUIContent(title ?? "")).x + 8f);
            GUI.Label(new Rect(bar.x + 12f, bar.y, Math.Max(40f, titleW), bar.height), title ?? "", tStyle);

            if (!string.IsNullOrEmpty(subtitle) && bar.width > titleW + 170f)
            {
                GUIStyle sStyle = new GUIStyle(SubLabelStyle);
                sStyle.wordWrap = false;
                sStyle.alignment = TextAnchor.MiddleLeft;
                sStyle.clipping = TextClipping.Clip;
                GUI.Label(new Rect(bar.x + 14f + titleW, bar.y, Math.Max(20f, bar.width - titleW - 86f), bar.height), subtitle, sStyle);
            }

            Rect shadeBtn = new Rect(bar.xMax - 56f, bar.y + 4f, 24f, 22f);
            Rect closeBtn = new Rect(bar.xMax - 28f, bar.y + 4f, 24f, 22f);
            if (GUI.Button(shadeBtn, shaded ? "□" : "−", ChipOffStyle))
                shaded = !shaded;
            if (GUI.Button(closeBtn, "×", DangerButtonStyle))
                closed = true;

            GUILayout.Space(4f);
            GUI.DragWindow(new Rect(0f, 0f, Math.Max(60f, bar.width - 58f), 32f));
        }

        public static bool DrawResizeGrip(ref Rect winRect, int winId, float minW, float minH, float maxW, float maxH)
        {
            Rect grip = new Rect(winRect.width - 18f, winRect.height - 18f, 16f, 16f);
            GUIStyle gs = new GUIStyle(SubLabelStyle);
            gs.alignment = TextAnchor.LowerRight;
            gs.fontSize = 11;
            gs.normal.textColor = (s_resizeWinId == winId) ? Acc : Hex(0x616D82);
            GUI.Label(grip, "◢", gs);

            Event ev = Event.current;
            bool resized = false;
            if (ev != null)
            {
                Vector2 scr = GUIUtility.GUIToScreenPoint(ev.mousePosition);
                if (ev.type == EventType.MouseDown && ev.button == 0 && grip.Contains(ev.mousePosition))
                {
                    s_resizeWinId = winId;
                    s_resizeStartMouse = scr;
                    s_resizeStartSize = new Vector2(winRect.width, winRect.height);
                    ev.Use();
                }
                else if (s_resizeWinId == winId && ev.type == EventType.MouseDrag)
                {
                    Vector2 delta = scr - s_resizeStartMouse;
                    float nw = Mathf.Clamp(s_resizeStartSize.x + delta.x, minW, maxW);
                    float nh = Mathf.Clamp(s_resizeStartSize.y + delta.y, minH, maxH);
                    if (Math.Abs(nw - winRect.width) > 0.5f || Math.Abs(nh - winRect.height) > 0.5f)
                    {
                        winRect.width = nw;
                        winRect.height = nh;
                        resized = true;
                    }
                    ev.Use();
                }
                else if (s_resizeWinId == winId && ev.type == EventType.MouseUp)
                {
                    s_resizeWinId = -1;
                    ev.Use();
                }
            }
            return resized;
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
            s_circleTex = null;
            MiniIconTex = null;
            MiniIconHoverTex = null;
            s_stylesBuilt = false;
        }
    }
}
