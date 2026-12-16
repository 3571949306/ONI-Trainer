using System;

namespace ONITrainer.Ui
{
    // 错误信息人话化（批A · A2）。
    // 统一 UI 展示出口：Humanize/HumanizeLine 给玩家看「发生了什么 + 建议怎么做」；
    // 原始技术串只经 Detail 放进 tooltip 或 trainer.log 的 [详情] 行，不再直接上屏。
    // 只做文案映射，不接触 Bridge/网络层逻辑，也不改任何协议命令常量。
    public static class UiMessage
    {
        // 未识别错误兜底
        public const string FallbackDetail = "操作没有成功（原因未识别）。建议：重试一次；仍失败请点「设置 → 打开日志目录」把 trainer.log 发给作者。";

        /// <summary>原样返回原始串，供 tooltip / 日志详情使用。</summary>
        public static string Detail(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "（无原始信息）";
            return raw;
        }

        /// <summary>
        /// 把一条原始错误串转成「人话 + 建议动作」。
        /// 已带建议/已人话的中文串保持原样，技术串命中词库后改写。
        /// </summary>
        public static string Humanize(string raw)
        {
            string s = (raw == null) ? "" : raw.Trim();
            if (s.Length == 0)
                return "操作没有成功（没有返回具体原因）。建议：重试一次；仍失败请点「设置 → 打开日志目录」查看详情。";

            string lower = s.ToLowerInvariant();

            // 0) 存档头版本提示（比验证版本新/旧）
            if (s.Contains("存档") && s.Contains("版本") && s.Contains("验证"))
                return "这个存档的版本比修改器验证过的更新（仍可使用，修改前已自动备份）。建议：先创建一份快照再修改；若游戏异常可用快照恢复。";

            // 1) 社区种子库分片 SHA-256 校验失败
            if ((s.Contains("SHA-256") || lower.Contains("sha256") || lower.Contains("sha-256"))
                && (s.Contains("校验") || s.Contains("失败") || lower.Contains("check")))
                return "社区种子库有文件下载不完整（本次已跳过该分片）。建议：点「重新同步」；仍失败可在设置里换镜像源。";
            if (s.Contains("分片") && (s.Contains("失败") || s.Contains("损坏")))
                return "种子库分片下载失败（网络不稳定，或镜像源暂时不可用）。建议：稍后重试；一直失败可在设置里换镜像源。";

            // 2) manifest / 索引拉取失败
            if (lower.Contains("manifest") || s.Contains("获取索引") || s.Contains("无法连接社区仓库")
                || s.Contains("无法连接种子库") || s.Contains("社区索引") || s.Contains("索引拉取"))
                return "连不上种子库（网络或镜像不可用）。建议：检查网络 / 在设置里换镜像源 / 稍后重试。";

            // 3) 桥接命令 ERR（游戏侧拒绝）
            if (s.StartsWith("ERR", StringComparison.OrdinalIgnoreCase)
                || lower.Contains("err code:") || lower.Contains("err not-in-save"))
                return HumanizeBridgeError(s);

            // 4) 游戏进程没响应 / 主线程超时
            if (s.Contains("未响应") || (s.Contains("游戏") && (s.Contains("超时") || s.Contains("响应")))
                || lower.Contains("not responding"))
                return "游戏暂时没有响应（可能在加载、暂停或卡顿）。建议：等游戏画面恢复后重试；必要时重启游戏。";

            // 5) 文件被占用 / 权限不足
            if (s.Contains("占用") || s.Contains("另一个程序") || s.Contains("另一进程") || s.Contains("拒绝访问")
                || lower.Contains("being used by another process") || lower.Contains("in use by another")
                || lower.Contains("access is denied") || lower.Contains("unauthorizedaccess"))
                return "目标文件被其他程序占用或没有写入权限（可能游戏或杀毒软件正在读写）。建议：关闭游戏/杀毒扫描后重试，或把修改器加入白名单。";

            // 6) 网络超时 / 连接失败
            if (s.Contains("超时") || s.Contains("连接失败") || lower.Contains("timed out") || lower.Contains("timeout")
                || lower.Contains("could not connect") || lower.Contains("connection"))
                return "网络请求超时或连接失败（服务器连不上，或网络太慢）。建议：检查网络/代理后重试；同步种子库时可在设置里换镜像源。";

            // 7) 下载文件不完整
            if (s.Contains("不完整") || s.Contains("大小校验失败") || lower.Contains("incomplete"))
                return "下载的文件不完整。建议：重新下载一次；仍失败请检查网络或稍后再试。";

            // 8) 内置组件缺失（桥接/助手 DLL 被杀毒软件删掉等）
            if ((s.Contains("缺少") || s.Contains("缺失") || s.Contains("释放"))
                && (s.Contains("组件") || lower.Contains(".dll")))
                return "内置组件缺失或被拦截（可能解压不完整，或被杀毒软件删除）。建议：重新解压完整程序包；装了杀毒软件请把程序加入白名单。";

            // 9) 常见游戏侧拒绝原因：补精确建议（避免一律落到通用兜底）
            if (s.Contains("不在存档") || s.Contains("未进入存档") || s.Contains("进入存档后"))
                return "游戏还没进入存档，这次操作被拒绝了。建议：回到游戏进入存档后再试。";
            if (s.Contains("未找到存活复制人") || s.Contains("没有找到存活复制人") || s.Contains("未找到可应用的复制人"))
                return "当前存档里没有找到可操作的复制人。建议：确认存档已加载完成、复制人存活后重试。";
            if (s.Contains("未选中") || s.Contains("没有选中") || s.Contains("未点选"))
                return "游戏里没有选中目标。建议：先在游戏画面点选目标后再试。";
            if (s.Contains("鼠标") && (s.Contains("不在地图") || s.Contains("无法读取")))
                return "鼠标不在游戏地图格上，读不到目标位置。建议：把鼠标移到游戏画面里的地图格上再试。";
            if (s.Contains("尚未定位到有效地图格"))
                return "还没定位到有效地图格。建议：先在游戏画面点击选中一格后再试。";
            if (s.Contains("受保护"))
                return "目标格受保护（中子质、建筑、砖块、生物或复制人），已跳过来防崩档。建议：换一格气体/液体再试。";

            // 10) 已经是中文人话的：带建议动作的直接放行；不带建议的补一句通用建议
            if (ContainsCjk(s))
            {
                if (s.Contains("建议") || s.Contains("请") || s.Contains("重试"))
                    return s;
                return AppendAdvice(s);
            }

            // 10) 兜底
            return FallbackDetail;
        }

