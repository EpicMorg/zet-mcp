using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace AstroZetMcp.App;

/// <summary>The settings tab (network, token, log files), client settings and the question before a change.</summary>
internal sealed partial class FormMain
{
    private readonly ComboBox _address = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill, AccessibleName = "Адрес" };
    private readonly NumericUpDown _port = new() { Minimum = 1024, Maximum = 65535, Width = 80, AccessibleName = "Порт" };
    private readonly TextBox _token = new() { Dock = DockStyle.Fill, PlaceholderText = "пусто: без токена, только для этого компьютера", AccessibleName = "Токен" };
    private readonly Button _newToken = NewButton("Создать");
    private readonly Button _copyToken = NewButton("Скопировать");
    private readonly Label _networkHelp = new() { AutoSize = true, Margin = new Padding(3, 6, 3, 3) };
    private readonly CheckBox _autoStart = new() { AutoSize = true, Text = "Запускать сервер вместе с программой" };
    private readonly CheckBox _saveLogs = new() { AutoSize = true, Text = "Сохранять журнал в файлы" };
    private readonly TextBox _logFolder = new() { Dock = DockStyle.Fill, PlaceholderText = Settings.DefaultLogFolder, AccessibleName = "Папка журнала" };
    private readonly Button _browseLogs = NewButton("Обзор...");
    private readonly Button _openLogs = NewButton("Открыть папку");
    private readonly Button _reset = NewButton("Сбросить");
    private readonly Button _apply = NewButton("Применить");
    private readonly SemaphoreSlim _oneQuestion = new(1);

    private sealed record AddressItem(string Address, string Label)
    {
        public override string ToString() => Label;
    }

    private static Label Caption(string text) => new() { Text = text, AutoSize = true };

    private TabPage SettingsPage()
    {
        var network = Rows2(Line(1, Caption("Адрес:"), _address, Caption("Порт:"), _port), Line(1, Caption("Токен:"), _token, _newToken, _copyToken), _networkHelp);
        var logs = Rows2(_saveLogs, Line(0, _logFolder, _browseLogs, _openLogs));
        return Page("Настройки", Rows(3, Group("Сеть:", network), Group("Журнал:", logs), _autoStart, new Panel(), Line(1, _reset, Gap(), _apply)));
    }

    private void InitSettings()
    {
        _logFile.Failed += text => BeginInvoke(() => Log(text));
        _logFile.Configure(_settings.SaveLogs ? LogFolder(_settings) : null);
        ShowSettings(_settings);
        _address.DropDown += (_, _) => FillAddresses(FormAddress);
        _address.SelectedIndexChanged += (_, _) => UpdateApply();
        _port.TextChanged += (_, _) => UpdateApply();
        _token.TextChanged += (_, _) => UpdateApply();
        _saveLogs.CheckedChanged += (_, _) => UpdateApply();
        _logFolder.TextChanged += (_, _) => UpdateApply();
        _autoStart.CheckedChanged += (_, _) => UpdateApply();
        _newToken.Click += (_, _) => _token.Text = NewToken();
        _copyToken.Click += (_, _) => Copy(_token.Text, "токен скопирован");
        _browseLogs.Click += (_, _) =>
        {
            using var dialog = new FolderBrowserDialog { Description = "Папка для журнала", UseDescriptionForTitle = true, InitialDirectory = LogFolder(SettingsFromForm()) };
            if (dialog.ShowDialog(this) == DialogResult.OK)
                _logFolder.Text = dialog.SelectedPath;
        };
        _openLogs.Click += (_, _) => OpenLogs();
        _reset.Click += (_, _) => ShowSettings(new Settings());
        _apply.Click += async (_, _) => await ApplyAsync();
    }

    private string FormAddress => (_address.SelectedItem as AddressItem)?.Address ?? "127.0.0.1";

    /// <summary>This computer, all adapters and every IPv4 address of the adapters that are up.</summary>
    private void FillAddresses(string selected)
    {
        var items = new List<AddressItem> { new("127.0.0.1", "только этот компьютер (127.0.0.1)"), new("0.0.0.0", "все сетевые адаптеры (0.0.0.0)") };
        try
        {
            items.AddRange(from nic in NetworkInterface.GetAllNetworkInterfaces()
                           where nic.OperationalStatus == OperationalStatus.Up
                           from ip in nic.GetIPProperties().UnicastAddresses
                           where ip.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(ip.Address)
                           select new AddressItem(ip.Address.ToString(), $"{ip.Address} ({nic.Name})"));
        }
        catch (NetworkInformationException e)
        {
            Log($"список сетевых адаптеров недоступен: {e.Message}");
        }
        if (items.All(i => i.Address != selected))
            items.Add(new AddressItem(selected, $"{selected} (сейчас недоступен)"));
        _address.Items.Clear();
        _address.Items.AddRange([.. items]);
        _address.SelectedItem = items.First(i => i.Address == selected);
    }

    private void ShowSettings(Settings s)
    {
        FillAddresses(s.BindAddress);
        _port.Value = s.Port;
        _token.Text = s.Token;
        _saveLogs.Checked = s.SaveLogs;
        _logFolder.Text = s.LogFolder;
        _autoStart.Checked = s.StartServer;
        UpdateApply();
    }

    private Settings SettingsFromForm() => _settings with
    {
        BindAddress = FormAddress, Port = (int)_port.Value, Token = _token.Text.Trim(), SaveLogs = _saveLogs.Checked, LogFolder = _logFolder.Text.Trim(), StartServer = _autoStart.Checked,
    };

    private void UpdateApply()
    {
        // the port text first: reading Value would correct a half-typed number under the cursor
        _apply.Enabled = !_busy && (_port.Text != _settings.Port.ToString() || SettingsFromForm() != _settings);
        _copyToken.Enabled = _token.TextLength > 0;
        _networkHelp.Text = FormAddress == "127.0.0.1"
            ? "Сервер доступен только с этого компьютера."
            : "Сервер будет виден в сети. Токен обязателен. Данные идут без шифрования:\nвключайте только в своей домашней сети. Windows может спросить про брандмауэр.";
    }

    private async Task ApplyAsync()
    {
        if (FormAddress != "127.0.0.1" && _token.Text.Trim().Length == 0)
        {
            _token.Text = NewToken();
            Log("создан токен: без него сервер в сеть не открывается");
        }
        var s = SettingsFromForm();
        if (s.Token.Any(c => c is <= ' ' or > '~' or '"' or '\\'))
        {
            Warn("В токене могут быть только латинские буквы, цифры и знаки, без пробелов и кавычек.");
            return;
        }
        var restart = _server is not null && s.ToServerOptions() != _settings.ToServerOptions();
        if (restart)
            await ToggleServerAsync();
        Remember(s);
        _logFile.Configure(s.SaveLogs ? LogFolder(s) : null);
        Log($"настройки сохранены: {s.BindAddress}:{s.Port}");
        if (restart && _server is null)
        {
            await ToggleServerAsync();
            Log("если менялся адрес, порт или токен, обновите настройки ИИ-клиента");
        }
    }

    private static string NewToken() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));

    private static string LogFolder(Settings s) => s.LogFolder.Length > 0 ? s.LogFolder : Settings.DefaultLogFolder;

    private void OpenLogs()
    {
        var folder = LogFolder(SettingsFromForm());
        try
        {
            Directory.CreateDirectory(folder);
            Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { folder } })?.Dispose();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or Win32Exception)
        {
            Warn(e.Message);
        }
    }

    private void Warn(string text) => MessageBox.Show(this, text, "AstroZET MCP", MessageBoxButtons.OK, MessageBoxIcon.Warning);

    private void Copy(string text, string done)
    {
        if (text.Length == 0)
            return;
        try
        {
            Clipboard.SetText(text);
            Log(done);
        }
        catch (System.Runtime.InteropServices.ExternalException e)
        {
            Warn($"Буфер обмена занят: {e.Message}");
        }
    }

    private IEnumerable<ToolStripItem> ClientItems() => ClientConfigs.All.Select(c =>
        new ToolStripMenuItem(c.Client, null, (_, _) => Copy(c.Text(_settings.ToServerOptions()), $"настройки для {c.Client} скопированы")));

    private void AddGridCopyMenu()
    {
        static string Row(DataGridViewRow r) => $"{r.Cells[0].Value}: {r.Cells[1].Value}";
        var menu = new ContextMenuStrip();
        menu.Items.Add("Копировать значение", null, (_, _) => Copy(_info.CurrentCell?.Value?.ToString() ?? "", "значение скопировано"));
        menu.Items.Add("Копировать всё", null, (_, _) => Copy(string.Join(Environment.NewLine, _info.Rows.Cast<DataGridViewRow>().Select(Row)), "таблица скопирована"));
        _info.ContextMenuStrip = menu;
        _info.CellMouseDown += (_, e) =>
        {
            if (e is { Button: MouseButtons.Right, RowIndex: >= 0, ColumnIndex: >= 0 })
                _info.CurrentCell = _info.Rows[e.RowIndex].Cells[e.ColumnIndex];
        };
    }

    /// <summary>Called by the server for every change; one question at a time.</summary>
    private async Task<bool> ApproveAsync(string text, CancellationToken cancel)
    {
        await _oneQuestion.WaitAsync(cancel);
        try
        {
            return await InvokeAsync(() =>
            {
                if (!_settings.AskBeforeEdits)
                    return true;
                ShowWindow();
                var yes = MessageBox.Show(this, $"ИИ-помощник хочет добавить запись в базу:\n\n{text}\n\nДобавить?", "Добавить запись?",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
                Log(yes ? "добавление записи разрешено" : "добавление записи отклонено");
                return yes;
            }, cancel);
        }
        finally
        {
            _oneQuestion.Release();
        }
    }
}
