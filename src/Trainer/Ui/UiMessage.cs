using System;

namespace ONITrainer.Ui
{
    public static class UiMessage
    {
        public static string FallbackDetail
        {
            get
            {
                return TrainerL10n.T(
                    "操作没有成功（原因未识别）。建议：重试一次；仍失败请在「设置 → 打开日志目录」查看 trainer.log。",
                    "The action did not succeed. Try again, or open the log folder in Settings to inspect trainer.log.");
            }
        }

        public static string Detail(string raw)
        {
            if (string.IsNullOrEmpty(raw))
                return TrainerL10n.T("（无原始信息）", "(No additional detail)");
            return raw;
        }

        public static string Humanize(string raw)
        {
            string s = (raw == null) ? "" : raw.Trim();
            if (s.Length == 0)
            {
                return TrainerL10n.T(
                    "操作没有成功（没有返回具体原因）。建议：重试一次；仍失败请点「设置 → 打开日志目录」查看详情。",
                    "The action did not succeed (no detail returned). Try again, or check the log folder in Settings.");
            }

            string lower = s.ToLowerInvariant();

            if (s.Contains("存档") && s.Contains("版本") && s.Contains("验证"))
            {
                return TrainerL10n.T(
                    "这个存档的版本比修改器最近验证过的更新（仍可使用，修改前已自动备份）。建议：先创建一份快照再修改；若游戏异常可用快照恢复。",
                    "This save version is newer than the last tested build (it still works and an auto-backup was created). Create a snapshot before making major edits.");
            }

            if ((s.Contains("SHA-256") || lower.Contains("sha256") || lower.Contains("sha-256"))
                && (s.Contains("校验") || s.Contains("失败") || lower.Contains("check")))
            {
                return TrainerL10n.T(
                    "社区种子库有文件下载不完整（本次已跳过该分片）。建议：点「重新同步」；仍失败可在设置里换镜像源。",
                    "A community seed shard failed verification and was skipped. Click Sync again or switch mirror in Source Settings.");
            }
            if (s.Contains("分片") && (s.Contains("失败") || s.Contains("损坏")))
            {
                return TrainerL10n.T(
                    "种子库分片下载失败（网络不稳定，或镜像源暂时不可用）。建议：稍后重试；一直失败可在设置里换镜像源。",
                    "Failed to download a community seed shard. Check your connection or try a mirror in Source Settings.");
            }

            if (lower.Contains("manifest") || s.Contains("获取索引") || s.Contains("无法连接社区仓库")
                || s.Contains("无法连接种子库") || s.Contains("社区索引") || s.Contains("索引拉取"))
            {
                return TrainerL10n.T(
                    "连不上种子库（网络或镜像不可用）。建议：检查网络 / 在设置里换镜像源 / 稍后重试。",
                    "Could not reach the community seed index. Check your network, configure a mirror, or retry later.");
            }

            if (s.StartsWith("ERR", StringComparison.OrdinalIgnoreCase)
                || lower.Contains("err code:") || lower.Contains("err not-in-save"))
                return HumanizeBridgeError(s);

            if (s.Contains("未响应") || (s.Contains("游戏") && (s.Contains("超时") || s.Contains("响应")))
                || lower.Contains("not responding"))
            {
                return TrainerL10n.T(
                    "游戏暂时没有响应（可能在加载、暂停或卡顿）。建议：等游戏画面恢复后重试；必要时重启游戏。",
                    "The game did not respond in time (it may be loading or busy). Wait a moment and try again.");
            }

            if (s.Contains("占用") || s.Contains("另一个程序") || s.Contains("另一进程") || s.Contains("拒绝访问")
                || lower.Contains("being used by another process") || lower.Contains("in use by another")
                || lower.Contains("access is denied") || lower.Contains("unauthorizedaccess"))
            {
                return TrainerL10n.T(
                    "目标文件被其他程序占用或没有写入权限（可能游戏或安全软件正在读写）。建议：稍后重试，或将修改器加入白名单。",
                    "The target file is in use or access was denied. Close any locking program, or add the trainer to antivirus exclusions.");
            }

            if (s.Contains("超时") || s.Contains("连接失败") || lower.Contains("timed out") || lower.Contains("timeout")
                || lower.Contains("could not connect") || lower.Contains("connection"))
            {
                return TrainerL10n.T(
                    "网络请求超时或连接失败（服务器连不上，或网络太慢）。建议：检查网络或代理后重试；同步种子库时可在设置里换镜像源。",
                    "The network request timed out or failed to connect. Check your internet connection or proxy settings and retry.");
            }

            if (s.Contains("不完整") || s.Contains("大小校验失败") || lower.Contains("incomplete"))
            {
                return TrainerL10n.T(
                    "下载的文件不完整。建议：重新下载一次；仍失败请检查网络或稍后再试。",
                    "The downloaded file was incomplete. Try downloading again.");
            }

            if ((s.Contains("缺少") || s.Contains("缺失") || s.Contains("释放"))
                && (s.Contains("组件") || lower.Contains(".dll")))
            {
                return TrainerL10n.T(
                    "内置组件缺失或被拦截（可能被安全软件隔离）。建议：重新下载完整程序，或将程序加入安全软件白名单。",
                    "A built-in helper file is missing or blocked (possibly by antivirus). Re-download the portable EXE or add an exclusion.");
            }

            if (s.Contains("不在存档") || s.Contains("未进入存档") || s.Contains("进入存档后"))
                return TrainerL10n.T("游戏还没进入存档，请先进入存档后再试。", "Load into a colony save in the game first, then try again.");
            if (s.Contains("未找到存活复制人") || s.Contains("没有找到存活复制人") || s.Contains("未找到可应用的复制人"))
                return TrainerL10n.T("当前存档里没有找到可操作的复制人。请确认存档已加载完成后重试。", "No living Duplicants found in the current save.");
            if (s.Contains("未选中") || s.Contains("没有选中") || s.Contains("未点选"))
                return TrainerL10n.T("游戏里没有选中目标。请先在游戏画面点选目标后再试。", "Nothing is selected in the game. Select a target first and retry.");
            if (s.Contains("鼠标") && (s.Contains("不在地图") || s.Contains("无法读取")))
                return TrainerL10n.T("鼠标不在游戏地图格上，请将鼠标移到游戏地图内再试。", "Move your cursor over a valid game map cell and retry.");
            if (s.Contains("尚未定位到有效地图格"))
                return TrainerL10n.T("还没定位到有效地图格，请先在游戏画面点击选中一格后再试。", "Select or hover a valid game cell first, then try again.");
            if (s.Contains("受保护"))
                return TrainerL10n.T("目标格受保护（中子质、建筑、砖块、生物或复制人），已自动跳过。请换一格气体/液体再试。", "Target cell is protected (neutronium, tile, building, critter, or Duplicant) and was skipped.");

            if (ContainsCjk(s))
            {
                if (TrainerL10n.IsEnglish)
                    return TrainerL10n.Translate(s);
                if (s.Contains("建议") || s.Contains("请") || s.Contains("重试"))
                    return s;
                return AppendAdvice(s);
            }

            return FallbackDetail;
        }

