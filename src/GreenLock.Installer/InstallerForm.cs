using System;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace GreenLock.Installer;

public class InstallerForm : Form
{
    private Label _lblStatus = null!;
    private ProgressBar _progressBar = null!;
    private Button _btnInstall = null!;
    private Button _btnCancel = null!;
    private CheckBox _chkShortcuts = null!;
    private CheckBox _chkContextMenus = null!;
    private CheckBox _chkLaunch = null!;
    private bool _isFinished = false;

    public InstallerForm()
    {
        InitializeUi();
    }

    private void InitializeUi()
    {
        Text = "Green Lock Setup";
        Size = new Size(560, 460);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(15, 23, 42); // #0F172A
        ForeColor = Color.FromArgb(248, 250, 252);
        Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);

        // Load Icon
        try
        {
            string iconPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "app.ico");
            if (!File.Exists(iconPath))
            {
                iconPath = @"c:\Users\SABUJ\Downloads\Greenlock\GL\app.ico";
            }
            if (File.Exists(iconPath))
            {
                Icon = new Icon(iconPath);
            }
        }
        catch { }

        // Header Panel
        Panel headerPanel = new Panel
        {
            Dock = DockStyle.Top,
            Height = 85,
            BackColor = Color.FromArgb(17, 24, 39), // #111827
            Padding = new Padding(24, 16, 24, 16)
        };

        PictureBox pbIcon = new PictureBox
        {
            Size = new Size(48, 48),
            Location = new Point(24, 18),
            SizeMode = PictureBoxSizeMode.Zoom
        };
        if (Icon != null)
        {
            pbIcon.Image = Icon.ToBitmap();
        }

        Label lblTitle = new Label
        {
            Text = "Green Lock Security Suite",
            Font = new Font("Segoe UI", 15f, FontStyle.Bold),
            ForeColor = Color.FromArgb(52, 211, 153), // #34D399
            Location = new Point(84, 18),
            AutoSize = true
        };

        Label lblSubtitle = new Label
        {
            Text = "Automated System Installer & Universal CLI Integration",
            Font = new Font("Segoe UI", 9f, FontStyle.Regular),
            ForeColor = Color.FromArgb(148, 163, 184), // #94A3B8
            Location = new Point(86, 48),
            AutoSize = true
        };

        headerPanel.Controls.Add(pbIcon);
        headerPanel.Controls.Add(lblTitle);
        headerPanel.Controls.Add(lblSubtitle);

        // Bottom Button Panel
        Panel bottomPanel = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 65,
            BackColor = Color.FromArgb(17, 24, 39),
            Padding = new Padding(24, 14, 24, 14)
        };

        _btnInstall = new Button
        {
            Text = "Install Now",
            Size = new Size(130, 36),
            Location = new Point(390, 14),
            BackColor = Color.FromArgb(5, 150, 105), // #059669
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            Cursor = Cursors.Hand
        };
        _btnInstall.FlatAppearance.BorderSize = 0;
        _btnInstall.Click += BtnInstall_Click;

        _btnCancel = new Button
        {
            Text = "Cancel",
            Size = new Size(90, 36),
            Location = new Point(290, 14),
            BackColor = Color.FromArgb(30, 41, 59), // #1E293B
            ForeColor = Color.FromArgb(148, 163, 184),
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 9.5f, FontStyle.Regular),
            Cursor = Cursors.Hand
        };
        _btnCancel.FlatAppearance.BorderSize = 0;
        _btnCancel.Click += (s, e) => Close();

        Label lblWatermark = new Label
        {
            Text = "All-in-One Distribution",
            ForeColor = Color.FromArgb(71, 85, 105),
            Font = new Font("Segoe UI", 8.5f, FontStyle.Regular),
            Location = new Point(24, 22),
            AutoSize = true
        };

        bottomPanel.Controls.Add(lblWatermark);
        bottomPanel.Controls.Add(_btnCancel);
        bottomPanel.Controls.Add(_btnInstall);

        // Center Content
        Panel contentPanel = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(28, 16, 28, 16)
        };

        Label lblDesc = new Label
        {
            Text = "This setup wizard installs Green Lock to your user profile, registers the global 'gl' command for Command Prompt and PowerShell, integrates Windows Explorer right-click menus, and associates .glk files with the locked file badge.",
            Location = new Point(28, 16),
            Size = new Size(488, 48),
            ForeColor = Color.FromArgb(203, 213, 225),
            Font = new Font("Segoe UI", 9f, FontStyle.Regular)
        };

        // Destination Box
        Panel destBox = new Panel
        {
            Location = new Point(28, 72),
            Size = new Size(488, 52),
            BackColor = Color.FromArgb(30, 41, 59)
        };
        Label lblDestTitle = new Label
        {
            Text = "INSTALLATION DIRECTORY",
            Font = new Font("Segoe UI", 7.5f, FontStyle.Bold),
            ForeColor = Color.FromArgb(100, 116, 139),
            Location = new Point(10, 6),
            AutoSize = true
        };
        string targetDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Programs", "GreenLock");
        Label lblDestPath = new Label
        {
            Text = targetDir,
            Font = new Font("Segoe UI", 9f, FontStyle.Regular),
            ForeColor = Color.FromArgb(241, 245, 249),
            Location = new Point(10, 24),
            Size = new Size(468, 20)
        };
        destBox.Controls.Add(lblDestTitle);
        destBox.Controls.Add(lblDestPath);

        // Progress Bar
        _progressBar = new ProgressBar
        {
            Location = new Point(28, 136),
            Size = new Size(488, 10),
            Style = ProgressBarStyle.Continuous,
            Visible = false
        };

        // Status Label
        _lblStatus = new Label
        {
            Text = "Ready to install.",
            Location = new Point(28, 152),
            Size = new Size(488, 20),
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            ForeColor = Color.FromArgb(16, 185, 129)
        };

        // Checkboxes
        _chkShortcuts = new CheckBox
        {
            Text = "Create Desktop and Start Menu shortcuts",
            Checked = true,
            Location = new Point(28, 182),
            Size = new Size(400, 24),
            ForeColor = Color.FromArgb(203, 213, 225)
        };

        _chkContextMenus = new CheckBox
        {
            Text = "Integrate right-click 'Encrypt with Green Lock' menus in File Explorer",
            Checked = true,
            Location = new Point(28, 208),
            Size = new Size(460, 24),
            ForeColor = Color.FromArgb(203, 213, 225)
        };

        _chkLaunch = new CheckBox
        {
            Text = "Launch Green Lock immediately when finished",
            Checked = true,
            Location = new Point(28, 234),
            Size = new Size(400, 24),
            ForeColor = Color.FromArgb(203, 213, 225)
        };

        contentPanel.Controls.Add(lblDesc);
        contentPanel.Controls.Add(destBox);
        contentPanel.Controls.Add(_progressBar);
        contentPanel.Controls.Add(_lblStatus);
        contentPanel.Controls.Add(_chkShortcuts);
        contentPanel.Controls.Add(_chkContextMenus);
        contentPanel.Controls.Add(_chkLaunch);

        Controls.Add(contentPanel);
        Controls.Add(bottomPanel);
        Controls.Add(headerPanel);
    }

    private async void BtnInstall_Click(object? sender, EventArgs e)
    {
        if (_isFinished)
        {
            Close();
            return;
        }

        _btnInstall.Enabled = false;
        _btnCancel.Enabled = false;
        _chkShortcuts.Enabled = false;
        _chkContextMenus.Enabled = false;
        _chkLaunch.Enabled = false;

        _progressBar.Visible = true;
        _progressBar.Value = 5;
        _lblStatus.Text = "Preparing installation...";

        try
        {
            await InstallEngine.ExecuteInstallAsync(
                (progress, status) =>
                {
                    if (InvokeRequired)
                    {
                        Invoke(new Action(() =>
                        {
                            _progressBar.Value = Math.Clamp((int)progress, 0, 100);
                            _lblStatus.Text = status;
                        }));
                    }
                    else
                    {
                        _progressBar.Value = Math.Clamp((int)progress, 0, 100);
                        _lblStatus.Text = status;
                    }
                },
                launchWhenDone: _chkLaunch.Checked,
                createShortcuts: _chkShortcuts.Checked,
                registerContextMenus: _chkContextMenus.Checked);

            _isFinished = true;
            _progressBar.Value = 100;
            _lblStatus.Text = "Installation Successful! Green Lock is ready to use.";
            _lblStatus.ForeColor = Color.FromArgb(52, 211, 153);
            _btnInstall.Text = "Finish";
            _btnInstall.Enabled = true;
            _btnCancel.Visible = false;
        }
        catch (Exception ex)
        {
            _lblStatus.Text = $"Error: {ex.Message}";
            _lblStatus.ForeColor = Color.FromArgb(248, 113, 113);
            _btnInstall.Enabled = true;
            _btnCancel.Enabled = true;
            _btnInstall.Text = "Retry";
        }
    }
}
