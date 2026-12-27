using System.Text.Json;

namespace AstroZetMcp.App;

/// <summary>The OpenCode tab: where its server is, a test, and a message into a session there.</summary>
internal sealed partial class FormMain
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

    private readonly TextBox _ocUrl = new() { Dock = DockStyle.Fill, PlaceholderText = "http://127.0.0.1:4096", AccessibleName = "Адрес OpenCode" };
    private readonly TextBox _ocUser = new() { Dock = DockStyle.Fill, PlaceholderText = "opencode", AccessibleName = "Имя" };
    private readonly TextBox _ocPassword = new() { Dock = DockStyle.Fill, UseSystemPasswordChar = true, PlaceholderText = "пусто: без пароля", AccessibleName = "Пароль" };
    private readonly TextBox _ocSession = new() { Dock = DockStyle.Fill, PlaceholderText = "пусто: последняя открытая сессия", AccessibleName = "Сессия" };
    private readonly Button _ocTest = NewButton("Проверить связь");
    private readonly Button _ocSave = NewButton("Сохранить");
    private readonly Label _ocResult = new() { AutoSize = true, MaximumSize = new Size(640, 0), Margin = new Padding(3, 6, 3, 6) };
    private readonly TextBox _ocMessage = new() { Dock = DockStyle.Fill, Multiline = true, ScrollBars = ScrollBars.Vertical, PlaceholderText = "Например: построй карту по последней записи из истории ZET", AccessibleName = "Сообщение" };
    private readonly Button _ocSend = NewButton("Отправить в OpenCode");

    private TabPage OpenCodePage()
    {
        var help = new Label
        {
            AutoSize = true, MaximumSize = new Size(640, 0), Margin = new Padding(3, 3, 3, 6),
            Text = "Отсюда можно написать ИИ-помощнику, который работает в OpenCode. Чтобы он видел ZET, сначала добавьте сервер в opencode.json: "
                   + "вкладка \"Главная\", кнопка \"Настройки для ИИ-клиента\".\n"
                   + "OpenCode 2.x: адрес покажет opencode service get. OpenCode 1.x: запустите с --port 4096. Пароль - OPENCODE_SERVER_PASSWORD.",
        };
        var fields = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2 };
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (var (text, box) in new[] { ("Адрес:", _ocUrl), ("Имя:", _ocUser), ("Пароль:", _ocPassword), ("Сессия:", _ocSession) })
        {
            var caption = Caption(text);
            caption.Anchor = AnchorStyles.Left;
            fields.Controls.Add(caption);
            fields.Controls.Add(box);
        }
        return Page("OpenCode", Rows(4, help, Group("Подключение:", Rows2(fields, Line(1, _ocTest, Gap(), _ocSave))), _ocResult, Caption("Сообщение:"), _ocMessage, Line(0, Gap(), _ocSend)));
    }

    private void InitOpenCode()
    {
        (_ocUrl.Text, _ocUser.Text, _ocPassword.Text, _ocSession.Text) = (_settings.OpenCode.Url, _settings.OpenCode.Username, _settings.OpenCode.Password, _settings.OpenCode.Session);
        foreach (var box in new[] { _ocUrl, _ocUser, _ocPassword, _ocSession, _ocMessage })
            box.TextChanged += (_, _) => UpdateOpenCode();
        _ocSave.Click += (_, _) =>
        {
            if (!UrlIsFine() || !PasswordIsFine())
                return;
            Remember(_settings with { OpenCode = OpenCodeFromForm() });
            UpdateOpenCode();
            Log("настройки OpenCode сохранены");
        };
        _ocTest.Click += async (_, _) => await TalkAsync(async client =>
            $"Связь есть. Сообщения пойдут в сессию {Describe(await client.ResolveSessionAsync())}");
        _ocSend.Click += async (_, _) => await TalkAsync(async client =>
        {
            var session = await client.PromptAsync(_ocMessage.Text.Trim());
            _ocMessage.Clear();
            Log("сообщение отправлено в OpenCode"); // not the text: it may hold personal data
            return $"Отправлено в сессию {Describe(session)}. Ответ появится в OpenCode.";
        });
        UpdateOpenCode();
    }

    private OpenCodeOptions OpenCodeFromForm() => new() { Url = _ocUrl.Text.Trim(), Username = _ocUser.Text.Trim(), Password = _ocPassword.Text, Session = _ocSession.Text.Trim() };

    private void UpdateOpenCode()
    {
        _ocSave.Enabled = OpenCodeFromForm() != _settings.OpenCode;
        _ocSend.Enabled = _ocTest.Enabled && !string.IsNullOrWhiteSpace(_ocMessage.Text);
    }

    private bool UrlIsFine()
    {
        if (Uri.TryCreate(_ocUrl.Text.Trim(), UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
            return true;
        Warn("Адрес должен быть вида http://127.0.0.1:4096.");
        return false;
    }

    private bool PasswordIsFine() => OpenCodeFromForm().PasswordExposure() is not { } exposure
        || MessageBox.Show(this, $"Внимание: {exposure}.\n\nПродолжить?", "OpenCode", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;

    private async Task TalkAsync(Func<OpenCodeClient, Task<string>> talk)
    {
        if (!UrlIsFine() || (OpenCodeFromForm() != _settings.OpenCode && !PasswordIsFine()))
            return;
        _ocTest.Enabled = false;
        UpdateOpenCode();
        _ocResult.Text = "Подключаюсь...";
        try
        {
            _ocResult.Text = await talk(new OpenCodeClient(Http, OpenCodeFromForm()));
        }
        catch (Exception e) when (e is OpenCodeException or HttpRequestException or TaskCanceledException or InvalidOperationException or UriFormatException or JsonException)
        {
            _ocResult.Text = e is TaskCanceledException ? "Не получилось: OpenCode не ответил за 15 секунд." : $"Не получилось: {e.Message}";
        }
        finally
        {
            _ocTest.Enabled = true;
            UpdateOpenCode();
        }
    }

    private static string Describe(OpenCodeSession s) => string.IsNullOrEmpty(s.Title) ? s.Id : $"\"{s.Title}\" ({s.Id})";
}
