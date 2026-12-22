// Program.cs - Main Entry Point Routing Rainmeter Actions (add, rename, remove, activate, sync)
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

public static class Program
{
    [DllImport("user32.dll")]
    static extern bool SetProcessDPIAware();

    [STAThread]
    public static void Main(string[] args)
    {
        try
        {
            ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | (SecurityProtocolType)12288; // TLS 1.2 & 1.3
        }
        catch
        {
            try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; } catch { }
        }

        try { SetProcessDPIAware(); } catch { }
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        string cmd = args.Length > 0 ? args[0].ToLowerInvariant() : "sync";
        string targetArg = args.Length > 1 ? args[1] : "";
        string theme = ((cmd == "add" || cmd == "manage") && args.Length > 1) ? args[1] : ((args.Length > 2) ? args[2] : "obsidian");
        string incPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "LiveQuota.inc");

        List<AccountRecord> accounts = VaultAndAuth.LoadVault();
        int targetIdx = VaultAndAuth.FindAccountIndex(accounts, null, targetArg);

        if (cmd == "manage")
        {
            bool isNew = false;
            Mutex m = null;
            try { m = new Mutex(true, "AntigravityRainmeterManagerMutex", out isNew); }
            catch (AbandonedMutexException) { isNew = true; }
            if (!isNew) return;
            try
            {
                using (AccountManagerForm mgr = new AccountManagerForm(theme, incPath))
                {
                    Application.Run(mgr);
                }
            }
            finally
            {
                if (m != null) { try { m.ReleaseMutex(); } catch { } m.Close(); }
            }
        }
        else if (cmd == "add")
        {
            bool isNew = false;
            Mutex m = null;
            try
            {
                m = new Mutex(true, "AntigravityRainmeterAuthMutex", out isNew);
            }
            catch (AbandonedMutexException)
            {
                isNew = true;
            }

            if (!isNew)
            {
                MessageBox.Show("An account addition process is already running.", "Antigravity Quota", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            try
            {
                string label = "";
                using (AccountDialog dlg = new AccountDialog("add", "", theme))
                {
                    if (dlg.ShowDialog() != DialogResult.OK) return;
                    label = dlg.InputValue;
                }

                AccountRecord created = VaultAndAuth.LoginInBrowser(label);
                if (created == null) return;

                AccountRecord toActivate = null;
                List<AccountRecord> snap;
                bool saved = VaultAndAuth.UpdateVault(delegate(List<AccountRecord> latest)
                {
                    int existing = latest.FindIndex(delegate(AccountRecord a) { return string.Equals(a.Email, created.Email, StringComparison.OrdinalIgnoreCase); });
                    if (existing >= 0)
                    {
                        AccountRecord target = latest[existing];
                        target.AccessToken = created.AccessToken;
                        if (!string.IsNullOrEmpty(created.RefreshToken)) target.RefreshToken = created.RefreshToken;
                        if (!string.IsNullOrEmpty(created.IdToken)) target.IdToken = created.IdToken;
                        target.ExpiresAt = created.ExpiresAt;
                        target.RawBlob = created.RawBlob;
                        target.ProjectId = created.ProjectId;
                        target.AuthFailed = false;
                        target.AuthError = "";
                        target.AuthErrorUrl = "";
                        if (!string.IsNullOrEmpty(label)) target.Label = label;
                        VaultAndAuth.ApplySyncTokenMetadata(target, true);
                        if (target.IsActive) toActivate = target.Clone();
                    }
                    else
                    {
                        created.IsActive = (latest.Count == 0);
                        created.IsVisible = true;
                        latest.Add(created);
                        if (created.IsActive) toActivate = created.Clone();
                    }
                    return true;
                }, out snap);

                if (saved)
                {
                    if (toActivate != null) VaultAndAuth.ActivateInIde(toActivate);
                    VaultAndAuth.SyncToMultiGravity(snap);
                }

                List<AccountRecord> beforePoll = VaultAndAuth.CloneList(snap);
                QuotaPoller.PollAll(snap);
                List<AccountRecord> merged;
                VaultAndAuth.ApplyPollResults(snap, beforePoll, out merged);
                QuotaPoller.SyncToRainmeter(merged, incPath);
            }
            finally
            {
                if (m != null)
                {
                    try { m.ReleaseMutex(); } catch { }
                    m.Close();
                }
            }
        }
        else if (cmd == "rename" && targetIdx >= 0 && targetIdx < accounts.Count)
        {
            AccountRecord acc = accounts[targetIdx];
            using (AccountDialog dlg = new AccountDialog("rename", acc.Label, theme))
            {
                if (dlg.ShowDialog() == DialogResult.OK)
                {
                    string newName = dlg.InputValue;
                    if (!string.IsNullOrEmpty(newName))
                    {
                        string accId = acc.Id;
                        string accEmail = acc.Email;
                        List<AccountRecord> snap;
                        if (VaultAndAuth.UpdateVault(delegate(List<AccountRecord> latest)
                        {
                            int i = VaultAndAuth.FindAccountIndex(latest, accId, null);
                            if (i < 0) i = VaultAndAuth.FindAccountIndex(latest, accEmail, null);
                            if (i < 0) return false;
                            latest[i].Label = newName;
                            if (string.Equals(latest[i].SyncMode, "full_sync", StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(latest[i].SyncMode, "quota_only", StringComparison.OrdinalIgnoreCase))
                            {
                                latest[i].UpdatedAt = DateTime.UtcNow.ToString("o");
                                string st = latest[i].SyncState ?? "";
                                if (!string.Equals(st, "purge_pending", StringComparison.OrdinalIgnoreCase) &&
                                    !string.Equals(st, "detached_remote_deleted", StringComparison.OrdinalIgnoreCase))
                                {
                                    latest[i].SyncState = "dirty_local";
                                }
                            }
                            return true;
                        }, out snap))
                        {
                            VaultAndAuth.SyncToMultiGravity(snap);
                            QuotaPoller.SyncToRainmeter(snap, incPath);
                        }
                    }
                }
            }
        }
        else if (cmd == "remove" && targetIdx >= 0 && targetIdx < accounts.Count)
        {
            AccountRecord acc = accounts[targetIdx];
            using (AccountDialog dlg = new AccountDialog("remove", acc.Label + " (" + acc.Email + ")", theme))
            {
                if (dlg.ShowDialog() == DialogResult.OK)
                {
                    string accId = acc.Id;
                    string accEmail = acc.Email;
                    AccountRecord newActive = null;
                    List<AccountRecord> snap;
                    if (VaultAndAuth.UpdateVault(delegate(List<AccountRecord> latest)
                    {
                        int i = VaultAndAuth.FindAccountIndex(latest, accId, null);
                        if (i < 0) i = VaultAndAuth.FindAccountIndex(latest, accEmail, null);
                        if (i < 0) return false;
                        bool wasActive = latest[i].IsActive;
                        latest.RemoveAt(i);
                        if (wasActive && latest.Count > 0)
                        {
                            latest[0].IsActive = true;
                            newActive = latest[0].Clone();
                        }
                        return true;
                    }, out snap))
                    {
                        if (newActive != null) VaultAndAuth.ActivateInIde(newActive);
                        VaultAndAuth.SyncToMultiGravity(snap);
                        if (snap.Count > 0)
                        {
                            QuotaPoller.SyncToRainmeter(snap, incPath);
                        }
                        else
                        {
                            VaultAndAuth.WriteTextAtomic(incPath, "[Variables]\r\nAccCount=0\r\n", new UnicodeEncoding(false, true));
                            QuotaPoller.WriteSnapshotJson(snap);
                            QuotaPoller.NotifySyncTimestampOnly();
                        }
                    }
                }
            }
        }
        else if (cmd == "activate" && targetIdx >= 0 && targetIdx < accounts.Count)
        {
            string accId = accounts[targetIdx].Id;
            string accEmail = accounts[targetIdx].Email;
            AccountRecord toActivate = null;
            List<AccountRecord> snap;
            if (VaultAndAuth.UpdateVault(delegate(List<AccountRecord> latest)
            {
                int i = VaultAndAuth.FindAccountIndex(latest, accId, null);
                if (i < 0) i = VaultAndAuth.FindAccountIndex(latest, accEmail, null);
                if (i < 0) return false;
                for (int k = 0; k < latest.Count; k++) latest[k].IsActive = (k == i);
                toActivate = latest[i].Clone();
                return true;
            }, out snap))
            {
                if (toActivate != null) VaultAndAuth.ActivateInIde(toActivate);
                VaultAndAuth.SyncToMultiGravity(snap);
                List<AccountRecord> beforePoll = VaultAndAuth.CloneList(snap);
                QuotaPoller.PollAll(snap);
                List<AccountRecord> merged;
                VaultAndAuth.ApplyPollResults(snap, beforePoll, out merged);
                QuotaPoller.SyncToRainmeter(merged, incPath);
            }
        }
        else
        {
            if (accounts.Count > 0)
            {
                List<AccountRecord> beforePoll = VaultAndAuth.CloneList(accounts);
                QuotaPoller.PollAll(accounts);
                List<AccountRecord> merged;
                VaultAndAuth.ApplyPollResults(accounts, beforePoll, out merged);
                QuotaPoller.SyncToRainmeter(merged, incPath);
            }
            else
            {
                QuotaPoller.WriteSnapshotJson(accounts);
                QuotaPoller.NotifySyncTimestampOnly();
            }
        }
    }
}
