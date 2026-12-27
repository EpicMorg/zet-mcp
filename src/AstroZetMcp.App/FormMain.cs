using Microsoft.AspNetCore.Builder;

namespace AstroZetMcp.App;

/// <summary>Main window, laid out like Hammer-MCP: process and server, check of ZET, settings, log.</summary>
internal sealed partial class FormMain : Form
{
    private readonly ComboBox _processes = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
    private readonly Label _processName = new() { AutoSize = true, Font = new Font("Segoe UI", 9.75F, FontStyle.Bold), Margin = new Padding(3, 3, 3, 6) };
    private readonly PictureBox _processImage = new() { BorderStyle = BorderStyle.FixedSingle, SizeMode = PictureBoxSizeMode.CenterImage, Size = new Size(50, 50) };
    private readonly Button _attach = NewButton("Подключить");
    private readonly DataGridView _info = new()
    {
        Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false, RowHeadersVisible = false,
        AllowUserToResizeRows = false, BackgroundColor = SystemColors.Control, ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize,
    };
    private readonly TextBox _folder = new() { Dock = DockStyle.Fill, ReadOnly = true, PlaceholderText = "Подключите запущенную ZET или выберите папку, где лежит zet.exe" };
    private readonly Button _browse = NewButton("Обзор...");
    private readonly Button _copyCommand = NewButton("Настройки для ИИ-клиента ▾");
    private readonly Button _startStop = NewButton("Запустить сервер");

    private readonly Label _checkHelp = new() { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(3, 3, 3, 9) };
    private readonly Button _checkStart = NewButton("Начать проверку");
    private readonly Button _checkFinish = NewButton("Готово, закончить");
    private readonly Button _checkSave = NewButton("Сохранить отчёт...");
    private readonly TextBox _report = NewText();

    private readonly CheckBox _ask = new() { AutoSize = true, Text = "Спрашивать меня перед изменением баз" };
    private readonly TextBox _log = NewText();

    private readonly ToolStripStatusLabel _status = new() { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly NotifyIcon _tray = new() { Visible = true };
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 2000, Enabled = true };
    private readonly LogFile _logFile = new();
    private Icon _iconStopped = null!, _iconStarted = null!;

    private Settings _settings = Settings.Load();
    private ZetProcess? _zet;
    private ZetCheck? _check;
    private WebApplication? _server;
    private ToolStripItem _trayServer = null!;
    private bool _busy, _exiting;

    public FormMain()
    {
        using (var icon = typeof(FormMain).Assembly.GetManifestResourceStream("zet-mcp.ico")!)
            Icon = new Icon(icon);
        _iconStopped = WithDot(Icon, Color.Firebrick);
        _iconStarted = WithDot(Icon, Color.LimeGreen);
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        Font = new Font("Segoe UI", 9F);
        Text = $"AstroZET MCP {Application.ProductVersion.Split('+')[0]}";
        ClientSize = new Size(700, 520);
        MinimumSize = new Size(680, 540);
        StartPosition = FormStartPosition.CenterScreen;
        _info.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Что", AutoSizeMode = DataGridViewAutoSizeColumnMode.AllCells });
        _info.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Значение", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill });

        var file = new ToolStripMenuItem("Файл", null, new ToolStripMenuItem("Выход", null, async (_, _) => await ExitAsync()));
        var help = new ToolStripMenuItem("Справка", null, new ToolStripMenuItem("О программе", null, (_, _) => MessageBox.Show(this,
            $"{Text}\n\nНеофициальный MCP-сервер для астропроцессора ZET.\nС автором ZET не связан.\n\nЛицензия AGPL-3.0, карты считает Swiss Ephemeris.\nИконка: Astro icons created by Deaology - Flaticon.\nhttps://github.com/EpicMorg/zet-mcp",
            "О программе", MessageBoxButtons.OK, MessageBoxIcon.Information)));
        var menu = new MenuStrip();
        menu.Items.AddRange([file, help]);
        var strip = new StatusStrip();
        strip.Items.Add(_status);
        var tabs = new TabControl { Dock = DockStyle.Fill };
        tabs.TabPages.AddRange([MainPage(), CheckPage(), SettingsPage(), OpenCodePage(), Page("Журнал", _log)]);
        Controls.Add(tabs); // the filling control first: docking goes from the last one
        Controls.Add(strip);
        Controls.Add(menu);
        MainMenuStrip = menu;

        var trayMenu = new ContextMenuStrip();
        trayMenu.Items.Add("Показать", null, (_, _) => ShowWindow());
        _trayServer = trayMenu.Items.Add("Запустить сервер", null, async (_, _) => await ToggleServerAsync());
        trayMenu.Items.Add(new ToolStripMenuItem("Настройки для ИИ-клиента", null, [.. ClientItems()]));
        trayMenu.Items.Add(new ToolStripSeparator());
        trayMenu.Items.Add("Выход", null, async (_, _) => await ExitAsync());
        _tray.ContextMenuStrip = trayMenu;
        _tray.DoubleClick += (_, _) => ShowWindow();

        _attach.Click += (_, _) => ToggleAttach();
        _processes.DropDown += (_, _) => FillProcesses();
        _browse.Click += (_, _) => Browse();
        var clients = new ContextMenuStrip();
        clients.Items.AddRange([.. ClientItems()]);
        _copyCommand.Click += (_, _) => clients.Show(_copyCommand, new Point(0, _copyCommand.Height));
        AddGridCopyMenu();
        _startStop.Click += async (_, _) => await ToggleServerAsync();
        _checkStart.Click += async (_, _) => await RunCheckAsync(true);
        _checkFinish.Click += async (_, _) => await RunCheckAsync(false);
        _checkSave.Click += (_, _) => SaveReport();
        _ask.Checked = _settings.AskBeforeEdits;
        _ask.CheckedChanged += (_, _) =>
        {
            Remember(_settings with { AskBeforeEdits = _ask.Checked });
            Log(_ask.Checked ? "перед изменением баз программа спросит вас" : "базы меняются без вопросов");
        };
        InitSettings();
        InitOpenCode();
        _timer.Tick += (_, _) => Watch();
        FormClosing += OnClosing;
        Shown += async (_, _) =>
        {
            if (_settings.StartServer && ZetServer.IsZetFolder(_settings.Folder))
                await ToggleServerAsync();
        };

        _checkHelp.Text = "Проверка смотрит, что ZET показывает другим программам. Она только читает: ничего не нажимает и не меняет. "
                          + "Буквы в отчёте заменены звёздочками, цифры - девятками.";
        FillProcesses();
        UpdateUi();
    }

