using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace ONITrainer.Features
{
    internal static class OverlayWin32Helper
    {
        const int GWL_EXSTYLE = -20;
        const int WS_EX_LAYERED = 0x00080000;
        const int WS_EX_TRANSPARENT = 0x00000020;

        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hWnd, int nIndex);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        public static void SetClickThrough(Form form, bool enable)
        {
            if (form == null || form.IsDisposed || !form.IsHandleCreated) return;
            try
            {
                int style = GetWindowLong(form.Handle, GWL_EXSTYLE);
                if (enable) style |= WS_EX_LAYERED | WS_EX_TRANSPARENT;
                else style &= ~WS_EX_TRANSPARENT;
                SetWindowLong(form.Handle, GWL_EXSTYLE, style);
            }
            catch { }
        }

        public static string BuildSnapshotPath(string fileName)
        {
            string dir = Bridge.RuntimeDir;
            return Path.Combine(dir, fileName);
        }

        public static bool FocusCellAsync(Bridge br, int worldId, int cellX, int cellY, int worldOffX, int worldOffY, int fullGridW)
        {
            if (br == null || fullGridW <= 0) return false;
            int gx = worldOffX + cellX;
            int gy = worldOffY + cellY;
            if (gx < 0 || gy < 0) return false;
            int cell = gy * fullGridW + gx;
            string err;
            string resp = br.RunHelperCmd(
                string.Format(CultureInfo.InvariantCulture, "FOCUSCELL {0} {1}", worldId, cell),
                out err, 2000);
            return resp != null;
        }

        public static bool FocusLocalAsync(Bridge br, int worldId, int localX, int localY)
        {
            if (br == null || localX < 0 || localY < 0) return false;
            string err;
            string resp = br.RunHelperCmd(
                string.Format(CultureInfo.InvariantCulture, "FOCUSXY {0} {1} {2}", worldId, localX, localY),
                out err, 2000);
            return resp != null;
        }
    }

    internal sealed class InfoCardData
    {
        public int WorldId;
        public int CellX, CellY;
        public string WorldName = "";
        public string ElementName = "";
        public int ElementState;
        public float MassKg;
        public float TempC;
        public string GermName = "无";
        public int GermCount;
        public int Lux;
        public float Rads;
        public string BuildingName = "";
        public string BuildingId = "";
        public string BuildingOp = "";
        public string BuildingPower = "";
        public string[] StorageItems = new string[0];
        public string LogicInfo = "";
        public string[] Entities = new string[0];

        public string StateLabel()
        {
            switch (ElementState)
            {
                case 0: return "真空";
                case 1: return "气体";
                case 2: return "液体";
                case 3: return "固体";
                default: return "未知";
            }
        }
    }

    internal sealed class OverlayWorldSummary
    {
        public int Id;
        public string Name = "";
        public int Width;
        public int Height;

        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture, "{0} ({1}x{2})", Name, Width, Height);
        }
    }

    internal sealed class OverlayElementEntry
    {
        public string Id = "";
        public string Name = "";
        public byte State;
        public byte R, G, B;
    }

    internal enum GasViewMode
    {
        ByElement = 0,
        ByPressure = 1,
        ByTemperature = 2
    }

    internal sealed class GasTotalEntry
    {
        public ushort ElemIdx;
        public string ElemId = "";
        public string ElemName = "";
        public float TotalKg;
        public byte R, G, B;
    }

    internal sealed class GasSnapshot
    {
        public int WorldId;
        public string WorldName = "";
        public int OffX, OffY, WorldW, WorldH, Step, SampleW, SampleH;
        public readonly List<OverlayWorldSummary> Worlds = new List<OverlayWorldSummary>();
        public readonly List<OverlayElementEntry> Palette = new List<OverlayElementEntry>();
        public byte[] Kind = new byte[0];     // 0=fog, 1=vac, 2=gas, 3=solid, 4=liq
        public ushort[] ElemIdx = new ushort[0];
        public float[] Mass = new float[0];
        public float[] TempC = new float[0];
        public readonly List<GasTotalEntry> Totals = new List<GasTotalEntry>();
    }

    internal enum MapViewMode
    {
        Terrain = 0,
        Temperature = 1,
        RevealFog = 2
    }

    internal sealed class MapGeyserMarker
    {
        public int InstId;
        public string Name = "";
        public int X, Y;

        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture, "{0} ({1}, {2})", Name, X, Y);
        }
    }

    internal sealed class MapDupeMarker
    {
        public string Name = "";
        public bool IsBionic;
        public int X, Y;

        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture, "{0}{1} ({2}, {3})", Name, IsBionic ? " [仿生]" : "", X, Y);
        }
    }

    internal sealed class MapSnapshot
    {
        public int WorldId;
        public string WorldName = "";
        public int OffX, OffY, WorldW, WorldH, Step, SampleW, SampleH, BuildingCount;
        public readonly List<OverlayWorldSummary> Worlds = new List<OverlayWorldSummary>();
        public byte[] Revealed = new byte[0];
        public byte[] State = new byte[0];
        public byte[] R = new byte[0];
        public byte[] G = new byte[0];
        public byte[] B = new byte[0];
        public float[] TempC = new float[0];
        public readonly List<MapGeyserMarker> Geysers = new List<MapGeyserMarker>();
        public readonly List<MapDupeMarker> Dupes = new List<MapDupeMarker>();
    }

    internal sealed class AutoPoint
    {
        public int X, Y;
        public bool IsRibbon;
        public int Value;
        public string Name = "";
    }

    internal sealed class AutomationNetworkDto
    {
        public int NetId;
        public int OutputValue;
        public int BitsUsed;
        public bool Overloaded;
        public int WireCount;
        public readonly List<AutoPoint> Wires = new List<AutoPoint>();
        public readonly List<AutoPoint> Senders = new List<AutoPoint>();
        public readonly List<AutoPoint> Receivers = new List<AutoPoint>();
        public string AnomalyCode = "";
        public string AnomalyText = "";

        public bool HasAnomaly { get { return !string.IsNullOrEmpty(AnomalyCode); } }

        public int FocusX
        {
            get
            {
                if (Senders.Count > 0) return Senders[0].X;
                if (Receivers.Count > 0) return Receivers[0].X;
                if (Wires.Count > 0) return Wires[0].X;
                return -1;
            }
        }

        public int FocusY
        {
            get
            {
                if (Senders.Count > 0) return Senders[0].Y;
                if (Receivers.Count > 0) return Receivers[0].Y;
                if (Wires.Count > 0) return Wires[0].Y;
                return -1;
            }
        }

        public override string ToString()
        {
            string sig = OutputValue > 0 ? ("信号 " + OutputValue) : "信号 0";
            string tag = HasAnomaly ? ("⚠ " + AnomalyText + " · ") : "";
            return string.Format(CultureInfo.InvariantCulture,
                "网络#{0} [{1}{2} · {3}线 · 发{4}/收{5}]", NetId, tag, sig, WireCount, Senders.Count, Receivers.Count);
        }
    }

    internal sealed class AutomationSnapshot
    {
        public int WorldId;
        public string WorldName = "";
        public int OffX, OffY, WorldW, WorldH;
        public readonly List<OverlayWorldSummary> Worlds = new List<OverlayWorldSummary>();
        public readonly List<AutomationNetworkDto> Networks = new List<AutomationNetworkDto>();
    }

    internal static class OverlayData
    {
        public static InfoCardData ParseInfoCard(string resp)
        {
            if (string.IsNullOrEmpty(resp)) return null;
            string body = resp.StartsWith("OK ", StringComparison.Ordinal) ? resp.Substring(3) : resp;
            if (!body.StartsWith("infocard|", StringComparison.Ordinal))
                return null;
            string[] cols = body.Split('|');
            if (cols.Length < 19) return null;

            InfoCardData d = new InfoCardData();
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
            d.BuildingId = cols[13];
            d.BuildingOp = cols[14];
            d.BuildingPower = cols[15];
            d.StorageItems = string.IsNullOrEmpty(cols[16]) ? new string[0] : cols[16].Split(new char[] { '^' }, StringSplitOptions.RemoveEmptyEntries);
            d.LogicInfo = cols[17];
            d.Entities = string.IsNullOrEmpty(cols[18]) ? new string[0] : cols[18].Split(new char[] { '^' }, StringSplitOptions.RemoveEmptyEntries);
            return d;
        }

        public static void WriteGasSnapshot(string path, GasSnapshot s)
        {
            using (MemoryStream ms = new MemoryStream())
            using (BinaryWriter bw = new BinaryWriter(ms, Encoding.UTF8))
            {
                bw.Write(new byte[] { (byte)'O', (byte)'N', (byte)'I', (byte)'G' });
                bw.Write((int)1);
                bw.Write(s.WorldId); bw.Write(s.WorldName ?? "");
                bw.Write(s.OffX); bw.Write(s.OffY); bw.Write(s.WorldW); bw.Write(s.WorldH);
                bw.Write(s.Step); bw.Write(s.SampleW); bw.Write(s.SampleH);
                bw.Write(s.Worlds.Count);
                for (int i = 0; i < s.Worlds.Count; i++)
                {
                    bw.Write(s.Worlds[i].Id); bw.Write(s.Worlds[i].Name ?? "");
                    bw.Write(s.Worlds[i].Width); bw.Write(s.Worlds[i].Height);
                }
                bw.Write(s.Palette.Count);
                for (int i = 0; i < s.Palette.Count; i++)
                {
                    OverlayElementEntry e = s.Palette[i];
                    bw.Write(e.Id ?? ""); bw.Write(e.Name ?? "");
                    bw.Write(e.State); bw.Write(e.R); bw.Write(e.G); bw.Write(e.B);
                }
                int n = s.SampleW * s.SampleH;
                for (int i = 0; i < n; i++)
                {
                    bw.Write(s.Kind[i]); bw.Write(s.ElemIdx[i]);
                    bw.Write(s.Mass[i]); bw.Write(s.TempC[i]);
                }
                bw.Write(s.Totals.Count);
                for (int i = 0; i < s.Totals.Count; i++)
                {
                    bw.Write(s.Totals[i].ElemIdx);
                    bw.Write(s.Totals[i].TotalKg);
                }
                bw.Flush();
                File.WriteAllBytes(path, ms.ToArray());
            }
        }

        public static GasSnapshot ReadGasSnapshot(string path)
        {
            byte[] raw = File.ReadAllBytes(path);
            using (MemoryStream ms = new MemoryStream(raw))
            using (BinaryReader br = new BinaryReader(ms, Encoding.UTF8))
            {
                byte[] magic = br.ReadBytes(4);
                if (magic.Length != 4 || magic[0] != 'O' || magic[1] != 'N' || magic[2] != 'I' || magic[3] != 'G')
                    return null;
                int ver = br.ReadInt32();
                if (ver != 1) return null;

                GasSnapshot s = new GasSnapshot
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
                {
                    s.Worlds.Add(new OverlayWorldSummary
                    {
                        Id = br.ReadInt32(),
                        Name = br.ReadString(),
                        Width = br.ReadInt32(),
                        Height = br.ReadInt32()
                    });
                }
                int pc = br.ReadInt32();
                for (int i = 0; i < pc; i++)
                {
                    s.Palette.Add(new OverlayElementEntry
                    {
                        Id = br.ReadString(),
                        Name = br.ReadString(),
                        State = br.ReadByte(),
                        R = br.ReadByte(),
                        G = br.ReadByte(),
                        B = br.ReadByte()
                    });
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
                    OverlayElementEntry pe = ei < s.Palette.Count ? s.Palette[ei] : null;
                    s.Totals.Add(new GasTotalEntry
                    {
                        ElemIdx = ei,
                        ElemId = pe != null ? pe.Id : ("E" + ei),
                        ElemName = pe != null ? pe.Name : ("气体#" + ei),
                        TotalKg = kg,
                        R = pe != null ? pe.R : (byte)140,
                        G = pe != null ? pe.G : (byte)200,
                        B = pe != null ? pe.B : (byte)255
                    });
                }
                s.Totals.Sort((a, b) => b.TotalKg.CompareTo(a.TotalKg));
                return s;
            }
        }

        public static void WriteMapSnapshot(string path, MapSnapshot s)
        {
            using (MemoryStream ms = new MemoryStream())
            using (BinaryWriter bw = new BinaryWriter(ms, Encoding.UTF8))
            {
                bw.Write(new byte[] { (byte)'O', (byte)'N', (byte)'I', (byte)'M' });
                bw.Write((int)1);
                bw.Write(s.WorldId); bw.Write(s.WorldName ?? "");
                bw.Write(s.OffX); bw.Write(s.OffY); bw.Write(s.WorldW); bw.Write(s.WorldH);
                bw.Write(s.Step); bw.Write(s.SampleW); bw.Write(s.SampleH);
                bw.Write(s.BuildingCount);
                bw.Write(s.Worlds.Count);
                for (int i = 0; i < s.Worlds.Count; i++)
                {
                    bw.Write(s.Worlds[i].Id); bw.Write(s.Worlds[i].Name ?? "");
                    bw.Write(s.Worlds[i].Width); bw.Write(s.Worlds[i].Height);
                }
                int n = s.SampleW * s.SampleH;
                for (int i = 0; i < n; i++)
                {
                    bw.Write(s.Revealed[i]); bw.Write(s.State[i]);
                    bw.Write(s.R[i]); bw.Write(s.G[i]); bw.Write(s.B[i]);
                    bw.Write(s.TempC[i]);
                }
                bw.Write(s.Geysers.Count);
                for (int i = 0; i < s.Geysers.Count; i++)
                {
                    bw.Write(s.Geysers[i].InstId); bw.Write(s.Geysers[i].Name ?? "");
                    bw.Write(s.Geysers[i].X); bw.Write(s.Geysers[i].Y);
                }
                bw.Write(s.Dupes.Count);
                for (int i = 0; i < s.Dupes.Count; i++)
                {
                    bw.Write(s.Dupes[i].Name ?? ""); bw.Write((byte)(s.Dupes[i].IsBionic ? 1 : 0));
                    bw.Write(s.Dupes[i].X); bw.Write(s.Dupes[i].Y);
                }
                bw.Flush();
                File.WriteAllBytes(path, ms.ToArray());
            }
        }

        public static MapSnapshot ReadMapSnapshot(string path)
        {
            byte[] raw = File.ReadAllBytes(path);
            using (MemoryStream ms = new MemoryStream(raw))
            using (BinaryReader br = new BinaryReader(ms, Encoding.UTF8))
            {
                byte[] magic = br.ReadBytes(4);
                if (magic.Length != 4 || magic[0] != 'O' || magic[1] != 'N' || magic[2] != 'I' || magic[3] != 'M')
                    return null;
                if (br.ReadInt32() != 1) return null;

                MapSnapshot s = new MapSnapshot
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
                {
                    s.Worlds.Add(new OverlayWorldSummary
                    {
                        Id = br.ReadInt32(),
                        Name = br.ReadString(),
                        Width = br.ReadInt32(),
                        Height = br.ReadInt32()
                    });
                }
                int n = s.SampleW * s.SampleH;
                s.Revealed = new byte[n];
                s.State = new byte[n];
                s.R = new byte[n];
                s.G = new byte[n];
                s.B = new byte[n];
                s.TempC = new float[n];
                for (int i = 0; i < n; i++)
                {
                    s.Revealed[i] = br.ReadByte();
                    s.State[i] = br.ReadByte();
                    s.R[i] = br.ReadByte();
                    s.G[i] = br.ReadByte();
                    s.B[i] = br.ReadByte();
                    s.TempC[i] = br.ReadSingle();
                }
                int gc = br.ReadInt32();
                for (int i = 0; i < gc; i++)
                {
                    s.Geysers.Add(new MapGeyserMarker
                    {
                        InstId = br.ReadInt32(),
                        Name = br.ReadString(),
                        X = br.ReadInt32(),
                        Y = br.ReadInt32()
                    });
                }
                int dc = br.ReadInt32();
                for (int i = 0; i < dc; i++)
                {
                    s.Dupes.Add(new MapDupeMarker
                    {
                        Name = br.ReadString(),
                        IsBionic = br.ReadByte() != 0,
                        X = br.ReadInt32(),
                        Y = br.ReadInt32()
                    });
                }
                return s;
            }
        }

        public static void WriteAutoSnapshot(string path, AutomationSnapshot s)
        {
            using (MemoryStream ms = new MemoryStream())
            using (BinaryWriter bw = new BinaryWriter(ms, Encoding.UTF8))
            {
                bw.Write(new byte[] { (byte)'O', (byte)'N', (byte)'I', (byte)'A' });
                bw.Write((int)1);
                bw.Write(s.WorldId); bw.Write(s.WorldName ?? "");
                bw.Write(s.OffX); bw.Write(s.OffY); bw.Write(s.WorldW); bw.Write(s.WorldH);
                bw.Write(s.Worlds.Count);
                for (int i = 0; i < s.Worlds.Count; i++)
                {
                    bw.Write(s.Worlds[i].Id); bw.Write(s.Worlds[i].Name ?? "");
                    bw.Write(s.Worlds[i].Width); bw.Write(s.Worlds[i].Height);
                }
                bw.Write(s.Networks.Count);
                for (int i = 0; i < s.Networks.Count; i++)
                {
                    AutomationNetworkDto n = s.Networks[i];
                    bw.Write(n.NetId); bw.Write(n.OutputValue); bw.Write(n.BitsUsed);
                    bw.Write((byte)(n.Overloaded ? 1 : 0)); bw.Write(n.WireCount);
                    bw.Write(n.Wires.Count);
                    for (int k = 0; k < n.Wires.Count; k++)
                    {
                        bw.Write(n.Wires[k].X); bw.Write(n.Wires[k].Y);
                        bw.Write((byte)(n.Wires[k].IsRibbon ? 1 : 0));
                    }
                    bw.Write(n.Senders.Count);
                    for (int k = 0; k < n.Senders.Count; k++)
                    {
                        bw.Write(n.Senders[k].X); bw.Write(n.Senders[k].Y);
                        bw.Write(n.Senders[k].Value); bw.Write(n.Senders[k].Name ?? "");
                    }
                    bw.Write(n.Receivers.Count);
                    for (int k = 0; k < n.Receivers.Count; k++)
                    {
                        bw.Write(n.Receivers[k].X); bw.Write(n.Receivers[k].Y);
                        bw.Write(n.Receivers[k].Name ?? "");
                    }
                }
                bw.Flush();
                File.WriteAllBytes(path, ms.ToArray());
            }
        }

        public static AutomationSnapshot ReadAutoSnapshot(string path)
        {
            byte[] raw = File.ReadAllBytes(path);
            using (MemoryStream ms = new MemoryStream(raw))
            using (BinaryReader br = new BinaryReader(ms, Encoding.UTF8))
            {
                byte[] magic = br.ReadBytes(4);
                if (magic.Length != 4 || magic[0] != 'O' || magic[1] != 'N' || magic[2] != 'I' || magic[3] != 'A')
                    return null;
                if (br.ReadInt32() != 1) return null;

                AutomationSnapshot s = new AutomationSnapshot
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
                {
                    s.Worlds.Add(new OverlayWorldSummary
                    {
                        Id = br.ReadInt32(),
                        Name = br.ReadString(),
                        Width = br.ReadInt32(),
                        Height = br.ReadInt32()
                    });
                }
                int nc = br.ReadInt32();
                for (int i = 0; i < nc; i++)
                {
                    AutomationNetworkDto n = new AutomationNetworkDto
                    {
                        NetId = br.ReadInt32(),
                        OutputValue = br.ReadInt32(),
                        BitsUsed = br.ReadInt32(),
                        Overloaded = br.ReadByte() != 0,
                        WireCount = br.ReadInt32()
                    };
                    int wCnt = br.ReadInt32();
                    for (int k = 0; k < wCnt; k++)
                        n.Wires.Add(new AutoPoint { X = br.ReadInt32(), Y = br.ReadInt32(), IsRibbon = br.ReadByte() != 0 });
                    int sCnt = br.ReadInt32();
                    for (int k = 0; k < sCnt; k++)
                        n.Senders.Add(new AutoPoint { X = br.ReadInt32(), Y = br.ReadInt32(), Value = br.ReadInt32(), Name = br.ReadString() });
                    int rCnt = br.ReadInt32();
                    for (int k = 0; k < rCnt; k++)
                        n.Receivers.Add(new AutoPoint { X = br.ReadInt32(), Y = br.ReadInt32(), Name = br.ReadString() });
                    s.Networks.Add(n);
                }
                ClassifyAutomationAnomalies(s);
                return s;
            }
        }

        public static void ClassifyAutomationAnomalies(AutomationSnapshot snap)
        {
            if (snap == null) return;
            for (int i = 0; i < snap.Networks.Count; i++)
            {
                AutomationNetworkDto n = snap.Networks[i];
                if (n.Overloaded)
                {
                    n.AnomalyCode = "OVERLOADED";
                    n.AnomalyText = "信号线过载（高信号写入普通单芯线）";
                }
                else if (n.Senders.Count == 0 && n.Receivers.Count > 0)
                {
                    n.AnomalyCode = "NO_SENDER";
                    n.AnomalyText = "缺少信号输出源（有接收端无发送端）";
                }
                else if (n.Senders.Count > 0 && n.Receivers.Count == 0 && n.WireCount > 0)
                {
                    n.AnomalyCode = "NO_RECEIVER";
                    n.AnomalyText = "信号线悬空（有发送端无接收设备）";
                }
                else if (n.Senders.Count > 1)
                {
                    bool hasActive = false, hasZero = false;
                    for (int k = 0; k < n.Senders.Count; k++)
                    {
                        if (n.Senders[k].Value > 0) hasActive = true;
                        else hasZero = true;
                    }
                    if (hasActive && hasZero)
                    {
                        n.AnomalyCode = "MULTI_SENDER_MIX";
                        n.AnomalyText = "多输出端同时接入（绿/红线或互斥源并线）";
                    }
                }
            }
        }

        public static Bitmap RenderGasBitmap(GasSnapshot snap, GasViewMode mode, string filterElemId)
        {
            if (snap == null || snap.SampleW <= 0 || snap.SampleH <= 0) return null;
            int w = snap.SampleW, h = snap.SampleH;
            int[] px = new int[w * h];
            bool hasFilter = !string.IsNullOrEmpty(filterElemId);

            for (int sy = 0; sy < h; sy++)
            {
                int dstRow = (h - 1 - sy) * w;
                int srcRow = sy * w;
                for (int sx = 0; sx < w; sx++)
                {
                    int si = srcRow + sx;
                    byte kind = snap.Kind[si];
                    int rgb;
                    if (kind == 0) rgb = unchecked((int)0xFF0A0B0F);
                    else if (kind == 1) rgb = unchecked((int)0xFF13161E);
                    else if (kind == 3) rgb = unchecked((int)0xFF282D38);
                    else if (kind == 4) rgb = unchecked((int)0xFF1E2D45);
                    else
                    {
                        ushort ei = snap.ElemIdx[si];
                        OverlayElementEntry pal = ei < snap.Palette.Count ? snap.Palette[ei] : null;
                        if (hasFilter && (pal == null || !string.Equals(pal.Id, filterElemId, StringComparison.OrdinalIgnoreCase)))
                        {
                            rgb = unchecked((int)0xFF1A1E28);
                        }
                        else if (mode == GasViewMode.ByPressure)
                        {
                            rgb = PressureColor(snap.Mass[si]);
                        }
                        else if (mode == GasViewMode.ByTemperature)
                        {
                            rgb = TemperatureColor(snap.TempC[si]);
                        }
                        else
                        {
                            int r = pal != null ? pal.R : 130;
                            int g = pal != null ? pal.G : 200;
                            int b = pal != null ? pal.B : 255;
                            float boost = Math.Max(0.45f, Math.Min(1.25f, 0.45f + snap.Mass[si] / 2.2f));
                            r = ClampByte((int)(r * boost));
                            g = ClampByte((int)(g * boost));
                            b = ClampByte((int)(b * boost));
                            rgb = unchecked((int)(0xFF000000u | ((uint)r << 16) | ((uint)g << 8) | (uint)b));
                        }
                    }
                    px[dstRow + sx] = rgb;
                }
            }

            return BlitArgbBitmap(w, h, px);
        }

        public static Bitmap RenderMapBitmap(MapSnapshot snap, MapViewMode mode, bool showDupes, bool showGeysers)
        {
            if (snap == null || snap.SampleW <= 0 || snap.SampleH <= 0) return null;
            int w = snap.SampleW, h = snap.SampleH;
            int[] px = new int[w * h];

            for (int sy = 0; sy < h; sy++)
            {
                int dstRow = (h - 1 - sy) * w;
                int srcRow = sy * w;
                for (int sx = 0; sx < w; sx++)
                {
                    int si = srcRow + sx;
                    bool vis = snap.Revealed[si] != 0;
                    int rgb;
                    if (!vis && mode != MapViewMode.RevealFog)
                    {
                        rgb = unchecked((int)0xFF0C0E14);
                    }
                    else if (mode == MapViewMode.Temperature)
                    {
                        rgb = snap.State[si] == 0 ? unchecked((int)0xFF141820) : TemperatureColor(snap.TempC[si]);
                    }
                    else
                    {
                        int r = snap.R[si], g = snap.G[si], b = snap.B[si];
                        if (snap.State[si] == 0) { r = 18; g = 21; b = 29; }
                        else if (!vis)
                        {
                            r = (r * 7) / 10;
                            g = (g * 7) / 10;
                            b = ClampByte((b * 8) / 10 + 18);
                        }
                        rgb = unchecked((int)(0xFF000000u | ((uint)r << 16) | ((uint)g << 8) | (uint)b));
                    }
                    px[dstRow + sx] = rgb;
                }
            }

            Bitmap bmp = BlitArgbBitmap(w, h, px);
            if ((showGeysers && snap.Geysers.Count > 0) || (showDupes && snap.Dupes.Count > 0))
            {
                int step = Math.Max(1, snap.Step);
                using (Graphics gr = Graphics.FromImage(bmp))
                {
                    gr.SmoothingMode = SmoothingMode.AntiAlias;
                    if (showGeysers)
                    {
                        using (SolidBrush br = new SolidBrush(Color.FromArgb(242, 196, 91)))
                        using (Pen pen = new Pen(Color.Black, 1f))
                        {
                            for (int i = 0; i < snap.Geysers.Count; i++)
                            {
                                float mx = snap.Geysers[i].X / (float)step;
                                float my = h - 1 - (snap.Geysers[i].Y / (float)step);
                                gr.FillEllipse(br, mx - 3, my - 3, 6, 6);
                                gr.DrawEllipse(pen, mx - 3, my - 3, 6, 6);
                            }
                        }
                    }
                    if (showDupes)
                    {
                        using (SolidBrush brNorm = new SolidBrush(Color.FromArgb(54, 214, 164)))
                        using (SolidBrush brBio = new SolidBrush(Color.FromArgb(95, 190, 255)))
                        {
                            for (int i = 0; i < snap.Dupes.Count; i++)
                            {
                                float mx = snap.Dupes[i].X / (float)step;
                                float my = h - 1 - (snap.Dupes[i].Y / (float)step);
                                gr.FillRectangle(snap.Dupes[i].IsBionic ? brBio : brNorm, mx - 2.5f, my - 2.5f, 5, 5);
                            }
                        }
                    }
                }
            }
            return bmp;
        }

        public static Bitmap RenderAutoBitmap(AutomationSnapshot snap, int canvasW, int canvasH, int highlightNetId, bool onlyAnomalies)
        {
            int w = Math.Max(128, canvasW);
            int h = Math.Max(128, canvasH);
            Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.FromArgb(14, 17, 24));
                g.SmoothingMode = SmoothingMode.AntiAlias;
                if (snap == null || snap.WorldW <= 0 || snap.WorldH <= 0) return bmp;

                float pad = 10f;
                float scale = Math.Min((w - pad * 2) / snap.WorldW, (h - pad * 2) / snap.WorldH);
                float ox = (w - snap.WorldW * scale) * 0.5f;
                float oy = (h - snap.WorldH * scale) * 0.5f;

                using (Pen borderPen = new Pen(Color.FromArgb(44, 52, 68), 1f))
                    g.DrawRectangle(borderPen, ox, oy, snap.WorldW * scale, snap.WorldH * scale);

                using (SolidBrush brGreen = new SolidBrush(Color.FromArgb(44, 230, 155)))
                using (SolidBrush brRed = new SolidBrush(Color.FromArgb(232, 93, 104)))
                using (SolidBrush brRib = new SolidBrush(Color.FromArgb(79, 195, 247)))
                using (SolidBrush brAnom = new SolidBrush(Color.FromArgb(242, 196, 91)))
                using (SolidBrush brHigh = new SolidBrush(Color.White))
                {
                    float cellSz = Math.Max(2.2f, scale);
                    for (int i = 0; i < snap.Networks.Count; i++)
                    {
                        AutomationNetworkDto n = snap.Networks[i];
                        if (onlyAnomalies && !n.HasAnomaly && n.NetId != highlightNetId) continue;

                        bool hi = highlightNetId >= 0 && n.NetId == highlightNetId;
                        bool hasBit = n.OutputValue > 0;
                        float drawSz = hi ? Math.Max(cellSz + 2f, 4.5f) : cellSz;

                        for (int k = 0; k < n.Wires.Count; k++)
                        {
                            AutoPoint pt = n.Wires[k];
                            float px = ox + pt.X * scale - drawSz * 0.5f;
                            float py = oy + (snap.WorldH - 1 - pt.Y) * scale - drawSz * 0.5f;
                            Brush br = hi ? brHigh : (n.HasAnomaly ? brAnom : (pt.IsRibbon ? brRib : (hasBit ? brGreen : brRed)));
                            g.FillRectangle(br, px, py, drawSz, drawSz);
                        }

                        float nodeSz = Math.Max(5.5f, scale * 1.4f);
                        for (int k = 0; k < n.Senders.Count; k++)
                        {
                            AutoPoint pt = n.Senders[k];
                            float px = ox + pt.X * scale - nodeSz * 0.5f;
                            float py = oy + (snap.WorldH - 1 - pt.Y) * scale - nodeSz * 0.5f;
                            g.FillRectangle(pt.Value > 0 ? brGreen : brRed, px, py, nodeSz, nodeSz);
                        }
                        for (int k = 0; k < n.Receivers.Count; k++)
                        {
                            AutoPoint pt = n.Receivers[k];
                            float px = ox + pt.X * scale - nodeSz * 0.5f;
                            float py = oy + (snap.WorldH - 1 - pt.Y) * scale - nodeSz * 0.5f;
                            g.FillEllipse(n.HasAnomaly ? brAnom : brRib, px, py, nodeSz, nodeSz);
                        }
                    }
                }
            }
            return bmp;
        }

        static Bitmap BlitArgbBitmap(int w, int h, int[] px)
        {
            Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            BitmapData bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                if (bd.Stride == w * 4)
                {
                    Marshal.Copy(px, 0, bd.Scan0, px.Length);
                }
                else
                {
                    for (int row = 0; row < h; row++)
                        Marshal.Copy(px, row * w, IntPtr.Add(bd.Scan0, row * bd.Stride), w);
                }
            }
            finally
            {
                bmp.UnlockBits(bd);
            }
            return bmp;
        }

        static int PressureColor(float kg)
        {
            // <0.2 kg low blue -> 0.5-2.0 green -> 2-5 yellow -> >5 high red
            float t = Math.Max(0f, Math.Min(1f, kg / 5f));
            int r, g, b;
            if (t < 0.35f)
            {
                float k = t / 0.35f;
                r = 35; g = (int)(110 + 115 * k); b = (int)(225 - 65 * k);
            }
            else if (t < 0.7f)
            {
                float k = (t - 0.35f) / 0.35f;
                r = (int)(45 + 200 * k); g = 225; b = (int)(160 - 110 * k);
            }
            else
            {
                float k = (t - 0.7f) / 0.3f;
                r = 245; g = (int)(220 - 150 * k); b = 55;
            }
            return unchecked((int)(0xFF000000u | ((uint)ClampByte(r) << 16) | ((uint)ClampByte(g) << 8) | (uint)ClampByte(b)));
        }

        static int TemperatureColor(float tempC)
        {
            // -60 C icy blue -> 22 C comfy green -> 80 C orange -> 300+ C red
            float t = Math.Max(0f, Math.Min(1f, (tempC + 60f) / 220f));
            int r, g, b;
            if (t < 0.38f)
            {
                float k = t / 0.38f;
                r = (int)(40 + 40 * k); g = (int)(140 + 85 * k); b = (int)(245 - 80 * k);
            }
            else if (t < 0.65f)
            {
                float k = (t - 0.38f) / 0.27f;
                r = (int)(80 + 165 * k); g = (int)(225 - 20 * k); b = (int)(165 - 120 * k);
            }
            else
            {
                float k = (t - 0.65f) / 0.35f;
                r = 245; g = (int)(205 - 140 * k); b = 48;
            }
            return unchecked((int)(0xFF000000u | ((uint)ClampByte(r) << 16) | ((uint)ClampByte(g) << 8) | (uint)ClampByte(b)));
        }

        static int ClampByte(int v)
        {
            if (v < 0) return 0;
            if (v > 255) return 255;
            return v;
        }
    }
}
