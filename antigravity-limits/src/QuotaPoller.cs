// QuotaPoller.cs - Language Server Discovery, Cloud Code Polling & Rainmeter IPC
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Management;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

public static class QuotaPoller
{
    private const string SkinConfig = @"AntigravityQuota\QuotaHUD";

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr FindWindow(string cls, string win);

    [StructLayout(LayoutKind.Sequential)]
    struct COPYDATASTRUCT { public IntPtr dwData; public int cbData; public IntPtr lpData; }

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, ref COPYDATASTRUCT lParam);

    [DllImport("iphlpapi.dll", SetLastError = true)]
    static extern uint GetExtendedTcpTable(IntPtr pTable, ref int len, bool sort, int ipVer, int cls, uint res);

    [StructLayout(LayoutKind.Sequential)]
    struct MIB_TCPROW_OWNER_PID { public uint state, localAddr, localPort, remAddr, remPort, pid; }

    public static void PollAll(List<AccountRecord> accounts)
    {
        CloudConfig cfg = CloudConfig.Load();
        bool anyVisible = false;
        foreach (AccountRecord acc in accounts)
        {
            if (!acc.IsVisible) continue;
            if (cfg.ShouldSkipLocalPoll(acc)) continue;
            anyVisible = true;
            VaultAndAuth.RefreshIfNeeded(acc);
            PollCloudCode(acc);
        }
        if (!anyVisible) return;

        string csrf;
        int port = FindLanguageServer(out csrf);
        if (port <= 0 || string.IsNullOrEmpty(csrf)) return;

        Dictionary<string, object> sum = QueryLs(port, csrf, "/exa.language_server_pb.LanguageServerService/RetrieveUserQuotaSummary", "{\"forceRefresh\":true}");
        Dictionary<string, object> st = QueryLs(port, csrf, "/exa.language_server_pb.LanguageServerService/GetUserStatus", "{\"metadata\":{\"ideName\":\"antigravity\",\"extensionName\":\"antigravity\",\"locale\":\"en\"}}");

        AccountRecord target = MatchAccount(accounts, st);
        if (target != null && target.IsVisible && !cfg.ShouldSkipLocalPoll(target)) ApplyLsData(target, sum, st);
    }

    private static AccountRecord MatchAccount(List<AccountRecord> accounts, Dictionary<string, object> st)
    {
        if (accounts.Count == 0) return null;
        if (st != null && st.ContainsKey("userStatus"))
        {
            Dictionary<string, object> us = st["userStatus"] as Dictionary<string, object>;
            if (us != null)
            {
                string email = us.ContainsKey("email") ? Convert.ToString(us["email"]) : null;
                if (string.IsNullOrEmpty(email) && us.ContainsKey("userInfo"))
                {
                    Dictionary<string, object> ui = us["userInfo"] as Dictionary<string, object>;
                    if (ui != null && ui.ContainsKey("email")) email = Convert.ToString(ui["email"]);
                }
                if (!string.IsNullOrEmpty(email))
                {
                    AccountRecord m = accounts.Find(delegate(AccountRecord a) { return string.Equals(a.Email, email, StringComparison.OrdinalIgnoreCase); });
                    if (m != null) return m;
                }
            }
        }
        return accounts.Find(delegate(AccountRecord a) { return a.IsActive; }) ?? accounts[0];
    }

    private static bool PostQuotaSummary(AccountRecord acc, string project, out HttpStatusCode status, out string body)
    {
        status = 0;
        body = "";
        try
        {
            HttpWebRequest r = (HttpWebRequest)WebRequest.Create("https://daily-cloudcode-pa.googleapis.com/v1internal:retrieveUserQuotaSummary");
            r.Method = "POST";
            r.ContentType = "application/json";
            r.UserAgent = "antigravity/hub/2.34.0"; // generic/old UAs make the backend omit the "Gemini 4 Argon" group
            r.Headers["Authorization"] = "Bearer " + acc.AccessToken;
            r.Timeout = 8000;
            string jsonBody = string.IsNullOrEmpty(project)
                ? "{}"
                : VaultAndAuth.Json.Serialize(new Dictionary<string, object> { { "project", project } });
            byte[] b = Encoding.UTF8.GetBytes(jsonBody);
            using (Stream s = r.GetRequestStream()) s.Write(b, 0, b.Length);
            using (HttpWebResponse resp = (HttpWebResponse)r.GetResponse())
            using (StreamReader sr = new StreamReader(resp.GetResponseStream()))
            {
                status = resp.StatusCode;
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
                    status = resp.StatusCode;
                    try
                    {
                        using (StreamReader sr = new StreamReader(resp.GetResponseStream()))
                            body = sr.ReadToEnd();
                    }
                    catch { }
                }
            }
            return false;
        }
        catch { return false; }
    }

    private static void ParseApiError(string body, out string reason, out string url)
    {
        reason = "";
        url = "";
        if (string.IsNullOrEmpty(body)) return;
        try
        {
            Dictionary<string, object> d = VaultAndAuth.Json.Deserialize<Dictionary<string, object>>(body);
            Dictionary<string, object> err = (d != null && d.ContainsKey("error")) ? d["error"] as Dictionary<string, object> : null;
            ArrayList details = (err != null && err.ContainsKey("details")) ? err["details"] as ArrayList : null;
            if (details == null) return;
            foreach (object obj in details)
            {
                Dictionary<string, object> det = obj as Dictionary<string, object>;
                if (det == null) continue;
                if (string.IsNullOrEmpty(reason) && det.ContainsKey("reason"))
                    reason = Convert.ToString(det["reason"]);
                if (det.ContainsKey("metadata"))
                {
                    Dictionary<string, object> meta = det["metadata"] as Dictionary<string, object>;
                    if (meta != null && meta.ContainsKey("validation_url") && string.IsNullOrEmpty(url))
                    {
                        string candidate = Convert.ToString(meta["validation_url"]);
                        if (VaultAndAuth.IsValidHttpsUrl(candidate)) url = candidate;
                    }
                }
            }
        }
        catch { }
    }

    public static bool PollCloudCode(AccountRecord acc)
    {
        if (string.IsNullOrEmpty(acc.AccessToken))
        {
            acc.AuthFailed = true;
            acc.AuthError = "TOKEN_EXPIRED";
            acc.AuthErrorUrl = "";
            return false;
        }

        string proj = string.IsNullOrEmpty(acc.ProjectId) ? "rising-fact-p41fc" : acc.ProjectId;
        HttpStatusCode status;
        string body;
        bool ok = PostQuotaSummary(acc, proj, out status, out body);

        if (!ok && status == HttpStatusCode.Unauthorized)
        {
            if (VaultAndAuth.RefreshIfNeeded(acc, true))
            {
                ok = PostQuotaSummary(acc, proj, out status, out body);
            }
            if (!ok && status == HttpStatusCode.Unauthorized)
            {
                acc.AuthFailed = true;
                acc.AuthError = "TOKEN_EXPIRED";
                acc.AuthErrorUrl = "";
                return false;
            }
        }

        if (ok)
        {
            try
            {
                Dictionary<string, object> root = VaultAndAuth.Json.Deserialize<Dictionary<string, object>>(body);
                if (root != null)
                {
                    ApplyLsData(acc, root, null);
                    acc.AuthFailed = false;
                    acc.AuthError = "";
                    acc.AuthErrorUrl = "";
                    return true;
                }
            }
            catch { }
            return false;
        }

        if (status == HttpStatusCode.Forbidden)
        {
            string reason, valUrl;
            ParseApiError(body, out reason, out valUrl);

            if (string.Equals(reason, "SUBSCRIPTION_REQUIRED", StringComparison.OrdinalIgnoreCase))
            {
                string liveProj = VaultAndAuth.FetchProjectId(acc.AccessToken);
                if (!string.IsNullOrEmpty(liveProj) && !string.Equals(liveProj, proj, StringComparison.OrdinalIgnoreCase))
                {
                    acc.ProjectId = liveProj;
                    ok = PostQuotaSummary(acc, liveProj, out status, out body);
                    if (ok)
                    {
                        try
                        {
                            Dictionary<string, object> root = VaultAndAuth.Json.Deserialize<Dictionary<string, object>>(body);
                            if (root != null)
                            {
                                ApplyLsData(acc, root, null);
                                acc.AuthFailed = false;
                                acc.AuthError = "";
                                acc.AuthErrorUrl = "";
                                return true;
                            }
                        }
                        catch { }
                        return false;
                    }
                    if (status == HttpStatusCode.Forbidden)
                        ParseApiError(body, out reason, out valUrl);
                }
            }

            acc.AuthFailed = true;
            acc.AuthError = string.IsNullOrEmpty(reason) ? "FORBIDDEN" : reason;
            acc.AuthErrorUrl = valUrl ?? "";
        }
        return false;
    }

    private static void ApplyLsData(AccountRecord acc, Dictionary<string, object> sum, Dictionary<string, object> st)
    {
        if (sum != null)
        {
            Dictionary<string, object> root = sum.ContainsKey("response") ? sum["response"] as Dictionary<string, object> : sum;
            ArrayList groups = (root != null && root.ContainsKey("groups")) ? root["groups"] as ArrayList : null;
            if (groups != null)
            {
                acc.HasArgon = false; // re-set below only if the API returns the Argon group
                foreach (object gObj in groups)
                {
                    Dictionary<string, object> g = gObj as Dictionary<string, object>;
                    if (g == null) continue;
                    string name = (g.ContainsKey("displayName") ? Convert.ToString(g["displayName"]) : "").ToLowerInvariant();
                    bool isA = name.Contains("argon");            // must be tested before isG ("Gemini 4 Argon" contains "gemini")
                    bool isG = !isA && name.Contains("gemini");
                    bool isC = name.Contains("claude") || name.Contains("opus") || name.Contains("gpt");
                    ArrayList buckets = g.ContainsKey("buckets") ? g["buckets"] as ArrayList : null;
                    if ((!isA && !isG && !isC) || buckets == null) continue;

                    foreach (object bObj in buckets)
                    {
                        Dictionary<string, object> b = bObj as Dictionary<string, object>;
                        if (b == null || !b.ContainsKey("remainingFraction")) continue;
                        double f = Convert.ToDouble(b["remainingFraction"], CultureInfo.InvariantCulture);
                        string win = (b.ContainsKey("window") ? Convert.ToString(b["window"]) : (b.ContainsKey("displayName") ? Convert.ToString(b["displayName"]) : "")).ToLowerInvariant();
                        string rawReset = b.ContainsKey("resetTime") ? Convert.ToString(b["resetTime"]) : "";
                        string rst = FormatReset(rawReset);
                        bool wk = win.Contains("week") || win.Contains("wk") || win.Contains("7d");
                        if (isA) { acc.HasArgon = true; acc.AWeekly = f; acc.AWeeklyReset = rst; acc.AWeeklyResetAt = rawReset; }   // Argon is weekly-only
                        if (isG) { if (wk) { acc.GWeekly = f; acc.GWeeklyReset = rst; acc.GWeeklyResetAt = rawReset; } else { acc.GFiveH = f; acc.GFiveHReset = rst; acc.GFiveHResetAt = rawReset; } }
                        if (isC) { if (wk) { acc.CWeekly = f; acc.CWeeklyReset = rst; acc.CWeeklyResetAt = rawReset; } else { acc.CFiveH = f; acc.CFiveHReset = rst; acc.CFiveHResetAt = rawReset; } }
                    }
                }
                acc.QuotaUpdatedAt = DateTime.UtcNow.ToString("o");
                acc.LastPolledBy = "local";
                return;
            }
        }

        if (st != null && st.ContainsKey("userStatus"))
        {
            Dictionary<string, object> us = st["userStatus"] as Dictionary<string, object>;
            Dictionary<string, object> cd = (us != null && us.ContainsKey("cascadeModelConfigData")) ? us["cascadeModelConfigData"] as Dictionary<string, object> : null;
            ArrayList configs = (cd != null && cd.ContainsKey("clientModelConfigs")) ? cd["clientModelConfigs"] as ArrayList : null;
            if (configs == null) return;

            double minG = 2.0, minC = 2.0;
            string rG = "--", rC = "--", rGRaw = "", rCRaw = "";
            foreach (object cObj in configs)
            {
                Dictionary<string, object> c = cObj as Dictionary<string, object>;
                if (c == null) continue;
                string lbl = (c.ContainsKey("label") ? Convert.ToString(c["label"]) : (c.ContainsKey("name") ? Convert.ToString(c["name"]) : "")).ToLowerInvariant();
                Dictionary<string, object> q = c.ContainsKey("quotaInfo") ? c["quotaInfo"] as Dictionary<string, object> : null;
                if (q == null || !q.ContainsKey("remainingFraction")) continue;
                double f = Convert.ToDouble(q["remainingFraction"], CultureInfo.InvariantCulture);
                string rawRt = q.ContainsKey("resetTime") ? Convert.ToString(q["resetTime"]) : "";
                string rt = FormatReset(rawRt);
                if (lbl.Contains("gemini") && f < minG) { minG = f; rG = rt; rGRaw = rawRt; }
                else if ((lbl.Contains("claude") || lbl.Contains("opus") || lbl.Contains("sonnet") || lbl.Contains("gpt")) && f < minC) { minC = f; rC = rt; rCRaw = rawRt; }
            }
            if (minG <= 1.0) { acc.GFiveH = minG; acc.GFiveHReset = rG; acc.GFiveHResetAt = rGRaw; }
            if (minC <= 1.0) { acc.CFiveH = minC; acc.CFiveHReset = rC; acc.CFiveHResetAt = rCRaw; }
            if (minG <= 1.0 || minC <= 1.0)
            {
                acc.QuotaUpdatedAt = DateTime.UtcNow.ToString("o");
                acc.LastPolledBy = "local";
            }
        }
    }

    private static int FindLanguageServer(out string csrf)
    {
        csrf = null;
        try
        {
            using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT ProcessId, CommandLine FROM Win32_Process WHERE Name LIKE '%language_server%'"))
            {
                foreach (ManagementObject o in s.Get())
                {
                    Match m = Regex.Match(Convert.ToString(o["CommandLine"]) ?? "", @"--csrf_token[=\s]+([a-f0-9\-]+)", RegexOptions.IgnoreCase);
                    if (!m.Success) continue;
                    csrf = m.Groups[1].Value;
                    foreach (int p in GetPortsForPid(Convert.ToInt32(o["ProcessId"])))
                    {
                        Dictionary<string, object> t = QueryLs(p, csrf, "/exa.language_server_pb.LanguageServerService/GetUserStatus", "{\"metadata\":{\"ideName\":\"antigravity\"}}");
                        if (t != null && t.ContainsKey("userStatus")) return p;
                    }
                }
            }
        }
        catch { }
        return 0;
    }

    private static Dictionary<string, object> QueryLs(int port, string csrf, string path, string body)
    {
        try
        {
            HttpWebRequest r = (HttpWebRequest)WebRequest.Create("https://127.0.0.1:" + port + path);
            r.Method = "POST"; r.ContentType = "application/json"; r.Timeout = 2000; r.AllowAutoRedirect = false;
            r.Headers["Connect-Protocol-Version"] = "1"; r.Headers["X-Codeium-Csrf-Token"] = csrf;
            // Language Server uses a local self-signed certificate; allow only loopback 127.0.0.1
            r.ServerCertificateValidationCallback = delegate(object sender, System.Security.Cryptography.X509Certificates.X509Certificate cert, System.Security.Cryptography.X509Certificates.X509Chain chain, System.Net.Security.SslPolicyErrors errors)
            {
                if (errors == System.Net.Security.SslPolicyErrors.None) return true;
                HttpWebRequest req = sender as HttpWebRequest;
                return req != null && req.Address != null && req.Address.IsLoopback && string.Equals(req.Address.Host, "127.0.0.1", StringComparison.Ordinal);
            };
            byte[] b = Encoding.UTF8.GetBytes(body);
            using (Stream s = r.GetRequestStream()) s.Write(b, 0, b.Length);
            using (HttpWebResponse resp = (HttpWebResponse)r.GetResponse())
            using (StreamReader sr = new StreamReader(resp.GetResponseStream()))
                return VaultAndAuth.Json.Deserialize<Dictionary<string, object>>(sr.ReadToEnd());
        }
        catch { return null; }
    }

    private static List<int> GetPortsForPid(int pid)
    {
        List<int> list = new List<int>();
        int sz = 0;
        GetExtendedTcpTable(IntPtr.Zero, ref sz, true, 2, 3, 0);
        for (int attempt = 0; attempt < 3 && sz > 0; attempt++)
        {
            IntPtr ptr = Marshal.AllocHGlobal(sz);
            try
            {
                uint res = GetExtendedTcpTable(ptr, ref sz, true, 2, 3, 0);
                if (res == 122) continue; // ERROR_INSUFFICIENT_BUFFER
                if (res == 0)
                {
                    int count = Marshal.ReadInt32(ptr);
                    IntPtr rowPtr = (IntPtr)((long)ptr + 4);
                    int rowSz = Marshal.SizeOf(typeof(MIB_TCPROW_OWNER_PID));
                    for (int i = 0; i < count; i++)
                    {
                        MIB_TCPROW_OWNER_PID row = (MIB_TCPROW_OWNER_PID)Marshal.PtrToStructure(rowPtr, typeof(MIB_TCPROW_OWNER_PID));
                        if ((int)row.pid == pid) list.Add((int)(((row.localPort & 0xFF) << 8) | ((row.localPort >> 8) & 0xFF)));
                        rowPtr = (IntPtr)((long)rowPtr + rowSz);
                    }
                }
                break;
            }
            finally { Marshal.FreeHGlobal(ptr); }
        }
        return list;
    }

    private static string FormatReset(string iso)
    {
        DateTimeOffset dt;
        if (string.IsNullOrEmpty(iso) || !DateTimeOffset.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out dt)) return "--";
        TimeSpan d = dt - DateTimeOffset.UtcNow;
        if (d.TotalSeconds <= 0) return "Ready";
        if (d.Days > 0) return string.Format("{0}d {1:D2}h", d.Days, d.Hours);
        return string.Format("{0}h {1:D2}m", d.Hours, d.Minutes);
    }

    public static string FormatResetPublic(string iso)
    {
        return FormatReset(iso);
    }

    public static List<AccountRecord> SortAccountsForDisplay(List<AccountRecord> accounts)
    {
        List<AccountRecord> copy = new List<AccountRecord>(accounts ?? new List<AccountRecord>());
        CloudConfig cfg = CloudConfig.Load();
        if (!cfg.SortByGemini) return copy;
        copy.Sort(delegate(AccountRecord a, AccountRecord b)
        {
            double aw = a.HasGemini ? a.GWeekly : -1.0;
            double bw = b.HasGemini ? b.GWeekly : -1.0;
            if (Math.Abs(bw - aw) > 1e-6) return bw.CompareTo(aw);
            double ah = a.HasGemini ? a.GFiveH : -1.0;
            double bh = b.HasGemini ? b.GFiveH : -1.0;
            if (Math.Abs(bh - ah) > 1e-6) return bh.CompareTo(ah);
            int lblCmp = string.Compare(a.Label ?? "", b.Label ?? "", StringComparison.OrdinalIgnoreCase);
            if (lblCmp != 0) return lblCmp;
            return string.Compare(a.Id ?? "", b.Id ?? "", StringComparison.OrdinalIgnoreCase);
        });
        return copy;
    }

    public static void SyncToRainmeter(List<AccountRecord> accounts, string incPath)
    {
        CloudConfig cfg = CloudConfig.Load();
        List<AccountRecord> sorted = SortAccountsForDisplay(accounts);
        List<AccountRecord> visibleAccounts = sorted.FindAll(delegate(AccountRecord a) { return a.IsVisible; });
        StringBuilder sb = new StringBuilder("[Variables]\r\n");
        int count = visibleAccounts.Count;
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        sb.AppendLine("AccCount=" + count);
        sb.AppendLine("LastSyncEpoch=" + now);
        WritePair(sb, "HubSyncStatus", cfg.Enabled ? (string.IsNullOrEmpty(cfg.LastHubStatus) ? "warn" : cfg.LastHubStatus) : "off");
        WritePair(sb, "HubSyncMsg", cfg.LastHubMessage ?? "");
        SendVar("AccCount", count.ToString());
        SendVar("LastSyncEpoch", now.ToString());

        for (int i = 0; i < count; i++)
        {
            int n = i + 1; AccountRecord a = visibleAccounts[i];
            int vaultIdx = accounts.IndexOf(a) + 1;
            WritePair(sb, "Acc" + n + "VaultIdx", vaultIdx.ToString());
            WritePair(sb, "Acc" + n + "Id", a.Id ?? "");
            WritePair(sb, "Acc" + n + "Name", a.Label);
            WritePair(sb, "Acc" + n + "SyncMode", a.SyncMode ?? "");
            WritePair(sb, "Acc" + n + "PollSource", a.PollSource ?? "");
            WritePair(sb, "Acc" + n + "Active", a.IsActive ? "1" : "0");
            WritePair(sb, "Acc" + n + "AuthFailed", a.AuthFailed ? "1" : "0");
            WritePair(sb, "Acc" + n + "AuthError", a.AuthFailed ? SanitizeAuthErrorCode(a.AuthError) : "");
            WritePair(sb, "Acc" + n + "HasGemini", a.HasGemini ? "1" : "0");
            WritePair(sb, "Acc" + n + "HasClaude", a.HasClaude ? "1" : "0");
            WritePair(sb, "Acc" + n + "GFiveH", a.GFiveH.ToString("0.00", CultureInfo.InvariantCulture));
            WritePair(sb, "Acc" + n + "GWeekly", a.GWeekly.ToString("0.00", CultureInfo.InvariantCulture));
            WritePair(sb, "Acc" + n + "GFiveHReset", a.GFiveHReset);
            WritePair(sb, "Acc" + n + "GWeeklyReset", a.GWeeklyReset);
            WritePair(sb, "Acc" + n + "CFiveH", a.CFiveH.ToString("0.00", CultureInfo.InvariantCulture));
            WritePair(sb, "Acc" + n + "CWeekly", a.CWeekly.ToString("0.00", CultureInfo.InvariantCulture));
            WritePair(sb, "Acc" + n + "CFiveHReset", a.CFiveHReset);
            WritePair(sb, "Acc" + n + "CWeeklyReset", a.CWeeklyReset);
            WritePair(sb, "Acc" + n + "HasArgon", a.HasArgon ? "1" : "0");
            WritePair(sb, "Acc" + n + "AWeekly", a.AWeekly.ToString("0.00", CultureInfo.InvariantCulture));
            WritePair(sb, "Acc" + n + "AWeeklyReset", a.AWeeklyReset);
        }
        bool wroteInc = VaultAndAuth.WriteTextAtomic(incPath, sb.ToString(), new UnicodeEncoding(false, true));
        WriteSnapshotJson(accounts);

        string metersPath = Path.Combine(Path.GetDirectoryName(incPath), "AccountsMeters.inc");
        bool metersChanged = EnsureAccountMeters(metersPath, Math.Max(count, 1));
        if (!wroteInc) return;
        if (metersChanged)
        {
            SendBang("!Refresh \"" + SkinConfig + "\"");
        }
        else
        {
            SendBang("!CommandMeasure MeasureScript \"OnBridgeSync()\" \"" + SkinConfig + "\"");
        }
    }

    public static bool EnsureAccountMeters(string metersPath, int neededCount)
    {
        int existing = 0;
        bool hasArgonPin = false;
        if (File.Exists(metersPath))
        {
            string cur = File.ReadAllText(metersPath);
            hasArgonPin = cur.Contains("APinClickZone");
            MatchCollection mc = Regex.Matches(cur, @"\[MeterAcc(\d+)StatusDot\]");
            foreach (Match m in mc)
            {
                int v;
                if (int.TryParse(m.Groups[1].Value, out v) && v > existing) existing = v;
            }
        }
        if (existing >= neededCount && hasArgonPin) return false;

        int target = Math.Max(neededCount, 1);
        StringBuilder sb = new StringBuilder();
        for (int i = 1; i <= target; i++)
        {
            sb.AppendFormat("; ==============================================================================\r\n; ACCOUNT {0}\r\n; ==============================================================================\r\n", i);
            sb.AppendFormat("[MeterAcc{0}StatusDot]\r\nMeter=Shape\r\nMeterStyle=StyleDot\r\n\r\n", i);
            sb.AppendFormat("[MeterAcc{0}Name]\r\nMeter=String\r\nMeterStyle=StyleAccName\r\nText=\"Account {0}\"\r\n\r\n", i);
            sb.AppendFormat("[MeterAcc{0}Chev]\r\nMeter=String\r\nMeterStyle=StyleAccChev\r\n\r\n", i);
            sb.AppendFormat("[MeterAcc{0}ClickZone]\r\nMeter=Image\r\nX=0\r\nW=320\r\nH=36\r\nSolidColor=0,0,0,1\r\nLeftMouseUpAction=[!CommandMeasure MeasureScript \"ToggleAcc({0})\"]\r\nMiddleMouseUpAction=[!CommandMeasure MeasureScript \"RenameAccount({0})\"]\r\n\r\n", i);
            sb.AppendFormat("[MeterAcc{0}Sum5HVal]\r\nMeter=String\r\nMeterStyle=StyleSumVal\r\nX=174\r\n\r\n", i);
            sb.AppendFormat("[MeterAcc{0}Sum5HLabel]\r\nMeter=String\r\nMeterStyle=StyleSumLbl\r\nX=174\r\nText=\"5h\"\r\n\r\n", i);
            sb.AppendFormat("[MeterAcc{0}SumWkVal]\r\nMeter=String\r\nMeterStyle=StyleSumVal\r\nX=226\r\n\r\n", i);
            sb.AppendFormat("[MeterAcc{0}SumWkLabel]\r\nMeter=String\r\nMeterStyle=StyleSumLbl\r\nX=226\r\nText=\"wk\"\r\n\r\n", i);
            sb.AppendFormat("[MeterAcc{0}SumReset]\r\nMeter=String\r\nMeterStyle=StyleResetVal\r\nStringAlign=Right\r\nX=286\r\n\r\n", i);
            sb.AppendFormat("[MeterAcc{0}NoModels]\r\nMeter=String\r\nDynamicVariables=1\r\nFontFace=#FontBody#\r\nFontWeight=500\r\nFontSize=9\r\nFontColor=#ColorTextMuted#\r\nX=18\r\nText=\"No active quotas configured\"\r\nAntiAlias=1\r\nHidden=1\r\n\r\n", i);
            sb.AppendFormat("[MeterAcc{0}GeminiLabel]\r\nMeter=String\r\nMeterStyle=StyleSecLabel\r\nText=\"GEMINI\"\r\n\r\n", i);
            sb.AppendFormat("[MeterAcc{0}GPinClickZone]\r\nMeter=Image\r\nX=16\r\nW=58\r\nH=20\r\nSolidColor=0,0,0,1\r\nLeftMouseUpAction=[!CommandMeasure MeasureScript \"SetSummaryModel({0}, 'G')\"]\r\nHidden=1\r\n\r\n", i);
            sb.AppendFormat("[MeterAcc{0}GRowClickZone]\r\nMeter=Image\r\nX=76\r\nW=226\r\nH=20\r\nSolidColor=0,0,0,1\r\nLeftMouseUpAction=[!CommandMeasure MeasureScript \"ToggleAcc({0})\"]\r\nHidden=1\r\n\r\n", i);
            sb.AppendFormat("[MeterAcc{0}GColHead5H]\r\nMeter=String\r\nMeterStyle=StyleColHead\r\nX=18\r\nText=\"5-HOUR LIMIT\"\r\n\r\n", i);
            sb.AppendFormat("[MeterAcc{0}GColHeadWk]\r\nMeter=String\r\nMeterStyle=StyleColHead\r\nX=168\r\nText=\"WEEKLY LIMIT\"\r\n\r\n", i);
            sb.AppendFormat("[MeterAcc{0}GFiveHVal]\r\nMeter=String\r\nMeterStyle=StyleHeroVal\r\nX=18\r\n\r\n", i);
            sb.AppendFormat("[MeterAcc{0}GFiveHResetVal]\r\nMeter=String\r\nMeterStyle=StyleResetVal\r\nX=18\r\n\r\n", i);
            sb.AppendFormat("[MeterAcc{0}GFiveHBar]\r\nMeter=Shape\r\nMeterStyle=StyleBar\r\nX=18\r\n\r\n", i);
            sb.AppendFormat("[MeterAcc{0}GWeeklyVal]\r\nMeter=String\r\nMeterStyle=StyleHeroVal\r\nX=168\r\n\r\n", i);
            sb.AppendFormat("[MeterAcc{0}GWeeklyResetVal]\r\nMeter=String\r\nMeterStyle=StyleResetVal\r\nX=168\r\n\r\n", i);
            sb.AppendFormat("[MeterAcc{0}GWeeklyBar]\r\nMeter=Shape\r\nMeterStyle=StyleBar\r\nX=168\r\n\r\n", i);
            sb.AppendFormat("[MeterAcc{0}ClaudeLabel]\r\nMeter=String\r\nMeterStyle=StyleSecLabel\r\nText=\"CLAUDE & GPT\"\r\n\r\n", i);
            sb.AppendFormat("[MeterAcc{0}CPinClickZone]\r\nMeter=Image\r\nX=16\r\nW=94\r\nH=20\r\nSolidColor=0,0,0,1\r\nLeftMouseUpAction=[!CommandMeasure MeasureScript \"SetSummaryModel({0}, 'C')\"]\r\nHidden=1\r\n\r\n", i);
            sb.AppendFormat("[MeterAcc{0}ClaudeSumVal]\r\nMeter=String\r\nDynamicVariables=1\r\nFontFace=#FontMono#\r\nFontWeight=600\r\nFontSize=9\r\nFontColor=#ColorPctGreen#\r\nStringAlign=Right\r\nX=286\r\nAntiAlias=1\r\nHidden=1\r\n\r\n", i);
            sb.AppendFormat("[MeterAcc{0}ClaudeChev]\r\nMeter=String\r\nDynamicVariables=1\r\nFontFace=#FontBody#\r\nFontWeight=500\r\nFontSize=9.5\r\nFontColor=#ColorTextMuted#\r\nStringAlign=Right\r\nX=302\r\nText=\"v\"\r\nAntiAlias=1\r\nHidden=1\r\n\r\n", i);
            sb.AppendFormat("[MeterAcc{0}ClaudeClickZone]\r\nMeter=Image\r\nX=112\r\nW=190\r\nH=20\r\nSolidColor=0,0,0,1\r\nLeftMouseUpAction=[!CommandMeasure MeasureScript \"ToggleClaude({0})\"]\r\nHidden=1\r\n\r\n", i);
            sb.AppendFormat("[MeterAcc{0}CColHead5H]\r\nMeter=String\r\nMeterStyle=StyleColHead\r\nX=18\r\nText=\"5-HOUR LIMIT\"\r\n\r\n", i);
            sb.AppendFormat("[MeterAcc{0}CColHeadWk]\r\nMeter=String\r\nMeterStyle=StyleColHead\r\nX=168\r\nText=\"WEEKLY LIMIT\"\r\n\r\n", i);
            sb.AppendFormat("[MeterAcc{0}CFiveHVal]\r\nMeter=String\r\nMeterStyle=StyleHeroVal\r\nX=18\r\n\r\n", i);
            sb.AppendFormat("[MeterAcc{0}CFiveHResetVal]\r\nMeter=String\r\nMeterStyle=StyleResetVal\r\nX=18\r\n\r\n", i);
            sb.AppendFormat("[MeterAcc{0}CFiveHBar]\r\nMeter=Shape\r\nMeterStyle=StyleBar\r\nX=18\r\n\r\n", i);
            sb.AppendFormat("[MeterAcc{0}CWeeklyVal]\r\nMeter=String\r\nMeterStyle=StyleHeroVal\r\nX=168\r\n\r\n", i);
            sb.AppendFormat("[MeterAcc{0}CWeeklyResetVal]\r\nMeter=String\r\nMeterStyle=StyleResetVal\r\nX=168\r\n\r\n", i);
            sb.AppendFormat("[MeterAcc{0}CWeeklyBar]\r\nMeter=Shape\r\nMeterStyle=StyleBar\r\nX=168\r\n\r\n", i);
            sb.AppendFormat("[MeterAcc{0}ArgonLabel]\r\nMeter=String\r\nMeterStyle=StyleSecLabel\r\nText=\"GEMINI 4 ARGON\"\r\n\r\n", i);
            sb.AppendFormat("[MeterAcc{0}APinClickZone]\r\nMeter=Image\r\nX=16\r\nW=120\r\nH=20\r\nSolidColor=0,0,0,1\r\nLeftMouseUpAction=[!CommandMeasure MeasureScript \"SetSummaryModel({0}, 'A')\"]\r\nHidden=1\r\n\r\n", i);
            sb.AppendFormat("[MeterAcc{0}AColHeadWk]\r\nMeter=String\r\nMeterStyle=StyleColHead\r\nX=18\r\nText=\"WEEKLY LIMIT\"\r\n\r\n", i);
            sb.AppendFormat("[MeterAcc{0}AWeeklyVal]\r\nMeter=String\r\nMeterStyle=StyleHeroVal\r\nX=18\r\n\r\n", i);
            sb.AppendFormat("[MeterAcc{0}AWeeklyResetVal]\r\nMeter=String\r\nMeterStyle=StyleResetVal\r\nX=18\r\n\r\n", i);
            sb.AppendFormat("[MeterAcc{0}AWeeklyBar]\r\nMeter=Shape\r\nMeterStyle=StyleBar\r\nX=18\r\n\r\n", i);
            sb.AppendFormat("[MeterAcc{0}Divider]\r\nMeter=Shape\r\nMeterStyle=StyleDivider\r\n\r\n", i);
        }
        return VaultAndAuth.WriteTextAtomic(metersPath, sb.ToString(), new UnicodeEncoding(false, true));
    }

    // Writes a token-free display snapshot for thin clients (e.g. TrafficMonitor)
    public static void WriteSnapshotJson(List<AccountRecord> accounts)
    {
        try
        {
            List<AccountRecord> sorted = SortAccountsForDisplay(accounts);
            List<Dictionary<string, object>> items = new List<Dictionary<string, object>>();
            if (sorted != null)
            {
                foreach (AccountRecord a in sorted)
                {
                    if (a == null) continue;
                    Dictionary<string, object> o = new Dictionary<string, object>();
                    o["id"] = a.Id ?? "";
                    o["label"] = a.Label ?? "";
                    o["email"] = a.Email ?? "";
                    o["project_id"] = string.IsNullOrEmpty(a.ProjectId) ? "rising-fact-p41fc" : a.ProjectId;
                    o["is_active"] = a.IsActive;
                    o["is_visible"] = a.IsVisible;
                    o["sync_mode"] = string.IsNullOrEmpty(a.SyncMode) ? "local_only" : a.SyncMode;
                    o["sync_state"] = string.IsNullOrEmpty(a.SyncState) ? "local_only" : a.SyncState;
                    o["poll_source"] = string.IsNullOrEmpty(a.PollSource) ? "local_poll" : a.PollSource;
                    o["auth_gen"] = a.AuthGen.HasValue ? a.AuthGen.Value : 0L;
                    o["quota_updated_at"] = a.QuotaUpdatedAt ?? "";
                    o["last_polled_by"] = a.LastPolledBy ?? "";
                    o["auth_failed"] = a.AuthFailed;
                    o["auth_error"] = a.AuthError ?? "";
                    o["auth_error_url"] = a.AuthErrorUrl ?? "";
                    o["has_gemini"] = a.HasGemini;
                    o["has_claude"] = a.HasClaude;
                    o["has_argon"] = a.HasArgon;
                    o["g_5h"] = a.GFiveH;
                    o["g_5h_reset_at"] = a.GFiveHResetAt ?? "";
                    o["g_wk"] = a.GWeekly;
                    o["g_wk_reset_at"] = a.GWeeklyResetAt ?? "";
                    o["c_5h"] = a.CFiveH;
                    o["c_5h_reset_at"] = a.CFiveHResetAt ?? "";
                    o["c_wk"] = a.CWeekly;
                    o["c_wk_reset_at"] = a.CWeeklyResetAt ?? "";
                    o["a_wk"] = a.AWeekly;
                    o["a_wk_reset_at"] = a.AWeeklyResetAt ?? "";
                    items.Add(o);
                }
            }

            Dictionary<string, object> root = new Dictionary<string, object>();
            root["schema_version"] = 1;
            root["generated_at"] = DateTime.UtcNow.ToString("o");
            root["source"] = "rainmeter_bridge";
            root["accounts"] = items;

            string snapshotPath = Path.Combine(VaultAndAuth.VaultDir, "snapshot.json");
            VaultAndAuth.WriteTextAtomic(snapshotPath, VaultAndAuth.Json.Serialize(root), new UTF8Encoding(false));
        }
        catch { }
    }

    public static void NotifySyncTimestampOnly()
    {
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        SendVar("LastSyncEpoch", now.ToString());
        SendBang("!CommandMeasure MeasureScript \"OnBridgeSync()\" \"" + SkinConfig + "\"");
    }

    private static string SanitizeAuthErrorCode(string err)
    {
        if (string.IsNullOrEmpty(err)) return "TOKEN_EXPIRED";
        StringBuilder sb = new StringBuilder();
        foreach (char c in err)
        {
            if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_')
                sb.Append(c);
        }
        string clean = sb.ToString();
        return string.IsNullOrEmpty(clean) ? "TOKEN_EXPIRED" : clean;
    }

    private static string SanitizeRainmeterValue(string v)
    {
        if (string.IsNullOrEmpty(v)) return "";
        StringBuilder sb = new StringBuilder(v.Length);
        foreach (char c in v)
        {
            if (c == '\0' || c == '\r' || c == '"') continue;
            if (c == '\n' || c == '\t') { sb.Append(' '); continue; }
            if (c < 0x20) continue;
            if (c == '#') continue;
            if (c == '[') { sb.Append('('); continue; }
            if (c == ']') { sb.Append(')'); continue; }
            sb.Append(c);
        }
        return sb.ToString();
    }

    private static void WritePair(StringBuilder sb, string k, string v)
    {
        string clean = SanitizeRainmeterValue(v);
        sb.AppendLine(k + "=" + clean);
        SendVar(k, clean);
    }

    private static void SendVar(string k, string v) { SendBang("!SetVariable " + k + " \"" + SanitizeRainmeterValue(v) + "\" \"" + SkinConfig + "\""); }

    private static void SendBang(string bang)
    {
        IntPtr hwnd = FindWindow("DummyRainWClass", null);
        if (hwnd == IntPtr.Zero) return;
        IntPtr ptr = Marshal.StringToHGlobalUni(bang);
        try
        {
            COPYDATASTRUCT cds = new COPYDATASTRUCT { dwData = (IntPtr)1, cbData = (bang.Length + 1) * 2, lpData = ptr };
            SendMessage(hwnd, 0x004A, IntPtr.Zero, ref cds);
        }
        finally { Marshal.FreeHGlobal(ptr); }
    }
}
