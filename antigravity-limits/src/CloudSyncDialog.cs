// CloudSyncDialog.cs - Pairing & settings dialog for Antigravity Hub (%LOCALAPPDATA%\AntigravityQuota\config.json + sync_secrets.dat)
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

public class CloudSyncDialog : Form
{
    private readonly CloudConfig config;
    private CheckBox chkEnabled, chkPaused, chkAcceptNew, chkAutoRemove, chkSortGemini, chkShowToken;
    private TextBox txtUrl, txtToken, txtLabel;
    private Label lblStatus, lblDevice;
    private Button btnTest, btnSave, btnCancel;
    private bool hadExistingToken = false;
    private string originalUrl = "";
    private readonly Color bgColor, panelBg, fgColor, subColor, btnBg, accentGreen, accentBlue, accentWarn, accentRed;

    public bool SyncNowRequested { get; private set; }

    public CloudSyncDialog(string theme)
    {
        bool isFrost = string.Equals(theme, "frost", StringComparison.OrdinalIgnoreCase);
        bgColor     = isFrost ? Color.FromArgb(246, 248, 251) : Color.FromArgb(11, 12, 15);
        panelBg     = isFrost ? Color.FromArgb(255, 255, 255) : Color.FromArgb(20, 22, 27);
        fgColor     = isFrost ? Color.FromArgb(30, 41, 59)    : Color.FromArgb(230, 228, 236);
        subColor    = isFrost ? Color.FromArgb(71, 85, 105)   : Color.FromArgb(171, 170, 177);
        btnBg       = isFrost ? Color.FromArgb(226, 232, 240) : Color.FromArgb(28, 30, 38);
        accentGreen = isFrost ? Color.FromArgb(5, 150, 105)   : Color.FromArgb(34, 197, 94);
        accentBlue  = isFrost ? Color.FromArgb(2, 132, 199)   : Color.FromArgb(56, 189, 248);
        accentWarn  = isFrost ? Color.FromArgb(180, 83, 9)    : Color.FromArgb(250, 204, 21);
        accentRed   = isFrost ? Color.FromArgb(220, 38, 38)   : Color.FromArgb(248, 113, 113);

        config = CloudConfig.Load();
        originalUrl = config.Url ?? "";
        string existingToken = CloudConfig.LoadTokenForUrl(originalUrl);
        hadExistingToken = !string.IsNullOrEmpty(existingToken);

        Text = "Cloud Sync — Antigravity Hub";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        TopMost = true;
        BackColor = bgColor;
        ForeColor = fgColor;
        Font = new Font("Segoe UI", 9.0f);
        AutoScaleMode = AutoScaleMode.None;
        int pad = 20;
        int innerW = 540;
        int clientW = innerW + pad * 2;
        ClientSize = new Size(clientW, 456);

        int y = 16;
        chkEnabled = new CheckBox { Text = "Enable Cloud Sync (off by default; zero HTTP calls when disabled)", Checked = config.Enabled, Location = new Point(pad, y), Size = new Size(innerW, 24), AutoSize = false, ForeColor = fgColor };
        Controls.Add(chkEnabled);
        y += 26;

        chkPaused = new CheckBox { Text = "Pause background sync", Checked = config.Paused, Location = new Point(pad + 20, y), Size = new Size(innerW - 20, 22), AutoSize = false, ForeColor = subColor };
        Controls.Add(chkPaused);
        y += 30;

        Controls.Add(new Label { Text = "Server URL (e.g. https://ag.example.com)", Location = new Point(pad, y), Size = new Size(innerW, 18), AutoSize = false, ForeColor = subColor });
        y += 22;
        txtUrl = new TextBox { Text = originalUrl, Location = new Point(pad, y), Size = new Size(innerW, 26), BackColor = panelBg, ForeColor = fgColor, BorderStyle = BorderStyle.FixedSingle };
        Controls.Add(txtUrl);
        y += 36;

        Controls.Add(new Label { Text = "Device Sync Token (ag_sync_..., DPAPI encrypted per URL)", Location = new Point(pad, y), Size = new Size(innerW, 18), AutoSize = false, ForeColor = subColor });
        y += 22;
        txtToken = new TextBox { Text = hadExistingToken ? existingToken : "", UseSystemPasswordChar = true, Location = new Point(pad, y), Size = new Size(innerW - 76, 26), BackColor = panelBg, ForeColor = fgColor, BorderStyle = BorderStyle.FixedSingle };
        Controls.Add(txtToken);
        chkShowToken = new CheckBox { Text = "Show", Location = new Point(pad + innerW - 68, y + 1), Size = new Size(68, 22), AutoSize = false, ForeColor = subColor };
        chkShowToken.CheckedChanged += delegate { txtToken.UseSystemPasswordChar = !chkShowToken.Checked; };
        Controls.Add(chkShowToken);
        y += 36;

        Controls.Add(new Label { Text = "Device Label", Location = new Point(pad, y), Size = new Size(innerW, 18), AutoSize = false, ForeColor = subColor });
        y += 22;
        txtLabel = new TextBox { Text = config.DeviceLabel, Location = new Point(pad, y), Size = new Size(250, 26), BackColor = panelBg, ForeColor = fgColor, BorderStyle = BorderStyle.FixedSingle };
        Controls.Add(txtLabel);
        lblDevice = new Label { Text = string.IsNullOrEmpty(config.DeviceId) ? "device_id: (unpaired)" : ("device_id: " + config.DeviceId), Location = new Point(pad + 264, y + 4), Size = new Size(innerW - 264, 20), AutoSize = false, ForeColor = subColor };
        Controls.Add(lblDevice);
        y += 40;

        chkSortGemini = new CheckBox { Text = "Sort HUD by Gemini Weekly -> 5h (bars show 5h -> Weekly)", Checked = config.SortByGemini, Location = new Point(pad, y), Size = new Size(innerW, 24), AutoSize = false, ForeColor = fgColor };
        Controls.Add(chkSortGemini);
        y += 28;

        chkAcceptNew = new CheckBox { Text = "Accept new accounts pulled from Hub (respects unlinked_ids)", Checked = config.AcceptNewRemoteAccounts, Location = new Point(pad, y), Size = new Size(innerW, 24), AutoSize = false, ForeColor = fgColor };
        Controls.Add(chkAcceptNew);
        y += 28;

        chkAutoRemove = new CheckBox { Text = "Auto-remove vault entries deleted on Hub (keeps AgVerse folders)", Checked = config.AutoRemoveRemoteDeleted, Location = new Point(pad, y), Size = new Size(innerW, 24), AutoSize = false, ForeColor = subColor };
        Controls.Add(chkAutoRemove);
        y += 36;

        lblStatus = new Label { Text = FormatInitialStatus(), Location = new Point(pad, y), Size = new Size(innerW, 44), AutoSize = false, ForeColor = subColor };
        Controls.Add(lblStatus);
        y += 52;

        btnTest = MakeBtn("Test Connection", new Point(pad, y), new Size(140, 34), btnBg, fgColor, false);
        btnTest.Click += delegate { DoTest(); };
        Controls.Add(btnTest);

        btnSave = MakeBtn("Save && Sync", new Point(pad + innerW - 206, y), new Size(116, 34), accentGreen, Color.Black, true);
        btnSave.Click += delegate { DoSave(true); };
        Controls.Add(btnSave);

        btnCancel = MakeBtn("Cancel", new Point(pad + innerW - 82, y), new Size(82, 34), btnBg, fgColor, false);
        btnCancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
        Controls.Add(btnCancel);

        ClientSize = new Size(clientW, y + 50);
    }

