using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using UnityEngine;

namespace ONITrainerMod
{
    public enum ModGasViewMode
    {
        ByElement = 0,
        ByPressure = 1,
        ByTemperature = 2,
        ByOxygen = 3
    }

    public enum ModMapViewMode
    {
        ElementColor = 0,
        Temperature = 1,
        RevealFog = 2
    }

    public enum ModPreviewViewMode
    {
        ElementColor = 0,
        ZoneBiome = 1,
        Temperature = 2
    }

    public sealed class ModInfoCardData
    {
        public int WorldId;
        public int CellX, CellY;
        public string WorldName = "";
        public string ElementName = "";
        public int ElementState;
        public float MassKg;
        public float TempC;
        public string GermName = "";
        public int GermCount;
        public int Lux;
        public float Rads;
        public string BuildingName = "";
        public string BuildingOp = "";
        public string BuildingPower = "";
        public string[] StorageItems = new string[0];
        public string LogicInfo = "";
        public string[] Entities = new string[0];
        public string RoomName = "";
        public int RoomCells;

        public static ModInfoCardData Parse(string resp)
        {
            if (string.IsNullOrEmpty(resp)) return null;
            string body = resp.StartsWith("OK ", StringComparison.Ordinal) ? resp.Substring(3) : resp;
            if (!body.StartsWith("infocard|", StringComparison.Ordinal)) return null;
            string[] cols = body.Split('|');
            if (cols.Length < 19) return null;

            ModInfoCardData d = new ModInfoCardData();
            int.TryParse(cols[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out d.WorldId);
            string[] xy = cols[2].Split(',');
            if (xy.Length >= 2)
            {
                int.TryParse(xy[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out d.CellX);
                int.TryParse(xy[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out d.CellY);
            }
            d.WorldName = cols[3];
            d.ElementName = cols[4];
            int.TryParse(cols[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out d.ElementState);
            float.TryParse(cols[6], NumberStyles.Float, CultureInfo.InvariantCulture, out d.MassKg);
            float.TryParse(cols[7], NumberStyles.Float, CultureInfo.InvariantCulture, out d.TempC);
            d.GermName = cols[8];
            int.TryParse(cols[9], NumberStyles.Integer, CultureInfo.InvariantCulture, out d.GermCount);
            int.TryParse(cols[10], NumberStyles.Integer, CultureInfo.InvariantCulture, out d.Lux);
            float.TryParse(cols[11], NumberStyles.Float, CultureInfo.InvariantCulture, out d.Rads);
            d.BuildingName = cols[12];
            d.BuildingOp = cols[14];
            d.BuildingPower = cols[15];
            d.StorageItems = string.IsNullOrEmpty(cols[16]) ? new string[0] : cols[16].Split(new char[] { '^' }, StringSplitOptions.RemoveEmptyEntries);
            d.LogicInfo = cols[17];
            d.Entities = string.IsNullOrEmpty(cols[18]) ? new string[0] : cols[18].Split(new char[] { '^' }, StringSplitOptions.RemoveEmptyEntries);
            if (cols.Length > 19) d.RoomName = cols[19];
            if (cols.Length > 20) int.TryParse(cols[20], NumberStyles.Integer, CultureInfo.InvariantCulture, out d.RoomCells);
            return d;
        }
    }

    public sealed class ModOverlayWorldSummary
    {
        public int Id;
        public string Name = "";
        public int Width;
        public int Height;
    }

    public sealed class ModOverlayElementEntry
    {
        public string Id = "";
        public string Name = "";
        public byte State;
        public byte R, G, B;
    }

    public sealed class ModGasTotalEntry
    {
        public ushort ElemIdx;
        public string ElemId = "";
        public string ElemName = "";
        public float TotalKg;
        public byte R, G, B;
        public bool IsLiquid;
    }

    public sealed class ModGasSnapshot
    {
        public int WorldId;
        public string WorldName = "";
        public int OffX, OffY, WorldW, WorldH;
        public int Step, SampleW, SampleH;
        public readonly List<ModOverlayWorldSummary> Worlds = new List<ModOverlayWorldSummary>();
        public readonly List<ModOverlayElementEntry> Palette = new List<ModOverlayElementEntry>();
        public byte[] Kind = new byte[0];
        public ushort[] ElemIdx = new ushort[0];
        public float[] Mass = new float[0];
        public float[] TempC = new float[0];
        public readonly List<ModGasTotalEntry> Totals = new List<ModGasTotalEntry>();
        public readonly List<ModGasTotalEntry> LiquidTotals = new List<ModGasTotalEntry>();
        readonly HashSet<ushort> _oxygenSet = new HashSet<ushort>();

        public bool IsOxygen(ushort idx) { return _oxygenSet.Contains(idx); }

        public static ModGasSnapshot Read(string path)
        {
            byte[] raw = File.ReadAllBytes(path);
            using (MemoryStream ms = new MemoryStream(raw))
            using (BinaryReader br = new BinaryReader(ms, Encoding.UTF8))
            {
                byte[] magic = br.ReadBytes(4);
                if (magic.Length != 4 || magic[0] != 'O' || magic[1] != 'N' || magic[2] != 'I' || magic[3] != 'G') return null;
                int ver = br.ReadInt32();
                if (ver != 1 && ver != 2) return null;

                ModGasSnapshot s = new ModGasSnapshot
                {
                    WorldId = br.ReadInt32(),
                    WorldName = br.ReadString(),
                    OffX = br.ReadInt32(),
                    OffY = br.ReadInt32(),
                    WorldW = br.ReadInt32(),
                    WorldH = br.ReadInt32(),
                    Step = br.ReadInt32(),
                    SampleW = br.ReadInt32(),
                    SampleH = br.ReadInt32()
                };
                int wc = br.ReadInt32();
                for (int i = 0; i < wc; i++)
                    s.Worlds.Add(new ModOverlayWorldSummary { Id = br.ReadInt32(), Name = br.ReadString(), Width = br.ReadInt32(), Height = br.ReadInt32() });
                int pc = br.ReadInt32();
                for (int i = 0; i < pc; i++)
                {
                    ModOverlayElementEntry pe = new ModOverlayElementEntry
                    {
                        Id = br.ReadString(),
                        Name = br.ReadString(),
                        State = br.ReadByte(),
                        R = br.ReadByte(),
                        G = br.ReadByte(),
                        B = br.ReadByte()
                    };
                    if (string.Equals(pe.Id, "Oxygen", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(pe.Id, "ContaminatedOxygen", StringComparison.OrdinalIgnoreCase))
                        s._oxygenSet.Add((ushort)i);
                    s.Palette.Add(pe);
                }
                int n = s.SampleW * s.SampleH;
                s.Kind = new byte[n];
                s.ElemIdx = new ushort[n];
                s.Mass = new float[n];
                s.TempC = new float[n];
                for (int i = 0; i < n; i++)
                {
                    s.Kind[i] = br.ReadByte();
                    s.ElemIdx[i] = br.ReadUInt16();
                    s.Mass[i] = br.ReadSingle();
                    s.TempC[i] = br.ReadSingle();
                }
                int tc = br.ReadInt32();
                for (int i = 0; i < tc; i++)
                {
                    ushort ei = br.ReadUInt16();
                    float kg = br.ReadSingle();
                    s.Totals.Add(MakeTotal(s, ei, kg, false));
                }
                s.Totals.Sort((a, b) => b.TotalKg.CompareTo(a.TotalKg));
                if (ver >= 2)
                {
                    int lc = br.ReadInt32();
                    for (int i = 0; i < lc; i++)
                    {
                        ushort ei = br.ReadUInt16();
                        float kg = br.ReadSingle();
                        s.LiquidTotals.Add(MakeTotal(s, ei, kg, true));
                    }
                    s.LiquidTotals.Sort((a, b) => b.TotalKg.CompareTo(a.TotalKg));
                }
                return s;
            }
        }

        static ModGasTotalEntry MakeTotal(ModGasSnapshot s, ushort ei, float kg, bool liquid)
        {
            ModOverlayElementEntry pe = ei < s.Palette.Count ? s.Palette[ei] : null;
            return new ModGasTotalEntry
            {
                ElemIdx = ei,
                ElemId = pe != null ? pe.Id : ("E" + ei),
                ElemName = pe != null ? pe.Name : ((liquid ? ModL10n.T("液体#", "Liquid#") : ModL10n.T("气体#", "Gas#")) + ei),
                TotalKg = kg,
                R = pe != null ? pe.R : (byte)140,
                G = pe != null ? pe.G : (byte)200,
                B = pe != null ? pe.B : (byte)255,
                IsLiquid = liquid
            };
        }

        public void RenderToTexture(ModGasViewMode mode, string filterElemId, ref Texture2D tex)
        {
            if (SampleW <= 0 || SampleH <= 0) return;
            tex = ModTextureHelper.EnsureTexture(tex, SampleW, SampleH);
            Color32[] px = new Color32[SampleW * SampleH];
            bool hasFilter = !string.IsNullOrEmpty(filterElemId);
            bool filterGasOnly = hasFilter && mode == ModGasViewMode.ByElement;

            // ONIG stores bottom-to-top rows (sy=0 is bottom); Texture2D.SetPixels32 expects bottom-to-top!
            for (int i = 0; i < px.Length; i++)
            {
                byte k = Kind[i];
                if (k == 0) px[i] = new Color32(6, 7, 9, 255);
                else if (k == 1) px[i] = new Color32(27, 32, 48, 255);
                else
                {
                    ushort ei = ElemIdx[i];
                    ModOverlayElementEntry pal = ei < Palette.Count ? Palette[ei] : null;
                    bool isGas = k == 2;
                    bool isLiq = k == 4;
                    bool isSol = k == 3;
                    if (hasFilter && (pal == null || !string.Equals(pal.Id, filterElemId, StringComparison.OrdinalIgnoreCase)))
                    {
                        px[i] = (filterGasOnly || isGas) ? new Color32(26, 30, 40, 255) : ScaledPal(pal, isLiq ? 0.55f : 0.35f, isLiq);
                    }
                    else if (isGas && mode == ModGasViewMode.ByPressure) px[i] = ModOverlayScales.EvalColor32(ModOverlayScales.Pressure, Mass[i]);
                    else if (isGas && mode == ModGasViewMode.ByTemperature) px[i] = ModOverlayScales.EvalColor32(ModOverlayScales.Temperature, TempC[i]);
                    else if (isGas && mode == ModGasViewMode.ByOxygen) px[i] = IsOxygen(ei) ? ModOverlayScales.EvalColor32(ModOverlayScales.Oxygen, Mass[i]) : new Color32(26, 30, 40, 255);
                    else if (isLiq) px[i] = ScaledPal(pal, 1f, true);
                    else if (isSol) px[i] = ScaledPal(pal, 0.42f, false);
                    else
                    {
                        byte r = pal != null ? pal.R : (byte)130;
                        byte g = pal != null ? pal.G : (byte)200;
                        byte b = pal != null ? pal.B : (byte)255;
                        float boost = Math.Max(0.45f, Math.Min(1.25f, 0.45f + Mass[i] / 2.2f));
                        px[i] = new Color32(ClampByte(r * boost), ClampByte(g * boost), ClampByte(b * boost), 255);
                    }
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, false);
        }

        static Color32 ScaledPal(ModOverlayElementEntry pal, float gain, bool liq)
        {
            byte r = pal != null ? pal.R : (byte)(liq ? 60 : 70);
            byte g = pal != null ? pal.G : (byte)(liq ? 110 : 74);
            byte b = pal != null ? pal.B : (byte)(liq ? 190 : 86);
            return new Color32(ClampByte(r * gain), ClampByte(g * gain), ClampByte(b * gain), 255);
        }

        static byte ClampByte(float v) { return (byte)(v <= 0f ? 0 : (v >= 255f ? 255 : (int)v)); }
    }

    public sealed class ModMapMarker
    {
        public string Name = "";
        public int X, Y;
        public bool IsBionic;
    }

    public sealed class ModMapSnapshot
    {
        public int WorldId;
        public string WorldName = "";
        public int OffX, OffY, WorldW, WorldH;
        public int Step, SampleW, SampleH, BuildingCount;
        public readonly List<ModOverlayWorldSummary> Worlds = new List<ModOverlayWorldSummary>();
        public readonly List<ModOverlayElementEntry> Palette = new List<ModOverlayElementEntry>();
        public byte[] Revealed = new byte[0];
        public byte[] State = new byte[0];
        public byte[] R = new byte[0];
        public byte[] G = new byte[0];
        public byte[] B = new byte[0];
        public float[] TempC = new float[0];
        public ushort[] ElemIdx = new ushort[0];
        public float[] Mass = new float[0];
        public readonly List<ModMapMarker> Geysers = new List<ModMapMarker>();
        public readonly List<ModMapMarker> Dupes = new List<ModMapMarker>();

        public static ModMapSnapshot Read(string path)
        {
            byte[] raw = File.ReadAllBytes(path);
            using (MemoryStream ms = new MemoryStream(raw))
            using (BinaryReader br = new BinaryReader(ms, Encoding.UTF8))
            {
                byte[] magic = br.ReadBytes(4);
                if (magic.Length != 4 || magic[0] != 'O' || magic[1] != 'N' || magic[2] != 'I' || magic[3] != 'M') return null;
                int ver = br.ReadInt32();
                if (ver != 1 && ver != 2) return null;

                ModMapSnapshot s = new ModMapSnapshot
                {
                    WorldId = br.ReadInt32(),
                    WorldName = br.ReadString(),
                    OffX = br.ReadInt32(),
                    OffY = br.ReadInt32(),
                    WorldW = br.ReadInt32(),
                    WorldH = br.ReadInt32(),
                    Step = br.ReadInt32(),
                    SampleW = br.ReadInt32(),
                    SampleH = br.ReadInt32(),
                    BuildingCount = br.ReadInt32()
                };
                int wc = br.ReadInt32();
                for (int i = 0; i < wc; i++)
                    s.Worlds.Add(new ModOverlayWorldSummary { Id = br.ReadInt32(), Name = br.ReadString(), Width = br.ReadInt32(), Height = br.ReadInt32() });
                if (ver >= 2)
                {
                    int pc = br.ReadInt32();
                    for (int i = 0; i < pc; i++)
                        s.Palette.Add(new ModOverlayElementEntry { Id = br.ReadString(), Name = br.ReadString(), State = br.ReadByte(), R = br.ReadByte(), G = br.ReadByte(), B = br.ReadByte() });
                }
                int n = s.SampleW * s.SampleH;
                s.Revealed = new byte[n];
                s.State = new byte[n];
                s.R = new byte[n];
                s.G = new byte[n];
                s.B = new byte[n];
                s.TempC = new float[n];
                bool hasElem = false;
                if (ver >= 2)
                {
                    hasElem = br.ReadByte() != 0;
                    if (hasElem) { s.ElemIdx = new ushort[n]; s.Mass = new float[n]; }
                }
                for (int i = 0; i < n; i++)
                {
                    s.Revealed[i] = br.ReadByte();
                    s.State[i] = br.ReadByte();
                    s.R[i] = br.ReadByte();
                    s.G[i] = br.ReadByte();
                    s.B[i] = br.ReadByte();
                    s.TempC[i] = br.ReadSingle();
                    if (hasElem) { s.ElemIdx[i] = br.ReadUInt16(); s.Mass[i] = br.ReadSingle(); }
                }
                int gc = br.ReadInt32();
                for (int i = 0; i < gc; i++)
                {
                    br.ReadInt32();
                    s.Geysers.Add(new ModMapMarker { Name = br.ReadString(), X = br.ReadInt32(), Y = br.ReadInt32() });
                }
                int dc = br.ReadInt32();
                for (int i = 0; i < dc; i++)
                {
                    s.Dupes.Add(new ModMapMarker { Name = br.ReadString(), IsBionic = br.ReadByte() != 0, X = br.ReadInt32(), Y = br.ReadInt32() });
                }
                return s;
            }
        }

        public void RenderToTexture(ModMapViewMode mode, bool showDupes, bool showGeysers, ref Texture2D tex)
        {
            if (SampleW <= 0 || SampleH <= 0) return;
            tex = ModTextureHelper.EnsureTexture(tex, SampleW, SampleH);
            Color32[] px = new Color32[SampleW * SampleH];
            for (int i = 0; i < px.Length; i++)
            {
                bool vis = Revealed[i] != 0;
                if (!vis && mode != ModMapViewMode.RevealFog) px[i] = new Color32(12, 14, 20, 255);
                else if (mode == ModMapViewMode.Temperature) px[i] = State[i] == 0 ? new Color32(20, 24, 32, 255) : ModOverlayScales.EvalColor32(ModOverlayScales.Temperature, TempC[i]);
                else
                {
                    int r = R[i], g = G[i], b = B[i];
                    if (State[i] == 0) { r = 18; g = 21; b = 29; }
                    else if (!vis) { r = (r * 7) / 10; g = (g * 7) / 10; b = Math.Min(255, (b * 8) / 10 + 18); }
                    px[i] = new Color32((byte)r, (byte)g, (byte)b, 255);
                }
            }
            int step = Math.Max(1, Step);
            if (showGeysers)
            {
                Color32 cG = new Color32(242, 196, 91, 255);
                for (int i = 0; i < Geysers.Count; i++)
                    ModTextureHelper.PlotMarker(px, SampleW, SampleH, Geysers[i].X / step, Geysers[i].Y / step, 2, cG, new Color32(0, 0, 0, 255));
            }
            if (showDupes)
            {
                Color32 cNorm = new Color32(54, 214, 164, 255);
                Color32 cBio = new Color32(95, 190, 255, 255);
                for (int i = 0; i < Dupes.Count; i++)
                    ModTextureHelper.PlotMarker(px, SampleW, SampleH, Dupes[i].X / step, Dupes[i].Y / step, 1, Dupes[i].IsBionic ? cBio : cNorm, new Color32(0, 0, 0, 255));
            }
            tex.SetPixels32(px);
            tex.Apply(false, false);
        }
    }

    public sealed class ModAutoPoint
    {
        public int X, Y;
        public bool IsRibbon;
        public int Value;
        public string Name = "";
    }

    public sealed class ModAutoNet
    {
        public int NetId;
        public int OutputValue;
        public int BitsUsed;
        public bool Overloaded;
        public int WireCount;
        public string AnomalyCode = "";
        public string AnomalyText = "";
        public readonly List<ModAutoPoint> Wires = new List<ModAutoPoint>();
        public readonly List<ModAutoPoint> Senders = new List<ModAutoPoint>();
        public readonly List<ModAutoPoint> Receivers = new List<ModAutoPoint>();
    }

    public sealed class ModAutoSnapshot
    {
        public int WorldId;
        public string WorldName = "";
        public int OffX, OffY, WorldW, WorldH;
        public readonly List<ModOverlayWorldSummary> Worlds = new List<ModOverlayWorldSummary>();
        public readonly List<ModAutoNet> Networks = new List<ModAutoNet>();

        public static ModAutoSnapshot Read(string path)
        {
            byte[] raw = File.ReadAllBytes(path);
            using (MemoryStream ms = new MemoryStream(raw))
            using (BinaryReader br = new BinaryReader(ms, Encoding.UTF8))
            {
                byte[] magic = br.ReadBytes(4);
                if (magic.Length != 4 || magic[0] != 'O' || magic[1] != 'N' || magic[2] != 'I' || magic[3] != 'A') return null;
                if (br.ReadInt32() != 1) return null;

                ModAutoSnapshot s = new ModAutoSnapshot
                {
                    WorldId = br.ReadInt32(),
                    WorldName = br.ReadString(),
                    OffX = br.ReadInt32(),
                    OffY = br.ReadInt32(),
                    WorldW = br.ReadInt32(),
                    WorldH = br.ReadInt32()
                };
                int wc = br.ReadInt32();
                for (int i = 0; i < wc; i++)
                    s.Worlds.Add(new ModOverlayWorldSummary { Id = br.ReadInt32(), Name = br.ReadString(), Width = br.ReadInt32(), Height = br.ReadInt32() });
                int nc = br.ReadInt32();
                for (int i = 0; i < nc; i++)
                {
                    ModAutoNet n = new ModAutoNet
                    {
                        NetId = br.ReadInt32(),
                        OutputValue = br.ReadInt32(),
                        BitsUsed = br.ReadInt32(),
                        Overloaded = br.ReadByte() != 0,
                        WireCount = br.ReadInt32()
                    };
                    int wCnt = br.ReadInt32();
                    for (int k = 0; k < wCnt; k++) n.Wires.Add(new ModAutoPoint { X = br.ReadInt32(), Y = br.ReadInt32(), IsRibbon = br.ReadByte() != 0 });
                    int sCnt = br.ReadInt32();
                    for (int k = 0; k < sCnt; k++) n.Senders.Add(new ModAutoPoint { X = br.ReadInt32(), Y = br.ReadInt32(), Value = br.ReadInt32(), Name = br.ReadString() });
                    int rCnt = br.ReadInt32();
                    for (int k = 0; k < rCnt; k++) n.Receivers.Add(new ModAutoPoint { X = br.ReadInt32(), Y = br.ReadInt32(), Name = br.ReadString() });

                    if (n.Overloaded) { n.AnomalyCode = "OVERLOADED"; n.AnomalyText = ModL10n.T("信号线过载", "Overloaded"); }
                    else if (n.Senders.Count == 0 && n.Receivers.Count > 0) { n.AnomalyCode = "NO_SENDER"; n.AnomalyText = ModL10n.T("缺信号输入源", "No Sender"); }
                    else if (n.Senders.Count > 0 && n.Receivers.Count == 0 && n.WireCount > 0) { n.AnomalyCode = "NO_RECEIVER"; n.AnomalyText = ModL10n.T("信号线悬空", "No Receiver"); }
                    else if (n.Senders.Count > 1)
                    {
                        bool hasAct = false, hasZ = false;
                        for (int k = 0; k < n.Senders.Count; k++) { if (n.Senders[k].Value > 0) hasAct = true; else hasZ = true; }
                        if (hasAct && hasZ) { n.AnomalyCode = "MULTI_SENDER_MIX"; n.AnomalyText = ModL10n.T("多输出端冲突", "Multi-Sender Mix"); }
                    }
                    s.Networks.Add(n);
                }
                return s;
            }
        }

        public void RenderToTexture(int highlightNetId, bool onlyAnomalies, int hoverNetId, ref Texture2D tex)
        {
            if (WorldW <= 0 || WorldH <= 0) return;
            tex = ModTextureHelper.EnsureTexture(tex, WorldW, WorldH);
            Color32[] px = new Color32[WorldW * WorldH];
            Color32 bg = new Color32(14, 17, 24, 255);
            for (int i = 0; i < px.Length; i++) px[i] = bg;

            Color32 cGreen = new Color32(44, 230, 155, 255);
            Color32 cRed = new Color32(232, 93, 104, 255);
            Color32 cWarn = new Color32(242, 196, 91, 255);
            Color32 cHi = new Color32(255, 255, 255, 255);

            for (int i = 0; i < Networks.Count; i++)
            {
                ModAutoNet net = Networks[i];
                bool isSel = (net.NetId == highlightNetId || net.NetId == hoverNetId);
                if (onlyAnomalies && string.IsNullOrEmpty(net.AnomalyCode) && !isSel) continue;

                Color32 baseC = net.Overloaded ? cWarn : (net.OutputValue > 0 ? cGreen : cRed);
                for (int w = 0; w < net.Wires.Count; w++)
                {
                    int x = net.Wires[w].X;
                    int y = net.Wires[w].Y;
                    if (x < 0 || x >= WorldW || y < 0 || y >= WorldH) continue;
                    px[y * WorldW + x] = isSel ? cHi : baseC;
                }
                for (int k = 0; k < net.Senders.Count; k++)
                    ModTextureHelper.PlotMarker(px, WorldW, WorldH, net.Senders[k].X, net.Senders[k].Y, 1, cWarn, bg);
                for (int k = 0; k < net.Receivers.Count; k++)
                    ModTextureHelper.PlotMarker(px, WorldW, WorldH, net.Receivers[k].X, net.Receivers[k].Y, 1, new Color32(105, 190, 255, 255), bg);
            }
            tex.SetPixels32(px);
            tex.Apply(false, false);
        }
    }

    public sealed class ModPreviewElement
    {
        public byte R, G, B, State;
        public string Name = "";
    }

    public sealed class ModPreviewPoi
    {
        public string PrefabId = "";
        public string Category = "";
        public string DisplayName = "";
        public int X, Y;
        public bool IsRandomGeyser;
        public bool HasGeyserStats;
        public float AvgYieldGps, EruptRateGps, OutputTempC, EruptSec, IdleSec, ActiveCycles, DormantCycles, Percentile;
        public byte Grade;
        public int DistFromStart;

        public string GradeText
        {
            get
            {
                if (Grade == 1) return "S";
                if (Grade == 2) return "A";
                if (Grade == 3) return "B";
                return Grade == 4 ? "C" : "-";
            }
        }

        public string FormatYieldShort()
        {
            if (!HasGeyserStats) return "";
            if (AvgYieldGps >= 1000f)
                return string.Format(CultureInfo.InvariantCulture, "{0:0.##}kg/s", AvgYieldGps / 1000f);
            return string.Format(CultureInfo.InvariantCulture, "{0:0}g/s", AvgYieldGps);
        }

        public string FormatDetailLine()
        {
            if (!HasGeyserStats)
            {
                return string.Format(CultureInfo.InvariantCulture, "({0},{1}) · {2} {3}",
                    X, Y, ModL10n.T("距起点", "Dist"), DistFromStart);
            }
            string g = Grade > 0 ? string.Format(CultureInfo.InvariantCulture, "[{0} {1:0}%] ", GradeText, Percentile) : "";
            return string.Format(CultureInfo.InvariantCulture,
                "{0}{1} {2:0.#}g/s · {3:0.#}℃ · {4} {5}",
                g, ModL10n.T("均产", "Avg"), AvgYieldGps, OutputTempC,
                ModL10n.T("距", "D"), DistFromStart);
        }
    }

    public sealed class ModMapPreviewData
    {
        public bool IsPoiOnly;
        public string ClusterFilePath = "";
        public int Seed;
        public int WorldIndex;
        public string WorldName = "";
        public int Width, Height, WorldOffsetX, WorldOffsetY, BaseStartX, BaseStartY, ElapsedMs;
        public string TraitsSummary = "";
        public ModPreviewElement[] Elements = new ModPreviewElement[0];
        public ushort[] ElemIdx = new ushort[0];
        public short[] TempDeciC = new short[0];
        public byte[] ZoneType = new byte[0];
        public readonly List<ModPreviewPoi> Pois = new List<ModPreviewPoi>();

        static readonly int[] s_zoneColors = new int[]
        {
            0x6AB4DF, // 0 FrozenWastes
            0x9B72CF, // 1 CrystalCaverns
            0x5E7A45, // 2 BoggyMarsh
            0xC8A86C, // 3 Sandstone
            0x8E4B7C, // 4 ToxicJungle
            0xD4492A, // 5 MagmaCore
            0x363646, // 6 OilField
            0x181B24, // 7 Space
            0x347E9E, // 8 Ocean
            0xA8603C, // 9 Rust
            0x4A9658, // 10 Forest
            0x5CC93C, // 11 Radioactive
            0x628E6E, // 12 Swamp
            0xB8824B, // 13 Wasteland
            0x464B58, // 14 RocketInterior
            0x9A8D5E, // 15 Metallic
            0x847A70, // 16 Barren
            0x6E8058, // 17 Moo
            0x79C2E6, // 18 IceCaves
            0x578696, // 19 CarrotQuarry
            0xC4748E, // 20 SugarWoods
            0x5BA362, // 21 PrehistoricGarden
            0x6E8B98, // 22 PrehistoricRaptor
            0x4F7D5C, // 23 PrehistoricWetlands
            0x2D7A6E, // 24 KelpForest
            0x2E8EB0, // 25 Reef
            0x1F2E4D, // 26 Abyss
            0xD9C28B  // 27 Beach
        };

        static readonly string[] s_zoneNamesZh = new string[]
        {
            "苔原生态", "水晶生态", "湿地生态", "砂岩生态", "丛林生态", "岩浆生态", "油质生态",
            "太空生态", "海洋生态", "铁锈生态", "森林生态", "辐射生态", "沼泽生态", "荒地生态",
            "火箭内部", "金属生态", "岩漠生态", "海牛生态", "冰窟生态", "冷池生态", "花蜜生态",
            "花园生态", "寒羽生态", "险沼生态", "藻林生态", "珊瑚生态", "深渊生态", "沙滩生态"
        };

        static readonly string[] s_zoneNamesEn = new string[]
        {
            "Tundra", "Crystal", "Marsh", "Sandstone", "Jungle", "Magma", "Oil",
            "Space", "Ocean", "Rust", "Forest", "Radioactive", "Swamp", "Wasteland",
            "Rocket", "Metallic", "Barren", "Moo", "Ice Caves", "Cool Pool", "Nectar",
            "Garden", "Raptor", "Wetlands", "Kelp Forest", "Reef", "Abyss", "Beach"
        };

        public static string GetZoneName(byte z)
        {
            if (ModL10n.IsEnglish)
                return z < s_zoneNamesEn.Length ? s_zoneNamesEn[z] : "Unknown";
            return z < s_zoneNamesZh.Length ? s_zoneNamesZh[z] : "未知生态";
        }

        public int CountMatchingPoiRule(string prefabId, int maxDist, float minYieldGps, byte minGrade)
        {
            if (string.IsNullOrEmpty(prefabId)) return 0;
            bool isWild = prefabId.StartsWith("@", StringComparison.Ordinal);
            string wildCat = isWild ? prefabId.Substring(1) : null;
            int cnt = 0;
            for (int i = 0; i < Pois.Count; i++)
            {
                ModPreviewPoi p = Pois[i];
                if (isWild)
                {
                    if (!string.Equals(p.Category, wildCat, StringComparison.OrdinalIgnoreCase)) continue;
                }
                else
                {
                    if (!string.Equals(p.PrefabId, prefabId, StringComparison.OrdinalIgnoreCase)) continue;
                }
                if (maxDist > 0 && p.DistFromStart > maxDist) continue;
                if (minYieldGps > 0f && (!p.HasGeyserStats || p.AvgYieldGps < minYieldGps)) continue;
                if (minGrade > 0 && (!p.HasGeyserStats || p.Grade == 0 || p.Grade > minGrade)) continue;
                cnt++;
            }
            return cnt;
        }

        public bool MatchesPoiRule(string prefabId, bool compareAtMost, int minCount, int maxDist, float minYieldGps, byte minGrade)
        {
            int cnt = CountMatchingPoiRule(prefabId, maxDist, minYieldGps, minGrade);
            return compareAtMost ? (cnt <= minCount) : (cnt >= minCount);
        }

        public static ModMapPreviewData Read(string path)
        {
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                int b0 = fs.ReadByte();
                int b1 = fs.ReadByte();
                fs.Position = 0;
                if (b0 == 0x1F && b1 == 0x8B)
                {
                    using (GZipStream gz = new GZipStream(fs, CompressionMode.Decompress))
                        return ReadStream(gz);
                }
                return ReadStream(fs);
            }
        }

        static ModMapPreviewData ReadStream(Stream stream)
        {
            using (BinaryReader br = new BinaryReader(stream, Encoding.UTF8))
            {
                byte[] magic = br.ReadBytes(4);
                if (magic.Length != 4 || magic[0] != 'O' || magic[1] != 'N' || magic[2] != 'I' || magic[3] != 'P') return null;
                int ver = br.ReadInt32();
                if (ver != 1 && ver != 2 && ver != 3) return null;

                ModMapPreviewData d = new ModMapPreviewData
                {
                    IsPoiOnly = (ver == 3),
                    ClusterFilePath = br.ReadString(),
                    Seed = br.ReadInt32(),
                    WorldIndex = br.ReadInt32(),
                    WorldName = br.ReadString(),
                    Width = br.ReadInt32(),
                    Height = br.ReadInt32(),
                    WorldOffsetX = br.ReadInt32(),
                    WorldOffsetY = br.ReadInt32(),
                    BaseStartX = br.ReadInt32(),
                    BaseStartY = br.ReadInt32(),
                    ElapsedMs = br.ReadInt32(),
                    TraitsSummary = br.ReadString()
                };

                if (ver != 3)
                {
                    int ec = br.ReadInt32();
                    d.Elements = new ModPreviewElement[ec];
                    for (int i = 0; i < ec; i++)
                        d.Elements[i] = new ModPreviewElement { R = br.ReadByte(), G = br.ReadByte(), B = br.ReadByte(), State = br.ReadByte(), Name = br.ReadString() };
                    int total = d.Width * d.Height;
                    d.ElemIdx = new ushort[total];
                    d.TempDeciC = new short[total];
                    for (int i = 0; i < total; i++) d.ElemIdx[i] = br.ReadUInt16();
                    for (int i = 0; i < total; i++) d.TempDeciC[i] = br.ReadInt16();
                    d.ZoneType = br.ReadBytes(total);
                }

                int pc = br.ReadInt32();
                for (int i = 0; i < pc; i++)
                {
                    string pid = br.ReadString();
                    string cat = br.ReadString();
                    string disp = br.ReadString();
                    int px = br.ReadInt32();
                    int py = br.ReadInt32();
                    bool isRand = br.ReadByte() != 0;
                    bool hasStats = false;
                    float avgY = 0f, eruptY = 0f, tempC = 0f, eSec = 0f, iSec = 0f, aCyc = 0f, dCyc = 0f, pct = 0f;
                    byte grade = 0;
                    if (ver >= 2)
                    {
                        hasStats = br.ReadByte() != 0;
                        avgY = br.ReadSingle();
                        eruptY = br.ReadSingle();
                        tempC = br.ReadSingle();
                        eSec = br.ReadSingle();
                        iSec = br.ReadSingle();
                        aCyc = br.ReadSingle();
                        dCyc = br.ReadSingle();
                        grade = br.ReadByte();
                        pct = br.ReadSingle();
                    }
                    int dist = (int)Math.Round(Math.Sqrt((px - d.BaseStartX) * (px - d.BaseStartX) + (py - d.BaseStartY) * (py - d.BaseStartY)));
                    d.Pois.Add(new ModPreviewPoi
                    {
                        PrefabId = pid,
                        Category = cat,
                        DisplayName = string.IsNullOrEmpty(disp) ? pid : disp,
                        X = px,
                        Y = py,
                        IsRandomGeyser = isRand,
                        HasGeyserStats = hasStats,
                        AvgYieldGps = avgY,
                        EruptRateGps = eruptY,
                        OutputTempC = tempC,
                        EruptSec = eSec,
                        IdleSec = iSec,
                        ActiveCycles = aCyc,
                        DormantCycles = dCyc,
                        Grade = grade,
                        Percentile = pct,
                        DistFromStart = dist
                    });
                }
                return d;
            }
        }

        public void RenderToTexture(ModPreviewViewMode mode, ref Texture2D tex)
        {
            if (IsPoiOnly || Width <= 0 || Height <= 0 || ElemIdx.Length != Width * Height) return;
            int w = Width, h = Height;
            tex = ModTextureHelper.EnsureTexture(tex, w, h);
            Color32[] px = new Color32[w * h];
            int elemLen = Elements != null ? Elements.Length : 0;
            bool hasZone = ZoneType != null && ZoneType.Length == w * h;

            for (int y = 0; y < h; y++)
            {
                int row = y * w;
                for (int x = 0; x < w; x++)
                {
                    int i = row + x;
                    if (mode == ModPreviewViewMode.Temperature)
                    {
                        float tc = TempDeciC[i] * 0.1f;
                        ushort eidx = ElemIdx[i];
                        byte st = eidx < elemLen ? Elements[eidx].State : (byte)0;
                        px[i] = st == 0 ? new Color32(22, 24, 32, 255) : ModOverlayScales.EvalColor32(ModOverlayScales.Temperature, tc);
                    }
                    else
                    {
                        ushort ei = ElemIdx[i];
                        byte er = 26, eg = 29, eb = 38, st = 0;
                        if (ei < elemLen)
                        {
                            ModPreviewElement e = Elements[ei];
                            er = e.R; eg = e.G; eb = e.B; st = e.State;
                        }

                        if (mode == ModPreviewViewMode.ElementColor)
                        {
                            if (st == 0) px[i] = new Color32(16, 18, 26, 255);
                            else if (st == 1) px[i] = new Color32((byte)((er * 75 + 20 * 25) / 100), (byte)((eg * 75 + 24 * 25) / 100), (byte)((eb * 75 + 34 * 25) / 100), 255);
                            else if (st == 2) px[i] = new Color32((byte)Math.Min(255, er + 18), (byte)Math.Min(255, eg + 18), (byte)Math.Min(255, eb + 18), 255);
                            else px[i] = new Color32(er, eg, eb, 255);
                        }
                        else
                        {
                            byte z = hasZone ? ZoneType[i] : (byte)3;
                            int zcol = z < s_zoneColors.Length ? s_zoneColors[z] : 0x262B38;
                            byte zr = (byte)((zcol >> 16) & 0xFF);
                            byte zg = (byte)((zcol >> 8) & 0xFF);
                            byte zb = (byte)(zcol & 0xFF);
                            byte rr, gg, bb;
                            if (st == 0)
                            {
                                rr = (byte)((zr * 45 + 14 * 55) / 100);
                                gg = (byte)((zg * 45 + 16 * 55) / 100);
                                bb = (byte)((zb * 45 + 22 * 55) / 100);
                            }
                            else if (st == 1)
                            {
                                rr = (byte)((er * 45 + zr * 55) / 100);
                                gg = (byte)((eg * 45 + zg * 55) / 100);
                                bb = (byte)((eb * 45 + zb * 55) / 100);
                            }
                            else if (st == 2)
                            {
                                rr = (byte)((er * 82 + zr * 18) / 100);
                                gg = (byte)((eg * 82 + zg * 18) / 100);
                                bb = (byte)((eb * 82 + zb * 18) / 100);
                            }
                            else
                            {
                                rr = (byte)((er * 65 + zr * 35) / 100);
                                gg = (byte)((eg * 65 + zg * 35) / 100);
                                bb = (byte)((eb * 65 + zb * 35) / 100);
                            }

                            bool biomeEdge = hasZone && ((y + 1 < h && ZoneType[(y + 1) * w + x] != z) || (x > 0 && ZoneType[i - 1] != z));
                            if (biomeEdge)
                            {
                                rr = (byte)((rr * 80) / 100);
                                gg = (byte)((gg * 80) / 100);
                                bb = (byte)((bb * 80) / 100);
                            }
                            else if (st == 3)
                            {
                                ushort ti = y + 1 < h ? ElemIdx[(y + 1) * w + x] : ei;
                                ushort li = x > 0 ? ElemIdx[i - 1] : ei;
                                ushort bi = y > 0 ? ElemIdx[(y - 1) * w + x] : ei;
                                ushort ri = x + 1 < w ? ElemIdx[i + 1] : ei;
                                byte ts = ti < elemLen ? Elements[ti].State : (byte)0;
                                byte ls = li < elemLen ? Elements[li].State : (byte)0;
                                byte bs = bi < elemLen ? Elements[bi].State : (byte)0;
                                byte rs = ri < elemLen ? Elements[ri].State : (byte)0;
                                if (ts != 3 || ls != 3)
                                {
                                    rr = (byte)Math.Min(255, rr + 14);
                                    gg = (byte)Math.Min(255, gg + 14);
                                    bb = (byte)Math.Min(255, bb + 14);
                                }
                                else if (bs != 3 || rs != 3)
                                {
                                    rr = (byte)((rr * 86) / 100);
                                    gg = (byte)((gg * 86) / 100);
                                    bb = (byte)((bb * 86) / 100);
                                }
                            }
                            px[i] = new Color32(rr, gg, bb, 255);
                        }
                    }
                }
            }
            for (int i = 0; i < Pois.Count; i++)
            {
                ModPreviewPoi p = Pois[i];
                Color32 mc = p.Grade == 1 ? new Color32(54, 214, 164, 255)
                    : (p.Category == "metal_volcano" ? new Color32(255, 160, 72, 255)
                    : (p.Category == "water_geyser" ? new Color32(90, 200, 255, 255)
                    : (p.Category == "gas_geyser" ? new Color32(190, 140, 255, 255)
                    : new Color32(242, 196, 91, 255))));
                ModTextureHelper.PlotMarker(px, w, h, p.X, p.Y, 2, mc, new Color32(0, 0, 0, 255));
            }
            if (BaseStartX > 0 && BaseStartY > 0)
                ModTextureHelper.PlotMarker(px, w, h, BaseStartX, BaseStartY, 3, new Color32(255, 255, 255, 255), new Color32(0, 0, 0, 255));
            tex.SetPixels32(px);
            tex.Apply(false, false);
        }

        public string ComputeLedgerSummary()
        {
            double waterKgS = 0, powerW = 0, metalGS = 0;
            int waterCnt = 0, gasCnt = 0, metalCnt = 0, oilCnt = 0;
            for (int i = 0; i < Pois.Count; i++)
            {
                ModPreviewPoi p = Pois[i];
                if (string.Equals(p.Category, "oil", StringComparison.OrdinalIgnoreCase)) { oilCnt++; continue; }
                if (!p.HasGeyserStats || p.AvgYieldGps <= 0f) continue;
                string pid = (p.PrefabId ?? "").ToLowerInvariant();
                if (string.Equals(p.Category, "water_geyser", StringComparison.OrdinalIgnoreCase) &&
                    !pid.Contains("sulfur") && !pid.Contains("oil_drip"))
                {
                    waterKgS += p.AvgYieldGps * 0.001;
                    waterCnt++;
                }
                else if (string.Equals(p.Category, "gas_geyser", StringComparison.OrdinalIgnoreCase))
                {
                    gasCnt++;
                    if (pid.Contains("methane") || pid.Contains("natural_gas"))
                        powerW += (p.AvgYieldGps / 90.0) * 800.0;
                    else if (pid.Contains("hydrogen"))
                        powerW += (p.AvgYieldGps / 100.0) * 800.0;
                }
                else if (string.Equals(p.Category, "metal_volcano", StringComparison.OrdinalIgnoreCase))
                {
                    metalGS += p.AvgYieldGps;
                    metalCnt++;
                }
            }
            int consDupes = (int)Math.Floor((waterKgS * 888.0 * 0.85) / 100.0);
            int maxDupes = (int)Math.Floor((waterKgS * 888.0) / 100.0);
            return ModL10n.F(
                "总账：数据源 {0} · 供水 {1:0.##} kg/s（{2}座，约养 {3}~{4} 人）· 气泉 {5}（发电 {6:0}W）· 金属火山 {7}（{8:0.#} g/s）· 油井 {9}",
                "Ledger: {0} POIs · Water {1:0.##} kg/s ({2}, ~{3}-{4} Dupes) · Gas {5} ({6:0}W) · Metal {7} ({8:0.#} g/s) · Oil {9}",
                Pois.Count, waterKgS, waterCnt, consDupes, maxDupes, gasCnt, powerW, metalCnt, metalGS, oilCnt);
        }
    }

    public sealed class ModStarmapWorld
    {
        public int Index, X, Y;
        public bool IsStart;
        public string WorldId = "";
        public string WorldName = "";
    }

    public sealed class ModStarmapPoi
    {
        public int Q, R;
        public string PrefabId = "";
        public string DisplayName = "";
    }

    public sealed class ModStarmapData
    {
        public string ClusterPath = "";
        public int Seed;
        public int NumRings;
        public int StartX, StartY;
        public readonly List<ModStarmapWorld> Worlds = new List<ModStarmapWorld>();
        public readonly List<ModStarmapPoi> Pois = new List<ModStarmapPoi>();

        public static ModStarmapData Read(string path)
        {
            if (!File.Exists(path)) return null;
            string[] lines = File.ReadAllLines(path, Encoding.UTF8);
            if (lines.Length < 4 || lines[0].Trim() != "ONIS1") return null;
            ModStarmapData d = new ModStarmapData();
            for (int i = 1; i < lines.Length; i++)
            {
                string ln = lines[i].Trim();
                if (ln.Length == 0) continue;
                string[] p = ln.Split('\t');
                if (p.Length < 2) continue;
                if (p[0] == "CLUSTER") d.ClusterPath = p[1];
                else if (p[0] == "SEED") int.TryParse(p[1], out d.Seed);
                else if (p[0] == "RINGS") int.TryParse(p[1], out d.NumRings);
                else if (p[0] == "WORLD" && p.Length >= 7)
                {
                    ModStarmapWorld w = new ModStarmapWorld
                    {
                        Index = int.Parse(p[1], CultureInfo.InvariantCulture),
                        X = int.Parse(p[2], CultureInfo.InvariantCulture),
                        Y = int.Parse(p[3], CultureInfo.InvariantCulture),
                        IsStart = p[4] == "1",
                        WorldId = p[5],
                        WorldName = p[6]
                    };
                    if (w.IsStart) { d.StartX = w.X; d.StartY = w.Y; }
                    d.Worlds.Add(w);
                }
                else if (p[0] == "POI" && p.Length >= 5)
                {
                    d.Pois.Add(new ModStarmapPoi
                    {
                        Q = int.Parse(p[1], CultureInfo.InvariantCulture),
                        R = int.Parse(p[2], CultureInfo.InvariantCulture),
                        PrefabId = p[3],
                        DisplayName = p[4]
                    });
                }
            }
            return d;
        }

        public void RenderToTexture(ref Texture2D tex)
        {
            int sz = 360;
            tex = ModTextureHelper.EnsureTexture(tex, sz, sz);
            Color32[] px = new Color32[sz * sz];
            Color32 bg = new Color32(14, 17, 24, 255);
            for (int i = 0; i < px.Length; i++) px[i] = bg;

            int rings = Math.Max(3, NumRings);
            float hexScale = (sz * 0.40f) / (rings * 1.75f);
            float cx = sz * 0.5f, cy = sz * 0.5f;

            for (int i = 0; i < Pois.Count; i++)
            {
                float pxX = cx + hexScale * (1.73205f * (Pois[i].Q + Pois[i].R * 0.5f));
                float pxY = cy + hexScale * (1.5f * Pois[i].R);
                ModTextureHelper.PlotMarker(px, sz, sz, (int)pxX, (int)pxY, 3, new Color32(242, 196, 91, 255), bg);
            }
            for (int i = 0; i < Worlds.Count; i++)
            {
                ModStarmapWorld w = Worlds[i];
                float pxX = cx + hexScale * (1.73205f * (w.X + w.Y * 0.5f));
                float pxY = cy + hexScale * (1.5f * w.Y);
                Color32 c = w.IsStart ? new Color32(54, 214, 164, 255) : new Color32(95, 190, 255, 255);
                ModTextureHelper.PlotMarker(px, sz, sz, (int)pxX, (int)pxY, w.IsStart ? 7 : 5, c, new Color32(255, 255, 255, 255));
            }
            tex.SetPixels32(px);
            tex.Apply(false, false);
        }
    }

    public sealed class ModTextureCanvasState
    {
        public float Zoom = 1f;
        public Vector2 Pan = Vector2.zero;
        public bool HoverValid;
        public int HoverSampleX;
        public int HoverSampleY;
        bool _dragging;
        Vector2 _lastDragPos;
        double _lastClickAt;

        public void Reset()
        {
            Zoom = 1f;
            Pan = Vector2.zero;
            HoverValid = false;
        }

        public bool DrawAndHandle(Rect viewRect, Texture2D tex, int texW, int texH, out int clickedX, out int clickedY)
        {
            clickedX = -1;
            clickedY = -1;
            ModUiTheme.DrawSolidRect(viewRect, new Color(0.04f, 0.05f, 0.07f, 1f));
            if (tex == null || texW <= 0 || texH <= 0) return false;

            float baseScale = Math.Min((viewRect.width - 8f) / texW, (viewRect.height - 8f) / texH);
            if (baseScale <= 0.01f) baseScale = 0.01f;
            float drawW = texW * baseScale * Zoom;
            float drawH = texH * baseScale * Zoom;
            Rect drawRect = new Rect(
                viewRect.x + (viewRect.width - drawW) * 0.5f + Pan.x,
                viewRect.y + (viewRect.height - drawH) * 0.5f + Pan.y,
                drawW, drawH);

            GUI.BeginGroup(viewRect);
            Rect localDraw = new Rect(drawRect.x - viewRect.x, drawRect.y - viewRect.y, drawRect.width, drawRect.height);
            GUI.DrawTexture(localDraw, tex, ScaleMode.StretchToFill);
            GUI.EndGroup();

            Event ev = Event.current;
            bool inside = viewRect.Contains(ev.mousePosition);
            HoverValid = false;
            if (inside && drawRect.Contains(ev.mousePosition))
            {
                float nx = (ev.mousePosition.x - drawRect.x) / Math.Max(1f, drawRect.width);
                float ny = 1f - (ev.mousePosition.y - drawRect.y) / Math.Max(1f, drawRect.height);
                HoverSampleX = Math.Max(0, Math.Min(texW - 1, (int)(nx * texW)));
                HoverSampleY = Math.Max(0, Math.Min(texH - 1, (int)(ny * texH)));
                HoverValid = true;
            }

            if (inside && ev.type == EventType.ScrollWheel)
            {
                float factor = ev.delta.y < 0 ? 1.18f : (1f / 1.18f);
                Zoom = Math.Max(0.5f, Math.Min(8f, Zoom * factor));
                ev.Use();
            }
            else if (inside && ev.type == EventType.MouseDown && ev.button == 0)
            {
                double now = Time.realtimeSinceStartup;
                if (ev.clickCount >= 2 || (now - _lastClickAt < 0.32 && HoverValid))
                {
                    clickedX = HoverSampleX;
                    clickedY = HoverSampleY;
                    _lastClickAt = 0;
                    ev.Use();
                    return clickedX >= 0;
                }
                _lastClickAt = now;
                _dragging = true;
                _lastDragPos = ev.mousePosition;
                ev.Use();
            }
            else if (_dragging && ev.type == EventType.MouseDrag)
            {
                Pan += ev.mousePosition - _lastDragPos;
                _lastDragPos = ev.mousePosition;
                ev.Use();
            }
            else if (_dragging && ev.type == EventType.MouseUp)
            {
                _dragging = false;
            }
            return false;
        }
    }

    public static class ModTextureHelper
    {
        public static Texture2D EnsureTexture(Texture2D existing, int w, int h)
        {
            if (existing != null && existing.width == w && existing.height == h) return existing;
            if (existing != null) UnityEngine.Object.Destroy(existing);
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;
            return tex;
        }

        public static void PlotMarker(Color32[] px, int w, int h, int cx, int cy, int radius, Color32 fill, Color32 border)
        {
            for (int dy = -radius - 1; dy <= radius + 1; dy++)
            {
                int y = cy + dy;
                if (y < 0 || y >= h) continue;
                for (int dx = -radius - 1; dx <= radius + 1; dx++)
                {
                    int x = cx + dx;
                    if (x < 0 || x >= w) continue;
                    int d2 = dx * dx + dy * dy;
                    if (d2 <= radius * radius) px[y * w + x] = fill;
                    else if (d2 <= (radius + 1) * (radius + 1)) px[y * w + x] = border;
                }
            }
        }
    }

    public sealed class ModTechItemInfo
    {
        public string Id = "";
        public string Name = "";
        public string DlcTag = "";
    }

    public sealed class ModResearchTypeInfo
    {
        public string Id = "";
        public string Name = "";
        public Color Color = new Color(0.56f, 0.64f, 0.90f, 1f);
    }

    public sealed class ModTechNodeRow
    {
        public string Id = "";
        public string Name = "";
        public string Category = "";
        public int Tier;
        public float X, Y, W = 208f, H = 128f;
        public bool Complete;
        public bool Active;
        public bool Target;
        public readonly List<string> RequiredIds = new List<string>();
        public readonly List<string> UnlockedItems = new List<string>();
        public readonly List<ModTechItemInfo> UnlockedItemList = new List<ModTechItemInfo>();
        public readonly Dictionary<string, float> Costs = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, float> Progress = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);

        public string DisplayName()
        {
            return ModTechCatalog.TechName(Id, Name);
        }
    }

    public sealed class ModTechCategoryRow
    {
        public string Id = "";
        public string Name = "";
        public float X, Y;
    }

    public sealed class ModTechGraphData
    {
        public string DlcMode = "exp1";
        public readonly List<ModTechCategoryRow> Categories = new List<ModTechCategoryRow>();
        public readonly Dictionary<string, ModResearchTypeInfo> ResearchTypesById = new Dictionary<string, ModResearchTypeInfo>(StringComparer.OrdinalIgnoreCase);
        public readonly List<ModTechNodeRow> Nodes = new List<ModTechNodeRow>();
        public readonly Dictionary<string, ModTechNodeRow> ById = new Dictionary<string, ModTechNodeRow>(StringComparer.OrdinalIgnoreCase);

        public static ModTechGraphData Parse(string raw)
        {
            ModTechGraphData g = new ModTechGraphData();
            if (string.IsNullOrEmpty(raw)) return g;
            string[] lines = raw.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string[] cols = lines[i].Split('\t');
                if (cols.Length == 0) continue;
                if (cols[0] == "META")
                {
                    for (int k = 1; k < cols.Length; k++)
                    {
                        int eq = cols[k].IndexOf('=');
                        if (eq <= 0) continue;
                        string mk = cols[k].Substring(0, eq).Trim();
                        string mv = cols[k].Substring(eq + 1).Trim();
                        if (string.Equals(mk, "dlc", StringComparison.OrdinalIgnoreCase)) g.DlcMode = string.Equals(mv, "base", StringComparison.OrdinalIgnoreCase) ? "base" : "exp1";
                    }
                }
                else if (cols[0] == "RTYPE" && cols.Length >= 4)
                {
                    Color col = ModUiTheme.Hex(0x8FA4E6);
                    int rgb;
                    if (int.TryParse(cols[3].Trim(), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out rgb))
                        col = ModUiTheme.Hex(rgb & 0xFFFFFF);
                    ModResearchTypeInfo rt = new ModResearchTypeInfo { Id = cols[1].Trim(), Name = cols[2].Trim(), Color = col };
                    if (!string.IsNullOrEmpty(rt.Id) && !g.ResearchTypesById.ContainsKey(rt.Id))
                    {
                        g.ResearchTypesById[rt.Id] = rt;
                    }
                }
                else if (cols[0] == "CAT" && cols.Length >= 5)
                {
                    g.Categories.Add(new ModTechCategoryRow
                    {
                        Id = cols[1].Trim(),
                        Name = cols[2].Trim(),
                        X = PF(cols[3], 0f),
                        Y = PF(cols[4], 0f)
                    });
                }
                else if (cols[0] == "TECH" && cols.Length >= 15)
                {
                    ModTechNodeRow n = new ModTechNodeRow
                    {
                        Id = cols[1],
                        Name = cols[2],
                        Category = cols[3],
                        X = PF(cols[5], 0f),
                        Y = PF(cols[6], 0f),
                        W = PF(cols[7], 208f),
                        H = PF(cols[8], 128f),
                        Complete = cols[9] == "1",
                        Active = cols[10] == "1",
                        Target = cols[11] == "1"
                    };
                    int.TryParse(cols[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out n.Tier);
                    if (!string.IsNullOrEmpty(cols[12]))
                    {
                        string[] reqs = cols[12].Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                        for (int r = 0; r < reqs.Length; r++) n.RequiredIds.Add(reqs[r].Trim());
                    }
                    if (!string.IsNullOrEmpty(cols[13]))
                    {
                        string[] cs = cols[13].Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                        for (int r = 0; r < cs.Length; r++)
                        {
                            int c = cs[r].IndexOf(':');
                            if (c > 0) n.Costs[cs[r].Substring(0, c).Trim()] = PF(cs[r].Substring(c + 1), 0f);
                        }
                    }
                    if (!string.IsNullOrEmpty(cols[14]))
                    {
                        string[] ps = cols[14].Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                        for (int r = 0; r < ps.Length; r++)
                        {
                            int c = ps[r].IndexOf(':');
                            if (c > 0) n.Progress[ps[r].Substring(0, c).Trim()] = PF(ps[r].Substring(c + 1), 0f);
                        }
                    }
                    if (cols.Length >= 16 && !string.IsNullOrEmpty(cols[15]))
                    {
                        string[] its = cols[15].Split(new char[] { '|' }, StringSplitOptions.RemoveEmptyEntries);
                        for (int r = 0; r < its.Length; r++)
                        {
                            string rawItem = its[r].Trim();
                            if (rawItem.Length == 0) continue;
                            ModTechItemInfo mi = new ModTechItemInfo();
                            int t1 = rawItem.IndexOf('~');
                            if (t1 >= 0)
                            {
                                mi.Id = rawItem.Substring(0, t1).Trim();
                                int t2 = rawItem.IndexOf('~', t1 + 1);
                                if (t2 >= 0)
                                {
                                    mi.Name = rawItem.Substring(t1 + 1, t2 - t1 - 1).Trim();
                                    mi.DlcTag = rawItem.Substring(t2 + 1).Trim();
                                }
                                else mi.Name = rawItem.Substring(t1 + 1).Trim();
                                if (string.IsNullOrEmpty(mi.Name)) mi.Name = mi.Id;
                            }
                            else
                            {
                                mi.Name = rawItem;
                            }
                            n.UnlockedItemList.Add(mi);
                            n.UnlockedItems.Add(mi.Name);
                        }
                    }
                    if (!string.IsNullOrEmpty(n.Id) && !g.ById.ContainsKey(n.Id))
                    {
                        g.Nodes.Add(n);
                        g.ById[n.Id] = n;
                    }
                }
            }
            return g;
        }

        static float PF(string s, float defVal)
        {
            float v;
            return float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : defVal;
        }
    }

    public static class ModTechCatalog
    {
        static readonly Dictionary<string, string[]> Cats = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, string[]> Techs = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);

        static ModTechCatalog()
        {
            C("_Food", "食物", "Food"); C("_Power", "电力", "Power");
            C("_SolidMaterial", "固体材料", "Solid Material"); C("_Solids", "固体材料", "Solid Material");
            C("_Radiation", "辐射", "Radiation"); C("_Gases", "气体", "Gases");
            C("_Liquids", "液体", "Liquids"); C("_Automation", "自动化", "Automation");
            C("_Decor", "装饰", "Decor"); C("_Medicine", "医疗", "Medicine");
            C("_Rocketry", "火箭", "Rocketry"); C("_ColonyDevelopment", "殖民地", "Colony");
            T("FarmingTech", "基础耕种", "Basic Farming"); T("FineDining", "食物制备", "Meal Prep");
            T("Agriculture", "农业", "Agriculture"); T("Ranching", "养殖", "Ranching");
            T("FoodRepurposing", "食物再利用", "Food Repurposing"); T("AnimalControl", "动物控制", "Animal Control");
            T("FinerDining", "美食制备", "Gourmet Prep"); T("AnimalComfort", "生物舒适", "Critter Comfort");
            T("DairyOperation", "成乳供应", "Brackene Flow"); T("Bioengineering", "生物工程", "Bioengineering");
            T("PowerRegulation", "电力调节", "Power Regulation"); T("Combustion", "内燃机", "Internal Combustion");
            T("ImprovedCombustion", "化石燃料", "Fossil Fuels"); T("Acoustics", "扩音器", "Sound Amps");
            T("AdvancedPowerRegulation", "高级电力调节", "Adv Power Reg"); T("Plastics", "塑料制造", "Plastics");
            T("PrettyGoodConductors", "低阻导体", "Conductors"); T("ValveMiniaturization", "泵小型化", "Mini Pumps");
            T("SpacePower", "太空电力", "Space Power"); T("RenewableEnergy", "可再生能源", "Renewable");
            T("BasicRefinement", "基础精炼", "Refinement"); T("SmartStorage", "智能存储", "Smart Storage");
            T("RefinedObjects", "精致翻修", "Renovations"); T("SolidTransport", "固体运输", "Solid Transport");
            T("Smelting", "熔炼", "Smelting"); T("SolidManagement", "固体控制", "Solid Control");
            T("HighTempForging", "超热锻造", "Superheated Forge"); T("NuclearResearch", "辐射研究", "Radiation Res");
            T("AdvancedNuclearResearch", "进阶辐射研究", "Adv Radiation"); T("AdvancedResearch", "高级研究", "Adv Research");
            T("Jobs", "就业", "Employment"); T("SpaceProgram", "太空计划", "Space Program");
            T("GasPiping", "气体管道", "Ventilation"); T("ImprovedGasPiping", "改良气管道", "Adv Ventilation");
            T("PressureManagement", "气压管理", "Pressure Mgmt"); T("ImprovedOxygen", "空气系统", "Air Systems");
            T("DirectedAirStreams", "气流引导", "Airflow"); T("Suits", "危险防护", "Suits");
            T("LiquidPiping", "液体管道", "Plumbing"); T("ImprovedLiquidPiping", "改良液管道", "Adv Plumbing");
            T("SanitationSciences", "卫生科学", "Sanitation"); T("LiquidFiltering", "液体过滤", "Liquid Filter");
            T("Distillation", "蒸馏", "Distillation"); T("LiquidTemperature", "液体温度", "Liquid Tuning");
            T("AdvancedFiltration", "净化", "Filtration"); T("LogicControl", "智能家居", "Smart Home");
            T("GenericSensors", "通用传感器", "Sensors"); T("LogicCircuits", "逻辑电路", "Logic Circuits");
            T("ParallelAutomation", "并行自动化", "Parallel Auto");
        }

        static void C(string id, string z, string e) { Cats[id] = new string[] { z, e }; }
        static void T(string id, string z, string e) { Techs[id] = new string[] { z, e }; }

        public static string CatName(string id)
        {
            string[] p;
            if (!string.IsNullOrEmpty(id) && Cats.TryGetValue(id, out p)) return ModL10n.IsEnglish ? p[1] : p[0];
            return (id ?? "").TrimStart('_');
        }

        public static string TechName(string id, string fallback)
        {
            string[] p;
            if (!string.IsNullOrEmpty(id) && Techs.TryGetValue(id, out p)) return ModL10n.IsEnglish ? p[1] : p[0];
            return !string.IsNullOrEmpty(fallback) ? fallback : (id ?? "");
        }
    }
}
