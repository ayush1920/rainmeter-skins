// CloudSync.cs - Global config.json, DPAPI sync_secrets.dat, and zero-dep Antigravity Hub HTTP client (.NET 4.0)
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;

public class CloudConfig
{
    public bool Enabled { get; set; }
    public string Url { get; set; }
    public string DeviceId { get; set; }
    public string DeviceLabel { get; set; }
    public bool Paused { get; set; }
    public bool AcceptNewRemoteAccounts { get; set; }
    public bool AutoRemoveRemoteDeleted { get; set; }
    public bool SortByGemini { get; set; }
    public long LastSyncRev { get; set; }
    public List<string> UnlinkedIds { get; set; }
    public string LastHubStatus { get; set; }
    public string LastHubMessage { get; set; }
    public string TokenExpiresAt { get; set; }
    public bool TokenExpiringSoon { get; set; }
    public long LastSkewSec { get; set; }
    public string LastHeartbeatAt { get; set; }
    public Dictionary<string, object> Extra { get; set; }

    public CloudConfig()
    {
        Enabled = false;
        Url = "";
        DeviceId = "";
        DeviceLabel = Environment.MachineName ?? "PC Client";
        Paused = false;
        AcceptNewRemoteAccounts = true;
        AutoRemoveRemoteDeleted = false;
        SortByGemini = true;
        LastSyncRev = 0;
        UnlinkedIds = new List<string>();
        LastHubStatus = "off";
        LastHubMessage = "Cloud sync disabled";
        TokenExpiresAt = "";
        TokenExpiringSoon = false;
        LastSkewSec = 0;
        LastHeartbeatAt = "";
        Extra = new Dictionary<string, object>(StringComparer.Ordinal);
    }

    public static string ConfigPath { get { return Path.Combine(VaultAndAuth.VaultDir, "config.json"); } }
    public static string SecretsPath { get { return Path.Combine(VaultAndAuth.VaultDir, "sync_secrets.dat"); } }

    public static string NormalizeUrl(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return "";
        return raw.Trim().TrimEnd('/');
    }

    public static bool IsAllowedServerUrl(string raw)
    {
        string norm = NormalizeUrl(raw);
        if (string.IsNullOrEmpty(norm)) return false;
        Uri uri;
        if (!Uri.TryCreate(norm, UriKind.Absolute, out uri)) return false;
        if (string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return true;
        if (string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) && uri.IsLoopback) return true;
        return false;
    }

    public bool IsActive()
    {
        return Enabled && !Paused && IsAllowedServerUrl(Url) && !string.IsNullOrEmpty(LoadTokenForUrl(Url));
    }

    public bool ShouldSkipLocalPoll(AccountRecord acc)
    {
        if (acc == null || !IsActive()) return false;
        if (!string.Equals(acc.SyncMode, "full_sync", StringComparison.OrdinalIgnoreCase)) return false;
        if (!string.Equals(acc.PollSource, "server_poll", StringComparison.OrdinalIgnoreCase)) return false;
        string st = (acc.SyncState ?? "").ToLowerInvariant();
        if (st == "dirty_local" || st == "purge_pending" || st == "detached_remote_deleted" || st == "conflict") return false;
        return true;
    }

    public void AddUnlinkedId(string id)
    {
        if (string.IsNullOrEmpty(id)) return;
        foreach (string existing in UnlinkedIds)
        {
            if (string.Equals(existing, id, StringComparison.OrdinalIgnoreCase)) return;
        }
        UnlinkedIds.Add(id);
    }

    public void RemoveUnlinkedId(string id)
    {
        if (string.IsNullOrEmpty(id)) return;
        UnlinkedIds.RemoveAll(delegate(string s) { return string.Equals(s, id, StringComparison.OrdinalIgnoreCase); });
    }