    private string FormatInitialStatus()
    {
        if (!config.Enabled) return "Disabled. Accounts remain strictly local (config.json has no secrets).";
        string extra = "";
        if (config.TokenExpiringSoon) extra += " [Token expiring soon!]";
        if (Math.Abs(config.LastSkewSec) >= 120) extra += " [Clock skew " + config.LastSkewSec + "s]";
        return (string.IsNullOrEmpty(config.LastHubMessage) ? "Configured." : config.LastHubMessage) + extra;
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
        return b;
    }

    private void DoTest()
    {
        string url = CloudConfig.NormalizeUrl(txtUrl.Text);
        string tok = txtToken.Text.Trim();
        btnTest.Enabled = false;
        lblStatus.ForeColor = subColor;
        lblStatus.Text = "Testing heartbeat...";
        ThreadPool.QueueUserWorkItem(delegate {
            HeartbeatResult hb = HubSyncClient.Heartbeat(url, tok, "", new List<string>());
            try
            {
                BeginInvoke((MethodInvoker)delegate {
                    btnTest.Enabled = true;
                    if (!hb.Ok)
                    {
                        lblStatus.ForeColor = accentRed;
                        lblStatus.Text = "Failed: " + (hb.Error ?? "Unknown error");
                        return;
                    }
                    if (!string.IsNullOrEmpty(hb.DeviceId)) lblDevice.Text = "device_id: " + hb.DeviceId;
                    List<string> notes = new List<string>();
                    notes.Add("Connected (" + hb.DeviceId + ")");
                    if (!string.IsNullOrEmpty(hb.TokenExpiresAt))
                    {
                        DateTimeOffset exp;
                        if (DateTimeOffset.TryParse(hb.TokenExpiresAt, out exp))
                        {
                            int days = (int)Math.Floor((exp.UtcDateTime - DateTime.UtcNow).TotalDays);
                            notes.Add("token expires in " + days + "d");
                        }
                    }
                    if (hb.ExpiringSoon) notes.Add("WARNING: expiring soon");
                    if (Math.Abs(hb.SkewSec) >= 120) notes.Add("WARNING: clock skew " + hb.SkewSec + "s");
                    lblStatus.ForeColor = (hb.ExpiringSoon || Math.Abs(hb.SkewSec) >= 120) ? accentWarn : accentGreen;
                    lblStatus.Text = string.Join(" · ", notes.ToArray());
                });
            }
            catch { }
        });
    }