    // ---- layout ------------------------------------------------------------------------------------------------

    private static Button NewButton(string text) => new() { Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(6, 1, 6, 1) };

    private static TextBox NewText() => new() { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false, MaxLength = 0, Font = new Font("Consolas", 9F) };

    private static TabPage Page(string title, Control content)
    {
        var page = new TabPage(title) { Padding = new Padding(6), UseVisualStyleBackColor = true };
        page.Controls.Add(content);
        return page;
    }

    /// <summary>Rows take their own height; the row number <paramref name="fill"/> takes the rest.</summary>
    private static TableLayoutPanel Rows(int fill, params Control[] rows)
    {
        var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = rows.Length };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (var i = 0; i < rows.Length; i++)
        {
            table.RowStyles.Add(i == fill ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));
            table.Controls.Add(rows[i], 0, i);
        }
        return table;
    }

    /// <summary>One line; the control number <paramref name="fill"/> takes the free width.</summary>
    private static TableLayoutPanel Line(int fill, params Control[] controls)
    {
        var table = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = controls.Length, RowCount = 1, Margin = Padding.Empty };
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        for (var i = 0; i < controls.Length; i++)
        {
            table.ColumnStyles.Add(i == fill ? new ColumnStyle(SizeType.Percent, 100) : new ColumnStyle(SizeType.AutoSize));
            controls[i].Anchor = i == fill ? AnchorStyles.Left | AnchorStyles.Right : AnchorStyles.Left;
            table.Controls.Add(controls[i], i, 0);
        }
        return table;
    }

    private static GroupBox Group(string title, Control content, bool fill = false)
    {
        var group = new GroupBox { Text = title, Dock = DockStyle.Fill, AutoSize = !fill, Padding = new Padding(6) };
        group.Controls.Add(content);
        return group;
    }

    private static Label Gap() => new() { AutoSize = true };

    private TabPage MainPage()
    {
        var name = Rows(-1, _processName, Line(0, _processes, _attach));
        name.AutoSize = true;
        var head = Line(1, _processImage, name);
        return Page("Главная", Rows(1, Group("Папка ZET:", Line(0, _folder, _browse)), Group("Процесс:", Rows(1, head, _info), true), _ask, Line(1, _copyCommand, Gap(), _startStop)));
    }

    private TabPage CheckPage() => Page("Проверка ZET", Rows(2, _checkHelp, Line(2, _checkStart, _checkFinish, Gap(), _checkSave), _report));

    private static TableLayoutPanel Rows2(params Control[] rows)
    {
        var table = Rows(-1, rows);
        table.AutoSize = true;
        return table;
    }

    // ---- process -----------------------------------------------------------------------------------------------

    private void FillProcesses()
    {
        var selected = (_processes.SelectedItem as ZetProcess)?.Id ?? _zet?.Id;
        var found = ZetProcess.List();
        _processes.Items.Clear();
        _processes.Items.AddRange([.. found]);
        _processes.SelectedItem = found.FirstOrDefault(p => p.Id == selected) ?? found.FirstOrDefault();
    }

    private void ToggleAttach()
    {
        if (_zet is not null)
        {
            Log($"отключено от процесса {_zet.Id}");
            _zet = null;
        }
        else
        {
            FillProcesses();
            if (_processes.SelectedItem is not ZetProcess zet)
            {
                MessageBox.Show(this, "Запущенная ZET не найдена. Откройте программу и попробуйте ещё раз.", "AstroZET MCP", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            var folder = Path.GetDirectoryName(zet.Path);
            if (_server is not null && !SameFolder(folder, _settings.Folder))
            {
                MessageBox.Show(this, "Эта ZET запущена из другой папки. Сначала остановите сервер.", "AstroZET MCP", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            _zet = zet;
            Log($"подключено к процессу {zet.Id}");
            if (folder is not null && ZetServer.IsZetFolder(folder) && !SameFolder(folder, _settings.Folder))
                Remember(_settings with { Folder = folder });
        }
        _check = null;
        UpdateUi();
    }

    private static bool SameFolder(string? a, string? b) => string.Equals(a?.TrimEnd('\\'), b?.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

    private void Watch()
    {
        if (_zet is null || _busy || _zet.IsAlive())
            return;
        Log($"процесс {_zet.Id} завершился");
        _zet = null;
        // a started check stays: closing ZET may be what writes its files
        UpdateUi();
    }

    private void Browse()
    {
        using var dialog = new FolderBrowserDialog { Description = "Папка, где лежит zet.exe", UseDescriptionForTitle = true, InitialDirectory = _settings.Folder };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;
        if (!ZetServer.IsZetFolder(dialog.SelectedPath))
        {
            MessageBox.Show(this, "В этой папке нет zet.exe.", "AstroZET MCP", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        Remember(_settings with { Folder = dialog.SelectedPath });
    }

    // ---- server ------------------------------------------------------------------------------------------------

    private async Task ToggleServerAsync()
    {
        if (_busy)
            return;
        _busy = true;
        UpdateUi();
        try
        {
            if (_server is not null)
            {
                await StopServerAsync();
                Log("сервер остановлен");
            }
            else
            {
                var options = _settings.ToServerOptions();
                var server = ZetServer.CreateHttp(new ZetFolder(_settings.Folder), options, tool => BeginInvoke(() => Log($"вызов {tool}")),
                    address => BeginInvoke(() => Log($"отказ клиенту {address}: нет токена или он неверный")), new Approval(ApproveAsync));
                try
                {
                    await server.StartAsync();
                }
                catch
                {
                    await server.DisposeAsync();
                    throw;
                }
                _server = server;
                Log($"сервер запущен: {options.Url}{(options.Token.Length > 0 ? ", нужен токен" : ", без токена")}");
            }
        }
        catch (Exception e)
        {
            Log($"ошибка сервера: {e.Message}");
            MessageBox.Show(this, $"{e.Message}\n\nЕсли порт занят, выберите другой в настройках.", "AstroZET MCP", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            _busy = false;
            UpdateUi();
        }
    }

    private async Task StopServerAsync()
    {
        if (_server is not { } server)
            return;
        _server = null;
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(3)); // open client streams would hold it for longer
        await server.StopAsync(limit.Token);
        await server.DisposeAsync();
    }

    // ---- check -------------------------------------------------------------------------------------------------

    private async Task RunCheckAsync(bool start)
    {
        if (start)
        {
            if (_zet is null)
                ToggleAttach();
            if (_zet is null)
                return;
            _check = new ZetCheck(_zet, _settings.Folder);
        }
        if (_check is not { } check)
            return;
        _busy = true;
        UpdateUi();
        try
        {
            _report.Text = await Task.Run(() => start ? check.Start() : check.Finish());
            if (start)
                _checkHelp.Text = "Теперь в ZET: 1) откройте другую карту из базы; 2) сделайте интерпретацию; 3) откройте окно \"Данные\" и не закрывайте его. "
                                  + "Потом вернитесь сюда и нажмите \"Готово, закончить\".";
            else
            {
                _check = null;
                _checkHelp.Text = "Проверка закончена. Просмотрите отчёт, сохраните его и пришлите разработчику.";
            }
            Log(start ? "проверка начата" : "проверка закончена");
        }
        catch (Exception e)
        {
            _check = null;
            Log($"ошибка проверки: {e.Message}");
            MessageBox.Show(this, e.Message, "AstroZET MCP", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            _busy = false;
            UpdateUi();
        }
    }

    private void SaveReport()
    {
        using var dialog = new SaveFileDialog { FileName = $"zet-check-{DateTime.Now:yyyyMMdd-HHmm}.txt", Filter = "Текст|*.txt" };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;
        try
        {
            File.WriteAllText(dialog.FileName, _report.Text);
            Log("отчёт сохранён");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, e.Message, "AstroZET MCP", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    // ---- state -------------------------------------------------------------------------------------------------

    private void Remember(Settings settings)
    {
        _settings = settings;
        try
        {
            settings.Save();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log($"настройки не сохранены: {e.Message}");
        }
        UpdateUi();
    }

    private void UpdateUi()
    {
        var folder = ZetServer.IsZetFolder(_settings.Folder);
        var running = _server is not null;
        _folder.Text = _settings.Folder;
        _browse.Enabled = !running && _zet is null && !_busy;
        _processes.Enabled = _zet is null && !_busy;
        _attach.Text = _zet is null ? "Подключить" : "Отключить";
        _attach.Enabled = !_busy;
        _startStop.Text = running ? "Остановить сервер" : "Запустить сервер";
        _startStop.Enabled = !_busy && (running || folder);
        _checkStart.Enabled = !_busy;
        _checkFinish.Enabled = !_busy && _check is not null;
        _checkSave.Enabled = !_busy && _report.TextLength > 0;
        UpdateApply();

        _processName.Text = _zet is null ? "<ZET не подключена>" : $"zet.exe ({_zet.Id})";
        var old = _processImage.Image;
        _processImage.Image = ZetIcon(folder);
        old?.Dispose();
        _info.Rows.Clear();
        if (folder)
        {
            _info.Rows.Add("Версия ZET", System.Diagnostics.FileVersionInfo.GetVersionInfo(Path.Combine(_settings.Folder, "zet.exe")).FileVersion ?? "?");
            _info.Rows.Add("Баз данных", Count(_settings.Folder));
        }
        if (_zet is not null)
            _info.Rows.Add("ZET от администратора", _zet.IsElevated() switch { true => Environment.IsPrivilegedProcess ? "да, AstroZET MCP тоже" : "да: запустите AstroZET MCP тоже от администратора", false => "нет", null => "не удалось узнать" });
        _info.Rows.Add("Сервер", running ? _settings.ToServerOptions().Url : "остановлен");
        _status.Text = $"{(running ? "Сервер работает" : "Сервер остановлен")}; {(_zet is null ? "ZET не подключена" : "ZET подключена")}";
        _trayServer.Text = _startStop.Text;
        _trayServer.Enabled = _startStop.Enabled;
        _tray.Icon = running ? _iconStarted : _iconStopped;
        _tray.Text = running ? "AstroZET MCP (работает)" : "AstroZET MCP (остановлен)";
    }

    private static string Count(string folder)
    {
        try
        {
            return new ZetFolder(folder).ListDatabases().Count.ToString();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return "нет доступа";
        }
    }

    private Bitmap? ZetIcon(bool folder)
    {
        try
        {
            using var icon = folder ? Icon.ExtractAssociatedIcon(Path.Combine(_settings.Folder, "zet.exe")) : null;
            return icon?.ToBitmap();
        }
        catch (Exception e) when (e is IOException or ArgumentException)
        {
            return null;
        }
    }

    private void Log(string text)
    {
        if (_log.TextLength > 200_000)
            _log.Clear();
        _log.AppendText($"{DateTime.Now:HH:mm:ss} {text}{Environment.NewLine}");
        _logFile.Write($"{DateTime.Now:HH:mm:ss} {text}");
    }

    /// <summary>The program icon with a coloured dot: green while the server runs.</summary>
    private static Icon WithDot(Icon icon, Color color)
    {
        using var small = new Icon(icon, 32, 32);
        using var bitmap = small.ToBitmap();
        using (var g = Graphics.FromImage(bitmap))
        using (var brush = new SolidBrush(color))
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.FillEllipse(Brushes.White, 16, 16, 15, 15);
            g.FillEllipse(brush, 18, 18, 11, 11);
        }
        return Icon.FromHandle(bitmap.GetHicon()); // two for the life of the program
    }

    private void ShowWindow()
    {
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
    }

    private void OnClosing(object? sender, FormClosingEventArgs e)
    {
        if (_exiting || e.CloseReason != CloseReason.UserClosing || _server is null)
        {
            _tray.Visible = false;
            return;
        }
        e.Cancel = true; // the server goes on: only hide
        Hide();
        _tray.ShowBalloonTip(3000, "AstroZET MCP", "Сервер продолжает работать. Выход - в меню этого значка.", ToolTipIcon.Info);
    }

    private async Task ExitAsync()
    {
        _exiting = true;
        try
        {
            await StopServerAsync();
        }
        catch (Exception e) when (e is OperationCanceledException or InvalidOperationException)
        {
            // leaving anyway
        }
        Close();
    }
}
