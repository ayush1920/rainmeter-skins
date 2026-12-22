// AccountManagerForm.cs - Dedicated Account Manager UI (Unlimited Accounts, Obsidian & Frost Themes)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

public class AccountManagerForm : Form
{
    private readonly string theme;
    private readonly string incPath;
    private List<AccountRecord> accounts;
    private ListView listView;
    private Label statusLabel;
    private Button btnAdd, btnActivate, btnRefreshToken, btnRename, btnRemove, btnUp, btnDown, btnRefresh;
    private bool isBusy = false;
    private bool isUpdatingList = false;

    private readonly Color bgColor, panelBg, fgColor, subColor, btnBg, accentGreen, accentBlue, accentRed;

    public AccountManagerForm(string theme, string incPath)
    {
        this.theme = theme ?? "obsidian";
        this.incPath = incPath;
        bool isFrost = this.theme.ToLowerInvariant() == "frost";

        bgColor     = isFrost ? Color.FromArgb(246, 248, 251) : Color.FromArgb(10, 13, 22);
        panelBg     = isFrost ? Color.FromArgb(255, 255, 255) : Color.FromArgb(17, 22, 36);
        fgColor     = isFrost ? Color.FromArgb(30, 41, 59)    : Color.FromArgb(241, 245, 249);
        subColor    = isFrost ? Color.FromArgb(71, 85, 105)   : Color.FromArgb(160, 175, 200);
        btnBg       = isFrost ? Color.FromArgb(226, 232, 240) : Color.FromArgb(28, 36, 56);
        accentGreen = isFrost ? Color.FromArgb(5, 150, 105)   : Color.FromArgb(16, 185, 129);
        accentBlue  = isFrost ? Color.FromArgb(2, 132, 199)   : Color.FromArgb(56, 189, 248);
        accentRed   = isFrost ? Color.FromArgb(220, 38, 38)   : Color.FromArgb(239, 68, 68);

        Text = "Antigravity Quota - Account Manager";
        FormBorderStyle = FormBorderStyle.Sizable;
        StartPosition = FormStartPosition.CenterScreen;
        MaximizeBox = true;
        MinimizeBox = true;
        TopMost = true;
        BackColor = bgColor;
        ForeColor = fgColor;
        Font = new Font("Segoe UI", 9.5f);
        ClientSize = new Size(780, 440);
        MinimumSize = new Size(740, 360);

        Label title = new Label();
        title.Text = "LINKED GOOGLE ACCOUNTS (Check to show on HUD)";
        title.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
        title.ForeColor = subColor;
        title.Location = new Point(16, 14);
        title.AutoSize = true;
        title.Anchor = AnchorStyles.Top | AnchorStyles.Left;
        Controls.Add(title);

        btnAdd = MakeBtn("+ Add Account", new Point(ClientSize.Width - 16 - 130, 10), new Size(130, 30), accentGreen, Color.White, true);
        btnAdd.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        btnAdd.Click += delegate { DoAdd(); };
        Controls.Add(btnAdd);

        listView = new ListView();
        listView.Location = new Point(16, 48);
        listView.Size = new Size(748, 300);
        listView.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        listView.View = View.Details;
        listView.FullRowSelect = true;
        listView.MultiSelect = false;
        listView.HideSelection = false;
        listView.CheckBoxes = true;
        listView.HeaderStyle = ColumnHeaderStyle.Nonclickable;
        listView.BorderStyle = BorderStyle.FixedSingle;
        listView.BackColor = panelBg;
        listView.ForeColor = fgColor;
        listView.Columns.Add("Show on HUD", 145);
        listView.Columns.Add("Email", 240);
        listView.Columns.Add("IDE Active", 85);
        listView.Columns.Add("Status / Quota", 155);
        listView.SelectedIndexChanged += delegate { UpdateButtons(); };
        listView.DoubleClick += delegate { DoRename(); };
        listView.ItemChecked += delegate(object sender, ItemCheckedEventArgs e)
        {
            if (isUpdatingList || isBusy) return;
            int idx = e.Item.Index;
            if (idx >= 0 && accounts != null && idx < accounts.Count)
            {
                bool wantVisible = e.Item.Checked;
                if (accounts[idx].IsVisible != wantVisible)
                {
                    accounts[idx].IsVisible = wantVisible;
                    string accId = accounts[idx].Id;
                    string accEmail = accounts[idx].Email;
                    UpdateAccountAndSync(wantVisible, idx, delegate(AccountRecord target)
                    {
                        target.IsVisible = wantVisible;
                        if (string.Equals(target.SyncMode, "full_sync", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(target.SyncMode, "quota_only", StringComparison.OrdinalIgnoreCase))
                        {
                            target.UpdatedAt = DateTime.UtcNow.ToString("o");
                            string st = target.SyncState ?? "";
                            if (!string.Equals(st, "purge_pending", StringComparison.OrdinalIgnoreCase) &&
                                !string.Equals(st, "detached_remote_deleted", StringComparison.OrdinalIgnoreCase))
                            {
                                target.SyncState = "dirty_local";
                            }
                        }
                    }, accId, accEmail);
                }
            }
        };
        Controls.Add(listView);

        int rowY = 360;
        int curX = 16;
        btnActivate = MakeBtn("Set IDE Active", new Point(curX, rowY), new Size(120, 32), accentBlue, Color.White, true);
        btnActivate.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
        btnActivate.Click += delegate { DoActivate(); };
        Controls.Add(btnActivate);
        curX += 126;

        btnRefreshToken = MakeBtn("Refresh Token", new Point(curX, rowY), new Size(126, 32), btnBg, fgColor, false);
        btnRefreshToken.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
        btnRefreshToken.Click += delegate { DoRefreshToken(); };
        Controls.Add(btnRefreshToken);
        curX += 132;

        btnRename = MakeBtn("Rename", new Point(curX, rowY), new Size(80, 32), btnBg, fgColor, false);
        btnRename.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
        btnRename.Click += delegate { DoRename(); };
        Controls.Add(btnRename);
        curX += 86;

        btnUp = MakeBtn("Up", new Point(curX, rowY), new Size(48, 32), btnBg, fgColor, false);
        btnUp.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
        btnUp.Click += delegate { DoMove(-1); };
        Controls.Add(btnUp);
        curX += 54;

        btnDown = MakeBtn("Down", new Point(curX, rowY), new Size(58, 32), btnBg, fgColor, false);
        btnDown.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
        btnDown.Click += delegate { DoMove(1); };
        Controls.Add(btnDown);
        curX += 64;

        btnRemove = MakeBtn("Remove", new Point(curX, rowY), new Size(80, 32), accentRed, Color.White, false);
        btnRemove.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
        btnRemove.Click += delegate { DoRemove(); };
        Controls.Add(btnRemove);

        btnRefresh = MakeBtn("Refresh All", new Point(ClientSize.Width - 16 - 110, rowY), new Size(110, 32), btnBg, fgColor, false);
        btnRefresh.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        btnRefresh.Click += delegate { DoRefreshAll(); };
        Controls.Add(btnRefresh);

        statusLabel = new Label();
        statusLabel.Location = new Point(16, 404);
        statusLabel.Size = new Size(748, 24);
        statusLabel.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        statusLabel.ForeColor = subColor;
        statusLabel.Text = "Ready. Unlimited accounts supported.";
        Controls.Add(statusLabel);

        Resize += delegate { AutoSizeEmailColumn(); };

        Shown += delegate {
            try { BringToFront(); Activate(); } catch { }
            AutoSizeEmailColumn();
            ReloadList(-1);
        };
    }

    private void AutoSizeEmailColumn()
    {
        if (listView == null || listView.Columns.Count < 4) return;
        int avail = listView.ClientSize.Width - listView.Columns[0].Width - listView.Columns[2].Width - listView.Columns[3].Width - 4;
        if (avail > 140) listView.Columns[1].Width = avail;
    }

    private Button MakeBtn(string text, Point loc, Size size, Color bg, Color fg, bool bold)
    {
        Button b = new Button();
        b.Text = text;
        b.Location = loc;
        b.Size = size;
        b.FlatStyle = FlatStyle.Flat;
        b.FlatAppearance.BorderSize = 0;
        b.BackColor = bg;
        b.ForeColor = fg;
        b.Font = new Font("Segoe UI", 9f, bold ? FontStyle.Bold : FontStyle.Regular);
        b.TextAlign = ContentAlignment.MiddleCenter;
        b.Margin = new Padding(0);
        return b;
    }

    private int SelectedIdx
    {
        get { return listView.SelectedIndices.Count > 0 ? listView.SelectedIndices[0] : -1; }
    }

    private void SetBusy(bool busy, string msg)
    {
        isBusy = busy;
        if (msg != null)
        {
            statusLabel.Text = msg;
            statusLabel.ForeColor = subColor;
        }
        btnAdd.Enabled = !busy;
        btnRefresh.Enabled = !busy;
        UpdateButtons();
    }

    private static string FormatAuthError(AccountRecord a)
    {
        string err = (a.AuthError ?? "").ToUpperInvariant();
        if (err == "VALIDATION_REQUIRED") return "[!] VERIFY ACCOUNT";
        if (err == "SUBSCRIPTION_REQUIRED") return "[!] NO LICENSE";
        if (err == "FORBIDDEN") return "[!] ACCESS DENIED";
        return "[!] TOKEN EXPIRED";
    }

    private void UpdateButtons()
    {
        int idx = SelectedIdx;
        bool hasSel = (!isBusy && idx >= 0 && accounts != null && idx < accounts.Count);
        btnActivate.Enabled = hasSel;
        btnRefreshToken.Enabled = hasSel;
        btnRename.Enabled = hasSel;
        btnRemove.Enabled = hasSel;
        btnUp.Enabled = hasSel && idx > 0;
        btnDown.Enabled = hasSel && idx < accounts.Count - 1;

        if (hasSel && accounts[idx].AuthFailed)
        {
            bool needsVerify = string.Equals(accounts[idx].AuthError, "VALIDATION_REQUIRED", StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrEmpty(accounts[idx].AuthErrorUrl);
            btnRefreshToken.Text = needsVerify ? "Verify Account" : "Refresh Token";
            btnRefreshToken.BackColor = accentRed;
            btnRefreshToken.ForeColor = Color.White;
            btnRefreshToken.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
        }
        else
        {
            btnRefreshToken.Text = "Refresh Token";
            btnRefreshToken.BackColor = btnBg;
            btnRefreshToken.ForeColor = fgColor;
            btnRefreshToken.Font = new Font("Segoe UI", 9f, FontStyle.Regular);
        }
    }

    private void ReloadList(int selectIdx)
    {
        accounts = VaultAndAuth.LoadVault();
        isUpdatingList = true;
        listView.BeginUpdate();
        listView.Items.Clear();
        int failedCount = 0;
        int visibleCount = 0;
        for (int i = 0; i < accounts.Count; i++)
        {
            AccountRecord a = accounts[i];
            if (a.AuthFailed) failedCount++;
            if (a.IsVisible) visibleCount++;

            string statusTxt;
            if (a.AuthFailed)
            {
                statusTxt = FormatAuthError(a);
            }
            else if (!a.IsVisible)
            {
                statusTxt = "Hidden (not polled)";
            }
            else
            {
                string gPct = ((int)Math.Round(a.GFiveH * 100.0)) + "%";
                statusTxt = a.HasArgon ? ("G:" + gPct + " A:" + ((int)Math.Round(a.AWeekly * 100.0)) + "%") : ("G:" + gPct + " wk:" + ((int)Math.Round(a.GWeekly * 100.0)) + "%");
            }

            ListViewItem item = new ListViewItem(a.Label ?? "");
            item.Checked = a.IsVisible;
            item.SubItems.Add(a.Email ?? "");
            item.SubItems.Add(a.IsActive ? "Active" : "");
            ListViewItem.ListViewSubItem subStatus = item.SubItems.Add(statusTxt);
            if (a.AuthFailed)
            {
                item.UseItemStyleForSubItems = false;
                subStatus.ForeColor = accentRed;
                subStatus.Font = new Font(listView.Font, FontStyle.Bold);
            }
            else if (!a.IsVisible)
            {
                item.UseItemStyleForSubItems = false;
                subStatus.ForeColor = subColor;
            }
            listView.Items.Add(item);
        }
        listView.EndUpdate();
        isUpdatingList = false;

        if (selectIdx >= 0 && selectIdx < listView.Items.Count)
        {
            listView.Items[selectIdx].Selected = true;
            listView.Items[selectIdx].Focused = true;
        }

        if (failedCount > 0)
        {
            statusLabel.Text = "Warning: " + failedCount + " account(s) need attention. Select an account to verify or refresh.";
            statusLabel.ForeColor = accentRed;
        }
        else
        {
            statusLabel.Text = accounts.Count + " account(s) linked (" + visibleCount + " shown on HUD). Unlimited supported.";
            statusLabel.ForeColor = subColor;
        }
        UpdateButtons();
    }

    private void UpdateAccountAndSync(bool pollNow, int selectIdx, Action<AccountRecord> edit, string accId, string accEmail)
    {
        SetBusy(true, pollNow ? "Polling quotas and updating HUD..." : "Updating HUD...");
        ThreadPool.QueueUserWorkItem(delegate {
            List<AccountRecord> finalList = null;
            try
            {
                List<AccountRecord> snap;
                VaultAndAuth.UpdateVault(delegate(List<AccountRecord> latest)
                {
                    int i = VaultAndAuth.FindAccountIndex(latest, accId, null);
                    if (i < 0) i = VaultAndAuth.FindAccountIndex(latest, accEmail, null);
                    if (i < 0) return false;
                    edit(latest[i]);
                    return true;
                }, out snap);

                if (pollNow && snap.Count > 0)
                {
                    List<AccountRecord> beforePoll = VaultAndAuth.CloneList(snap);
                    QuotaPoller.PollAll(snap);
                    VaultAndAuth.ApplyPollResults(snap, beforePoll, out finalList);
                }
                else
                {
                    finalList = snap;
                    VaultAndAuth.SyncToMultiGravity(finalList);
                }
                QuotaPoller.SyncToRainmeter(finalList, incPath);
            }
            catch { }
            FinishSyncUi(finalList, selectIdx);
        });
    }

    private void SyncAndRefreshHud(bool pollNow, int selectIdx)
    {
        SetBusy(true, pollNow ? "Polling quotas and updating HUD..." : "Updating HUD...");
        ThreadPool.QueueUserWorkItem(delegate {
            List<AccountRecord> finalList = null;
            try
            {
                List<AccountRecord> snap = VaultAndAuth.LoadVault();
                if (pollNow && snap.Count > 0)
                {
                    List<AccountRecord> beforePoll = VaultAndAuth.CloneList(snap);
                    QuotaPoller.PollAll(snap);
                    VaultAndAuth.ApplyPollResults(snap, beforePoll, out finalList);
                }
                else
                {
                    finalList = snap;
                    VaultAndAuth.SyncToMultiGravity(finalList);
                }
                QuotaPoller.SyncToRainmeter(finalList, incPath);
            }
            catch { }
            FinishSyncUi(finalList, selectIdx);
        });
    }

    private void FinishSyncUi(List<AccountRecord> finalList, int selectIdx)
    {
        try
        {
            BeginInvoke((MethodInvoker)delegate {
                ReloadList(selectIdx);
                bool anyFailed = (finalList ?? accounts).Exists(delegate(AccountRecord a) { return a.AuthFailed; });
                SetBusy(false, anyFailed ? null : ("Synced " + accounts.Count + " account(s) to Rainmeter HUD."));
            });
        }
        catch { }
    }

    private void DoRefreshToken()
    {
        int idx = SelectedIdx;
        if (isBusy || idx < 0 || idx >= accounts.Count) return;
        AccountRecord acc = accounts[idx].Clone();
        AccountRecord before = acc.Clone();

        SetBusy(true, "Refreshing token & quota for " + acc.Email + "...");
        ThreadPool.QueueUserWorkItem(delegate {
            bool tokenOk = false;
            try
            {
                tokenOk = VaultAndAuth.RefreshIfNeeded(acc, force: true);
                if (tokenOk)
                {
                    QuotaPoller.PollCloudCode(acc);
                }
                List<AccountRecord> merged;
                VaultAndAuth.ApplyPollResults(new List<AccountRecord> { acc }, new List<AccountRecord> { before }, out merged);
            }
            catch { tokenOk = false; }

            try
            {
                BeginInvoke((MethodInvoker)delegate {
                    if (!tokenOk)
                    {
                        DialogResult dr = MessageBox.Show(this,
                            "Google token refresh failed for " + acc.Email + ".\n(The refresh token may have expired, been revoked, or a network error occurred).\n\nWould you like to re-authenticate this account in your browser now?",
                            "Token Refresh Failed",
                            MessageBoxButtons.YesNo,
                            MessageBoxIcon.Warning);

                        if (dr == DialogResult.Yes)
                        {
                            DoReauth(acc, idx);
                        }
                        else
                        {
                            UpdateAccountAndSync(false, idx, delegate(AccountRecord target)
                            {
                                target.AuthFailed = true;
                                target.AuthError = "TOKEN_EXPIRED";
                                target.AuthErrorUrl = "";
                            }, acc.Id, acc.Email);
                        }
                    }
                    else if (acc.AuthFailed && string.Equals(acc.AuthError, "VALIDATION_REQUIRED", StringComparison.OrdinalIgnoreCase))
                    {
                        string verifyUrl = acc.AuthErrorUrl;
                        SyncAndRefreshHud(false, idx);
                        if (!string.IsNullOrEmpty(verifyUrl))
                        {
                            DialogResult dr = MessageBox.Show(this,
                                "The OAuth token for " + acc.Email + " is valid, but Google requires account verification before returning quota.\n\nOpen the Google verification page in your browser now? After verifying, click 'Verify Account' again.",
                                "Account Verification Required",
                                MessageBoxButtons.YesNo,
                                MessageBoxIcon.Warning);
                            if (dr == DialogResult.Yes)
                            {
                                try { Process.Start(new ProcessStartInfo(verifyUrl) { UseShellExecute = true }); } catch { }
                            }
                        }
                        else
                        {
                            MessageBox.Show(this,
                                "The OAuth token for " + acc.Email + " is valid, but Google requires account verification before returning quota.",
                                "Account Verification Required",
                                MessageBoxButtons.OK,
                                MessageBoxIcon.Warning);
                        }
                    }
                    else if (acc.AuthFailed)
                    {
                        string err = string.IsNullOrEmpty(acc.AuthError) ? "Unknown error" : acc.AuthError;
                        SyncAndRefreshHud(false, idx);
                        MessageBox.Show(this,
                            "OAuth token refreshed for " + acc.Email + ", but Google rejected the quota request (" + err + ").",
                            "Quota Request Failed",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Warning);
                    }
                    else
                    {
                        SyncAndRefreshHud(false, idx);
                        MessageBox.Show(this, "Token and quota refreshed successfully for " + acc.Email + "!", "Refreshed", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                });
            }
            catch { }
        });
    }

    private void DoReauth(AccountRecord acc, int idx)
    {
        SetBusy(true, "Waiting for browser sign-in for " + acc.Email + "...");
        ThreadPool.QueueUserWorkItem(delegate {
            AccountRecord renewed = null;
            try { renewed = VaultAndAuth.LoginInBrowser(acc.Label); } catch { }
            try
            {
                BeginInvoke((MethodInvoker)delegate {
                    if (renewed == null)
                    {
                        SetBusy(false, "Re-authentication cancelled or timed out.");
                        return;
                    }
                    if (!string.IsNullOrEmpty(acc.Email) && !string.Equals(renewed.Email, acc.Email, StringComparison.OrdinalIgnoreCase))
                    {
                        SetBusy(false, "Re-authentication aborted: account mismatch.");
                        MessageBox.Show(this,
                            "Signed in as '" + renewed.Email + "', which does not match '" + acc.Email + "'.\n\nRe-authentication aborted so the existing account was not overwritten.",
                            "Account Mismatch",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Warning);
                        return;
                    }
                    AccountRecord toActivate = null;
                    List<AccountRecord> snap;
                    bool saved = VaultAndAuth.UpdateVault(delegate(List<AccountRecord> latest)
                    {
                        int i = VaultAndAuth.FindAccountIndex(latest, acc.Id, null);
                        if (i < 0) i = VaultAndAuth.FindAccountIndex(latest, acc.Email, null);
                        if (i < 0) return false;
                        AccountRecord target = latest[i];
                        target.AccessToken = renewed.AccessToken;
                        if (!string.IsNullOrEmpty(renewed.RefreshToken)) target.RefreshToken = renewed.RefreshToken;
                        if (!string.IsNullOrEmpty(renewed.IdToken)) target.IdToken = renewed.IdToken;
                        target.ExpiresAt = renewed.ExpiresAt;
                        target.RawBlob = renewed.RawBlob;
                        target.ProjectId = renewed.ProjectId;
                        target.AuthFailed = false;
                        target.AuthError = "";
                        target.AuthErrorUrl = "";
                        VaultAndAuth.ApplySyncTokenMetadata(target, true);
                        if (target.IsActive) toActivate = target.Clone();
                        return true;
                    }, out snap);
                    if (saved && toActivate != null) VaultAndAuth.ActivateInIde(toActivate);
                    SyncAndRefreshHud(true, idx);
                    MessageBox.Show(this, "Account " + acc.Email + " re-authenticated successfully!", "Authentication Successful", MessageBoxButtons.OK, MessageBoxIcon.Information);
                });
            }
            catch { }
        });
    }

    private void DoAdd()
    {
        if (isBusy) return;
        string label = "";
        using (AccountDialog dlg = new AccountDialog("add", "", theme))
        {
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            label = dlg.InputValue;
        }

        SetBusy(true, "Waiting for Google Sign-In in browser...");
        ThreadPool.QueueUserWorkItem(delegate {
            AccountRecord created = null;
            try { created = VaultAndAuth.LoginInBrowser(label); } catch { }
            try
            {
                BeginInvoke((MethodInvoker)delegate {
                    if (created == null)
                    {
                        SetBusy(false, "Sign-in cancelled or timed out.");
                        return;
                    }
                    int targetIdx = 0;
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
                            targetIdx = existing;
                        }
                        else
                        {
                            created.IsActive = (latest.Count == 0);
                            created.IsVisible = true;
                            latest.Add(created);
                            if (created.IsActive) toActivate = created.Clone();
                            targetIdx = latest.Count - 1;
                        }
                        return true;
                    }, out snap);
                    if (saved && toActivate != null) VaultAndAuth.ActivateInIde(toActivate);
                    SyncAndRefreshHud(true, targetIdx);
                });
            }
            catch { }
        });
    }

    private void DoActivate()
    {
        int idx = SelectedIdx;
        if (isBusy || idx < 0 || idx >= accounts.Count) return;
        string accId = accounts[idx].Id;
        string accEmail = accounts[idx].Email;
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
        }
        SyncAndRefreshHud(true, idx);
    }