        /// <summary>
        /// 处理 MainForm 日志行：仅对 [失败]/[错误]/[警告] 行做「人话化」，
        /// 保留原有的「[失败] 上下文：」前缀；其它行原样返回。
        /// </summary>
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
                return "游戏还没进入存档，这次操作被拒绝了。建议：回到游戏进入存档后再试。";
            if (s.Contains("no-selection"))
                return "游戏里没有选中目标。建议：先在游戏画面点选目标科技或格子，再试一次。";
            if (s.Contains("main-timeout") || s.Contains("timeout") || s.Contains("timed-out"))
                return "游戏主线程太忙，这次操作等待超时了。建议：等游戏加载/卡顿结束后重试；连续失败请打开日志目录反馈。";
            if (s.Contains("no-pipe") || s.Contains("connect") || s.Contains("busy") || s.Contains("write-timeout"))
                return "跟游戏的连接暂时不可用（桥接组件未就绪或游戏正忙）。建议：等状态条变绿后再试；持续失败请重启游戏。";
            if (s.Contains("no-hook") || s.Contains("not-ready") || s.Contains("no-helper")
                || s.Contains("no-db") || s.Contains("no-class") || s.Contains("missing-field") || s.Contains("no-static"))
                return "桥接组件还没准备好，无法执行这次操作。建议：等状态条显示「已连接存档 · 功能就绪」后重试；一直不变请重启游戏。";
            if (s.Contains("no-tech") || s.Contains("empty") || s.Contains("args") || s.Contains("no-open-api") || s.Contains("open-failed"))
                return "游戏里没有找到对应数据（可能版本不匹配或当前界面不对）。建议：确认已进入存档并打开对应界面后重试。";
            return "游戏拒绝了这次操作（可能未进存档，或目标无效）。建议：确认已进入存档后重试；持续失败请打开日志目录反馈。";
        }

        static string AppendAdvice(string s)
        {
            string body = s.TrimEnd();
            int n = body.Length;
            if (n > 0 && (body[n - 1] == '。' || body[n - 1] == '.' || body[n - 1] == '！' || body[n - 1] == '!'))
                body = body.Substring(0, n - 1);
            return body + "。建议：重试一次；仍失败请点「设置 → 打开日志目录」反馈。";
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