    private void DoSave(bool syncNow)
    {
        string url = CloudConfig.NormalizeUrl(txtUrl.Text);
        string tok = txtToken.Text.Trim();
        if (chkEnabled.Checked && !CloudConfig.IsAllowedServerUrl(url))
        {
            MessageBox.Show(this, "Enter a valid https:// server URL (or http://localhost for local testing).", "Cloud Sync", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (chkEnabled.Checked && string.IsNullOrEmpty(tok))
        {
            MessageBox.Show(this, "Paste a scoped ag_sync_... token from Antigravity Hub before enabling sync.", "Cloud Sync", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        config.Enabled = chkEnabled.Checked;
        config.Paused = chkPaused.Checked;
        config.Url = url;
        config.DeviceLabel = string.IsNullOrEmpty(txtLabel.Text.Trim()) ? (Environment.MachineName ?? "PC Client") : txtLabel.Text.Trim();
        config.SortByGemini = chkSortGemini.Checked;
        config.AcceptNewRemoteAccounts = chkAcceptNew.Checked;
        config.AutoRemoveRemoteDeleted = chkAutoRemove.Checked;
        if (!string.Equals(originalUrl, url, StringComparison.OrdinalIgnoreCase))
        {
            config.LastSyncRev = 0;
            config.DeviceId = "";
        }
        if (!config.Enabled)
        {
            config.LastHubStatus = "off";
            config.LastHubMessage = "Cloud sync disabled";
        }
        if (!string.IsNullOrEmpty(url) && !string.IsNullOrEmpty(tok))
        {
            CloudConfig.SaveTokenForUrl(url, tok);
        }
        else if (!config.Enabled && string.IsNullOrEmpty(tok))
        {
            CloudConfig.SaveTokenForUrl("", "");
        }
        config.Save();
        SyncNowRequested = syncNow && config.Enabled && !config.Paused;
        DialogResult = DialogResult.OK;
        Close();
    }
}
