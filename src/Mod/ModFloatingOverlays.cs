using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace ONITrainerMod
{
    public sealed partial class ModHost
    {
        sealed class GeyserLiveRow
        {
            public bool Ok;
            public bool NotFound;
            public int InstId;
            public int Phase;
            public float RemainSec;
            public int WorldId;
            public float DistCells;
            public string Error = "";
        }

        ModInfoCardData _infoCard;
        float _nextInfoPollAt;
        string _infoErr = "";

        float _nextGeyserPollAt;
        GeyserLiveRow _geyserLive = new GeyserLiveRow();
        ModGeyserRow _geyserTrackBest;
        Vector2 _geyserTrackScroll;

        ModGasSnapshot _gasSnap;
        Texture2D _gasTex;
        readonly ModTextureCanvasState _gasCanvas = new ModTextureCanvasState();
        ModGasViewMode _gasMode = ModGasViewMode.ByElement;
        string _gasFilterElem = "";
        int _gasWorldReq = -1;
        int _gasStep = 2;
        float _nextGasPollAt;
        Texture2D _gradPressure, _gradTemp, _gradOxygen;
        Vector2 _gasRankScroll;

        ModMapSnapshot _mapSnap;
        Texture2D _mapTex;
        readonly ModTextureCanvasState _mapCanvas = new ModTextureCanvasState();
        ModMapViewMode _mapMode = ModMapViewMode.ElementColor;
        bool _mapShowDupes = true, _mapShowGeysers = true;
        int _mapWorldReq = -1;
        int _mapStep = 2;
        float _nextMapPollAt;

        ModAutoSnapshot _autoSnap;
        Texture2D _autoTex;
        readonly ModTextureCanvasState _autoCanvas = new ModTextureCanvasState();
        bool _autoOnlyAnomalies;
        int _autoWorldReq = -1;
        int _autoHighlightNetId = -1;
        int _autoHoverNetId = -1;
        float _nextAutoPollAt;
        Vector2 _autoListScroll;

        void DrawInfoCardWindow(int id)
        {
            bool closed;
            ModUiTheme.DrawFloatingHeader(
                ModL10n.T("鼠标悬停增强信息卡", "Enhanced Hover Info Card"),
                ModL10n.T("实时信息浮窗 · 4Hz 采样", "Read-only · 4Hz live"),
                false, ref _infoShaded, out closed);
            if (closed) { ModStorage.ShowInfoCard = false; ModStorage.Save(); return; }
            if (_infoShaded) return;

            if (Time.unscaledTime >= _nextInfoPollAt)
            {
                _nextInfoPollAt = Time.unscaledTime + 0.25f;
                string raw = ExecRaw("HELPERCMD INFOCARD");
                ModInfoCardData parsed = ModInfoCardData.Parse(raw);
                if (parsed != null) { _infoCard = parsed; _infoErr = ""; }
                else _infoErr = raw;
            }

            if (_infoCard == null)
            {
                GUILayout.Label(string.IsNullOrEmpty(_infoErr)
                    ? ModL10n.T("将鼠标移至地图格内...", "Move the cursor over a map tile...")
                    : ModL10n.T("等待鼠标移至有效地图格内...", "Waiting for a valid map tile..."), ModUiTheme.SubLabelStyle);
            }
            else
            {
                GUILayout.Label(ModL10n.F("星球：{0}  ({1},{2})", "Planetoid: {0}  ({1},{2})", _infoCard.WorldName, _infoCard.CellX, _infoCard.CellY), ModUiTheme.BoldLabelStyle);
                GUILayout.Label(ModL10n.F("物质：{0} · {1:0.###} kg · {2:0.#}℃", "Element: {0} · {1:0.###} kg · {2:0.#}°C", _infoCard.ElementName, _infoCard.MassKg, _infoCard.TempC), ModUiTheme.LabelStyle);
                if (!string.IsNullOrEmpty(_infoCard.RoomName))
                    GUILayout.Label(ModL10n.F("房间：{0} ({1} 格)", "Room: {0} ({1} tiles)", _infoCard.RoomName, _infoCard.RoomCells), ModUiTheme.LabelStyle);
                GUILayout.Label(ModL10n.F("病菌：{0} ({1}) · 光照 {2} lux · 辐射 {3:0.#} Rads",
                    "Germs: {0} ({1}) · Light {2} lux · Rad {3:0.#} Rads",
                    string.IsNullOrEmpty(_infoCard.GermName) ? ModL10n.T("无", "None") : _infoCard.GermName, _infoCard.GermCount, _infoCard.Lux, _infoCard.Rads), ModUiTheme.SubLabelStyle);
                if (!string.IsNullOrEmpty(_infoCard.BuildingName))
                {
                    GUILayout.Label(ModL10n.F("建筑：{0} ({1} {2})", "Building: {0} ({1} {2})", _infoCard.BuildingName, _infoCard.BuildingOp, _infoCard.BuildingPower), ModUiTheme.LabelStyle);
                }
                if (_infoCard.StorageItems.Length > 0)
                    GUILayout.Label(ModL10n.T("库存：", "Storage: ") + string.Join(", ", _infoCard.StorageItems), ModUiTheme.SubLabelStyle);
                if (!string.IsNullOrEmpty(_infoCard.LogicInfo))
                    GUILayout.Label(ModL10n.T("信号：", "Automation: ") + _infoCard.LogicInfo, ModUiTheme.SubLabelStyle);
                if (_infoCard.Entities.Length > 0)
                    GUILayout.Label(ModL10n.T("实体：", "Entities: ") + string.Join(", ", _infoCard.Entities), ModUiTheme.SubLabelStyle);
            }
        }

        void DrawGeyserTrackerWindow(int id)
        {
            bool closed;
            ModUiTheme.DrawFloatingHeader(
                ModL10n.T("间歇泉倒计时提示", "Geyser Timer Overlay"),
                ModL10n.T("镜头附近 / 选定泉", "Nearby / Selected"),
                false, ref _geyserShaded, out closed);
            if (closed) { ModStorage.ShowGeyserTracker = false; ModStorage.Save(); return; }
            if (_geyserShaded) return;

            if (Time.unscaledTime >= _nextGeyserPollAt)
            {
                _nextGeyserPollAt = Time.unscaledTime + 1.0f;
                if (_geysers.Count == 0) RefreshGeysers();
                string p, e;
                int targetId = _geyserTrackBest != null ? _geyserTrackBest.InstId : 0;
                if (ExecOk("HELPERCMD GEYSERTRACK " + targetId + " SCREEN:0.30", out p, out e))
                    ParseGeyserTrack(p);
                else
                    _geyserLive = new GeyserLiveRow { NotFound = (e ?? "").Contains("none"), Error = e ?? "" };
            }

            if (_geyserLive.Ok)
            {
                string phase = _geyserLive.Phase == 1 ? ModL10n.T("喷发中", "Erupting") :
                    (_geyserLive.Phase == 2 ? ModL10n.T("间隔冷却", "Idle") :
                    (_geyserLive.Phase == 3 ? ModL10n.T("休眠中", "Dormant") : ModL10n.T("未知", "Unknown")));
                ModGeyserRow match = FindGeyserRow(_geyserLive.InstId);
                string title = match != null ? match.DisplayName : (ModL10n.T("泉 #", "Geyser #") + _geyserLive.InstId);
                GUILayout.Label(ModL10n.F("{0} · [{1}] 剩余 {2:0.#} 秒", "{0} · [{1}] {2:0.#}s left", title, phase, _geyserLive.RemainSec), ModUiTheme.BadgeOkStyle);
                if (match != null)
                    GUILayout.Label(ModL10n.F("均产：{0:0.##} g/s · 喷发期：{1:0.##} g/s · 温度：{2:0.#}℃", "Avg: {0:0.##} g/s · Emit: {1:0.##} g/s · Temp: {2:0.#}°C", match.AvgGps, match.EmitGps, match.TempC), ModUiTheme.LabelStyle);
            }
            else
            {
                GUILayout.Label(_geyserLive.NotFound
                    ? ModL10n.T("屏幕中心 30% 范围内无间歇泉，可在下方点击跳转", "No geyser within 30% of screen center; select one below to jump")
                    : ModL10n.HumanizeErr(_geyserLive.Error), ModUiTheme.SubLabelStyle);
            }

            _geyserTrackScroll = GUILayout.BeginScrollView(_geyserTrackScroll, GUILayout.Height(115f));
            for (int i = 0; i < _geysers.Count; i++)
            {
                ModGeyserRow g = _geysers[i];
                if (GUILayout.Button(g.DisplayName + " · " + g.WorldName + " (" + g.AvgGps.ToString("0.#", CultureInfo.InvariantCulture) + "g/s)",
                    (_geyserTrackBest != null && _geyserTrackBest.InstId == g.InstId) ? ModUiTheme.ChipOnStyle : ModUiTheme.ChipOffStyle))
                {
                    _geyserTrackBest = g;
                    string p, e;
                    ExecOk("HELPERCMD GEYSERFOCUS " + g.InstId, out p, out e);
                }
            }
            GUILayout.EndScrollView();
        }

        void DrawGasOverlayWindow(int id)
        {
            bool closed;
            ModUiTheme.DrawFloatingHeader(
                ModL10n.T("气体分布视图", "Gas Distribution Map"),
                ModL10n.T("元素 / 气压 / 温度 / 氧气", "Element / Pressure / Temp / O2"),
                false, ref _gasShaded, out closed);
            if (closed) { ModStorage.ShowGasOverlay = false; ModStorage.Save(); return; }
            if (_gasShaded) return;

            if (Time.unscaledTime >= _nextGasPollAt)
            {
                _nextGasPollAt = Time.unscaledTime + 1.2f;
                RefreshGasSnapshot();
            }

            GUILayout.BeginHorizontal();
            if (ModUiTheme.ToggleButton(ModL10n.T("元素", "Elements"), _gasMode == ModGasViewMode.ByElement)) { _gasMode = ModGasViewMode.ByElement; RenderGas(); }
            if (ModUiTheme.ToggleButton(ModL10n.T("气压", "Pressure"), _gasMode == ModGasViewMode.ByPressure)) { _gasMode = ModGasViewMode.ByPressure; RenderGas(); }
            if (ModUiTheme.ToggleButton(ModL10n.T("温度", "Temp"), _gasMode == ModGasViewMode.ByTemperature)) { _gasMode = ModGasViewMode.ByTemperature; RenderGas(); }
            if (ModUiTheme.ToggleButton(ModL10n.T("氧气", "Oxygen"), _gasMode == ModGasViewMode.ByOxygen)) { _gasMode = ModGasViewMode.ByOxygen; RenderGas(); }
            if (GUILayout.Button(ModL10n.T("重置视角", "Reset View"), ModUiTheme.ChipOffStyle)) _gasCanvas.Reset();
            if (GUILayout.Button(ModL10n.T("导出PNG", "Export PNG"), ModUiTheme.ChipOffStyle)) ExportOverlayTexture(_gasTex, "gas");
            GUILayout.EndHorizontal();

            if (_gasSnap != null && _gasSnap.Worlds.Count > 1)
            {
                GUILayout.BeginHorizontal();
                for (int i = 0; i < _gasSnap.Worlds.Count; i++)
                {
                    ModOverlayWorldSummary w = _gasSnap.Worlds[i];
                    if (ModUiTheme.ToggleButton(w.Name, _gasSnap.WorldId == w.Id))
                    {
                        _gasWorldReq = w.Id;
                        _nextGasPollAt = 0f;
                    }
                }
                GUILayout.EndHorizontal();
            }

            GUILayout.BeginHorizontal();
            Rect canvasRect = GUILayoutUtility.GetRect(350f, 330f, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            int cx, cy;
            if (_gasCanvas.DrawAndHandle(canvasRect, _gasTex, _gasSnap != null ? _gasSnap.SampleW : 0, _gasSnap != null ? _gasSnap.SampleH : 0, out cx, out cy) && _gasSnap != null)
            {
                int wx = cx * Math.Max(1, _gasSnap.Step);
                int wy = cy * Math.Max(1, _gasSnap.Step);
                string p, e;
                ExecOk(string.Format(CultureInfo.InvariantCulture, "HELPERCMD FOCUSXY {0} {1} {2}", _gasSnap.WorldId, wx, wy), out p, out e);
            }

            GUILayout.BeginVertical(GUILayout.Width(175f));
            GUILayout.Label(ModL10n.T("气体/液体质量排行 (点击筛选)", "Gas/Liquid Mass Rank (Click)"), ModUiTheme.SubLabelStyle);
            if (!string.IsNullOrEmpty(_gasFilterElem) && GUILayout.Button(ModL10n.T("清除筛选：", "Clear Filter: ") + _gasFilterElem, ModUiTheme.ChipOnStyle))
            {
                _gasFilterElem = "";
                RenderGas();
            }
            _gasRankScroll = GUILayout.BeginScrollView(_gasRankScroll, GUILayout.Height(305f));
            if (_gasSnap != null)
            {
                for (int i = 0; i < _gasSnap.Totals.Count; i++)
                {
                    ModGasTotalEntry t = _gasSnap.Totals[i];
                    if (GUILayout.Button(ModL10n.T("[气] ", "[Gas] ") + t.ElemName + " " + FormatMassKg(t.TotalKg),
                        string.Equals(_gasFilterElem, t.ElemId, StringComparison.OrdinalIgnoreCase) ? ModUiTheme.ChipOnStyle : ModUiTheme.ChipOffStyle))
                    {
                        _gasFilterElem = string.Equals(_gasFilterElem, t.ElemId, StringComparison.OrdinalIgnoreCase) ? "" : t.ElemId;
                        RenderGas();
                    }
                }
                for (int i = 0; i < _gasSnap.LiquidTotals.Count; i++)
                {
                    ModGasTotalEntry t = _gasSnap.LiquidTotals[i];
                    if (GUILayout.Button(ModL10n.T("[液] ", "[Liq] ") + t.ElemName + " " + FormatMassKg(t.TotalKg),
                        string.Equals(_gasFilterElem, t.ElemId, StringComparison.OrdinalIgnoreCase) ? ModUiTheme.ChipOnStyle : ModUiTheme.ChipOffStyle))
                    {
                        _gasFilterElem = string.Equals(_gasFilterElem, t.ElemId, StringComparison.OrdinalIgnoreCase) ? "" : t.ElemId;
                        RenderGas();
                    }
                }
            }
            GUILayout.EndScrollView();
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();

            if (_gasMode == ModGasViewMode.ByPressure)
            {
                if (_gradPressure == null) _gradPressure = ModOverlayScales.BuildGradientTexture(ModOverlayScales.Pressure);
                ModUiTheme.DrawLegendBar(_gradPressure, "0 kg", "2 kg", "10+ kg");
            }
            else if (_gasMode == ModGasViewMode.ByTemperature)
            {
                if (_gradTemp == null) _gradTemp = ModOverlayScales.BuildGradientTexture(ModOverlayScales.Temperature);
                ModUiTheme.DrawLegendBar(_gradTemp, "-80℃", "45℃", "1400℃");
            }
            else if (_gasMode == ModGasViewMode.ByOxygen)
            {
                if (_gradOxygen == null) _gradOxygen = ModOverlayScales.BuildGradientTexture(ModOverlayScales.Oxygen);
                ModUiTheme.DrawLegendBar(_gradOxygen, "0 kg", "1 kg", ModL10n.T("4+ kg 氧", "4+ kg O2"));
            }

            if (_gasSnap != null && _gasCanvas.HoverValid)
            {
                int idx = _gasCanvas.HoverSampleY * _gasSnap.SampleW + _gasCanvas.HoverSampleX;
                if (idx >= 0 && idx < _gasSnap.Kind.Length)
                {
                    int wx = _gasCanvas.HoverSampleX * _gasSnap.Step;
                    int wy = _gasCanvas.HoverSampleY * _gasSnap.Step;
                    byte k = _gasSnap.Kind[idx];
                    ushort ei = _gasSnap.ElemIdx[idx];
                    string en = k == 0 ? ModL10n.T("未探索", "Unexplored") :
                        (k == 1 ? ModL10n.T("真空", "Vacuum") : (ei < _gasSnap.Palette.Count ? _gasSnap.Palette[ei].Name : ModL10n.T("未知", "Unknown")));
                    GUILayout.Label(ModL10n.F("({0},{1}) {2} · {3:0.###} kg · {4:0.#}℃  (双击跳转镜头)",
                        "({0},{1}) {2} · {3:0.###} kg · {4:0.#}°C  (Double-click to jump)",
                        wx, wy, en, _gasSnap.Mass[idx], _gasSnap.TempC[idx]), ModUiTheme.SubLabelStyle);
                }
            }
            else GUILayout.Label(ModL10n.T("滚轮缩放 · 左键拖拽平移 · 双击地图格跳转游戏镜头", "Wheel: Zoom · Drag: Pan · Double-click: Jump Camera"), ModUiTheme.SubLabelStyle);

            if (ModUiTheme.DrawResizeGrip(ref _gasRect, WIN_GAS, 440f, 320f, 1180f, 820f))
                _rectsDirty = true;
        }

        void DrawMapOverlayWindow(int id)
        {
            bool closed;
            ModUiTheme.DrawFloatingHeader(
                ModL10n.T("实时元素地图", "Live Element Map"),
                ModL10n.T("缩放小地图 · 透视迷雾 · 跳转", "Zoomable minimap · Reveal Fog"),
                false, ref _mapShaded, out closed);
            if (closed) { ModStorage.ShowMapOverlay = false; ModStorage.Save(); return; }
            if (_mapShaded) return;

            if (Time.unscaledTime >= _nextMapPollAt)
            {
                _nextMapPollAt = Time.unscaledTime + 1.5f;
                RefreshMapSnapshot();
            }

            GUILayout.BeginHorizontal();
            if (ModUiTheme.ToggleButton(ModL10n.T("元素色", "Elements"), _mapMode == ModMapViewMode.ElementColor)) { _mapMode = ModMapViewMode.ElementColor; RenderMap(); }
            if (ModUiTheme.ToggleButton(ModL10n.T("温度热图", "Temp Heatmap"), _mapMode == ModMapViewMode.Temperature)) { _mapMode = ModMapViewMode.Temperature; RenderMap(); }
            if (ModUiTheme.ToggleButton(ModL10n.T("透视迷雾", "Reveal Fog"), _mapMode == ModMapViewMode.RevealFog)) { _mapMode = ModMapViewMode.RevealFog; RenderMap(); }
            bool sd = ModUiTheme.DrawCheck(_mapShowDupes, ModL10n.T("复制人", "Dupes"), GUILayout.Width(74f));
            bool sg = ModUiTheme.DrawCheck(_mapShowGeysers, ModL10n.T("间歇泉", "Geysers"), GUILayout.Width(78f));
            if (sd != _mapShowDupes || sg != _mapShowGeysers) { _mapShowDupes = sd; _mapShowGeysers = sg; RenderMap(); }
            if (GUILayout.Button(ModL10n.T("导出", "Export"), ModUiTheme.ChipOffStyle)) ExportOverlayTexture(_mapTex, "map");
            GUILayout.EndHorizontal();

            if (_mapSnap != null && _mapSnap.Worlds.Count > 1)
            {
                GUILayout.BeginHorizontal();
                for (int i = 0; i < _mapSnap.Worlds.Count; i++)
                {
                    ModOverlayWorldSummary w = _mapSnap.Worlds[i];
                    if (ModUiTheme.ToggleButton(w.Name, _mapSnap.WorldId == w.Id))
                    {
                        _mapWorldReq = w.Id;
                        _nextMapPollAt = 0f;
                    }
                }
                GUILayout.EndHorizontal();
            }

            Rect canvasRect = GUILayoutUtility.GetRect(520f, 340f, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            int cx, cy;
            if (_mapCanvas.DrawAndHandle(canvasRect, _mapTex, _mapSnap != null ? _mapSnap.SampleW : 0, _mapSnap != null ? _mapSnap.SampleH : 0, out cx, out cy) && _mapSnap != null)
            {
                int wx = cx * Math.Max(1, _mapSnap.Step);
                int wy = cy * Math.Max(1, _mapSnap.Step);
                string p, e;
                ExecOk(string.Format(CultureInfo.InvariantCulture, "HELPERCMD FOCUSXY {0} {1} {2}", _mapSnap.WorldId, wx, wy), out p, out e);
            }

            if (_mapSnap != null)
            {
                string info = ModL10n.F("{0} ({1}×{2}) · 建筑数 {3} · 复制人 {4} · 泉 {5}",
                    "{0} ({1}x{2}) · Buildings {3} · Dupes {4} · Geysers {5}",
                    _mapSnap.WorldName, _mapSnap.WorldW, _mapSnap.WorldH, _mapSnap.BuildingCount, _mapSnap.Dupes.Count, _mapSnap.Geysers.Count);
                if (_mapCanvas.HoverValid)
                {
                    int idx = _mapCanvas.HoverSampleY * _mapSnap.SampleW + _mapCanvas.HoverSampleX;
                    if (idx >= 0 && idx < _mapSnap.TempC.Length)
                    {
                        string en = (_mapSnap.ElemIdx.Length == _mapSnap.TempC.Length && _mapSnap.ElemIdx[idx] < _mapSnap.Palette.Count)
                            ? _mapSnap.Palette[_mapSnap.ElemIdx[idx]].Name : "";
                        info = string.Format(CultureInfo.InvariantCulture, "({0},{1}) {2} {3:0.#}°C | {4}",
                            _mapCanvas.HoverSampleX * _mapSnap.Step, _mapCanvas.HoverSampleY * _mapSnap.Step, en, _mapSnap.TempC[idx], info);
                    }
                }
                GUILayout.Label(info, ModUiTheme.SubLabelStyle);
            }

            if (ModUiTheme.DrawResizeGrip(ref _mapRect, WIN_MAP, 460f, 320f, 1280f, 860f))
                _rectsDirty = true;
        }

        void DrawAutoOverlayWindow(int id)
        {
            bool closed;
            ModUiTheme.DrawFloatingHeader(
                ModL10n.T("自动化信号视图", "Automation Signal Map"),
                ModL10n.T("红绿网络 · 异常诊断 · 点击定位", "Signal nets · Anomalies · Focus"),
                false, ref _autoShaded, out closed);
            if (closed) { ModStorage.ShowAutoOverlay = false; ModStorage.Save(); return; }
            if (_autoShaded) return;

            if (Time.unscaledTime >= _nextAutoPollAt)
            {
                _nextAutoPollAt = Time.unscaledTime + 1.0f;
                RefreshAutoSnapshot();
            }

            GUILayout.BeginHorizontal();
            bool oa = ModUiTheme.DrawCheck(_autoOnlyAnomalies, ModL10n.T("仅看异常信号网络", "Issues Only"), GUILayout.Width(144f));
            if (oa != _autoOnlyAnomalies) { _autoOnlyAnomalies = oa; RenderAuto(); }
            if (GUILayout.Button(ModL10n.T("重置视角", "Reset View"), ModUiTheme.ChipOffStyle)) _autoCanvas.Reset();
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            Rect canvasRect = GUILayoutUtility.GetRect(350f, 360f, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            int cx, cy;
            if (_autoCanvas.DrawAndHandle(canvasRect, _autoTex, _autoSnap != null ? _autoSnap.WorldW : 0, _autoSnap != null ? _autoSnap.WorldH : 0, out cx, out cy) && _autoSnap != null)
            {
                string p, e;
                ExecOk(string.Format(CultureInfo.InvariantCulture, "HELPERCMD FOCUSXY {0} {1} {2}", _autoSnap.WorldId, cx, cy), out p, out e);
            }

            GUILayout.BeginVertical(GUILayout.Width(220f));
            GUILayout.Label(ModL10n.T("自动化网络（悬停高亮 · 点击跳转）", "Automation Nets (Hover/Click)"), ModUiTheme.SubLabelStyle);
            _autoListScroll = GUILayout.BeginScrollView(_autoListScroll, GUILayout.Height(340f));
            int nextHover = -1;
            if (_autoSnap != null)
            {
                for (int i = 0; i < _autoSnap.Networks.Count; i++)
                {
                    ModAutoNet net = _autoSnap.Networks[i];
                    if (_autoOnlyAnomalies && string.IsNullOrEmpty(net.AnomalyCode)) continue;
                    string tag = !string.IsNullOrEmpty(net.AnomalyText) ? ("[!" + net.AnomalyText + "] ") :
                        (net.OutputValue > 0 ? ModL10n.T("[绿] ", "[Green] ") : ModL10n.T("[红] ", "[Red] "));
                    string ep = net.Senders.Count > 0 ? net.Senders[0].Name : (net.Receivers.Count > 0 ? net.Receivers[0].Name : "");
                    if (GUILayout.Button(tag + ModL10n.F("网#{0} ({1}格) ", "Net#{0} ({1}) ", net.NetId, net.WireCount) + ep,
                        _autoHighlightNetId == net.NetId ? ModUiTheme.ChipOnStyle : ModUiTheme.ChipOffStyle))
                    {
                        _autoHighlightNetId = net.NetId;
                        RenderAuto();
                        if (net.Wires.Count > 0)
                        {
                            string p, e;
                            ExecOk(string.Format(CultureInfo.InvariantCulture, "HELPERCMD FOCUSXY {0} {1} {2}",
                                _autoSnap.WorldId, net.Wires[0].X, net.Wires[0].Y), out p, out e);
                        }
                    }
                    if (Event.current.type == EventType.Repaint && GUILayoutUtility.GetLastRect().Contains(Event.current.mousePosition))
                        nextHover = net.NetId;
                }
            }
            if (nextHover != _autoHoverNetId) { _autoHoverNetId = nextHover; RenderAuto(); }
            GUILayout.EndScrollView();
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();

            if (ModUiTheme.DrawResizeGrip(ref _autoRect, WIN_AUTO, 460f, 320f, 1280f, 860f))
                _rectsDirty = true;
        }

        void RefreshGasSnapshot()
        {
            string path = Path.Combine(ModStorage.CacheDir, "live_gas.onig");
            string p, e;
            if (ExecOk(string.Format(CultureInfo.InvariantCulture, "HELPERCMD GASSNAP {0}|{1}|{2}", _gasWorldReq, _gasStep, path), out p, out e) && File.Exists(path))
            {
                _gasSnap = ModGasSnapshot.Read(path);
                RenderGas();
            }
        }

        void RenderGas()
        {
            if (_gasSnap != null) _gasSnap.RenderToTexture(_gasMode, _gasFilterElem, ref _gasTex);
        }

        void RefreshMapSnapshot()
        {
            string path = Path.Combine(ModStorage.CacheDir, "live_map.onim");
            string p, e;
            if (ExecOk(string.Format(CultureInfo.InvariantCulture, "HELPERCMD MAPSNAP {0}|{1}|{2}", _mapWorldReq, _mapStep, path), out p, out e) && File.Exists(path))
            {
                _mapSnap = ModMapSnapshot.Read(path);
                RenderMap();
            }
        }

        void RenderMap()
        {
            if (_mapSnap != null) _mapSnap.RenderToTexture(_mapMode, _mapShowDupes, _mapShowGeysers, ref _mapTex);
        }

        void RefreshAutoSnapshot()
        {
            string path = Path.Combine(ModStorage.CacheDir, "live_auto.onia");
            string p, e;
            if (ExecOk(string.Format(CultureInfo.InvariantCulture, "HELPERCMD AUTOSNAP {0}|{1}", _autoWorldReq, path), out p, out e) && File.Exists(path))
            {
                _autoSnap = ModAutoSnapshot.Read(path);
                RenderAuto();
            }
        }

        void RenderAuto()
        {
            if (_autoSnap != null) _autoSnap.RenderToTexture(_autoHighlightNetId, _autoOnlyAnomalies, _autoHoverNetId, ref _autoTex);
        }

        void ParseGeyserTrack(string resp)
        {
            GeyserLiveRow row = new GeyserLiveRow();
            string[] parts = resp.Split('|');
            for (int i = 0; i < parts.Length; i++)
            {
                int col = parts[i].IndexOf(':');
                if (col <= 0) continue;
                string k = parts[i].Substring(0, col).Trim();
                string v = parts[i].Substring(col + 1).Trim();
                if (k == "inst") { int n; if (int.TryParse(v, out n)) { row.InstId = n; row.Ok = true; } }
                else if (k == "phase") int.TryParse(v, out row.Phase);
                else if (k == "remain") float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out row.RemainSec);
                else if (k == "world") int.TryParse(v, out row.WorldId);
                else if (k == "dist") float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out row.DistCells);
            }
            _geyserLive = row;
        }

        ModGeyserRow FindGeyserRow(int instId)
        {
            for (int i = 0; i < _geysers.Count; i++) if (_geysers[i].InstId == instId) return _geysers[i];
            return null;
        }

        void ExportOverlayTexture(Texture2D tex, string prefix)
        {
            string outPath = ModStorage.ExportPng(tex, prefix);
            if (!string.IsNullOrEmpty(outPath)) Log(ModL10n.T("[完成] PNG 图片已导出：", "[Done] PNG exported: ") + outPath, true);
            else Log(ModL10n.T("[失败] 画面尚未就绪，导出失败", "[Failed] View is not ready to export yet"), true);
        }

        static string FormatMassKg(float kg)
        {
            if (kg >= 1000f) return (kg * 0.001f).ToString("0.##", CultureInfo.InvariantCulture) + "t";
            return kg.ToString("0.#", CultureInfo.InvariantCulture) + "kg";
        }
    }
}
