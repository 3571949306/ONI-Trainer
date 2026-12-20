using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace ONITrainer
{
    public sealed class SaveSnapshotInfo
    {
        public string Id;
        public string ColonyKey;
        public string SavePath;
        public string FilePath;
        public string Operation;
        public DateTime Timestamp;
        public long Length;
        public string Sha256;

        public string Display
        {
            get
            {
                return Timestamp.ToString("MM-dd HH:mm:ss") + "  " + Operation + "  " + FormatBytes(Length);
            }
        }

        static string FormatBytes(long bytes)
        {
            if (bytes >= 1024L * 1024L)
                return (bytes / (1024d * 1024d)).ToString("0.0") + " MB";
            if (bytes >= 1024L)
                return (bytes / 1024d).ToString("0") + " KB";
            return bytes + " B";
        }
    }

    internal static class SaveSnapshotManager
    {
        public const int DefaultCapacity = 10;

        static readonly object _sync = new object();
        static readonly JavaScriptSerializer s_json = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 };
        static int _capacity = DefaultCapacity;

        public static int Capacity
        {
            get { lock (_sync) return _capacity; }
            set { lock (_sync) _capacity = Math.Max(1, Math.Min(30, value)); }
        }

        public static string SnapshotsRootDir
        {
            get
            {
                string app = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                return Path.Combine(Path.Combine(app, "ONITrainer"), "snapshots");
            }
        }

        public static string ResolveColonyKey(string savePath, string colonyKey)
        {
            string raw = (colonyKey ?? "").Trim();
            if (raw.Length == 0 && !string.IsNullOrEmpty(savePath))
            {
                try
                {
                    string full = Path.GetFullPath(savePath);
                    string baseName = Path.GetFileNameWithoutExtension(full) ?? "save";
                    string hash8 = Sha256Hex(Encoding.UTF8.GetBytes(full.ToLowerInvariant())).Substring(0, 8);
                    raw = baseName + "_" + hash8;
                }
                catch
                {
                    raw = "default";
                }
            }
            if (raw.Length == 0) raw = "default";
            StringBuilder sb = new StringBuilder(raw.Length);
            for (int i = 0; i < raw.Length; i++)
            {
                char ch = raw[i];
                if (char.IsLetterOrDigit(ch) || ch == '-' || ch == '_' || ch == '.')
                    sb.Append(ch);
                else
                    sb.Append('_');
            }
            string clean = sb.ToString().Trim('_', '.');
            return clean.Length > 0 ? clean : "default";
        }

        public static string GetColonySnapshotDir(string savePath, string colonyKey)
        {
            return Path.Combine(SnapshotsRootDir, ResolveColonyKey(savePath, colonyKey));
        }

        public static SaveSnapshotInfo Capture(string savePath, string operation, bool writePersistentBak)
        {
            return Capture(savePath, null, operation, writePersistentBak);
        }

        public static SaveSnapshotInfo Capture(string savePath, string colonyKey, string operation, bool writePersistentBak)
        {
            if (string.IsNullOrEmpty(savePath)) throw new ArgumentException("savePath is empty");
            string full = Path.GetFullPath(savePath);
            if (!File.Exists(full)) throw new FileNotFoundException("存档文件不存在", full);

            byte[] data = ReadAllBytesShared(full);
            if (data.Length == 0) throw new InvalidDataException("存档文件为空");

            string sha = Sha256Hex(data);
            string key = ResolveColonyKey(full, colonyKey);
            DateTime now = DateTime.Now;
            string opText = string.IsNullOrEmpty(operation) ? "手动快照" : operation;

            lock (_sync)
            {
                string dir = Path.Combine(SnapshotsRootDir, key);
                Directory.CreateDirectory(dir);
                List<SaveSnapshotInfo> items = LoadIndexLocked(dir);

                if (items.Count > 0 && string.Equals(items[items.Count - 1].Sha256, sha, StringComparison.OrdinalIgnoreCase))
                {
                    if (!string.IsNullOrEmpty(items[items.Count - 1].FilePath) && File.Exists(items[items.Count - 1].FilePath))
                    {
                        if (writePersistentBak) WritePersistentBak(full, data);
                        return items[items.Count - 1];
                    }
                }

                string id = now.ToString("yyyyMMdd_HHmmss_fff", CultureInfo.InvariantCulture) + "_" + sha.Substring(0, 6);
                string snapFile = Path.Combine(dir, id + ".sav");
                AtomicWrite(snapFile, data, null);

                SaveSnapshotInfo info = new SaveSnapshotInfo
                {
                    Id = id,
                    ColonyKey = key,
                    SavePath = full,
                    FilePath = snapFile,
                    Operation = opText,
                    Timestamp = now,
                    Length = data.Length,
                    Sha256 = sha
                };
                items.Add(info);

                while (items.Count > _capacity)
                {
                    SaveSnapshotInfo oldest = items[0];
                    items.RemoveAt(0);
                    TryDeleteFile(oldest.FilePath);
                }

                SaveIndexLocked(dir, items);
                if (writePersistentBak) WritePersistentBak(full, data);
                return info;
            }
        }

        public static SaveSnapshotInfo[] GetSnapshots(string savePath, string colonyKey = null)
        {
            if (string.IsNullOrEmpty(savePath) && string.IsNullOrEmpty(colonyKey))
                return new SaveSnapshotInfo[0];

            lock (_sync)
            {
                string dir = GetColonySnapshotDir(savePath, colonyKey);
                List<SaveSnapshotInfo> items = LoadIndexLocked(dir);
                if (items.Count == 0 && !string.IsNullOrEmpty(savePath) && !string.IsNullOrEmpty(colonyKey))
                {
                    string fallbackDir = GetColonySnapshotDir(savePath, null);
                    if (!string.Equals(dir, fallbackDir, StringComparison.OrdinalIgnoreCase))
                        items = LoadIndexLocked(fallbackDir);
                }
                SaveSnapshotInfo[] result = new SaveSnapshotInfo[items.Count];
                for (int i = items.Count - 1; i >= 0; i--)
                    result[items.Count - 1 - i] = items[i];
                return result;
            }
        }

        public static int GetSnapshotCount(string savePath, string colonyKey = null)
        {
            return GetSnapshots(savePath, colonyKey).Length;
        }

        public static SaveSnapshotInfo RestoreLatest(string savePath, string colonyKey = null)
        {
            SaveSnapshotInfo[] snaps = GetSnapshots(savePath, colonyKey);
            if (snaps.Length == 0)
                throw new InvalidOperationException("该存档没有可恢复的快照");
            return RestoreSnapshot(savePath, snaps[0].Id, colonyKey);
        }

        public static SaveSnapshotInfo RestoreSnapshot(string savePath, string snapshotId, string colonyKey = null)
        {
            if (string.IsNullOrEmpty(savePath)) throw new ArgumentException("savePath is empty");
            if (string.IsNullOrEmpty(snapshotId)) throw new ArgumentException("snapshotId is empty");
            string full = Path.GetFullPath(savePath);

            SaveSnapshotInfo targetInfo = null;
            lock (_sync)
            {
                string dir = GetColonySnapshotDir(full, colonyKey);
                List<SaveSnapshotInfo> items = LoadIndexLocked(dir);
                targetInfo = FindById(items, snapshotId);
                if (targetInfo == null && !string.IsNullOrEmpty(colonyKey))
                {
                    items = LoadIndexLocked(GetColonySnapshotDir(full, null));
                    targetInfo = FindById(items, snapshotId);
                }
            }
            if (targetInfo == null)
                throw new InvalidOperationException("找不到指定的快照：" + snapshotId);
            if (string.IsNullOrEmpty(targetInfo.FilePath) || !File.Exists(targetInfo.FilePath))
                throw new FileNotFoundException("快照数据文件已丢失", targetInfo.FilePath ?? snapshotId);

            byte[] data = ReadAllBytesShared(targetInfo.FilePath);
            string sha = Sha256Hex(data);
            if (!string.Equals(sha, targetInfo.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("快照 SHA-256 校验失败，已取消恢复");

            string targetDir = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(targetDir) && !Directory.Exists(targetDir)) Directory.CreateDirectory(targetDir);
            string before = full + ".before-restore";
            AtomicWrite(full, data, before);
            return targetInfo;
        }

        public static bool DeleteSnapshot(string savePath, string snapshotId, string colonyKey = null)
        {
            if (string.IsNullOrEmpty(snapshotId)) return false;
            lock (_sync)
            {
                string dir = GetColonySnapshotDir(savePath, colonyKey);
                if (DeleteFromDirLocked(dir, snapshotId)) return true;
                if (!string.IsNullOrEmpty(savePath) && !string.IsNullOrEmpty(colonyKey))
                {
                    string fallbackDir = GetColonySnapshotDir(savePath, null);
                    if (!string.Equals(dir, fallbackDir, StringComparison.OrdinalIgnoreCase))
                        return DeleteFromDirLocked(fallbackDir, snapshotId);
                }
                return false;
            }
        }

        static bool DeleteFromDirLocked(string dir, string snapshotId)
        {
            List<SaveSnapshotInfo> items = LoadIndexLocked(dir);
            for (int i = 0; i < items.Count; i++)
            {
                if (string.Equals(items[i].Id, snapshotId, StringComparison.OrdinalIgnoreCase))
                {
                    TryDeleteFile(items[i].FilePath);
                    items.RemoveAt(i);
                    SaveIndexLocked(dir, items);
                    return true;
                }
            }
            return false;
        }

        public static void Clear(string savePath, string colonyKey = null)
        {
            lock (_sync)
            {
                string dir = GetColonySnapshotDir(savePath, colonyKey);
                if (!Directory.Exists(dir)) return;
                List<SaveSnapshotInfo> items = LoadIndexLocked(dir);
                for (int i = 0; i < items.Count; i++) TryDeleteFile(items[i].FilePath);
                TryDeleteFile(Path.Combine(dir, "index.json"));
            }
        }

        static SaveSnapshotInfo FindById(List<SaveSnapshotInfo> items, string id)
        {
            for (int i = 0; i < items.Count; i++)
                if (string.Equals(items[i].Id, id, StringComparison.OrdinalIgnoreCase))
                    return items[i];
            return null;
        }

        sealed class IndexDiskItem
        {
            public string Id { get; set; }
            public string ColonyKey { get; set; }
            public string SavePath { get; set; }
            public string FileName { get; set; }
            public string Operation { get; set; }
            public string TimestampUtc { get; set; }
            public long Length { get; set; }
            public string Sha256 { get; set; }
        }

        // 索引中的 FileName 必须是快照目录下的纯文件名：拒绝绝对路径、目录分隔符、盘符/ADS、".."。
        static bool TryResolveSnapshotFilePath(string dir, string fileName, out string fullPath)
        {
            fullPath = null;
            if (string.IsNullOrEmpty(dir) || string.IsNullOrEmpty(fileName)) return false;
            if (fileName == "." || fileName == "..") return false;
            if (fileName.IndexOf('\0') >= 0) return false;
            if (fileName.IndexOf('/') >= 0 || fileName.IndexOf('\\') >= 0 || fileName.IndexOf(':') >= 0) return false;
            if (Path.IsPathRooted(fileName)) return false;
            if (fileName.IndexOf("..", StringComparison.Ordinal) >= 0) return false;
            if (fileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return false;
            if (!string.Equals(Path.GetFileName(fileName), fileName, StringComparison.Ordinal)) return false;
            try
            {
                string fullDir = Path.GetFullPath(dir);
                string candidate = Path.GetFullPath(Path.Combine(fullDir, fileName));
                string prefix = fullDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
                if (!candidate.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;
                fullPath = candidate;
                return true;
            }
            catch { return false; }
        }

        static List<SaveSnapshotInfo> LoadIndexLocked(string dir)
        {
            List<SaveSnapshotInfo> list = new List<SaveSnapshotInfo>();
            try
            {
                string idxPath = Path.Combine(dir, "index.json");
                if (!File.Exists(idxPath)) return list;
                string raw = File.ReadAllText(idxPath, Encoding.UTF8);
                IndexDiskItem[] arr = s_json.Deserialize<IndexDiskItem[]>(raw);
                if (arr == null) return list;
                bool pruned = false;
                for (int i = 0; i < arr.Length; i++)
                {
                    IndexDiskItem d = arr[i];
                    if (d == null || string.IsNullOrEmpty(d.Id) || string.IsNullOrEmpty(d.FileName))
                    {
                        pruned = true;
                        continue;
                    }
                    string fp;
                    if (!TryResolveSnapshotFilePath(dir, d.FileName, out fp))
                    {
                        // 非法索引项（路径穿越 / 绝对路径 / 子目录）直接丢弃，随后重写清洗后的索引。
                        pruned = true;
                        continue;
                    }
                    if (!File.Exists(fp))
                    {
                        pruned = true;
                        continue;
                    }
                    DateTime ts;
                    if (DateTime.TryParseExact(d.TimestampUtc ?? "", "yyyy-MM-ddTHH:mm:ss.fffZ",
                        CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out ts))
                        ts = ts.ToLocalTime();
                    else
                        ts = File.GetLastWriteTime(fp);

                    list.Add(new SaveSnapshotInfo
                    {
                        Id = d.Id,
                        ColonyKey = d.ColonyKey ?? "",
                        SavePath = d.SavePath ?? "",
                        FilePath = fp,
                        Operation = d.Operation ?? "快照",
                        Timestamp = ts,
                        Length = d.Length > 0 ? d.Length : new FileInfo(fp).Length,
                        Sha256 = d.Sha256 ?? ""
                    });
                }
                if (pruned) SaveIndexLocked(dir, list);
            }
            catch { }
            return list;
        }

        static void SaveIndexLocked(string dir, List<SaveSnapshotInfo> items)
        {
            try
            {
                Directory.CreateDirectory(dir);
                List<IndexDiskItem> disk = new List<IndexDiskItem>(items.Count);
                for (int i = 0; i < items.Count; i++)
                {
                    SaveSnapshotInfo s = items[i];
                    disk.Add(new IndexDiskItem
                    {
                        Id = s.Id,
                        ColonyKey = s.ColonyKey,
                        SavePath = s.SavePath,
                        FileName = Path.GetFileName(s.FilePath ?? (s.Id + ".sav")),
                        Operation = s.Operation,
                        TimestampUtc = s.Timestamp.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture),
                        Length = s.Length,
                        Sha256 = s.Sha256
                    });
                }
                string json = s_json.Serialize(disk.ToArray());
                AtomicWrite(Path.Combine(dir, "index.json"), new UTF8Encoding(false).GetBytes(json), null);
            }
            catch { }
        }

        static void TryDeleteFile(string path)
        {
            try { if (!string.IsNullOrEmpty(path) && File.Exists(path)) File.Delete(path); } catch { }
        }

        static void WritePersistentBak(string savePath, byte[] data)
        {
            try { AtomicWrite(savePath + ".bak", data, null); } catch { }
        }

        static byte[] ReadAllBytesShared(string path)
        {
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (MemoryStream ms = new MemoryStream())
            {
                byte[] buffer = new byte[128 * 1024];
                int n;
                while ((n = fs.Read(buffer, 0, buffer.Length)) > 0) ms.Write(buffer, 0, n);
                return ms.ToArray();
            }
        }

        static string Sha256Hex(byte[] data)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(data);
                StringBuilder sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2"));
                return sb.ToString();
            }
        }

        static void AtomicWrite(string path, byte[] data, string backupPath)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            string tmp = path + ".trainer-tmp";
            if (File.Exists(tmp)) File.Delete(tmp);

            using (FileStream fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                fs.Write(data, 0, data.Length);
                fs.Flush(true);
            }

            try
            {
                if (File.Exists(path))
                    File.Replace(tmp, path, string.IsNullOrEmpty(backupPath) ? null : backupPath, true);
                else
                    File.Move(tmp, path);
            }
            catch
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                throw;
            }
        }
    }
}
