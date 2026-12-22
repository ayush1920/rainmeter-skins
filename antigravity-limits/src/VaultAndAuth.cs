// VaultAndAuth.cs - DPAPI Vault, Google OAuth PKCE Login, Token Refresh & IDE Activator
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

public class AccountRecord
{
    public string Id { get; set; }
    public string Email { get; set; }
    public string Label { get; set; }
    public string ProjectId { get; set; }
    public bool IsActive { get; set; }
    public bool IsVisible { get; set; }
    public bool AuthFailed { get; set; }
    public string AuthError { get; set; }
    public string AuthErrorUrl { get; set; }
    public string AccessToken { get; set; }
    public string RefreshToken { get; set; }
    public string IdToken { get; set; }
    public long ExpiresAt { get; set; }
    public string RawBlob { get; set; }

    public bool HasGemini { get; set; }
    public bool HasClaude { get; set; }
    public double GFiveH { get; set; }
    public double GWeekly { get; set; }
    public string GFiveHReset { get; set; }
    public string GWeeklyReset { get; set; }
    public double CFiveH { get; set; }
    public double CWeekly { get; set; }
    public string CFiveHReset { get; set; }
    public string CWeeklyReset { get; set; }
    public bool HasArgon { get; set; }
    public double AWeekly { get; set; }
    public string AWeeklyReset { get; set; }

    // Optional NestHub sync & ISO timestamp fields (preserved/written only when set)
    public string SyncMode { get; set; }
    public string SyncState { get; set; }
    public string PollSource { get; set; }
    public string RefreshOrigin { get; set; }
    public long? AuthGen { get; set; }
    public string TokenUpdatedAt { get; set; }
    public string QuotaUpdatedAt { get; set; }
    public string LastPolledBy { get; set; }
    public string UpdatedAt { get; set; }
    public string GFiveHResetAt { get; set; }
    public string GWeeklyResetAt { get; set; }
    public string CFiveHResetAt { get; set; }
    public string CWeeklyResetAt { get; set; }
    public string AWeeklyResetAt { get; set; }

    // Preserves any unrecognized JSON keys written by AgVerse, TrafficMonitor, or future tools
    public Dictionary<string, object> ExtraFields { get; set; }

    public AccountRecord()
    {
        Id = "";
        Email = "";
        Label = "";
        IsVisible = true;
        AuthFailed = false;
        AuthError = "";
        AuthErrorUrl = "";
        AWeekly = 1.0; AWeeklyReset = "--";
        ProjectId = "rising-fact-p41fc";
        HasGemini = true; HasClaude = true;
        GFiveH = 1.0; GWeekly = 1.0; GFiveHReset = "--"; GWeeklyReset = "--";
        CFiveH = 1.0; CWeekly = 1.0; CFiveHReset = "--"; CWeeklyReset = "--";
        ExtraFields = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
    }

    public AccountRecord Clone()
    {
        AccountRecord c = new AccountRecord();
        c.Id = Id;
        c.Email = Email;
        c.Label = Label;
        c.ProjectId = ProjectId;
        c.IsActive = IsActive;
        c.IsVisible = IsVisible;
        c.AuthFailed = AuthFailed;
        c.AuthError = AuthError;
        c.AuthErrorUrl = AuthErrorUrl;
        c.AccessToken = AccessToken;
        c.RefreshToken = RefreshToken;
        c.IdToken = IdToken;
        c.ExpiresAt = ExpiresAt;
        c.RawBlob = RawBlob;
        c.HasGemini = HasGemini;
        c.HasClaude = HasClaude;
        c.GFiveH = GFiveH;
        c.GWeekly = GWeekly;
        c.GFiveHReset = GFiveHReset;
        c.GWeeklyReset = GWeeklyReset;
        c.CFiveH = CFiveH;
        c.CWeekly = CWeekly;
        c.CFiveHReset = CFiveHReset;
        c.CWeeklyReset = CWeeklyReset;
        c.HasArgon = HasArgon;
        c.AWeekly = AWeekly;
        c.AWeeklyReset = AWeeklyReset;
        c.SyncMode = SyncMode;
        c.SyncState = SyncState;
        c.PollSource = PollSource;
        c.RefreshOrigin = RefreshOrigin;
        c.AuthGen = AuthGen;
        c.TokenUpdatedAt = TokenUpdatedAt;
        c.QuotaUpdatedAt = QuotaUpdatedAt;
        c.LastPolledBy = LastPolledBy;
        c.UpdatedAt = UpdatedAt;
        c.GFiveHResetAt = GFiveHResetAt;
        c.GWeeklyResetAt = GWeeklyResetAt;
        c.CFiveHResetAt = CFiveHResetAt;
        c.CWeeklyResetAt = CWeeklyResetAt;
        c.AWeeklyResetAt = AWeeklyResetAt;
        if (ExtraFields != null)
        {
            foreach (KeyValuePair<string, object> kv in ExtraFields)
                c.ExtraFields[kv.Key] = kv.Value;
        }
        return c;
    }
}

public static class VaultAndAuth
{
    private static readonly string ClientId = Dec(new byte[] { 107, 106, 109, 107, 106, 106, 108, 106, 108, 106, 111, 99, 107, 119, 46, 55, 50, 41, 41, 51, 52, 104, 50, 104, 107, 54, 57, 40, 63, 104, 105, 111, 44, 46, 53, 54, 53, 48, 50, 110, 61, 110, 106, 105, 63, 42, 116, 59, 42, 42, 41, 116, 61, 53, 53, 61, 54, 63, 47, 41, 63, 40, 57, 53, 52, 46, 63, 52, 46, 116, 57, 53, 55 });
    private static readonly string ClientSecret = Dec(new byte[] { 29, 21, 25, 9, 10, 2, 119, 17, 111, 98, 28, 13, 8, 110, 98, 108, 22, 62, 22, 16, 107, 55, 22, 24, 98, 41, 2, 25, 110, 32, 108, 43, 30, 27, 60 });