    public bool IsUnlinked(string id)
    {
        if (string.IsNullOrEmpty(id)) return false;
        foreach (string existing in UnlinkedIds)
        {
            if (string.Equals(existing, id, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    public static CloudConfig Load()
    {
        CloudConfig cfg = new CloudConfig();
        try
        {
            if (!File.Exists(ConfigPath)) return cfg;
            string raw = File.ReadAllText(ConfigPath, Encoding.UTF8);
            Dictionary<string, object> d = VaultAndAuth.Json.Deserialize<Dictionary<string, object>>(raw);
            if (d == null) return cfg;

            cfg.DeviceId = GetStr(d, "device_id", cfg.DeviceId);
            cfg.DeviceLabel = GetStr(d, "device_label", cfg.DeviceLabel);
            cfg.SortByGemini = GetBool(d, "sort_by_gemini", true);

            Dictionary<string, object> nh = GetDict(d, "nesthub");
            if (nh != null)
            {
                cfg.Enabled = GetBool(nh, "enabled", false);
                cfg.Url = NormalizeUrl(GetStr(nh, "url", ""));
                cfg.Paused = GetBool(nh, "paused", false);
                cfg.AcceptNewRemoteAccounts = GetBool(nh, "accept_new_remote_accounts", true);
                cfg.AutoRemoveRemoteDeleted = GetBool(nh, "auto_remove_remote_deleted", false);
                cfg.LastSyncRev = GetLong(nh, "last_sync_rev", 0);
                cfg.LastHubStatus = GetStr(nh, "last_status", cfg.Enabled ? "warn" : "off");
                cfg.LastHubMessage = GetStr(nh, "last_message", "");
                cfg.TokenExpiresAt = GetStr(nh, "token_expires_at", "");
                cfg.TokenExpiringSoon = GetBool(nh, "token_expiring_soon", false);
                cfg.LastSkewSec = GetLong(nh, "last_skew_sec", 0);
                cfg.LastHeartbeatAt = GetStr(nh, "last_heartbeat_at", "");

                ArrayList ul = nh.ContainsKey("unlinked_ids") ? nh["unlinked_ids"] as ArrayList : null;
                if (ul != null)
                {
                    foreach (object item in ul)
                    {
                        string s = Convert.ToString(item);
                        if (!string.IsNullOrEmpty(s)) cfg.AddUnlinkedId(s);
                    }
                }
            }

            foreach (KeyValuePair<string, object> kv in d)
            {
                if (kv.Key != "device_id" && kv.Key != "device_label" && kv.Key != "sort_by_gemini" && kv.Key != "nesthub")
                    cfg.Extra[kv.Key] = kv.Value;
            }
        }
        catch { }
        return cfg;
    }

    public bool Save()
    {
        try
        {
            Dictionary<string, object> root = new Dictionary<string, object>(StringComparer.Ordinal);
            if (Extra != null)
            {
                foreach (KeyValuePair<string, object> kv in Extra)
                    root[kv.Key] = kv.Value;
            }
            root["device_id"] = DeviceId ?? "";
            root["device_label"] = string.IsNullOrEmpty(DeviceLabel) ? "PC Client" : DeviceLabel;
            root["sort_by_gemini"] = SortByGemini;

            Dictionary<string, object> nh = new Dictionary<string, object>(StringComparer.Ordinal);
            nh["enabled"] = Enabled;
            nh["url"] = NormalizeUrl(Url);
            nh["paused"] = Paused;
            nh["accept_new_remote_accounts"] = AcceptNewRemoteAccounts;
            nh["auto_remove_remote_deleted"] = AutoRemoveRemoteDeleted;
            nh["last_sync_rev"] = LastSyncRev;
            nh["unlinked_ids"] = UnlinkedIds.ToArray();
            nh["last_status"] = string.IsNullOrEmpty(LastHubStatus) ? (Enabled ? "warn" : "off") : LastHubStatus;
            nh["last_message"] = LastHubMessage ?? "";
            nh["token_expires_at"] = TokenExpiresAt ?? "";
            nh["token_expiring_soon"] = TokenExpiringSoon;
            nh["last_skew_sec"] = LastSkewSec;
            nh["last_heartbeat_at"] = LastHeartbeatAt ?? "";
            root["nesthub"] = nh;

            return VaultAndAuth.WriteTextAtomic(ConfigPath, VaultAndAuth.Json.Serialize(root), new UTF8Encoding(false));
        }
        catch { return false; }
    }

    public static bool SaveTokenForUrl(string url, string token)
    {
        try
        {
            string normUrl = NormalizeUrl(url);
            string tok = (token ?? "").Trim();
            if (string.IsNullOrEmpty(normUrl) || string.IsNullOrEmpty(tok))
            {
                if (File.Exists(SecretsPath)) { try { File.Delete(SecretsPath); } catch { } }
                return true;
            }
            Dictionary<string, object> sec = new Dictionary<string, object>(StringComparer.Ordinal);
            sec["url"] = normUrl;
            sec["token"] = tok;
            byte[] raw = Encoding.UTF8.GetBytes(VaultAndAuth.Json.Serialize(sec));
            byte[] enc = ProtectedData.Protect(raw, null, DataProtectionScope.CurrentUser);
            return VaultAndAuth.WriteFileAtomic(SecretsPath, enc);
        }
        catch { return false; }
    }

    public static string LoadTokenForUrl(string expectedUrl)
    {
        try
        {
            string normExpected = NormalizeUrl(expectedUrl);
            if (string.IsNullOrEmpty(normExpected) || !File.Exists(SecretsPath)) return "";
            byte[] dec = ProtectedData.Unprotect(File.ReadAllBytes(SecretsPath), null, DataProtectionScope.CurrentUser);
            Dictionary<string, object> sec = VaultAndAuth.Json.Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(dec));
            if (sec == null) return "";
            string storedUrl = NormalizeUrl(GetStr(sec, "url", ""));
            if (!string.Equals(storedUrl, normExpected, StringComparison.OrdinalIgnoreCase)) return "";
            return GetStr(sec, "token", "").Trim();
        }
        catch { return ""; }
    }

    public static void RecordLocalRemoval(string accId)
    {
        if (string.IsNullOrEmpty(accId)) return;
        CloudConfig cfg = Load();
        if (!cfg.Enabled) return;
        cfg.AddUnlinkedId(accId);
        cfg.Save();
    }

    internal static Dictionary<string, object> GetDict(Dictionary<string, object> d, string key)
    {
        if (d == null || !d.ContainsKey(key)) return null;
        return d[key] as Dictionary<string, object>;
    }

    internal static string GetStr(Dictionary<string, object> d, string key, string defVal)
    {
        if (d == null || !d.ContainsKey(key) || d[key] == null) return defVal;
        return Convert.ToString(d[key], CultureInfo.InvariantCulture);
    }

    internal static bool GetBool(Dictionary<string, object> d, string key, bool defVal)
    {
        if (d == null || !d.ContainsKey(key) || d[key] == null) return defVal;
        if (d[key] is bool) return (bool)d[key];
        bool b;
        return bool.TryParse(Convert.ToString(d[key], CultureInfo.InvariantCulture), out b) ? b : defVal;
    }

    internal static long GetLong(Dictionary<string, object> d, string key, long defVal)
    {
        if (d == null || !d.ContainsKey(key) || d[key] == null) return defVal;
        try { return Convert.ToInt64(d[key], CultureInfo.InvariantCulture); }
        catch { return defVal; }
    }

    internal static double GetDouble(Dictionary<string, object> d, string key, double defVal)
    {
        if (d == null || !d.ContainsKey(key) || d[key] == null) return defVal;
        try { return Convert.ToDouble(d[key], CultureInfo.InvariantCulture); }
        catch { return defVal; }
    }
}

public class HeartbeatResult
{
    public bool Ok { get; set; }
    public int StatusCode { get; set; }
    public string Error { get; set; }
    public string DeviceId { get; set; }
    public string ServerTime { get; set; }
    public long SkewSec { get; set; }
    public string TokenExpiresAt { get; set; }
    public bool ExpiringSoon { get; set; }
}

public class SyncCycleResult
{
    public bool Ran { get; set; }
    public bool Ok { get; set; }
    public string Status { get; set; } // off | ok | warn | err
    public string Message { get; set; }
}

public static class HubSyncClient
{
    private const long ClockSkewWarnSec = 120;

    private static bool HttpJson(string method, string fullUrl, string token, string jsonBody, out int statusCode, out string body)
    {
        statusCode = 0;
        body = "";
        if (!CloudConfig.IsAllowedServerUrl(fullUrl))
        {
            body = "HTTPS_REQUIRED";
            return false;
        }
        try
        {
            HttpWebRequest r = (HttpWebRequest)WebRequest.Create(fullUrl);
            r.Method = method;
            r.AllowAutoRedirect = false;
            r.Timeout = 10000;
            r.ReadWriteTimeout = 10000;
            r.UserAgent = "AntigravityBridge/1.2";
            if (!string.IsNullOrEmpty(token)) r.Headers["Authorization"] = "Bearer " + token;
            if (jsonBody != null)
            {
                r.ContentType = "application/json";
                byte[] b = Encoding.UTF8.GetBytes(jsonBody);
                using (Stream s = r.GetRequestStream()) s.Write(b, 0, b.Length);
            }
            using (HttpWebResponse resp = (HttpWebResponse)r.GetResponse())
            using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
            {
                statusCode = (int)resp.StatusCode;
                body = sr.ReadToEnd();
                return true;
            }
        }
        catch (WebException wex)
        {
            using (HttpWebResponse resp = wex.Response as HttpWebResponse)
            {
                if (resp != null)
                {
                    statusCode = (int)resp.StatusCode;
                    try
                    {
                        using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                            body = sr.ReadToEnd();
                    }
                    catch { }
                }
                else
                {
                    body = wex.Message ?? "NETWORK_ERROR";
                }
            }
            return false;
        }
        catch (Exception ex)
        {
            body = ex.Message ?? "NETWORK_ERROR";
            return false;
        }
    }

    private static long ComputeSkewSec(string serverTimeIso)
    {
        DateTimeOffset srv;
        if (string.IsNullOrEmpty(serverTimeIso) || !DateTimeOffset.TryParse(serverTimeIso, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out srv))
            return 0;
        return (long)Math.Round((srv.UtcDateTime - DateTime.UtcNow).TotalSeconds);
    }

    private static string MapPollSourceToMode(string pollSource)
    {
        if (string.Equals(pollSource, "server_poll", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(pollSource, "server", StringComparison.OrdinalIgnoreCase))
            return "server";
        return "local";
    }

    private static string MapPollModeToSource(string pollMode)
    {
        if (string.Equals(pollMode, "server", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(pollMode, "server_poll", StringComparison.OrdinalIgnoreCase))
            return "server_poll";
        return "local_poll";
    }

    public static HeartbeatResult Heartbeat(string baseUrl, string token, string activeAccountId, List<string> activePollIds)
    {
        HeartbeatResult res = new HeartbeatResult();
        string norm = CloudConfig.NormalizeUrl(baseUrl);
        if (!CloudConfig.IsAllowedServerUrl(norm))
        {
            res.Error = "Server URL must use https:// (or http://localhost for local tests).";
            return res;
        }
        if (string.IsNullOrEmpty(token))
        {
            res.Error = "Sync token is required.";
            return res;
        }

        Dictionary<string, object> reqObj = new Dictionary<string, object>(StringComparer.Ordinal);
        if (!string.IsNullOrEmpty(activeAccountId)) reqObj["active_account_id"] = activeAccountId;
        if (activePollIds != null) reqObj["active_poll_ids"] = activePollIds.ToArray();

        int code;
        string body;
        bool ok = HttpJson("POST", norm + "/api/antigravity/sync/heartbeat", token, VaultAndAuth.Json.Serialize(reqObj), out code, out body);
        res.StatusCode = code;
        if (!ok)
        {
            res.Error = ExtractApiError(body, code);
            return res;
        }
        try
        {
            Dictionary<string, object> d = VaultAndAuth.Json.Deserialize<Dictionary<string, object>>(body);
            if (d == null)
            {
                res.Error = "Invalid response from server.";
                return res;
            }
            res.Ok = true;
            res.DeviceId = CloudConfig.GetStr(d, "device_id", "");
            res.ServerTime = CloudConfig.GetStr(d, "server_time", "");
            res.TokenExpiresAt = CloudConfig.GetStr(d, "token_expires_at", "");
            res.ExpiringSoon = CloudConfig.GetBool(d, "expiring_soon", false);
            res.SkewSec = ComputeSkewSec(res.ServerTime);
        }
        catch (Exception ex)
        {
            res.Error = "Invalid JSON: " + ex.Message;
        }
        return res;
    }

    private static string ExtractApiError(string body, int code)
    {
        if (!string.IsNullOrEmpty(body))
        {
            try
            {
                Dictionary<string, object> d = VaultAndAuth.Json.Deserialize<Dictionary<string, object>>(body);
                string e = CloudConfig.GetStr(d, "error", "");
                if (!string.IsNullOrEmpty(e)) return e + (code > 0 ? (" (HTTP " + code + ")") : "");
            }
            catch { }
        }
        return code > 0 ? ("HTTP " + code) : (string.IsNullOrEmpty(body) ? "Network error" : body);
    }

    private static ArrayList BuildBucketsPayload(AccountRecord a)
    {
        ArrayList list = new ArrayList();
        bool hasAny = !string.IsNullOrEmpty(a.QuotaUpdatedAt) ||
                      !string.IsNullOrEmpty(a.GFiveHResetAt) || !string.IsNullOrEmpty(a.GWeeklyResetAt) ||
                      !string.IsNullOrEmpty(a.CFiveHResetAt) || !string.IsNullOrEmpty(a.CWeeklyResetAt) ||
                      !string.IsNullOrEmpty(a.AWeeklyResetAt);
        if (!hasAny) return list;

        if (a.HasGemini)
        {
            list.Add(MakeBucket("gemini", "5h", "Gemini Models", a.GFiveH, a.GFiveHResetAt));
            list.Add(MakeBucket("gemini", "weekly", "Gemini Models", a.GWeekly, a.GWeeklyResetAt));
        }
        if (a.HasClaude)
        {
            list.Add(MakeBucket("claude", "5h", "Claude & GPT", a.CFiveH, a.CFiveHResetAt));
            list.Add(MakeBucket("claude", "weekly", "Claude & GPT", a.CWeekly, a.CWeeklyResetAt));
        }
        if (a.HasArgon)
        {
            list.Add(MakeBucket("argon", "weekly", "Gemini 4 Argon", a.AWeekly, a.AWeeklyResetAt));
        }
        return list;
    }

    private static Dictionary<string, object> MakeBucket(string groupKey, string windowKey, string displayName, double frac, string resetAt)
    {
        double clamped = (double.IsNaN(frac) || double.IsInfinity(frac)) ? 0.0 : Math.Max(0.0, Math.Min(1.0, frac));
        Dictionary<string, object> b = new Dictionary<string, object>(StringComparer.Ordinal);
        b["group_key"] = groupKey;
        b["window_key"] = windowKey;
        b["display_name"] = displayName;
        b["remaining_fraction"] = clamped;
        b["reset_at"] = string.IsNullOrEmpty(resetAt) ? null : resetAt;
        return b;
    }

    private static void ApplyBucketsFromServer(AccountRecord target, ArrayList buckets)
    {
        if (buckets == null) return;
        bool sawArgon = false;
        foreach (object obj in buckets)
        {
            Dictionary<string, object> b = obj as Dictionary<string, object>;
            if (b == null) continue;
            string gk = CloudConfig.GetStr(b, "group_key", "").ToLowerInvariant();
            string wk = CloudConfig.GetStr(b, "window_key", "").ToLowerInvariant();
            double f = Math.Max(0.0, Math.Min(1.0, CloudConfig.GetDouble(b, "remaining_fraction", 1.0)));
            string rawReset = CloudConfig.GetStr(b, "reset_at", "");
            string fmt = QuotaPoller.FormatResetPublic(rawReset);
            bool isWeekly = wk.Contains("week") || wk.Contains("wk") || wk.Contains("7d");
            if (gk == "argon")
            {
                sawArgon = true;
                target.HasArgon = true;
                target.AWeekly = f;
                target.AWeeklyReset = fmt;
                target.AWeeklyResetAt = rawReset;
            }
            else if (gk == "gemini")
            {
                target.HasGemini = true;
                if (isWeekly) { target.GWeekly = f; target.GWeeklyReset = fmt; target.GWeeklyResetAt = rawReset; }
                else { target.GFiveH = f; target.GFiveHReset = fmt; target.GFiveHResetAt = rawReset; }
            }
            else if (gk == "claude")
            {
                target.HasClaude = true;
                if (isWeekly) { target.CWeekly = f; target.CWeeklyReset = fmt; target.CWeeklyResetAt = rawReset; }
                else { target.CFiveH = f; target.CFiveHReset = fmt; target.CFiveHResetAt = rawReset; }
            }
        }
        if (buckets.Count > 0 && !sawArgon) target.HasArgon = false;
    }

    private static void ApplyServerAccountToLocal(AccountRecord target, Dictionary<string, object> item, bool allowCreds)
    {
        string syncMode = CloudConfig.GetStr(item, "sync_mode", "quota_only");
        string pollMode = CloudConfig.GetStr(item, "poll_mode", "local");
        long serverRev = CloudConfig.GetLong(item, "revision", 0);
        long serverGen = CloudConfig.GetLong(item, "auth_gen", 0);

        target.Label = CloudConfig.GetStr(item, "label", target.Label);
        string proj = CloudConfig.GetStr(item, "project_id", "");
        if (!string.IsNullOrEmpty(proj)) target.ProjectId = proj;

        string srvEmail = CloudConfig.GetStr(item, "email", "");
        if (!string.IsNullOrEmpty(srvEmail)) target.Email = srvEmail;

        target.SyncMode = syncMode;
        if (string.Equals(syncMode, "full_sync", StringComparison.OrdinalIgnoreCase))
            target.PollSource = MapPollModeToSource(pollMode);
        else
            target.PollSource = "local_poll";

        string alias = CloudConfig.GetStr(item, "alias", "");
        if (!string.IsNullOrEmpty(alias)) VaultAndAuth.SetExtraStr(target, "Alias", alias);
        if (string.Equals(syncMode, "quota_only", StringComparison.OrdinalIgnoreCase))
            VaultAndAuth.SetExtraBool(target, "HideEmail", string.IsNullOrEmpty(srvEmail));

        VaultAndAuth.SetExtraLong(target, "Revision", serverRev);
        target.AuthGen = serverGen;
        target.AuthFailed = CloudConfig.GetBool(item, "auth_failed", false);
        target.AuthError = CloudConfig.GetStr(item, "auth_error", "");
        string errUrl = CloudConfig.GetStr(item, "auth_error_url", "");
        target.AuthErrorUrl = VaultAndAuth.IsValidHttpsUrl(errUrl) ? errUrl : "";
        target.LastPolledBy = CloudConfig.GetStr(item, "last_polled_by", target.LastPolledBy);
        string qAt = CloudConfig.GetStr(item, "quota_updated_at", "");
        if (!string.IsNullOrEmpty(qAt)) target.QuotaUpdatedAt = qAt;
        string uAt = CloudConfig.GetStr(item, "updated_at", "");
        if (!string.IsNullOrEmpty(uAt)) target.UpdatedAt = uAt;

        ArrayList buckets = item.ContainsKey("buckets") ? item["buckets"] as ArrayList : null;
        if (buckets != null && buckets.Count > 0) ApplyBucketsFromServer(target, buckets);

        if (allowCreds && string.Equals(syncMode, "full_sync", StringComparison.OrdinalIgnoreCase))
        {
            Dictionary<string, object> creds = CloudConfig.GetDict(item, "credentials");
            if (creds != null)
            {
                string at = CloudConfig.GetStr(creds, "access_token", "");
                string rt = CloudConfig.GetStr(creds, "refresh_token", "");
                string idt = CloudConfig.GetStr(creds, "id_token", "");
                long exp = CloudConfig.GetLong(creds, "expires_at", 0);
                if (!string.IsNullOrEmpty(at)) target.AccessToken = at;
                if (!string.IsNullOrEmpty(rt)) target.RefreshToken = rt;
                if (!string.IsNullOrEmpty(idt)) target.IdToken = idt;
                if (exp > 0) target.ExpiresAt = exp;
                target.RefreshOrigin = CloudConfig.GetStr(creds, "refresh_origin", "server");
                string tUpd = CloudConfig.GetStr(creds, "token_updated_at", "");
                if (!string.IsNullOrEmpty(tUpd)) target.TokenUpdatedAt = tUpd;
                target.RawBlob = VaultAndAuth.BuildBlob(target);
            }
        }
        target.SyncState = "synced";
        VaultAndAuth.SetExtraStr(target, "ConflictReason", "");
    }

    public static SyncCycleResult SyncCycle(string incPath, bool forcePullAll = false)
    {
        SyncCycleResult res = new SyncCycleResult();
        CloudConfig cfg = CloudConfig.Load();
        if (!cfg.Enabled)
        {
            res.Status = "off";
            res.Message = "Cloud sync disabled";
            return res;
        }
        if (cfg.Paused)
        {
            res.Status = "warn";
            res.Message = "Sync paused";
            return res;
        }
        string normUrl = CloudConfig.NormalizeUrl(cfg.Url);
        string token = CloudConfig.LoadTokenForUrl(normUrl);
        if (!CloudConfig.IsAllowedServerUrl(normUrl) || string.IsNullOrEmpty(token))
        {
            cfg.LastHubStatus = "err";
            cfg.LastHubMessage = "Missing URL or DPAPI token";
            cfg.Save();
            res.Status = "err";
            res.Message = cfg.LastHubMessage;
            return res;
        }

        res.Ran = true;
        List<AccountRecord> accounts;
        if (!VaultAndAuth.TryLoadVault(out accounts))
        {
            res.Status = "err";
            res.Message = "Vault locked/unreadable";
            return res;
        }

        string activeId = "";
        List<string> activePollIds = new List<string>();
        foreach (AccountRecord a in accounts)
        {
            if (a.IsActive) activeId = a.Id ?? "";
            if (a.IsVisible && string.Equals(a.SyncMode, "full_sync", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(a.PollSource, "server_poll", StringComparison.OrdinalIgnoreCase))
            {
                activePollIds.Add(a.Id ?? "");
            }
        }

        // 1. Heartbeat
        HeartbeatResult hb = Heartbeat(normUrl, token, activeId, activePollIds);
        if (!hb.Ok)
        {
            cfg.LastHubStatus = (hb.StatusCode == 401 || hb.StatusCode == 403) ? "err" : "warn";
            cfg.LastHubMessage = hb.Error ?? "Offline";
            cfg.Save();
            res.Status = cfg.LastHubStatus;
            res.Message = cfg.LastHubMessage;
            return res;
        }
        if (!string.IsNullOrEmpty(hb.DeviceId)) cfg.DeviceId = hb.DeviceId;
        cfg.TokenExpiresAt = hb.TokenExpiresAt ?? "";
        cfg.TokenExpiringSoon = hb.ExpiringSoon;
        cfg.LastSkewSec = hb.SkewSec;
        cfg.LastHeartbeatAt = DateTime.UtcNow.ToString("o");

        List<string> warnings = new List<string>();
        if (hb.ExpiringSoon) warnings.Add("Token expiring soon");
        if (Math.Abs(hb.SkewSec) >= ClockSkewWarnSec) warnings.Add("Clock skew " + hb.SkewSec + "s");

        // 2. Pull
        long sinceRev = forcePullAll ? 0 : cfg.LastSyncRev;
        int pullCode;
        string pullBody;
        bool pullOk = HttpJson("GET", normUrl + "/api/antigravity/sync/pull?since_rev=" + sinceRev, token, null, out pullCode, out pullBody);
        if (!pullOk)
        {
            cfg.LastHubStatus = (pullCode == 401 || pullCode == 403) ? "err" : "warn";
            cfg.LastHubMessage = "Pull failed: " + ExtractApiError(pullBody, pullCode);
            cfg.Save();
            res.Status = cfg.LastHubStatus;
            res.Message = cfg.LastHubMessage;
            return res;
        }

        try
        {
            Dictionary<string, object> pDict = VaultAndAuth.Json.Deserialize<Dictionary<string, object>>(pullBody);
            if (pDict != null)
            {
                long nextRev = CloudConfig.GetLong(pDict, "next_rev", cfg.LastSyncRev);
                ArrayList srvAccounts = pDict.ContainsKey("accounts") ? pDict["accounts"] as ArrayList : null;
                ArrayList srvTombstones = pDict.ContainsKey("tombstones") ? pDict["tombstones"] as ArrayList : null;
                List<AccountRecord> activeToActivate = new List<AccountRecord>();

                List<AccountRecord> afterPull;
                bool pullSaved = VaultAndAuth.UpdateVault(delegate(List<AccountRecord> latest)
                {
                    bool changed = false;

                    if (srvTombstones != null)
                    {
                        foreach (object tObj in srvTombstones)
                        {
                            Dictionary<string, object> td = tObj as Dictionary<string, object>;
                            if (td == null) continue;
                            string tid = CloudConfig.GetStr(td, "id", "");
                            long trev = CloudConfig.GetLong(td, "revision", 0);
                            if (string.IsNullOrEmpty(tid)) continue;
                            int idx = VaultAndAuth.FindAccountIndex(latest, tid, null);
                            if (idx < 0) continue;
                            AccountRecord local = latest[idx];
                            if (string.IsNullOrEmpty(local.SyncMode) || string.Equals(local.SyncMode, "local_only", StringComparison.OrdinalIgnoreCase))
                                continue;
                            long localRev = VaultAndAuth.GetExtraLong(local, "Revision", 0);
                            if (trev <= localRev) continue;
                            string st = (local.SyncState ?? "").ToLowerInvariant();
                            if (st == "dirty_local")
                            {
                                local.SyncState = "conflict";
                                VaultAndAuth.SetExtraStr(local, "ConflictReason", "deleted_on_server");
                                changed = true;
                            }
                            else if (st != "purge_pending" && st != "detached_remote_deleted")
                            {
                                if (cfg.AutoRemoveRemoteDeleted)
                                {
                                    latest.RemoveAt(idx);
                                    changed = true;
                                }
                                else
                                {
                                    local.SyncState = "detached_remote_deleted";
                                    changed = true;
                                }
                            }
                        }
                    }

                    if (srvAccounts != null)
                    {
                        foreach (object aObj in srvAccounts)
                        {
                            Dictionary<string, object> sd = aObj as Dictionary<string, object>;
                            if (sd == null) continue;
                            string sid = CloudConfig.GetStr(sd, "id", "");
                            if (string.IsNullOrEmpty(sid)) continue;
                            int idx = VaultAndAuth.FindAccountIndex(latest, sid, null);
                            if (idx >= 0)
                            {
                                AccountRecord local = latest[idx];
                                string lm = (local.SyncMode ?? "local_only").ToLowerInvariant();
                                if (lm == "local_only") continue;
                                string ls = (local.SyncState ?? "synced").ToLowerInvariant();
                                if (ls == "dirty_local" || ls == "purge_pending" || ls == "detached_remote_deleted" || ls == "conflict")
                                    continue;

                                long localRev = VaultAndAuth.GetExtraLong(local, "Revision", 0);
                                long srvRev = CloudConfig.GetLong(sd, "revision", 0);
                                if (!forcePullAll && srvRev <= localRev) continue;

                                string prevAt = local.AccessToken;
                                ApplyServerAccountToLocal(local, sd, true);
                                if (local.IsActive && !string.Equals(prevAt ?? "", local.AccessToken ?? "", StringComparison.Ordinal))
                                    activeToActivate.Add(local.Clone());
                                changed = true;
                            }
                            else if (cfg.AcceptNewRemoteAccounts && !cfg.IsUnlinked(sid))
                            {
                                AccountRecord added = new AccountRecord();
                                added.Id = sid;
                                added.IsActive = false;
                                added.IsVisible = true;
                                ApplyServerAccountToLocal(added, sd, true);
                                if (string.Equals(added.SyncMode, "full_sync", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(added.AccessToken))
                                {
                                    latest.Add(added);
                                    changed = true;
                                }
                                else if (string.Equals(added.SyncMode, "quota_only", StringComparison.OrdinalIgnoreCase))
                                {
                                    latest.Add(added);
                                    changed = true;
                                }
                            }
                        }
                    }
                    return changed;
                }, out afterPull);

                if (pullSaved)
                {
                    foreach (AccountRecord act in activeToActivate)
                        VaultAndAuth.ActivateInIde(act);
                    VaultAndAuth.SyncToMultiGravity(afterPull);
                }
                if (nextRev > cfg.LastSyncRev) cfg.LastSyncRev = nextRev;
            }
        }
        catch (Exception ex)
        {
            warnings.Add("Pull parse: " + ex.Message);
        }

        // 3. Process purge_pending downgrades
        List<AccountRecord> curList;
        if (VaultAndAuth.TryLoadVault(out curList))
        {
            foreach (AccountRecord a in curList)
            {
                if (!string.Equals(a.SyncState, "purge_pending", StringComparison.OrdinalIgnoreCase)) continue;
                string mode = (a.SyncMode ?? "local_only").ToLowerInvariant();
                string scope = (mode == "quota_only") ? "credentials" : "account";
                int dc;
                string db;
                bool dOk = HttpJson("DELETE", normUrl + "/api/antigravity/sync/accounts/" + Uri.EscapeDataString(a.Id) + "?scope=" + scope, token, null, out dc, out db);
                if (dOk || dc == 404)
                {
                    string targetId = a.Id;
                    string targetMode = mode;
                    VaultAndAuth.UpdateVault(delegate(List<AccountRecord> latest)
                    {
                        int i = VaultAndAuth.FindAccountIndex(latest, targetId, null);
                        if (i < 0) return false;
                        latest[i].SyncState = (targetMode == "quota_only") ? "dirty_local" : "local_only";
                        VaultAndAuth.SetExtraStr(latest[i], "ConflictReason", "");
                        return true;
                    });
                    if (targetMode == "local_only") cfg.AddUnlinkedId(targetId);
                }
                else
                {
                    warnings.Add("Purge " + a.Label + ": HTTP " + dc);
                }
            }
        }

        // 4. Push dirty_local & locally polled synced accounts
        if (VaultAndAuth.TryLoadVault(out curList))
        {
            ArrayList pushItems = new ArrayList();
            List<string> pushedIds = new List<string>();
            foreach (AccountRecord a in curList)
            {
                string mode = (a.SyncMode ?? "local_only").ToLowerInvariant();
                if (mode != "quota_only" && mode != "full_sync") continue;
                string st = (a.SyncState ?? "synced").ToLowerInvariant();
                if (st == "purge_pending" || st == "detached_remote_deleted" || st == "conflict") continue;
                bool isLocalPolled = (mode == "quota_only") || !string.Equals(a.PollSource, "server_poll", StringComparison.OrdinalIgnoreCase);
                bool shouldPush = (st == "dirty_local") || (isLocalPolled && !string.IsNullOrEmpty(a.QuotaUpdatedAt));
                if (!shouldPush) continue;

                Dictionary<string, object> pi = new Dictionary<string, object>(StringComparer.Ordinal);
                pi["id"] = a.Id;
                pi["label"] = string.IsNullOrEmpty(a.Label) ? a.Id : a.Label;
                pi["project_id"] = string.IsNullOrEmpty(a.ProjectId) ? "rising-fact-p41fc" : a.ProjectId;
                pi["sync_mode"] = mode;
                pi["base_revision"] = VaultAndAuth.GetExtraLong(a, "Revision", 0);
                pi["auth_gen"] = a.AuthGen.HasValue ? a.AuthGen.Value : 0L;
                bool forceRestore = VaultAndAuth.GetExtraBool(a, "ForceRestore", false);
                if (forceRestore) pi["force_restore"] = true;

                bool hideEmail = (mode == "quota_only") && VaultAndAuth.GetExtraBool(a, "HideEmail", false);
                pi["hide_email"] = hideEmail;
                string alias = VaultAndAuth.GetExtraStr(a, "Alias", "");
                if (!string.IsNullOrEmpty(alias)) pi["alias"] = alias;
                if (!hideEmail && !string.IsNullOrEmpty(a.Email)) pi["email"] = a.Email;

                if (mode == "full_sync")
                {
                    pi["poll_mode"] = MapPollSourceToMode(a.PollSource);
                    bool includeCreds = (st == "dirty_local") || (VaultAndAuth.GetExtraLong(a, "Revision", 0) == 0);
                    if (includeCreds && !string.IsNullOrEmpty(a.AccessToken))
                    {
                        Dictionary<string, object> c = new Dictionary<string, object>(StringComparer.Ordinal);
                        c["access_token"] = a.AccessToken;
                        c["refresh_token"] = a.RefreshToken ?? "";
                        c["id_token"] = a.IdToken ?? "";
                        c["expires_at"] = a.ExpiresAt;
                        c["raw_blob"] = string.IsNullOrEmpty(a.RawBlob) ? VaultAndAuth.BuildBlob(a) : a.RawBlob;
                        c["refresh_origin"] = string.IsNullOrEmpty(a.RefreshOrigin) ? "routine" : a.RefreshOrigin;
                        c["token_updated_at"] = a.TokenUpdatedAt ?? "";
                        pi["credentials"] = c;
                    }
                }

                if (isLocalPolled || st == "dirty_local")
                {
                    pi["auth_failed"] = a.AuthFailed;
                    pi["auth_error"] = a.AuthError ?? "";
                    pi["auth_error_url"] = VaultAndAuth.IsValidHttpsUrl(a.AuthErrorUrl) ? a.AuthErrorUrl : "";
                    if (!string.IsNullOrEmpty(a.QuotaUpdatedAt)) pi["quota_updated_at"] = a.QuotaUpdatedAt;
                    ArrayList bk = BuildBucketsPayload(a);
                    if (bk.Count > 0) pi["buckets"] = bk;
                }

                pushItems.Add(pi);
                pushedIds.Add(a.Id);
            }

            if (pushItems.Count > 0)
            {
                Dictionary<string, object> payload = new Dictionary<string, object>(StringComparer.Ordinal);
                payload["accounts"] = pushItems;
                int pushCode;
                string pushBody;
                bool pushOk = HttpJson("POST", normUrl + "/api/antigravity/sync/push", token, VaultAndAuth.Json.Serialize(payload), out pushCode, out pushBody);
                if (pushOk)
                {
                    try
                    {
                        Dictionary<string, object> pRes = VaultAndAuth.Json.Deserialize<Dictionary<string, object>>(pushBody);
                        long pRev = CloudConfig.GetLong(pRes, "next_rev", cfg.LastSyncRev);
                        if (pRev > cfg.LastSyncRev) cfg.LastSyncRev = pRev;
                        ArrayList results = (pRes != null && pRes.ContainsKey("results")) ? pRes["results"] as ArrayList : null;
                        if (results != null)
                        {
                            VaultAndAuth.UpdateVault(delegate(List<AccountRecord> latest)
                            {
                                bool changed = false;
                                foreach (object rObj in results)
                                {
                                    Dictionary<string, object> rd = rObj as Dictionary<string, object>;
                                    if (rd == null) continue;
                                    string rid = CloudConfig.GetStr(rd, "id", "");
                                    string status = CloudConfig.GetStr(rd, "status", "");
                                    string reason = CloudConfig.GetStr(rd, "reason", "");
                                    long rev = CloudConfig.GetLong(rd, "revision", 0);
                                    int idx = VaultAndAuth.FindAccountIndex(latest, rid, null);
                                    if (idx < 0) continue;
                                    AccountRecord target = latest[idx];
                                    if (status == "ok")
                                    {
                                        if (rev > 0) VaultAndAuth.SetExtraLong(target, "Revision", rev);
                                        target.SyncState = "synced";
                                        VaultAndAuth.SetExtraBool(target, "ForceRestore", false);
                                        VaultAndAuth.SetExtraStr(target, "ConflictReason", "");
                                        changed = true;
                                    }
                                    else if (status == "conflict")
                                    {
                                        target.SyncState = "conflict";
                                        VaultAndAuth.SetExtraStr(target, "ConflictReason", string.IsNullOrEmpty(reason) ? "conflict" : reason);
                                        changed = true;
                                        warnings.Add("Conflict: " + target.Label + " (" + reason + ")");
                                    }
                                    else if (status == "rejected")
                                    {
                                        warnings.Add("Rejected: " + target.Label + " (" + reason + ")");
                                    }
                                }
                                return changed;
                            });
                        }
                    }
                    catch (Exception ex)
                    {
                        warnings.Add("Push parse: " + ex.Message);
                    }
                }
                else
                {
                    warnings.Add("Push failed: " + ExtractApiError(pushBody, pushCode));
                }
            }
        }

        if (warnings.Count > 0)
        {
            cfg.LastHubStatus = warnings.Exists(delegate(string w) { return w.StartsWith("Conflict") || w.StartsWith("Rejected"); }) ? "err" : "warn";
            cfg.LastHubMessage = string.Join(" · ", warnings.ToArray());
        }
        else
        {
            cfg.LastHubStatus = "ok";
            cfg.LastHubMessage = "Synced" + (!string.IsNullOrEmpty(cfg.DeviceId) ? (" (" + cfg.DeviceId + ")") : "");
        }
        cfg.Save();

        if (!string.IsNullOrEmpty(incPath))
        {
            List<AccountRecord> refreshed;
            if (VaultAndAuth.TryLoadVault(out refreshed))
                QuotaPoller.SyncToRainmeter(refreshed, incPath);
        }

        res.Ok = (cfg.LastHubStatus != "err");
        res.Status = cfg.LastHubStatus;
        res.Message = cfg.LastHubMessage;
        return res;
    }
}
