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
    private ContextMenuStrip rowMenu;
    private ToolStripMenuItem menuSetActive, menuModeRoot, menuModeLocal, menuModeQuota, menuModeQuotaHidden, menuModeFullServer, menuModeFullLocal, menuAlias, menuForcePush, menuKeepServer, menuDetach;
    private Label statusLabel;
    private Button btnCloudSync, btnAdd, btnActivate, btnRefreshToken, btnRename, btnRemove, btnUp, btnDown, btnRefresh;
    private bool isBusy = false;
    private bool isUpdatingList = false;

    private readonly Color bgColor, panelBg, fgColor, subColor, btnBg, accentGreen, accentBlue, accentWarn, accentRed;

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
        accentWarn  = isFrost ? Color.FromArgb(180, 83, 9)    : Color.FromArgb(250, 204, 21);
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
        ClientSize = new Size(880, 440);
        MinimumSize = new Size(820, 360);

        Label title = new Label();
        title.Text = "LINKED ACCOUNTS (Check = HUD · Right-click = sync mode)";
        title.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
        title.ForeColor = subColor;
        title.Location = new Point(16, 15);
        title.Size = new Size(ClientSize.Width - 16 - 130 - 8 - 114 - 12 - 16, 22);
        title.AutoSize = false;
        title.AutoEllipsis = true;
        title.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        Controls.Add(title);

        btnAdd = MakeBtn("+ Add Account", new Point(ClientSize.Width - 16 - 130, 10), new Size(130, 30), accentGreen, Color.White, true);
        btnAdd.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        btnAdd.Click += delegate { DoAdd(); };
        Controls.Add(btnAdd);

        btnCloudSync = MakeBtn("Cloud Sync…", new Point(ClientSize.Width - 16 - 130 - 8 - 114, 10), new Size(114, 30), btnBg, fgColor, false);
        btnCloudSync.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        btnCloudSync.Click += delegate { DoOpenCloudSync(); };
        Controls.Add(btnCloudSync);

        listView = new ListView();
        listView.Location = new Point(16, 48);
        listView.Size = new Size(848, 300);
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
        listView.Columns.Add("Show on HUD", 136);
        listView.Columns.Add("Email", 230);
        listView.Columns.Add("Sync", 122);
        listView.Columns.Add("IDE Active", 76);
        listView.Columns.Add("Status / Quota", 150);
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
                    // IsVisible is strictly local (F-46) — do NOT bump UpdatedAt or mark dirty_local
                    UpdateAccountAndSync(wantVisible, false, idx, delegate(AccountRecord target)
                    {
                        target.IsVisible = wantVisible;
                    }, accId, accEmail);
                }
            }
        };
        BuildRowContextMenu();
        listView.ContextMenuStrip = rowMenu;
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
        statusLabel.Size = new Size(848, 24);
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

    private void BuildRowContextMenu()
    {
        rowMenu = new ContextMenuStrip();
        menuSetActive = new ToolStripMenuItem("Set IDE Active", null, delegate { DoActivate(); });
        menuModeRoot = new ToolStripMenuItem("Sync Mode");
        menuModeLocal = new ToolStripMenuItem("Local Only", null, delegate { SetAccountSyncMode("local_only", "local_poll", false); });
        menuModeQuota = new ToolStripMenuItem("Quota Only", null, delegate { SetAccountSyncMode("quota_only", "local_poll", false); });
        menuModeQuotaHidden = new ToolStripMenuItem("Quota Only (hide email)", null, delegate { SetAccountSyncMode("quota_only", "local_poll", true); });
        menuModeFullServer = new ToolStripMenuItem("Full Sync — Server 24/7 Poll", null, delegate { SetAccountSyncMode("full_sync", "server_poll", false); });
        menuModeFullLocal = new ToolStripMenuItem("Full Sync — Local Poll", null, delegate { SetAccountSyncMode("full_sync", "local_poll", false); });
        menuModeRoot.DropDownItems.Add(menuModeLocal);
        menuModeRoot.DropDownItems.Add(menuModeQuota);
        menuModeRoot.DropDownItems.Add(menuModeQuotaHidden);
        menuModeRoot.DropDownItems.Add(new ToolStripSeparator());
        menuModeRoot.DropDownItems.Add(menuModeFullServer);
        menuModeRoot.DropDownItems.Add(menuModeFullLocal);

        menuAlias = new ToolStripMenuItem("Set Alias…", null, delegate { DoSetAlias(); });
        menuForcePush = new ToolStripMenuItem("Force Push to Hub", null, delegate { DoForcePush(); });
        menuKeepServer = new ToolStripMenuItem("Keep Server Version", null, delegate { DoKeepServerVersion(); });
        menuDetach = new ToolStripMenuItem("Detach to Local Only (keep on Hub)", null, delegate { DoDetachLocalOnly(); });

        rowMenu.Items.Add(menuSetActive);
        rowMenu.Items.Add(menuModeRoot);
        rowMenu.Items.Add(menuAlias);
        rowMenu.Items.Add(new ToolStripSeparator());
        rowMenu.Items.Add(menuForcePush);
        rowMenu.Items.Add(menuKeepServer);
        rowMenu.Items.Add(menuDetach);

        rowMenu.Opening += delegate(object sender, System.ComponentModel.CancelEventArgs e)
        {
            int idx = SelectedIdx;
            if (isBusy || idx < 0 || accounts == null || idx >= accounts.Count) { e.Cancel = true; return; }
            AccountRecord a = accounts[idx];
            string mode = (a.SyncMode ?? "local_only").ToLowerInvariant();
            string poll = (a.PollSource ?? "local_poll").ToLowerInvariant();
            string st = (a.SyncState ?? "").ToLowerInvariant();
            bool hideEmail = VaultAndAuth.GetExtraBool(a, "HideEmail", false);
            bool hubActive = CloudConfig.Load().IsActive();

            menuModeLocal.Checked = (mode == "local_only");
            menuModeLocal.Text = (mode == "full_sync") ? "Local Only (purge from Hub)" : "Local Only";
            menuModeQuota.Checked = (mode == "quota_only" && !hideEmail);
            menuModeQuotaHidden.Checked = (mode == "quota_only" && hideEmail);
            menuModeFullServer.Checked = (mode == "full_sync" && poll == "server_poll");
            menuModeFullLocal.Checked = (mode == "full_sync" && poll != "server_poll");

            menuForcePush.Enabled = hubActive && (mode != "local_only");
            menuKeepServer.Enabled = hubActive && (mode != "local_only") && (st == "conflict" || st == "detached_remote_deleted" || st == "dirty_local");
            menuDetach.Enabled = (mode != "local_only");
        };
    }

    private void AutoSizeEmailColumn()
    {
        if (listView == null || listView.Columns.Count < 5) return;
        int avail = listView.ClientSize.Width - listView.Columns[0].Width - listView.Columns[2].Width - listView.Columns[3].Width - listView.Columns[4].Width - 4;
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
        btnCloudSync.Enabled = !busy;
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

    private string FormatSyncCell(AccountRecord a, out Color col, out bool bold)
    {
        bold = false;
        string mode = (a.SyncMode ?? "local_only").ToLowerInvariant();
        string poll = (a.PollSource ?? "local_poll").ToLowerInvariant();
        string st = (a.SyncState ?? "").ToLowerInvariant();
        bool hideEmail = VaultAndAuth.GetExtraBool(a, "HideEmail", false);

        if (st == "conflict") { col = accentRed; bold = true; return "CONFLICT"; }
        if (st == "detached_remote_deleted") { col = accentRed; bold = true; return "DELETED"; }
        if (st == "purge_pending") { col = accentWarn; return "purge…"; }

        string label;
        if (mode == "full_sync")
        {
            if (poll == "server_poll") { label = "full · server"; col = accentGreen; }
            else { label = "full · local"; col = accentBlue; }
        }
        else if (mode == "quota_only")
        {
            label = hideEmail ? "quota (hidden)" : "quota_only";
            col = accentBlue;
        }
        else
        {
            label = "local_only";
            col = subColor;
        }
        if (st == "dirty_local" && mode != "local_only")
        {
            label += " · dirty";
            col = accentWarn;
        }
        return label;
    }

    private void ReloadList(int selectIdx)
    {
        List<AccountRecord> loaded;
        if (!VaultAndAuth.TryLoadVault(out loaded))
        {
            statusLabel.Text = "Error: could not read vault.dat (locked or corrupt). No changes written.";
            statusLabel.ForeColor = accentRed;
            UpdateButtons();
            return;
        }
        accounts = loaded;
        isUpdatingList = true;
        listView.BeginUpdate();
        listView.Items.Clear();
        int failedCount = 0;
        int visibleCount = 0;
        int conflictCount = 0;
        for (int i = 0; i < accounts.Count; i++)
        {
            AccountRecord a = accounts[i];
            if (a.AuthFailed) failedCount++;
            if (a.IsVisible) visibleCount++;
            string st = (a.SyncState ?? "").ToLowerInvariant();
            if (st == "conflict" || st == "detached_remote_deleted") conflictCount++;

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

            Color syncCol;
            bool syncBold;
            string syncTxt = FormatSyncCell(a, out syncCol, out syncBold);

            ListViewItem item = new ListViewItem(a.Label ?? "");
            item.Checked = a.IsVisible;
            item.UseItemStyleForSubItems = false;
            item.SubItems.Add(a.Email ?? "");
            ListViewItem.ListViewSubItem subSync = item.SubItems.Add(syncTxt);
            subSync.ForeColor = syncCol;
            if (syncBold) subSync.Font = new Font(listView.Font, FontStyle.Bold);
            item.SubItems.Add(a.IsActive ? "Active" : "");
            ListViewItem.ListViewSubItem subStatus = item.SubItems.Add(statusTxt);
            if (a.AuthFailed)
            {
                subStatus.ForeColor = accentRed;
                subStatus.Font = new Font(listView.Font, FontStyle.Bold);
            }
            else if (!a.IsVisible)
            {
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

        CloudConfig cfg = CloudConfig.Load();
        if (failedCount > 0)
        {
            statusLabel.Text = "Warning: " + failedCount + " account(s) need attention. Select an account to verify or refresh.";
            statusLabel.ForeColor = accentRed;
        }
        else if (conflictCount > 0)
        {
            statusLabel.Text = "Sync attention: " + conflictCount + " account(s) in conflict or deleted on Hub. Right-click to resolve.";
            statusLabel.ForeColor = accentWarn;
        }
        else
        {
            string hubSuffix = cfg.Enabled
                ? (cfg.Paused ? " · Hub: paused" : (" · Hub: " + (string.IsNullOrEmpty(cfg.LastHubStatus) ? "ready" : cfg.LastHubStatus)))
                : " · Hub: off";
            statusLabel.Text = accounts.Count + " account(s) linked (" + visibleCount + " shown on HUD)" + hubSuffix;
            statusLabel.ForeColor = (cfg.Enabled && cfg.LastHubStatus == "err") ? accentRed : subColor;
        }
        UpdateButtons();
    }

    private void DoOpenCloudSync()
    {
        if (isBusy) return;
        bool prevSort = CloudConfig.Load().SortByGemini;
        using (CloudSyncDialog dlg = new CloudSyncDialog(theme))
        {
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            if (dlg.SyncNowRequested)
            {
                RunHubSyncOnly(SelectedIdx, false);
                return;
            }
        }
        CloudConfig after = CloudConfig.Load();
        List<AccountRecord> latest;
        if (VaultAndAuth.TryLoadVault(out latest) && (after.SortByGemini != prevSort || !after.Enabled || after.Paused))
        {
            QuotaPoller.SyncToRainmeter(latest, incPath);
        }
        ReloadList(SelectedIdx);
    }

    private void RunHubSyncOnly(int selectIdx, bool forcePullAll)
    {
        SetBusy(true, forcePullAll ? "Pulling server version from Hub..." : "Syncing with Antigravity Hub...");
        ThreadPool.QueueUserWorkItem(delegate {
            SyncCycleResult res = null;
            try
            {
                res = HubSyncClient.SyncCycle(incPath, forcePullAll);
            }
            catch (Exception ex)
            {
                res = new SyncCycleResult { Ok = false, Status = "err", Message = ex.Message };
            }
            try
            {
                BeginInvoke((MethodInvoker)delegate {
                    ReloadList(selectIdx);
                    if (res != null && !string.IsNullOrEmpty(res.Message))
                    {
                        statusLabel.Text = "Hub: " + res.Message;
                        statusLabel.ForeColor = (res.Status == "err") ? accentRed : ((res.Status == "warn") ? accentWarn : subColor);
                    }
                    SetBusy(false, null);
                });
            }
            catch { }
        });
    }

    private void SetAccountSyncMode(string newMode, string newPollSource, bool hideEmail)
    {
        int idx = SelectedIdx;
        if (isBusy || idx < 0 || accounts == null || idx >= accounts.Count) return;
        AccountRecord acc = accounts[idx];
        string accId = acc.Id;
        string accEmail = acc.Email;
        string prevMode = (acc.SyncMode ?? "local_only").ToLowerInvariant();
        if (prevMode == "full_sync" && newMode == "local_only")
        {
            DialogResult dr = MessageBox.Show(this,
                "Switch '" + acc.Label + "' to Local Only and PURGE its stored OAuth credentials from Antigravity Hub?",
                "Downgrade Sync Mode",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);
            if (dr != DialogResult.Yes) return;
        }
        else if (prevMode == "full_sync" && newMode == "quota_only")
        {
            DialogResult dr = MessageBox.Show(this,
                "Switch '" + acc.Label + "' to Quota Only and purge its stored OAuth tokens from Antigravity Hub?",
                "Downgrade to Quota Only",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);
            if (dr != DialogResult.Yes) return;
        }

        UpdateAccountAndSync(false, true, idx, delegate(AccountRecord target)
        {
            string oldMode = (target.SyncMode ?? "local_only").ToLowerInvariant();
            target.SyncMode = newMode;
            target.PollSource = (newMode == "full_sync") ? newPollSource : "local_poll";
            VaultAndAuth.SetExtraBool(target, "HideEmail", newMode == "quota_only" && hideEmail);
            target.UpdatedAt = DateTime.UtcNow.ToString("o");
            if (oldMode == "full_sync" && (newMode == "quota_only" || newMode == "local_only"))
            {
                target.SyncState = "purge_pending";
                VaultAndAuth.SetExtraStr(target, "ConflictReason", "");
            }
            else if (newMode == "local_only")
            {
                target.SyncState = "local_only";
                VaultAndAuth.SetExtraStr(target, "ConflictReason", "");
            }
            else
            {
                string st = (target.SyncState ?? "").ToLowerInvariant();
                if (st != "conflict" && st != "purge_pending")
                    target.SyncState = "dirty_local";
            }
        }, accId, accEmail);
    }

    private void DoSetAlias()
    {
        int idx = SelectedIdx;
        if (isBusy || idx < 0 || accounts == null || idx >= accounts.Count) return;
        AccountRecord acc = accounts[idx];
        string curAlias = VaultAndAuth.GetExtraStr(acc, "Alias", "");
        using (AccountDialog dlg = new AccountDialog("alias", curAlias, theme))
        {
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            string newAlias = dlg.InputValue;
            UpdateAccountAndSync(false, true, idx, delegate(AccountRecord target)
            {
                VaultAndAuth.SetExtraStr(target, "Alias", newAlias);
                if (string.Equals(target.SyncMode, "full_sync", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(target.SyncMode, "quota_only", StringComparison.OrdinalIgnoreCase))
                {
                    target.UpdatedAt = DateTime.UtcNow.ToString("o");
                    string st = (target.SyncState ?? "").ToLowerInvariant();
                    if (st != "purge_pending" && st != "detached_remote_deleted" && st != "conflict")
                        target.SyncState = "dirty_local";
                }
            }, acc.Id, acc.Email);
        }
    }

    private void DoForcePush()
    {
        int idx = SelectedIdx;
        if (isBusy || idx < 0 || accounts == null || idx >= accounts.Count) return;
        AccountRecord acc = accounts[idx];
        UpdateAccountAndSync(false, true, idx, delegate(AccountRecord target)
        {
            if (string.Equals(target.SyncMode, "local_only", StringComparison.OrdinalIgnoreCase)) return;
            VaultAndAuth.SetExtraBool(target, "ForceRestore", true);
            VaultAndAuth.SetExtraStr(target, "ConflictReason", "");
            target.UpdatedAt = DateTime.UtcNow.ToString("o");
            if (string.Equals(target.SyncMode, "full_sync", StringComparison.OrdinalIgnoreCase))
            {
                target.AuthGen = (target.AuthGen.HasValue ? target.AuthGen.Value : 0L) + 1L;
                target.TokenUpdatedAt = target.UpdatedAt;
                target.RefreshOrigin = "manual_reauth";
            }
            target.SyncState = "dirty_local";
        }, acc.Id, acc.Email);
    }

    private void DoKeepServerVersion()
    {
        int idx = SelectedIdx;
        if (isBusy || idx < 0 || accounts == null || idx >= accounts.Count) return;
        AccountRecord acc = accounts[idx];
        string accId = acc.Id;
        string accEmail = acc.Email;
        List<AccountRecord> snap;
        bool saved = VaultAndAuth.UpdateVault(delegate(List<AccountRecord> latest)
        {
            int i = VaultAndAuth.FindAccountIndex(latest, accId, null);
            if (i < 0) i = VaultAndAuth.FindAccountIndex(latest, accEmail, null);
            if (i < 0) return false;
            latest[i].SyncState = "synced";
            VaultAndAuth.SetExtraStr(latest[i], "ConflictReason", "");
            VaultAndAuth.SetExtraBool(latest[i], "ForceRestore", false);
            return true;
        }, out snap);
        if (!saved)
        {
            statusLabel.Text = "Error: could not update vault.dat.";
            statusLabel.ForeColor = accentRed;
            return;
        }
        RunHubSyncOnly(idx, true);
    }

    private void DoDetachLocalOnly()
    {
        int idx = SelectedIdx;
        if (isBusy || idx < 0 || accounts == null || idx >= accounts.Count) return;
        AccountRecord acc = accounts[idx];
        string accId = acc.Id;
        string accEmail = acc.Email;
        CloudConfig.RecordLocalRemoval(accId);
        UpdateAccountAndSync(false, false, idx, delegate(AccountRecord target)
        {
            target.SyncMode = "local_only";
            target.PollSource = "local_poll";
            target.SyncState = "local_only";
            VaultAndAuth.SetExtraStr(target, "ConflictReason", "");
            VaultAndAuth.SetExtraBool(target, "ForceRestore", false);
        }, accId, accEmail);
    }

    private void UpdateAccountAndSync(bool pollNow, bool pushHub, int selectIdx, Action<AccountRecord> edit, string accId, string accEmail)
    {
        SetBusy(true, pollNow ? "Polling quotas and updating HUD..." : (pushHub ? "Saving and syncing with Hub..." : "Updating HUD..."));
        ThreadPool.QueueUserWorkItem(delegate {
            List<AccountRecord> finalList = null;
            string errMsg = null;
            try
            {
                List<AccountRecord> snap;
                if (!VaultAndAuth.UpdateVault(delegate(List<AccountRecord> latest)
                {
                    int i = VaultAndAuth.FindAccountIndex(latest, accId, null);
                    if (i < 0) i = VaultAndAuth.FindAccountIndex(latest, accEmail, null);
                    if (i < 0) return false;
                    edit(latest[i]);
                    return true;
                }, out snap))
                {
                    errMsg = "Could not save vault.dat (locked or corrupt).";
                }
                else
                {
                    if (pollNow && snap.Count > 0)
                    {
                        List<AccountRecord> beforePoll = VaultAndAuth.CloneList(snap);
                        QuotaPoller.PollAll(snap);
                        if (!VaultAndAuth.ApplyPollResults(snap, beforePoll, out finalList))
                            errMsg = "Poll finished, but vault.dat could not be updated.";
                    }
                    else
                    {
                        finalList = snap;
                        VaultAndAuth.SyncToMultiGravity(finalList);
                    }
                    if (errMsg == null)
                    {
                        if (pushHub && CloudConfig.Load().IsActive())
                        {
                            SyncCycleResult sr = HubSyncClient.SyncCycle(incPath, false);
                            if (sr != null && sr.Ran && !sr.Ok) errMsg = "Hub: " + sr.Message;
                        }
                        else
                        {
                            QuotaPoller.SyncToRainmeter(finalList, incPath);
                        }
                    }
                }
            }
            catch (Exception ex) { errMsg = ex.Message; }
            FinishSyncUi(finalList, selectIdx, errMsg);
        });
    }

    private void SyncAndRefreshHud(bool pollNow, int selectIdx)
    {
        SetBusy(true, pollNow ? "Polling quotas and updating HUD..." : "Updating HUD...");
        ThreadPool.QueueUserWorkItem(delegate {
            List<AccountRecord> finalList = null;
            string errMsg = null;
            try
            {
                List<AccountRecord> snap;
                if (!VaultAndAuth.TryLoadVault(out snap))
                {
                    errMsg = "Could not read vault.dat (locked or corrupt).";
                }
                else
                {
                    if (pollNow && snap.Count > 0)
                    {
                        List<AccountRecord> beforePoll = VaultAndAuth.CloneList(snap);
                        QuotaPoller.PollAll(snap);
                        if (!VaultAndAuth.ApplyPollResults(snap, beforePoll, out finalList))
                            errMsg = "Poll finished, but vault.dat could not be updated.";
                    }
                    else
                    {
                        finalList = snap;
                        VaultAndAuth.SyncToMultiGravity(finalList);
                    }
                    if (errMsg == null)
                    {
                        if (pollNow && CloudConfig.Load().IsActive())
                        {
                            SyncCycleResult sr = HubSyncClient.SyncCycle(incPath, false);
                            if (sr != null && sr.Ran && !sr.Ok) errMsg = "Hub: " + sr.Message;
                        }
                        else
                        {
                            QuotaPoller.SyncToRainmeter(finalList, incPath);
                        }
                    }
                }
            }
            catch (Exception ex) { errMsg = ex.Message; }
            FinishSyncUi(finalList, selectIdx, errMsg);
        });
    }

    private void FinishSyncUi(List<AccountRecord> finalList, int selectIdx, string errMsg)
    {
        try
        {
            BeginInvoke((MethodInvoker)delegate {
                ReloadList(selectIdx);
                if (!string.IsNullOrEmpty(errMsg))
                {
                    SetBusy(false, errMsg);
                    statusLabel.ForeColor = accentRed;
                }
                else
                {
                    bool anyFailed = (finalList ?? accounts).Exists(delegate(AccountRecord a) { return a.AuthFailed; });
                    SetBusy(false, anyFailed ? null : ("Synced " + accounts.Count + " account(s) to Rainmeter HUD."));
                }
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
            bool quotaOk = false;
            try
            {
                tokenOk = VaultAndAuth.RefreshIfNeeded(acc, force: true);
                if (tokenOk)
                {
                    quotaOk = QuotaPoller.PollCloudCode(acc);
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
                            UpdateAccountAndSync(false, false, idx, delegate(AccountRecord target)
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
                        if (!string.IsNullOrEmpty(verifyUrl) && VaultAndAuth.IsValidHttpsUrl(verifyUrl))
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
                    else if (!quotaOk)
                    {
                        SyncAndRefreshHud(false, idx);
                        MessageBox.Show(this,
                            "OAuth token refreshed for " + acc.Email + ", but fetching live quota failed (transient network/server error). Existing quota was kept.",
                            "Quota Fetch Failed",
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

    private Mutex TryAcquireAuthMutex()
    {
        Mutex m = new Mutex(false, "AntigravityRainmeterAuthMutex");
        bool acquired = false;
        try { acquired = m.WaitOne(0); }
        catch (AbandonedMutexException) { acquired = true; }
        if (!acquired) { m.Close(); return null; }
        return m;
    }

    private void DoReauth(AccountRecord acc, int idx)
    {
        Mutex authMutex = TryAcquireAuthMutex();
        if (authMutex == null)
        {
            MessageBox.Show(this, "Another Google sign-in is already in progress.", "Antigravity Quota", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        SetBusy(true, "Waiting for browser sign-in for " + acc.Email + "...");
        ThreadPool.QueueUserWorkItem(delegate {
            AccountRecord renewed = null;
            try { renewed = VaultAndAuth.LoginInBrowser(acc.Label); }
            catch { }
            finally { try { authMutex.ReleaseMutex(); } catch { } authMutex.Close(); }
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
                        target.ProjectId = renewed.ProjectId;
                        target.RawBlob = VaultAndAuth.BuildBlob(target);
                        target.AuthFailed = false;
                        target.AuthError = "";
                        target.AuthErrorUrl = "";
                        VaultAndAuth.ApplySyncTokenMetadata(target, true);
                        if (target.IsActive) toActivate = target.Clone();
                        return true;
                    }, out snap);
                    if (!saved)
                    {
                        SetBusy(false, "Failed to save updated credentials to vault.dat.");
                        MessageBox.Show(this, "Could not save re-authenticated credentials for " + acc.Email + " (account removed or vault locked).", "Save Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return;
                    }
                    if (toActivate != null) VaultAndAuth.ActivateInIde(toActivate);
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
        Mutex authMutex = TryAcquireAuthMutex();
        if (authMutex == null)
        {
            MessageBox.Show(this, "Another Google sign-in is already in progress.", "Antigravity Quota", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        SetBusy(true, "Waiting for Google Sign-In in browser...");
        ThreadPool.QueueUserWorkItem(delegate {
            AccountRecord created = null;
            try { created = VaultAndAuth.LoginInBrowser(label); }
            catch { }
            finally { try { authMutex.ReleaseMutex(); } catch { } authMutex.Close(); }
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
                            target.ProjectId = created.ProjectId;
                            target.RawBlob = VaultAndAuth.BuildBlob(target);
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
                    if (!saved)
                    {
                        SetBusy(false, "Failed to save account to vault.dat.");
                        MessageBox.Show(this, "Could not save account " + created.Email + " (vault locked or corrupt).", "Save Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return;
                    }
                    if (toActivate != null) VaultAndAuth.ActivateInIde(toActivate);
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
                UpdateAccountAndSync(false, true, idx, delegate(AccountRecord target)
                {
                    target.Label = newName;
                    if (string.Equals(target.SyncMode, "full_sync", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(target.SyncMode, "quota_only", StringComparison.OrdinalIgnoreCase))
                    {
                        target.UpdatedAt = DateTime.UtcNow.ToString("o");
                        string st = target.SyncState ?? "";
                        if (!string.Equals(st, "purge_pending", StringComparison.OrdinalIgnoreCase) &&
                            !string.Equals(st, "detached_remote_deleted", StringComparison.OrdinalIgnoreCase) &&
                            !string.Equals(st, "conflict", StringComparison.OrdinalIgnoreCase))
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
                CloudConfig.RecordLocalRemoval(accId);
                if (newActive != null) VaultAndAuth.ActivateInIde(newActive);
                if (remainingCount == 0)
                {
                    QuotaPoller.SyncToRainmeter(snap, incPath);
                    ReloadList(-1);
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