    private static string Dec(byte[] b)
    {
        byte[] r = new byte[b.Length];
        for (int i = 0; i < b.Length; i++) r[i] = (byte)(b[i] ^ 0x5A);
        return Encoding.UTF8.GetString(r);
    }
    private const string RedirectUri = "http://localhost:51121/oauth-callback";
    private const string VaultMutexName = @"Local\AntigravityQuotaVaultMutex";
    private const int MOVEFILE_REPLACE_EXISTING = 0x1;
    private const int MOVEFILE_WRITE_THROUGH = 0x8;
    public static readonly JavaScriptSerializer Json = new JavaScriptSerializer();

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool MoveFileEx(string lpExistingFileName, string lpNewFileName, int dwFlags);

    private static readonly HashSet<string> KnownKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "Id", "Email", "Label", "ProjectId", "IsActive", "IsVisible",
        "AuthFailed", "AuthError", "AuthErrorUrl",
        "AccessToken", "RefreshToken", "IdToken", "ExpiresAt", "RawBlob",
        "HasGemini", "HasClaude", "GFiveH", "GWeekly", "GFiveHReset", "GWeeklyReset",
        "CFiveH", "CWeekly", "CFiveHReset", "CWeeklyReset",
        "HasArgon", "AWeekly", "AWeeklyReset",
        "SyncMode", "SyncState", "PollSource", "RefreshOrigin", "AuthGen",
        "TokenUpdatedAt", "QuotaUpdatedAt", "LastPolledBy", "UpdatedAt",
        "GFiveHResetAt", "GWeeklyResetAt", "CFiveHResetAt", "CWeeklyResetAt", "AWeeklyResetAt"
    };

    public static string VaultDir
    {
        get
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AntigravityQuota");
        }
    }

    private static string VaultPath
    {
        get
        {
            return Path.Combine(VaultDir, "vault.dat");
        }
    }

    public static bool WriteFileAtomic(string path, byte[] bytes)
    {
        string tmp = null;
        try
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            tmp = path + ".tmp." + Process.GetCurrentProcess().Id + "." + Thread.CurrentThread.ManagedThreadId;
            File.WriteAllBytes(tmp, bytes);
            if (!MoveFileEx(tmp, path, MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH))
            {
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
            }
            return true;
        }
        catch
        {
            if (tmp != null) { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } }
            return false;
        }
    }

    public static bool WriteTextAtomic(string path, string content, Encoding encoding)
    {
        byte[] preamble = encoding.GetPreamble();
        byte[] body = encoding.GetBytes(content ?? "");
        if (preamble == null || preamble.Length == 0) return WriteFileAtomic(path, body);
        byte[] combined = new byte[preamble.Length + body.Length];
        Buffer.BlockCopy(preamble, 0, combined, 0, preamble.Length);
        Buffer.BlockCopy(body, 0, combined, preamble.Length, body.Length);
        return WriteFileAtomic(path, combined);
    }

    private static string GetStr(Dictionary<string, object> d, string key, string defVal)
    {
        object v;
        if (!TryGetIgnoreCase(d, key, out v) || v == null) return defVal;
        return Convert.ToString(v, CultureInfo.InvariantCulture);
    }

    private static bool GetBool(Dictionary<string, object> d, string key, bool defVal)
    {
        object v;
        if (!TryGetIgnoreCase(d, key, out v) || v == null) return defVal;
        if (v is bool) return (bool)v;
        bool parsed;
        if (bool.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), out parsed)) return parsed;
        return defVal;
    }

    private static double GetDouble(Dictionary<string, object> d, string key, double defVal)
    {
        object v;
        if (!TryGetIgnoreCase(d, key, out v) || v == null) return defVal;
        try { return Convert.ToDouble(v, CultureInfo.InvariantCulture); }
        catch { return defVal; }
    }

    private static long GetLong(Dictionary<string, object> d, string key, long defVal)
    {
        object v;
        if (!TryGetIgnoreCase(d, key, out v) || v == null) return defVal;
        try { return Convert.ToInt64(v, CultureInfo.InvariantCulture); }
        catch { return defVal; }
    }

    private static long? GetNullableLong(Dictionary<string, object> d, string key)
    {
        object v;
        if (!TryGetIgnoreCase(d, key, out v) || v == null) return null;
        try { return Convert.ToInt64(v, CultureInfo.InvariantCulture); }
        catch { return null; }
    }

    private static bool TryGetIgnoreCase(Dictionary<string, object> d, string key, out object value)
    {
        if (d.TryGetValue(key, out value)) return true;
        foreach (KeyValuePair<string, object> kv in d)
        {
            if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase))
            {
                value = kv.Value;
                return true;
            }
        }
        value = null;
        return false;
    }

    private static AccountRecord FromDict(Dictionary<string, object> d)
    {
        AccountRecord a = new AccountRecord();
        a.Id = GetStr(d, "Id", "");
        a.Email = GetStr(d, "Email", "");
        a.Label = GetStr(d, "Label", "");
        a.ProjectId = GetStr(d, "ProjectId", "rising-fact-p41fc");
        a.IsActive = GetBool(d, "IsActive", false);
        a.IsVisible = GetBool(d, "IsVisible", true);
        a.AuthFailed = GetBool(d, "AuthFailed", false);
        a.AuthError = GetStr(d, "AuthError", "");
        a.AuthErrorUrl = GetStr(d, "AuthErrorUrl", "");
        a.AccessToken = GetStr(d, "AccessToken", "");
        a.RefreshToken = GetStr(d, "RefreshToken", "");
        a.IdToken = GetStr(d, "IdToken", "");
        a.ExpiresAt = GetLong(d, "ExpiresAt", 0);
        a.RawBlob = GetStr(d, "RawBlob", "");
        a.HasGemini = GetBool(d, "HasGemini", true);
        a.HasClaude = GetBool(d, "HasClaude", true);
        a.GFiveH = GetDouble(d, "GFiveH", 1.0);
        a.GWeekly = GetDouble(d, "GWeekly", 1.0);
        a.GFiveHReset = GetStr(d, "GFiveHReset", "--");
        a.GWeeklyReset = GetStr(d, "GWeeklyReset", "--");
        a.CFiveH = GetDouble(d, "CFiveH", 1.0);
        a.CWeekly = GetDouble(d, "CWeekly", 1.0);
        a.CFiveHReset = GetStr(d, "CFiveHReset", "--");
        a.CWeeklyReset = GetStr(d, "CWeeklyReset", "--");
        a.HasArgon = GetBool(d, "HasArgon", false);
        a.AWeekly = GetDouble(d, "AWeekly", 1.0);
        a.AWeeklyReset = GetStr(d, "AWeeklyReset", "--");

        a.SyncMode = GetStr(d, "SyncMode", null);
        a.SyncState = GetStr(d, "SyncState", null);
        a.PollSource = GetStr(d, "PollSource", null);
        a.RefreshOrigin = GetStr(d, "RefreshOrigin", null);
        a.AuthGen = GetNullableLong(d, "AuthGen");
        a.TokenUpdatedAt = GetStr(d, "TokenUpdatedAt", null);
        a.QuotaUpdatedAt = GetStr(d, "QuotaUpdatedAt", null);
        a.LastPolledBy = GetStr(d, "LastPolledBy", null);
        a.UpdatedAt = GetStr(d, "UpdatedAt", null);
        a.GFiveHResetAt = GetStr(d, "GFiveHResetAt", null);
        a.GWeeklyResetAt = GetStr(d, "GWeeklyResetAt", null);
        a.CFiveHResetAt = GetStr(d, "CFiveHResetAt", null);
        a.CWeeklyResetAt = GetStr(d, "CWeeklyResetAt", null);
        a.AWeeklyResetAt = GetStr(d, "AWeeklyResetAt", null);

        foreach (KeyValuePair<string, object> kv in d)
        {
            if (!KnownKeys.Contains(kv.Key))
                a.ExtraFields[kv.Key] = kv.Value;
        }
        return a;
    }

    private static Dictionary<string, object> ToDict(AccountRecord a)
    {
        Dictionary<string, object> d = new Dictionary<string, object>();
        if (a.ExtraFields != null)
        {
            foreach (KeyValuePair<string, object> kv in a.ExtraFields)
            {
                if (!KnownKeys.Contains(kv.Key)) d[kv.Key] = kv.Value;
            }
        }
        d["Id"] = a.Id ?? "";
        d["Email"] = a.Email ?? "";
        d["Label"] = a.Label ?? "";
        d["ProjectId"] = string.IsNullOrEmpty(a.ProjectId) ? "rising-fact-p41fc" : a.ProjectId;
        d["IsActive"] = a.IsActive;
        d["IsVisible"] = a.IsVisible;
        d["AuthFailed"] = a.AuthFailed;
        d["AuthError"] = a.AuthError ?? "";
        d["AuthErrorUrl"] = a.AuthErrorUrl ?? "";
        d["AccessToken"] = a.AccessToken ?? "";
        d["RefreshToken"] = a.RefreshToken ?? "";
        d["IdToken"] = a.IdToken ?? "";
        d["ExpiresAt"] = a.ExpiresAt;
        d["RawBlob"] = a.RawBlob ?? "";
        d["HasGemini"] = a.HasGemini;
        d["HasClaude"] = a.HasClaude;
        d["GFiveH"] = a.GFiveH;
        d["GWeekly"] = a.GWeekly;
        d["GFiveHReset"] = a.GFiveHReset ?? "--";
        d["GWeeklyReset"] = a.GWeeklyReset ?? "--";
        d["CFiveH"] = a.CFiveH;
        d["CWeekly"] = a.CWeekly;
        d["CFiveHReset"] = a.CFiveHReset ?? "--";
        d["CWeeklyReset"] = a.CWeeklyReset ?? "--";
        d["HasArgon"] = a.HasArgon;
        d["AWeekly"] = a.AWeekly;
        d["AWeeklyReset"] = a.AWeeklyReset ?? "--";

        if (!string.IsNullOrEmpty(a.SyncMode)) d["SyncMode"] = a.SyncMode;
        if (!string.IsNullOrEmpty(a.SyncState)) d["SyncState"] = a.SyncState;
        if (!string.IsNullOrEmpty(a.PollSource)) d["PollSource"] = a.PollSource;
        if (!string.IsNullOrEmpty(a.RefreshOrigin)) d["RefreshOrigin"] = a.RefreshOrigin;
        if (a.AuthGen.HasValue) d["AuthGen"] = a.AuthGen.Value;
        if (!string.IsNullOrEmpty(a.TokenUpdatedAt)) d["TokenUpdatedAt"] = a.TokenUpdatedAt;
        if (!string.IsNullOrEmpty(a.QuotaUpdatedAt)) d["QuotaUpdatedAt"] = a.QuotaUpdatedAt;
        if (!string.IsNullOrEmpty(a.LastPolledBy)) d["LastPolledBy"] = a.LastPolledBy;
        if (!string.IsNullOrEmpty(a.UpdatedAt)) d["UpdatedAt"] = a.UpdatedAt;
        if (!string.IsNullOrEmpty(a.GFiveHResetAt)) d["GFiveHResetAt"] = a.GFiveHResetAt;
        if (!string.IsNullOrEmpty(a.GWeeklyResetAt)) d["GWeeklyResetAt"] = a.GWeeklyResetAt;
        if (!string.IsNullOrEmpty(a.CFiveHResetAt)) d["CFiveHResetAt"] = a.CFiveHResetAt;
        if (!string.IsNullOrEmpty(a.CWeeklyResetAt)) d["CWeeklyResetAt"] = a.CWeeklyResetAt;
        if (!string.IsNullOrEmpty(a.AWeeklyResetAt)) d["AWeeklyResetAt"] = a.AWeeklyResetAt;
        return d;
    }

    private static List<AccountRecord> LoadVaultUnlocked(out bool readOk)
    {
        if (!File.Exists(VaultPath))
        {
            readOk = true;
            return new List<AccountRecord>();
        }
        try
        {
            byte[] dec = ProtectedData.Unprotect(File.ReadAllBytes(VaultPath), null, DataProtectionScope.CurrentUser);
            string json = Encoding.UTF8.GetString(dec);
            object parsed = Json.DeserializeObject(json);
            object[] arr = parsed as object[];
            ArrayList listObj = parsed as ArrayList;
            if (arr == null && listObj == null)
            {
                readOk = false;
                return new List<AccountRecord>();
            }
            IEnumerable items = (arr != null) ? (IEnumerable)arr : (IEnumerable)listObj;
            List<AccountRecord> result = new List<AccountRecord>();
            foreach (object item in items)
            {
                Dictionary<string, object> dict = item as Dictionary<string, object>;
                if (dict != null) result.Add(FromDict(dict));
            }
            readOk = true;
            return result;
        }
        catch
        {
            readOk = false;
            return new List<AccountRecord>();
        }
    }

    private static bool SaveVaultUnlocked(List<AccountRecord> list)
    {
        try
        {
            List<Dictionary<string, object>> rawList = new List<Dictionary<string, object>>();
            if (list != null)
            {
                foreach (AccountRecord a in list)
                {
                    if (a != null) rawList.Add(ToDict(a));
                }
            }
            byte[] raw = Encoding.UTF8.GetBytes(Json.Serialize(rawList));
            byte[] enc = ProtectedData.Protect(raw, null, DataProtectionScope.CurrentUser);
            return WriteFileAtomic(VaultPath, enc);
        }
        catch
        {
            return false;
        }
    }

    public static List<AccountRecord> LoadVault()
    {
        if (!File.Exists(VaultPath)) return new List<AccountRecord>();
        try
        {
            using (Mutex mutex = new Mutex(false, VaultMutexName))
            {
                bool locked = false;
                try
                {
                    try { locked = mutex.WaitOne(2500); }
                    catch (AbandonedMutexException) { locked = true; }
                    if (!locked) return new List<AccountRecord>();
                    bool readOk;
                    return LoadVaultUnlocked(out readOk);
                }
                finally
                {
                    if (locked) { try { mutex.ReleaseMutex(); } catch { } }
                }
            }
        }
        catch { return new List<AccountRecord>(); }
    }

    public static bool UpdateVault(Func<List<AccountRecord>, bool> mutator, out List<AccountRecord> snapshot)
    {
        snapshot = new List<AccountRecord>();
        try
        {
            using (Mutex mutex = new Mutex(false, VaultMutexName))
            {
                bool locked = false;
                try
                {
                    try { locked = mutex.WaitOne(2500); }
                    catch (AbandonedMutexException) { locked = true; }
                    if (!locked) return false;

                    bool readOk;
                    List<AccountRecord> list = LoadVaultUnlocked(out readOk);
                    if (!readOk) return false;

                    bool assignedId = false;
                    foreach (AccountRecord a in list)
                    {
                        if (string.IsNullOrEmpty(a.Id))
                        {
                            a.Id = Guid.NewGuid().ToString("N").Substring(0, 8);
                            assignedId = true;
                        }
                    }

                    bool changed = mutator(list);
                    bool saved = true;
                    if (changed || assignedId)
                    {
                        saved = SaveVaultUnlocked(list);
                    }
                    snapshot = CloneList(list);
                    return saved && changed;
                }
                finally
                {
                    if (locked) { try { mutex.ReleaseMutex(); } catch { } }
                }
            }
        }
        catch { return false; }
    }

    public static bool UpdateVault(Func<List<AccountRecord>, bool> mutator)
    {
        List<AccountRecord> unused;
        return UpdateVault(mutator, out unused);
    }

    public static void SaveVault(List<AccountRecord> list)
    {
        bool saved = false;
        try
        {
            using (Mutex mutex = new Mutex(false, VaultMutexName))
            {
                bool locked = false;
                try
                {
                    try { locked = mutex.WaitOne(2500); }
                    catch (AbandonedMutexException) { locked = true; }
                    if (!locked) return;
                    saved = SaveVaultUnlocked(list);
                }
                finally
                {
                    if (locked) { try { mutex.ReleaseMutex(); } catch { } }
                }
            }
        }
        catch { }
        if (saved) SyncToMultiGravity(list);
    }

    public static List<AccountRecord> CloneList(List<AccountRecord> list)
    {
        List<AccountRecord> copy = new List<AccountRecord>();
        if (list == null) return copy;
        foreach (AccountRecord a in list) copy.Add(a.Clone());
        return copy;
    }

    public static int FindAccountIndex(List<AccountRecord> list, string idOrEmail, string fallbackIdOrIndex)
    {
        if (list == null || list.Count == 0) return -1;
        if (!string.IsNullOrEmpty(idOrEmail))
        {
            int byId = list.FindIndex(delegate(AccountRecord a) { return !string.IsNullOrEmpty(a.Id) && string.Equals(a.Id, idOrEmail, StringComparison.OrdinalIgnoreCase); });
            if (byId >= 0) return byId;
            int byEmail = list.FindIndex(delegate(AccountRecord a) { return !string.IsNullOrEmpty(a.Email) && string.Equals(a.Email, idOrEmail, StringComparison.OrdinalIgnoreCase); });
            if (byEmail >= 0) return byEmail;
        }
        if (!string.IsNullOrEmpty(fallbackIdOrIndex))
        {
            if (fallbackIdOrIndex.StartsWith("id:", StringComparison.OrdinalIgnoreCase))
            {
                string id = fallbackIdOrIndex.Substring(3);
                return list.FindIndex(delegate(AccountRecord a) { return !string.IsNullOrEmpty(a.Id) && string.Equals(a.Id, id, StringComparison.OrdinalIgnoreCase); });
            }
            int idx;
            if (int.TryParse(fallbackIdOrIndex, out idx) && idx >= 1 && idx <= list.Count) return idx - 1;
        }
        return -1;
    }

    public static void ApplySyncTokenMetadata(AccountRecord acc, bool isManualReauth)
    {
        if (acc == null) return;
        if (!string.Equals(acc.SyncMode, "full_sync", StringComparison.OrdinalIgnoreCase)) return;
        string nowIso = DateTime.UtcNow.ToString("o");
        acc.TokenUpdatedAt = nowIso;
        acc.UpdatedAt = nowIso;
        acc.RefreshOrigin = isManualReauth ? "manual_reauth" : "routine";
        if (isManualReauth)
        {
            acc.AuthGen = (acc.AuthGen.HasValue ? acc.AuthGen.Value : 0L) + 1L;
        }
        string st = acc.SyncState ?? "";
        if (!string.Equals(st, "purge_pending", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(st, "detached_remote_deleted", StringComparison.OrdinalIgnoreCase))
        {
            acc.SyncState = "dirty_local";
        }
    }

    public static bool ApplyPollResults(List<AccountRecord> polled, List<AccountRecord> beforePoll, out List<AccountRecord> merged)
    {
        List<AccountRecord> snap;
        bool saved = UpdateVault(delegate(List<AccountRecord> latest)
        {
            bool changed = false;
            foreach (AccountRecord p in polled)
            {
                int idx = FindAccountIndex(latest, p.Id, null);
                if (idx < 0 && !string.IsNullOrEmpty(p.Email))
                    idx = FindAccountIndex(latest, p.Email, null);
                if (idx < 0) continue;

                AccountRecord orig = null;
                if (beforePoll != null)
                {
                    int origIdx = FindAccountIndex(beforePoll, p.Id, null);
                    if (origIdx < 0 && !string.IsNullOrEmpty(p.Email))
                        origIdx = FindAccountIndex(beforePoll, p.Email, null);
                    if (origIdx >= 0) orig = beforePoll[origIdx];
                }

                AccountRecord target = latest[idx];
                bool tokenUnchangedSincePoll = (orig == null) ||
                    ((target.AuthGen == orig.AuthGen) &&
                     string.Equals(target.TokenUpdatedAt ?? "", orig.TokenUpdatedAt ?? "", StringComparison.Ordinal) &&
                     string.Equals(target.RefreshToken ?? "", orig.RefreshToken ?? "", StringComparison.Ordinal));

                // Only apply refreshed tokens if the vault wasn't re-authenticated or rotated mid-poll
                if (tokenUnchangedSincePoll &&
                    (p.ExpiresAt > target.ExpiresAt ||
                     !string.Equals(p.RefreshToken ?? "", target.RefreshToken ?? "", StringComparison.Ordinal) ||
                     !string.Equals(p.AccessToken ?? "", target.AccessToken ?? "", StringComparison.Ordinal)))
                {
                    if (!string.IsNullOrEmpty(p.AccessToken)) target.AccessToken = p.AccessToken;
                    if (!string.IsNullOrEmpty(p.RefreshToken)) target.RefreshToken = p.RefreshToken;
                    if (!string.IsNullOrEmpty(p.IdToken)) target.IdToken = p.IdToken;
                    if (p.ExpiresAt > 0) target.ExpiresAt = p.ExpiresAt;
                    if (!string.IsNullOrEmpty(p.RawBlob)) target.RawBlob = p.RawBlob;
                    if (!string.IsNullOrEmpty(p.RefreshOrigin)) target.RefreshOrigin = p.RefreshOrigin;
                    if (!string.IsNullOrEmpty(p.TokenUpdatedAt)) target.TokenUpdatedAt = p.TokenUpdatedAt;
                    if (!string.IsNullOrEmpty(p.UpdatedAt)) target.UpdatedAt = p.UpdatedAt;
                    if (!string.IsNullOrEmpty(p.SyncState)) target.SyncState = p.SyncState;
                    changed = true;
                }

                if (!string.IsNullOrEmpty(p.ProjectId)) target.ProjectId = p.ProjectId;
                target.AuthFailed = p.AuthFailed;
                target.AuthError = p.AuthError ?? "";
                target.AuthErrorUrl = p.AuthErrorUrl ?? "";
                target.HasGemini = p.HasGemini;
                target.HasClaude = p.HasClaude;
                target.HasArgon = p.HasArgon;
                target.GFiveH = p.GFiveH;
                target.GWeekly = p.GWeekly;
                target.GFiveHReset = p.GFiveHReset;
                target.GWeeklyReset = p.GWeeklyReset;
                target.GFiveHResetAt = p.GFiveHResetAt;
                target.GWeeklyResetAt = p.GWeeklyResetAt;
                target.CFiveH = p.CFiveH;
                target.CWeekly = p.CWeekly;
                target.CFiveHReset = p.CFiveHReset;
                target.CWeeklyReset = p.CWeeklyReset;
                target.CFiveHResetAt = p.CFiveHResetAt;
                target.CWeeklyResetAt = p.CWeeklyResetAt;
                target.AWeekly = p.AWeekly;
                target.AWeeklyReset = p.AWeeklyReset;
                target.AWeeklyResetAt = p.AWeeklyResetAt;
                if (!string.IsNullOrEmpty(p.QuotaUpdatedAt)) target.QuotaUpdatedAt = p.QuotaUpdatedAt;
                if (!string.IsNullOrEmpty(p.LastPolledBy)) target.LastPolledBy = p.LastPolledBy;
                changed = true;
            }
            return changed;
        }, out snap);
        merged = snap;
        if (saved) SyncToMultiGravity(merged);
        return saved;
    }

    public static void SyncToMultiGravity(List<AccountRecord> list)
    {
        try
        {
            string profDir = null;
            string[] pointers = new string[]
            {
                Path.Combine(VaultDir, "agverse_profiles.txt"),
                Path.Combine(VaultDir, "multigravity_profiles.txt")
            };
            foreach (string pointer in pointers)
            {
                if (File.Exists(pointer))
                {
                    try
                    {
                        string candidate = File.ReadAllText(pointer, Encoding.UTF8).Trim();
                        if (!string.IsNullOrEmpty(candidate) && Directory.Exists(candidate))
                        {
                            profDir = candidate;
                            break;
                        }
                    }
                    catch { }
                }
            }

            if (string.IsNullOrEmpty(profDir) || !Directory.Exists(profDir)) return;

            string[] subdirs = Directory.GetDirectories(profDir);

            foreach (AccountRecord a in list)
            {
                if (string.IsNullOrEmpty(a.RawBlob) || string.IsNullOrEmpty(a.Email)) continue;

                string targetProfilePath = null;

                foreach (string d in subdirs)
                {
                    string dname = Path.GetFileName(d);
                    if (string.Equals(dname, a.Label, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(dname, a.Email, StringComparison.OrdinalIgnoreCase))
                    {
                        targetProfilePath = d;
                        break;
                    }

                    string tf = Path.Combine(d, "home", ".gemini", "jetski-standalone-oauth-token");
                    if (File.Exists(tf))
                    {
                        try
                        {
                            string raw = File.ReadAllText(tf);
                            if (raw.IndexOf(a.Email, StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                targetProfilePath = d;
                                break;
                            }
                        }
                        catch { }
                    }
                }

                if (targetProfilePath != null)
                {
                    string tokenFile = Path.Combine(targetProfilePath, "home", ".gemini", "jetski-standalone-oauth-token");
                    WriteTextAtomic(tokenFile, a.RawBlob, new UTF8Encoding(false));
                }
            }
        }
        catch { }
    }

    public static AccountRecord LoginInBrowser(string customLabel)
    {
        byte[] vb = new byte[48];
        byte[] sb = new byte[16];
        using (RandomNumberGenerator rng = RandomNumberGenerator.Create())
        {
            rng.GetBytes(vb);
            rng.GetBytes(sb);
        }
        string verifier = Base64Url(vb);
        string expectedState = Base64Url(sb);
        string challenge;
        using (SHA256 sha = SHA256.Create()) challenge = Base64Url(sha.ComputeHash(Encoding.ASCII.GetBytes(verifier)));

        string scopes = "https://www.googleapis.com/auth/cloud-platform https://www.googleapis.com/auth/userinfo.email https://www.googleapis.com/auth/userinfo.profile https://www.googleapis.com/auth/cclog https://www.googleapis.com/auth/experimentsandconfigs";
        string url = "https://accounts.google.com/o/oauth2/v2/auth?client_id=" + Uri.EscapeDataString(ClientId)
            + "&response_type=code&redirect_uri=" + Uri.EscapeDataString(RedirectUri)
            + "&scope=" + Uri.EscapeDataString(scopes)
            + "&code_challenge=" + Uri.EscapeDataString(challenge)
            + "&code_challenge_method=S256"
            + "&state=" + Uri.EscapeDataString(expectedState)
            + "&access_type=offline&prompt=consent";

        string code = null;
        string returnedState = null;
        string oauthError = null;
        TcpListener srv = null;
        try
        {
            srv = new TcpListener(IPAddress.Loopback, 51121);
            srv.Start();
        }
        catch (Exception ex)
        {
            MessageBox.Show("Port 51121 is currently in use by another application. Please ensure no other authentication is active and try again.\n\nError: " + ex.Message, "Antigravity Quota", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return null;
        }

        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            DateTime limit = DateTime.UtcNow.AddSeconds(120);
            while (DateTime.UtcNow < limit && code == null && oauthError == null)
            {
                if (!srv.Pending()) { Thread.Sleep(150); continue; }
                using (TcpClient c = srv.AcceptTcpClient())
                using (NetworkStream s = c.GetStream())
                {
                    byte[] buf = new byte[4096];
                    int n = s.Read(buf, 0, buf.Length);
                    string req = Encoding.UTF8.GetString(buf, 0, n);
                    Match m = Regex.Match(req, @"GET\s+/oauth-callback\?([^\s]+)\s+HTTP", RegexOptions.IgnoreCase);
                    if (m.Success)
                    {
                        foreach (string kv in m.Groups[1].Value.Split('&'))
                        {
                            string[] p = kv.Split(new char[] { '=' }, 2);
                            if (p.Length != 2) continue;
                            string k = p[0];
                            string v = Uri.UnescapeDataString(p[1]);
                            if (k == "code") code = v;
                            else if (k == "state") returnedState = v;
                            else if (k == "error") oauthError = v;
                        }
                        bool stateOk = string.Equals(returnedState, expectedState, StringComparison.Ordinal);
                        bool okResp = string.IsNullOrEmpty(oauthError) && !string.IsNullOrEmpty(code) && stateOk;
                        string statusLine = okResp ? "HTTP/1.1 200 OK" : "HTTP/1.1 400 Bad Request";
                        string htmlText = okResp
                            ? "<!DOCTYPE html><html><head><meta charset='utf-8'><title>Antigravity Linked</title></head><body style='background:#0d1117;color:#3fb950;font-family:Segoe UI,sans-serif;text-align:center;padding-top:15%'><h2>&#10003; Antigravity Account Linked</h2><p style='color:#8b949e;font-size:15px'>You can close this browser tab and return to Rainmeter.</p></body></html>"
                            : "<!DOCTYPE html><html><head><meta charset='utf-8'><title>Antigravity Sign-In Failed</title></head><body style='background:#0d1117;color:#f87171;font-family:Segoe UI,sans-serif;text-align:center;padding-top:15%'><h2>&#10007; Sign-In Validation Failed</h2><p style='color:#8b949e;font-size:15px'>Please close this tab and retry sign-in from Rainmeter.</p></body></html>";
                        byte[] html = Encoding.UTF8.GetBytes(htmlText);
                        byte[] hdr = Encoding.ASCII.GetBytes(statusLine + "\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: " + html.Length + "\r\nConnection: close\r\n\r\n");
                        s.Write(hdr, 0, hdr.Length);
                        s.Write(html, 0, html.Length);
                        s.Flush();
                        Thread.Sleep(200);
                        if (!stateOk)
                        {
                            code = null;
                            oauthError = "STATE_MISMATCH";
                        }
                        break;
                    }
                    else
                    {
                        byte[] notFound = Encoding.ASCII.GetBytes("HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
                        s.Write(notFound, 0, notFound.Length);
                        s.Flush();
                    }
                }
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show("An error occurred during browser authentication: " + ex.Message, "Antigravity Quota", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return null;
        }
        finally
        {
            if (srv != null)
            {
                try { srv.Stop(); } catch { }
            }
        }

        if (string.Equals(oauthError, "STATE_MISMATCH", StringComparison.Ordinal))
        {
            MessageBox.Show("OAuth state validation failed (possible stale or unexpected callback). Please try signing in again.", "Antigravity Quota", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return null;
        }
        if (!string.IsNullOrEmpty(oauthError))
        {
            MessageBox.Show("Authentication failed or was cancelled: " + oauthError, "Antigravity Quota", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return null;
        }
        if (string.IsNullOrEmpty(code))
        {
            MessageBox.Show("Authentication timed out or was cancelled in the browser.", "Antigravity Quota", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return null;
        }

        string body = "client_id=" + Uri.EscapeDataString(ClientId) + "&client_secret=" + Uri.EscapeDataString(ClientSecret)
            + "&code=" + Uri.EscapeDataString(code) + "&grant_type=authorization_code"
            + "&redirect_uri=" + Uri.EscapeDataString(RedirectUri) + "&code_verifier=" + Uri.EscapeDataString(verifier);

        Dictionary<string, object> tok = PostForm("https://oauth2.googleapis.com/token", body);
        if (tok == null || !tok.ContainsKey("access_token"))
        {
            MessageBox.Show("Failed to exchange authorization code for Google tokens. Please check your network connection.", "Antigravity Quota", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return null;
        }

        AccountRecord acc = new AccountRecord();
        acc.Id = Guid.NewGuid().ToString("N").Substring(0, 8);
        acc.AccessToken = Convert.ToString(tok["access_token"]);
        acc.RefreshToken = tok.ContainsKey("refresh_token") ? Convert.ToString(tok["refresh_token"]) : "";
        acc.IdToken = tok.ContainsKey("id_token") ? Convert.ToString(tok["id_token"]) : "";
        acc.ExpiresAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + (tok.ContainsKey("expires_in") ? Convert.ToInt64(tok["expires_in"]) : 3600);
        acc.Email = ExtractEmail(acc.IdToken, acc.AccessToken);
        if (string.IsNullOrEmpty(acc.Email))
        {
            MessageBox.Show("Could not determine email address from the authorized Google account.", "Antigravity Quota", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return null;
        }
        acc.Label = !string.IsNullOrEmpty(customLabel) ? customLabel : acc.Email.Split('@')[0];
        acc.ProjectId = FetchProjectId(acc.AccessToken);
        acc.RawBlob = BuildBlob(acc);
        return acc;
    }

    public static bool RefreshIfNeeded(AccountRecord acc, bool force = false)
    {
        if (!force && (acc.ExpiresAt > DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 120)) return true;
        if (string.IsNullOrEmpty(acc.RefreshToken))
        {
            if (acc.ExpiresAt <= DateTimeOffset.UtcNow.ToUnixTimeSeconds())
            {
                acc.AuthFailed = true;
                acc.AuthError = "TOKEN_EXPIRED";
                acc.AuthErrorUrl = "";
            }
            return false;
        }

        string body = "client_id=" + Uri.EscapeDataString(ClientId) + "&client_secret=" + Uri.EscapeDataString(ClientSecret)
            + "&refresh_token=" + Uri.EscapeDataString(acc.RefreshToken) + "&grant_type=refresh_token";
        Dictionary<string, object> tok = PostForm("https://oauth2.googleapis.com/token", body);
        if (tok != null && tok.ContainsKey("access_token"))
        {
            acc.AccessToken = Convert.ToString(tok["access_token"]);
            acc.ExpiresAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + (tok.ContainsKey("expires_in") ? Convert.ToInt64(tok["expires_in"]) : 3600);
            if (tok.ContainsKey("refresh_token"))
            {
                string newRt = Convert.ToString(tok["refresh_token"]);
                if (!string.IsNullOrEmpty(newRt)) acc.RefreshToken = newRt;
            }
            if (tok.ContainsKey("id_token"))
            {
                string newIdTok = Convert.ToString(tok["id_token"]);
                if (!string.IsNullOrEmpty(newIdTok)) acc.IdToken = newIdTok;
            }
            acc.RawBlob = BuildBlob(acc);
            acc.AuthFailed = false;
            acc.AuthError = "";
            acc.AuthErrorUrl = "";
            ApplySyncTokenMetadata(acc, false);
            if (acc.IsActive) ActivateInIde(acc);
            return true;
        }
        else
        {
            acc.AuthFailed = true;
            acc.AuthError = "TOKEN_EXPIRED";
            acc.AuthErrorUrl = "";
            return false;
        }
    }

    public static bool ForceRefreshToken(AccountRecord acc)
    {
        return RefreshIfNeeded(acc, true);
    }

    private static string BuildBlob(AccountRecord a)
    {
        string exp = DateTimeOffset.FromUnixTimeSeconds(a.ExpiresAt).UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss+00:00");
        return Json.Serialize(new Dictionary<string, object> {
            { "token", new Dictionary<string, object> { { "access_token", a.AccessToken }, { "token_type", "Bearer" }, { "refresh_token", a.RefreshToken }, { "expiry", exp } } },
            { "auth_method", "consumer" },
            { "id_token", a.IdToken ?? "" }
        });
    }

    private static string ExtractEmail(string idToken, string accessToken)
    {
        if (!string.IsNullOrEmpty(idToken) && idToken.Contains("."))
        {
            try
            {
                string p = idToken.Split('.')[1].Replace('-', '+').Replace('_', '/');
                while (p.Length % 4 != 0) p += "=";
                Dictionary<string, object> d = Json.Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(Convert.FromBase64String(p)));
                if (d != null && d.ContainsKey("email")) return Convert.ToString(d["email"]);
            }
            catch { }
        }
        if (!string.IsNullOrEmpty(accessToken))
        {
            try
            {
                HttpWebRequest r = (HttpWebRequest)WebRequest.Create("https://www.googleapis.com/oauth2/v1/userinfo?alt=json");
                r.Headers["Authorization"] = "Bearer " + accessToken;
                r.UserAgent = "google-antigravity/2.25.0";
                r.Timeout = 5000;
                using (HttpWebResponse resp = (HttpWebResponse)r.GetResponse())
                using (StreamReader sr = new StreamReader(resp.GetResponseStream()))
                {
                    Dictionary<string, object> d = Json.Deserialize<Dictionary<string, object>>(sr.ReadToEnd());
                    if (d != null && d.ContainsKey("email")) return Convert.ToString(d["email"]);
                }
            }
            catch { }
        }
        return null;
    }

    public static string FetchProjectId(string accessToken)
    {
        try
        {
            HttpWebRequest r = (HttpWebRequest)WebRequest.Create("https://daily-cloudcode-pa.googleapis.com/v1internal:loadCodeAssist");
            r.Method = "POST"; r.ContentType = "application/json";
            r.Headers["Authorization"] = "Bearer " + accessToken;
            r.UserAgent = "google-antigravity/2.25.0";
            r.Timeout = 6000;
            byte[] b = Encoding.UTF8.GetBytes("{\"metadata\":{\"ideType\":\"ANTIGRAVITY\"}}");
            using (Stream s = r.GetRequestStream()) s.Write(b, 0, b.Length);
            using (HttpWebResponse resp = (HttpWebResponse)r.GetResponse())
            using (StreamReader sr = new StreamReader(resp.GetResponseStream()))
            {
                Dictionary<string, object> d = Json.Deserialize<Dictionary<string, object>>(sr.ReadToEnd());
                if (d != null && d.ContainsKey("cloudaicompanionProject"))
                {
                    object proj = d["cloudaicompanionProject"];
                    if (proj is string && !string.IsNullOrEmpty((string)proj)) return (string)proj;
                    Dictionary<string, object> pd = proj as Dictionary<string, object>;
                    if (pd != null && pd.ContainsKey("id")) return Convert.ToString(pd["id"]);
                }
            }
        }
        catch { }
        return "rising-fact-p41fc";
    }

    public static Dictionary<string, object> PostForm(string url, string body)
    {
        try
        {
            HttpWebRequest r = (HttpWebRequest)WebRequest.Create(url);
            r.Method = "POST";
            r.ContentType = "application/x-www-form-urlencoded";
            r.UserAgent = "google-antigravity/2.25.0";
            r.Timeout = 10000;
            byte[] b = Encoding.UTF8.GetBytes(body);
            using (Stream s = r.GetRequestStream()) s.Write(b, 0, b.Length);
            using (HttpWebResponse resp = (HttpWebResponse)r.GetResponse())
            using (StreamReader sr = new StreamReader(resp.GetResponseStream()))
                return Json.Deserialize<Dictionary<string, object>>(sr.ReadToEnd());
        }
        catch { return null; }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct CREDENTIAL
    {
        public int Flags; public int Type; public string TargetName; public string Comment;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
        public int CredentialBlobSize; public IntPtr CredentialBlob; public int Persist;
        public int AttributeCount; public IntPtr Attributes; public string TargetAlias; public string UserName;
    }

    [DllImport("Advapi32.dll", SetLastError = true, EntryPoint = "CredWriteW", CharSet = CharSet.Unicode)]
    static extern bool CredWrite([In] ref CREDENTIAL cred, int flags);

    public static void ActivateInIde(AccountRecord a)
    {
        if (string.IsNullOrEmpty(a.RawBlob)) return;
        try
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".gemini");
            WriteTextAtomic(Path.Combine(dir, "jetski-standalone-oauth-token"), a.RawBlob, new UTF8Encoding(false));
            byte[] bytes = Encoding.UTF8.GetBytes(a.RawBlob);
            IntPtr ptr = Marshal.AllocHGlobal(bytes.Length);
            try
            {
                Marshal.Copy(bytes, 0, ptr, bytes.Length);
                CREDENTIAL c = new CREDENTIAL { Type = 1, TargetName = "gemini:antigravity", UserName = "antigravity", CredentialBlob = ptr, CredentialBlobSize = bytes.Length, Persist = 2 };
                CredWrite(ref c, 0);
            }
            finally { Marshal.FreeHGlobal(ptr); }
        }
        catch { }
    }

    private static string Base64Url(byte[] b)
    {
        return Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }
}