    private void DoRename()
    {
        int idx = SelectedIdx;
        if (isBusy || idx < 0 || idx >= accounts.Count) return;
        AccountRecord acc = accounts[idx];
        using (AccountDialog dlg = new AccountDialog("rename", acc.Label, theme))
        {
            if (dlg.ShowDialog(this) == DialogResult.OK && !string.IsNullOrEmpty(dlg.InputValue))
            {
                string newName = dlg.InputValue;
                UpdateAccountAndSync(false, idx, delegate(AccountRecord target)
                {
                    target.Label = newName;
                    if (string.Equals(target.SyncMode, "full_sync", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(target.SyncMode, "quota_only", StringComparison.OrdinalIgnoreCase))
                    {
                        target.UpdatedAt = DateTime.UtcNow.ToString("o");
                        string st = target.SyncState ?? "";
                        if (!string.Equals(st, "purge_pending", StringComparison.OrdinalIgnoreCase) &&
                            !string.Equals(st, "detached_remote_deleted", StringComparison.OrdinalIgnoreCase))
                        {
                            target.SyncState = "dirty_local";
                        }
                    }
                }, acc.Id, acc.Email);
            }
        }
    }

    private void DoMove(int delta)
    {
        int idx = SelectedIdx;
        int target = idx + delta;
        if (isBusy || idx < 0 || target < 0 || target >= accounts.Count) return;
        string accId = accounts[idx].Id;
        string accEmail = accounts[idx].Email;
        int newIdx = idx;
        VaultAndAuth.UpdateVault(delegate(List<AccountRecord> latest)
        {
            int cur = VaultAndAuth.FindAccountIndex(latest, accId, null);
            if (cur < 0) cur = VaultAndAuth.FindAccountIndex(latest, accEmail, null);
            int dst = cur + delta;
            if (cur < 0 || dst < 0 || dst >= latest.Count) return false;
            AccountRecord tmp = latest[cur];
            latest[cur] = latest[dst];
            latest[dst] = tmp;
            newIdx = dst;
            return true;
        });
        SyncAndRefreshHud(false, newIdx);
    }

    private void DoRemove()
    {
        int idx = SelectedIdx;
        if (isBusy || idx < 0 || idx >= accounts.Count) return;
        AccountRecord acc = accounts[idx];
        using (AccountDialog dlg = new AccountDialog("remove", acc.Label + " (" + acc.Email + ")", theme))
        {
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            string accId = acc.Id;
            string accEmail = acc.Email;
            AccountRecord newActive = null;
            int remainingCount = 0;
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
                remainingCount = latest.Count;
                return true;
            }, out snap))
            {
                if (newActive != null) VaultAndAuth.ActivateInIde(newActive);
                if (remainingCount == 0)
                {
                    VaultAndAuth.WriteTextAtomic(incPath, "[Variables]\r\nAccCount=0\r\n", new UnicodeEncoding(false, true));
                    QuotaPoller.WriteSnapshotJson(snap);
                    ReloadList(-1);
                    QuotaPoller.NotifySyncTimestampOnly();
                    return;
                }
            }
            SyncAndRefreshHud(false, Math.Min(idx, Math.Max(remainingCount - 1, 0)));
        }
    }

    private void DoRefreshAll()
    {
        if (isBusy) return;
        SyncAndRefreshHud(true, SelectedIdx);
    }
}