        public static string HumanizeLine(string line)
        {
            if (string.IsNullOrEmpty(line)) return line;

            string prefix;
            string rest;
            if (line.StartsWith("[失败]", StringComparison.Ordinal)) { prefix = "[失败] "; rest = line.Substring(4).Trim(); }
            else if (line.StartsWith("[错误]", StringComparison.Ordinal)) { prefix = "[错误] "; rest = line.Substring(4).Trim(); }
            else if (line.StartsWith("[警告]", StringComparison.Ordinal)) { prefix = "[警告] "; rest = line.Substring(4).Trim(); }
            else return line;
            if (rest.Length == 0) return line;

            string label = "";
            int colon = rest.IndexOf('：');
            if (colon > 0 && colon < rest.Length - 1 && colon <= 40)
            {
                label = rest.Substring(0, colon + 1);
                rest = rest.Substring(colon + 1).Trim();
            }

            string human = Humanize(rest);
            if (string.Equals(human, rest, StringComparison.Ordinal)) return line;
            return prefix + label + human;
        }

        static string HumanizeBridgeError(string raw)
        {
            string s = raw.ToLowerInvariant();
            if (s.Contains("not-in-save"))
                return TrainerL10n.T("游戏还没进入存档，请回到游戏进入存档后再试。", "Load a colony save in the game first, then try again.");
            if (s.Contains("no-selected-cell"))
                return TrainerL10n.T("未选中游戏地图格：请先在游戏地图上左键点击一格（出现白色虚线框），再点生成。",
                    "No map tile selected. Left-click an open tile in-game (white dashed box) before spawning.");
            if (s.Contains("blocked-cell"))
                return TrainerL10n.T("所选格被固体砖阻挡，无法生成。请先左键选中一格空地或可通行格。",
                    "Selected tile is blocked by a solid tile. Select an open or passable tile first.");
            if (s.Contains("space-cell"))
                return TrainerL10n.T("所选格位于太空真空区或无效区域，无法生成。",
                    "Selected tile is in space or outside the playable world.");
            if (s.Contains("no-pod"))
                return TrainerL10n.T("当前星球未找到打印舱或传送点。",
                    "No Printing Pod or teleporter found on the active planetoid.");
            if (s.Contains("no-selection"))
                return TrainerL10n.T("游戏里没有选中目标。请先在游戏画面点选目标科技或格子再试。", "Nothing selected. Click a tech node or map cell in the game first.");
            if (s.Contains("main-timeout") || s.Contains("timeout") || s.Contains("timed-out"))
                return TrainerL10n.T("游戏画面正忙或仍在加载，操作等待超时。请稍后再试。", "The game took too long to respond. Wait for loading/lag to clear and retry.");
            if (s.Contains("no-pipe") || s.Contains("connect") || s.Contains("busy") || s.Contains("write-timeout"))
                return TrainerL10n.T("与游戏的连接暂时不可用。请等右上角连接状态变绿后再试；持续失败请重启游戏。", "Connection to the game is temporarily busy or unavailable. Wait for the green Ready badge or restart the game.");
            if (s.Contains("no-hook") || s.Contains("not-ready") || s.Contains("no-helper")
                || s.Contains("no-db") || s.Contains("no-class") || s.Contains("missing-field") || s.Contains("no-static"))
                return TrainerL10n.T("游戏连接尚未就绪，请等待右上角连接状态显示「已连接存档 · 功能就绪」后再试。", "Game connection is not ready yet. Wait for the green 'Save connected · Ready' badge.");
            if (s.Contains("no-tech") || s.Contains("empty") || s.Contains("args") || s.Contains("no-open-api") || s.Contains("open-failed"))
                return TrainerL10n.T("游戏里没有找到对应目标或界面尚未打开。请确认已进入对应界面后再试。", "Target data was not found or the matching game screen is not open yet.");
            return TrainerL10n.T("无法完成该操作，请确认已进入存档且目标有效后再试。", "Could not complete this action. Make sure a valid save and target are loaded.");
        }

        static string AppendAdvice(string s)
        {
            string body = s.TrimEnd();
            int n = body.Length;
            if (n > 0 && (body[n - 1] == '。' || body[n - 1] == '.' || body[n - 1] == '！' || body[n - 1] == '!'))
                body = body.Substring(0, n - 1);
            return body + "。请重试一次；仍失败可在「设置 → 打开日志目录」查看日志。";
        }

        static bool ContainsCjk(string s)
        {
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c >= '\u4E00' && c <= '\u9FFF') return true;
            }
            return false;
        }
    }
}
