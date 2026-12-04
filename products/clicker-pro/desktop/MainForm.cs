using System.Runtime.InteropServices;
using System.Text.Json;

namespace PlugDistrict.ClickerPro;

public sealed class MainForm : Form
{
    private const int HotkeyIdStartStop = 1;
    private const int HotkeyIdEmergency = 2;
    private const uint ModNone = 0;
    private const uint VkF6 = 0x75;
    private const uint VkF7 = 0x76;
    private const string ApiUrl = "https://licenses.plugdistrict.com"; // Replace with production API hostname.

    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    private const int WmHotkey = 0x0312;

    private readonly NumericUpDown _cps = new() { Minimum = 1, Maximum = 1000, Value = 10, Width = 110 };
    private readonly ComboBox _button = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 };
    private readonly Label _status = new() { AutoSize = true, Text = "● READY", ForeColor = Color.FromArgb(130, 130, 130) };
    private readonly Button _toggle = new() { Text = "START CLICKING", Width = 190, Height = 44 };
    private readonly Button _licenseButton = new() { Text = "ACTIVATE LICENSE", Width = 150, Height = 34 };
    private readonly Label _licenseStatus = new() { AutoSize = true, Text = "License not activated", ForeColor = Color.Silver };
    private readonly System.Windows.Forms.Timer _clickTimer = new() { Interval = 100 };
    private readonly string _deviceId;
    private readonly string _settingsPath;
    private LicenseClient? _licenseClient;
    private string _licenseKey = "";
    private bool _licensed;
    private bool _running;

    public MainForm()
    {
        Text = "Plug District Clicker Pro";
        MinimumSize = new Size(520, 420);
        Size = new Size(570, 470);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(15, 15, 18);
        ForeColor = Color.White;
        Font = new Font("Segoe UI", 10);
        _settingsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PlugDistrict", "ClickerPro");
        Directory.CreateDirectory(_settingsPath);
        _deviceId = LoadDeviceId();
        _licenseClient = new LicenseClient(ApiUrl, _deviceId);
        BuildUi();
        _clickTimer.Tick += (_, _) => NativeMouse.Click(_button.SelectedIndex == 1);
        _toggle.Click += (_, _) => ToggleClicking();
        _licenseButton.Click += async (_, _) => await ActivateLicenseAsync();
        FormClosing += (_, _) => StopClicking();
        Shown += (_, _) =>
        {
            RegisterHotKey(Handle, HotkeyIdStartStop, ModNone, VkF6);
            RegisterHotKey(Handle, HotkeyIdEmergency, ModNone, VkF7);
            _ = RestoreLicenseAsync();
        };
    }

    private void BuildUi()
    {
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(28), ColumnCount = 1, RowCount = 6 };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 70));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 78));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 64));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        Controls.Add(root);

        var heading = new Panel { Dock = DockStyle.Fill };
        heading.Controls.Add(new Label { Text = "PLUG DISTRICT", Font = new Font("Segoe UI", 17, FontStyle.Bold), ForeColor = Color.White, AutoSize = true, Location = new Point(0, 0) });
        heading.Controls.Add(new Label { Text = "CLICKER PRO", Font = new Font("Segoe UI", 10, FontStyle.Bold), ForeColor = Color.FromArgb(235, 55, 65), AutoSize = true, Location = new Point(2, 38) });
        root.Controls.Add(heading, 0, 0);

        var settings = Card();
        settings.Controls.Add(SectionLabel("CLICK SETTINGS", 16, 12));
        settings.Controls.Add(new Label { Text = "Clicks per second", ForeColor = Color.Gainsboro, AutoSize = true, Location = new Point(16, 48) });
        _cps.Location = new Point(160, 43);
        _cps.BackColor = Color.FromArgb(35, 35, 40);
        _cps.ForeColor = Color.White;
        settings.Controls.Add(_cps);
        settings.Controls.Add(new Label { Text = "Mouse button", ForeColor = Color.Gainsboro, AutoSize = true, Location = new Point(16, 80) });
        _button.Items.AddRange(new object[] { "Left click", "Right click" });
        _button.SelectedIndex = 0;
        _button.Location = new Point(160, 75);
        _button.BackColor = Color.FromArgb(35, 35, 40);
        _button.ForeColor = Color.White;
        settings.Controls.Add(_button);
        root.Controls.Add(settings, 0, 1);

        var controls = Card();
        controls.Controls.Add(SectionLabel("CONTROLS", 16, 12));
        _toggle.Location = new Point(16, 43);
        _toggle.BackColor = Color.FromArgb(190, 35, 48);
        _toggle.ForeColor = Color.White;
        _toggle.FlatStyle = FlatStyle.Flat;
        _toggle.FlatAppearance.BorderSize = 0;
        controls.Controls.Add(_toggle);
        controls.Controls.Add(new Label { Text = "F6  Start / Stop     F7  Emergency stop", ForeColor = Color.Silver, AutoSize = true, Location = new Point(225, 56) });
        root.Controls.Add(controls, 0, 2);

        var statusCard = Card();
        statusCard.Controls.Add(SectionLabel("STATUS", 16, 12));
        _status.Location = new Point(16, 43);
        statusCard.Controls.Add(_status);
        root.Controls.Add(statusCard, 0, 3);

        var license = Card();
        license.Controls.Add(SectionLabel("YOUR LICENSE", 16, 12));
        _licenseStatus.Location = new Point(16, 48);
        license.Controls.Add(_licenseStatus);
        _licenseButton.Location = new Point(16, 78);
        _licenseButton.BackColor = Color.FromArgb(42, 42, 48);
        _licenseButton.ForeColor = Color.White;
        _licenseButton.FlatStyle = FlatStyle.Flat;
        license.Controls.Add(_licenseButton);
        root.Controls.Add(license, 0, 4);

        root.Controls.Add(new Label { Text = "PLUG DISTRICT  •  CLICKER PRO  •  v0.1.0", ForeColor = Color.DimGray, AutoSize = true, TextAlign = ContentAlignment.MiddleLeft }, 0, 5);
    }

    private static Panel Card() => new() { Dock = DockStyle.Fill, BackColor = Color.FromArgb(25, 25, 30), Margin = new Padding(0, 4, 0, 8) };
    private static Label SectionLabel(string text, int x, int y) => new() { Text = text, Font = new Font("Segoe UI", 8, FontStyle.Bold), ForeColor = Color.FromArgb(235, 55, 65), AutoSize = true, Location = new Point(x, y) };

    private string LoadDeviceId()
    {
        var path = Path.Combine(_settingsPath, "device.id");
        if (File.Exists(path)) return File.ReadAllText(path).Trim();
        var id = Guid.NewGuid().ToString("N");
        File.WriteAllText(path, id);
        return id;
    }

    private async Task RestoreLicenseAsync()
    {
        var path = Path.Combine(_settingsPath, "license.dat");
        if (!File.Exists(path)) return;
        try
        {
            var protectedBytes = Convert.FromBase64String(File.ReadAllText(path));
            var plain = System.Security.Cryptography.ProtectedData.Unprotect(protectedBytes, null, System.Security.Cryptography.DataProtectionScope.CurrentUser);
            _licenseKey = System.Text.Encoding.UTF8.GetString(plain);
            _licensed = await _licenseClient!.ValidateAsync(_licenseKey);
            UpdateLicenseUi();
        }
        catch { _licensed = false; _licenseStatus.Text = "License needs activation"; }
    }

    private async Task ActivateLicenseAsync()
    {
        if (_licensed)
        {
            var confirm = MessageBox.Show("Deactivate this device and release its license?", "Plug District", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (confirm != DialogResult.Yes) return;
            await _licenseClient!.DeactivateAsync(_licenseKey);
            _licensed = false;
            _licenseKey = "";
            var path = Path.Combine(_settingsPath, "license.dat");
            if (File.Exists(path)) File.Delete(path);
            UpdateLicenseUi();
            StopClicking();
            return;
        }

        var key = Microsoft.VisualBasic.Interaction.InputBox("Enter your Plug District Clicker Pro license key:", "Activate Clicker Pro");
        if (string.IsNullOrWhiteSpace(key)) return;
        _licenseButton.Enabled = false;
        var result = await _licenseClient!.ActivateAsync(key.Trim());
        _licenseButton.Enabled = true;
        if (!result.Ok) { MessageBox.Show(result.Message, "Activation failed", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }

        _licenseKey = key.Trim();
        var protectedBytes = System.Security.Cryptography.ProtectedData.Protect(
            System.Text.Encoding.UTF8.GetBytes(_licenseKey), null, System.Security.Cryptography.DataProtectionScope.CurrentUser);
        File.WriteAllText(Path.Combine(_settingsPath, "license.dat"), Convert.ToBase64String(protectedBytes));
        _licensed = true;
        UpdateLicenseUi();
        MessageBox.Show("Your license is activated. Enjoy Clicker Pro!", "Plug District", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void UpdateLicenseUi()
    {
        _licenseStatus.Text = _licensed ? "● License active on this device" : "License not activated";
        _licenseStatus.ForeColor = _licensed ? Color.LightGreen : Color.Silver;
        _licenseButton.Text = _licensed ? "DEACTIVATE DEVICE" : "ACTIVATE LICENSE";
        _toggle.Enabled = _licensed;
    }

    private void ToggleClicking()
    {
        if (!_licensed) return;
        if (_running) StopClicking();
        else
        {
            _clickTimer.Interval = Math.Max(1, 1000 / (int)_cps.Value);
            _clickTimer.Start();
            _running = true;
            _toggle.Text = "STOP CLICKING";
            _status.Text = "● CLICKING";
            _status.ForeColor = Color.LightGreen;
        }
    }

    private void StopClicking()
    {
        _clickTimer.Stop();
        _running = false;
        if (_toggle.IsHandleCreated) _toggle.Text = "START CLICKING";
        if (_status.IsHandleCreated)
        {
            _status.Text = "● READY";
            _status.ForeColor = Color.FromArgb(130, 130, 130);
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmHotkey)
        {
            if (m.WParam.ToInt32() == HotkeyIdStartStop) ToggleClicking();
            if (m.WParam.ToInt32() == HotkeyIdEmergency) StopClicking();
        }
        base.WndProc(ref m);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        UnregisterHotKey(Handle, HotkeyIdStartStop);
        UnregisterHotKey(Handle, HotkeyIdEmergency);
        base.OnFormClosed(e);
    }
}
