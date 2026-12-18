using System;
using System.Drawing;

namespace ONITrainer.Features
{
    // 色标单一真相源：渲染与图例共用同一组断点，杜绝「图例文字与实际着色不一致」。
    internal struct ColorStop
    {
        public float Value;
        public int R, G, B;

        public ColorStop(float value, int r, int g, int b)
        {
            Value = value; R = r; G = g; B = b;
        }
    }

    internal static class OverlayScales
    {
        // 气压（kg/格）：游戏内单格气体质量量级约 0~10 kg
        public static readonly ColorStop[] Pressure = new ColorStop[]
        {
            new ColorStop(0.00f,  18,  26,  54),
            new ColorStop(0.20f,  38,  88, 198),
            new ColorStop(1.00f,  46, 186, 162),
            new ColorStop(2.00f,  88, 218, 110),
            new ColorStop(3.50f, 234, 214,  70),
            new ColorStop(5.00f, 245, 148,  50),
            new ColorStop(10.0f, 240,  68,  70),
        };

        // 温度（℃）：覆盖游戏内常见区间，岩浆/火山等高温段不再全部同色
        public static readonly ColorStop[] Temperature = new ColorStop[]
        {
            new ColorStop(-80f,   28,  38, 118),
            new ColorStop(-40f,   48, 118, 230),
            new ColorStop(0f,     58, 198, 220),
            new ColorStop(22f,    80, 224, 120),
            new ColorStop(45f,   234, 214,  70),
            new ColorStop(80f,   245, 148,  50),
            new ColorStop(150f,  240,  80,  70),
            new ColorStop(400f,  188,  40,  60),
            new ColorStop(1400f, 118,  20,  50),
        };

        // 氧气含量（kg/格，Oxygen + ContaminatedOxygen 合计）。
        // 说明：这是按氧气质量的参考分级，不是游戏原生「可呼吸」判定。
        public static readonly ColorStop[] Oxygen = new ColorStop[]
        {
            new ColorStop(0.00f,  88,  24,  34),
            new ColorStop(0.20f, 198,  58,  60),
            new ColorStop(1.00f, 234, 214,  70),
            new ColorStop(2.00f,  80, 224, 120),
            new ColorStop(4.00f,  58, 198, 240),
        };

        public static Color Eval(ColorStop[] stops, float v)
        {
            if (stops == null || stops.Length == 0) return Color.FromArgb(128, 128, 128);
            if (v <= stops[0].Value) return Color.FromArgb(stops[0].R, stops[0].G, stops[0].B);
            for (int i = 1; i < stops.Length; i++)
            {
                if (v <= stops[i].Value)
                {
                    ColorStop a = stops[i - 1];
                    ColorStop b = stops[i];
                    float span = b.Value - a.Value;
                    float k = span > 1e-6f ? (v - a.Value) / span : 0f;
                    if (k < 0f) k = 0f;
                    if (k > 1f) k = 1f;
                    return Color.FromArgb(
                        (int)(a.R + (b.R - a.R) * k),
                        (int)(a.G + (b.G - a.G) * k),
                        (int)(a.B + (b.B - a.B) * k));
                }
            }
            ColorStop last = stops[stops.Length - 1];
            return Color.FromArgb(last.R, last.G, last.B);
        }

        public static int EvalArgb(ColorStop[] stops, float v)
        {
            Color c = Eval(stops, v);
            return unchecked((int)(0xFF000000u | ((uint)c.R << 16) | ((uint)c.G << 8) | (uint)c.B));
        }

        public static float Min(ColorStop[] stops) { return stops != null && stops.Length > 0 ? stops[0].Value : 0f; }
        public static float Max(ColorStop[] stops) { return stops != null && stops.Length > 0 ? stops[stops.Length - 1].Value : 1f; }
    }
}
