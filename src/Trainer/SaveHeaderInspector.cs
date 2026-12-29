using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace ONITrainer
{
    public sealed class SaveHeaderInfo
    {
        public string Path;
        public long FileSize;
        public string Sha256;
        public int NumberOfCycles;
        public int NumberOfDuplicants;
        public string BaseName;
        public bool IsAutoSave;
        public string OriginalSaveName;
        public int SaveMajorVersion;
        public int SaveMinorVersion;
        public string ClusterId;
        public bool SandboxEnabled;
        public string ColonyGuid;
        public List<string> DlcIds = new List<string>();
        public string HeaderJson;

        public bool IsExpectedVersion
        {
            get { return SaveMajorVersion == SaveHeaderInspector.ExpectedMajorVersion && SaveMinorVersion == SaveHeaderInspector.ExpectedMinorVersion; }
        }

        public bool IsVerifiedVersion
        {
            get { return IsExpectedVersion; }
        }

        // Non-blocking: players are never locked out of trainer features.
        public bool CanWrite
        {
            get { return true; }
        }

        public string WarningHint
        {
            get
            {
                if (SandboxEnabled) return "当前为沙盒存档（已解除限制，建议先建快照）";
                if (!IsExpectedVersion) return string.Format(CultureInfo.InvariantCulture,
                    "存档版本 {0}.{1}（非原验证版本 {2}.{3}，建议先建快照）",
                    SaveMajorVersion, SaveMinorVersion,
                    SaveHeaderInspector.ExpectedMajorVersion, SaveHeaderInspector.ExpectedMinorVersion);
                return "";
            }
        }

        public string WriteBlockReason
        {
            get { return WarningHint; }
        }

        public string DisplaySummary
        {
            get
            {
                return string.Format(CultureInfo.InvariantCulture,
                    "{0}  ·  Cycle {1}  ·  {2} 人  ·  存档 {3}.{4}  ·  {5}  ·  SHA-256 {6}",
                    string.IsNullOrEmpty(BaseName) ? System.IO.Path.GetFileName(Path) : BaseName,
                    NumberOfCycles, NumberOfDuplicants, SaveMajorVersion, SaveMinorVersion,
                    SandboxEnabled ? "沙盒" : (IsExpectedVersion ? "普通" : "未知版本"),
                    string.IsNullOrEmpty(Sha256) ? "—" : Sha256.Substring(0, Math.Min(12, Sha256.Length)));
            }
        }
    }

    internal static class SaveHeaderInspector
    {
        public const int ExpectedMajorVersion = 7;
        public const int ExpectedMinorVersion = 39;

        static readonly JavaScriptSerializer s_json = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 };

        public static SaveHeaderInfo Read(string path)
        {
            if (string.IsNullOrEmpty(path)) throw new ArgumentException("path is empty");
            if (!File.Exists(path)) throw new FileNotFoundException("存档不存在", path);
            byte[] data;
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (MemoryStream ms = new MemoryStream())
            {
                byte[] buffer = new byte[128 * 1024];
                int n;
                while ((n = fs.Read(buffer, 0, buffer.Length)) > 0) ms.Write(buffer, 0, n);
                data = ms.ToArray();
            }
            if (data.Length < 32 || data[16] != '{') throw new InvalidDataException("不是受支持的 ONI 存档头格式");

            string text = Encoding.UTF8.GetString(data, 16, Math.Min(data.Length - 16, 1024 * 1024));
            string json = ExtractFirstObject(text);
            Dictionary<string, object> root = s_json.Deserialize<Dictionary<string, object>>(json);
            if (root == null) throw new InvalidDataException("存档头 JSON 无效");

            SaveHeaderInfo info = new SaveHeaderInfo
            {
                Path = Path.GetFullPath(path),
                FileSize = data.Length,
                Sha256 = Sha256Hex(data),
                NumberOfCycles = GetInt(root, "numberOfCycles", 0),
                NumberOfDuplicants = GetInt(root, "numberOfDuplicants", 0),
                BaseName = GetString(root, "baseName"),
                IsAutoSave = GetBool(root, "isAutoSave", false),
                OriginalSaveName = GetString(root, "originalSaveName"),
                SaveMajorVersion = GetInt(root, "saveMajorVersion", 0),
                SaveMinorVersion = GetInt(root, "saveMinorVersion", 0),
                ClusterId = GetString(root, "clusterId"),
                SandboxEnabled = GetBool(root, "sandboxEnabled", false),
                ColonyGuid = GetString(root, "colonyGuid"),
                HeaderJson = json
            };
            object dlcObj;
            if (root.TryGetValue("dlcIds", out dlcObj) && dlcObj != null)
            {
                System.Collections.IEnumerable seq = dlcObj as System.Collections.IEnumerable;
                if (seq != null && !(dlcObj is string))
                {
                    foreach (object item in seq)
                    {
                        string id = item as string;
                        if (!string.IsNullOrEmpty(id) && !info.DlcIds.Contains(id)) info.DlcIds.Add(id);
                    }
                }
            }
            string singleDlc = GetString(root, "dlcId");
            if (!string.IsNullOrEmpty(singleDlc) && !info.DlcIds.Contains(singleDlc))
                info.DlcIds.Add(singleDlc);
            return info;
        }

        public static bool TryRead(string path, out SaveHeaderInfo info, out string error)
        {
            info = null;
            error = null;
            try { info = Read(path); return true; }
            catch (Exception e) { error = e.Message; return false; }
        }

        static string ExtractFirstObject(string text)
        {
            int start = text.IndexOf('{');
            if (start < 0) throw new InvalidDataException("存档头缺少 JSON 对象");
            bool inString = false, escape = false;
            for (int i = start; i < text.Length; i++)
            {
                char c = text[i];
                if (inString)
                {
                    if (escape) escape = false;
                    else if (c == '\\') escape = true;
                    else if (c == '"') inString = false;
                    continue;
                }
                if (c == '"') { inString = true; continue; }
                if (c == '}') return text.Substring(start, i - start + 1);
            }
            throw new InvalidDataException("存档头 JSON 未闭合");
        }

        static string GetString(Dictionary<string, object> obj, string key)
        {
            object v;
            return obj.TryGetValue(key, out v) ? (v as string ?? "") : "";
        }

        static int GetInt(Dictionary<string, object> obj, string key, int def)
        {
            object v;
            if (!obj.TryGetValue(key, out v) || v == null) return def;
            try { return Convert.ToInt32(v, CultureInfo.InvariantCulture); }
            catch { return def; }
        }

        static bool GetBool(Dictionary<string, object> obj, string key, bool def)
        {
            object v;
            if (!obj.TryGetValue(key, out v) || v == null) return def;
            if (v is bool) return (bool)v;
            if (v is string) return string.Equals((string)v, "true", StringComparison.OrdinalIgnoreCase) || (string)v == "1";
            try { return Convert.ToInt32(v, CultureInfo.InvariantCulture) != 0; }
            catch { return def; }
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
    }
}
