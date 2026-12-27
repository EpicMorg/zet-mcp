# Runs the window next to the stand-in ZET, goes through its tabs and the check, keeps pictures and the report.
param([string]$App, [string]$FakeZet, [string]$Out)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Windows.Forms, System.Drawing
Add-Type -Namespace Test -Name Win -MemberDefinition '[DllImport("user32.dll")] public static extern bool PostMessage(IntPtr window, uint message, IntPtr w, IntPtr l);'
$A = [System.Windows.Automation.AutomationElement]
New-Item -ItemType Directory -Force $Out, "$FakeZet\LANGUAGE\Russian", "$FakeZet\DBase", "$FakeZet\Wrk" | Out-Null
$FakeZet = (Resolve-Path $FakeZet).Path; $Out = (Resolve-Path $Out).Path; $App = (Resolve-Path $App).Path
$ansi = [Text.Encoding]::GetEncoding(1251)
[IO.File]::WriteAllText("$FakeZet\LANGUAGE\Russian\Interface.txt", "N1;Гороскоп`r`nN2;Интерпретация`r`n", $ansi)
[IO.File]::WriteAllText("$FakeZet\DBase\Test.zbs", '', $ansi)
[IO.File]::WriteAllText("$FakeZet\History.log", "one`r`n", $ansi)
$settings = "$env:APPDATA\EpicMorg\AstroZET-MCP"
New-Item -ItemType Directory -Force $settings | Out-Null
@{ Folder = $FakeZet; Port = 47810; StartServer = $true } | ConvertTo-Json | Set-Content "$settings\settings.json" -Encoding UTF8

function Find($root, [string]$name, $scope = 'Descendants') {
    $condition = New-Object System.Windows.Automation.PropertyCondition($A::NameProperty, $name)
    for ($i = 0; $i -lt 60; $i++) {
        $found = $root.FindFirst($scope, $condition)
        if ($found) { return $found }
        Start-Sleep -Milliseconds 250
    }
    throw "Not found: $name"
}
function Click([string]$name) { (Find $script:win $name).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep -Milliseconds 700 }
function Tab([string]$name) { (Find $script:win $name).GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select(); Start-Sleep -Milliseconds 500 }
function Picture([string]$name) {
    $r = $script:win.Current.BoundingRectangle
    $bitmap = New-Object System.Drawing.Bitmap([int]$r.Width, [int]$r.Height)
    $g = [System.Drawing.Graphics]::FromImage($bitmap)
    $g.CopyFromScreen([int]$r.X, [int]$r.Y, 0, 0, $bitmap.Size)
    $bitmap.Save("$Out\$name.png"); $g.Dispose(); $bitmap.Dispose()
}
function Report { ($script:win.FindAll('Descendants', (New-Object System.Windows.Automation.PropertyCondition($A::ControlTypeProperty, [System.Windows.Automation.ControlType]::Document))) + $script:win.FindAll('Descendants', (New-Object System.Windows.Automation.PropertyCondition($A::ControlTypeProperty, [System.Windows.Automation.ControlType]::Edit))) |
    ForEach-Object { try { $_.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value } catch { try { $_.GetCurrentPattern([System.Windows.Automation.TextPattern]::Pattern).DocumentRange.GetText(-1) } catch { '' } } }) -join "`n" }

$zet = Start-Process "$FakeZet\zet.exe" -PassThru
$mcp = Start-Process $App -PassThru
try {
    $own = New-Object System.Windows.Automation.PropertyCondition($A::ProcessIdProperty, $mcp.Id)
    for ($i = 0; $i -lt 120 -and -not $script:win; $i++) {
        Start-Sleep -Milliseconds 250
        $script:win = $A::RootElement.FindAll('Children', $own) | Where-Object { $_.Current.Name -like 'AstroZET MCP*' } | Select-Object -First 1
    }
    if (-not $script:win) { throw "The window did not open; exited: $($mcp.HasExited)" }
    Find $win 'Остановить сервер' | Out-Null
    Picture '1-start'
    Click 'Подключить'
    Picture '2-attached'
    Tab 'Проверка ZET'
    Click 'Начать проверку'
    Start-Sleep 2
    Picture '3-check'
    [IO.File]::AppendAllText("$FakeZet\History.log", "two`r`n")
    [IO.File]::WriteAllText("$FakeZet\Wrk\Interp.html", 'x')
    Click 'Готово, закончить'
    Start-Sleep 2
    Picture '4-checked'
    $report = Report
    Set-Content "$Out\report.txt" $report -Encoding UTF8
    Tab 'Настройки'; Picture '5-settings'
    Tab 'OpenCode'
    Click 'Проверить связь'
    Start-Sleep 5
    Picture '6-opencode'
    foreach ($want in 'Интерпретация', '101', '9.99.9999', 'Interp.html new', 'first line same, last line changed') { if (-not $report.Contains($want)) { throw "The report lacks: $want" } }
    foreach ($secret in 'Иван', 'Тестов', 'Тайное', '1990') { if ($report.Contains($secret)) { throw "The report shows: $secret" } }

    $url = 'http://127.0.0.1:47810/mcp'
    $accept = @{ Accept = 'application/json, text/event-stream' }
    $body = '{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"t","version":"1"}}}'
    $answer = Invoke-WebRequest $url -Method Post -Body $body -ContentType application/json -Headers $accept -UseBasicParsing
    if (-not "$($answer.Content)".Contains('serverInfo')) { throw 'The server does not answer.' }

    # a token typed in the settings: the server restarts and asks for it
    Tab 'Настройки'
    (Find $win 'Токен').GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue('window-test')
    Click 'Применить'
    Start-Sleep 5
    Picture '7-token'
    $status = 0
    try { Invoke-WebRequest $url -Method Post -Body $body -ContentType application/json -Headers $accept -UseBasicParsing | Out-Null } catch { $status = [int]$_.Exception.Response.StatusCode }
    if ($status -ne 401) { throw "Without the token: $status instead of 401" }
    $accept.Authorization = 'Bearer window-test'
    $answer = Invoke-WebRequest $url -Method Post -Body $body -ContentType application/json -Headers $accept -UseBasicParsing
    if ($answer.Headers['Mcp-Session-Id']) { $accept['Mcp-Session-Id'] = "$($answer.Headers['Mcp-Session-Id'])" }

    # a change waits for the user's answer
    $database = "$FakeZet\DBase\Test.zbs"
    foreach ($button in 'No', 'Yes') {
        $job = Start-Job -ArgumentList $url, $accept {
            param($url, $headers)
            $call = '{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"zet_add_record","arguments":{"database":"Test","name":"Test Person","date":"1.02.1990","time":"10:00","offset":"+3","place":"Moscow","latitude":55.75,"longitude":37.6,"sex":"male"}}}'
            (Invoke-WebRequest $url -Method Post -Body $call -ContentType application/json -Headers $headers -UseBasicParsing).Content
        }
        $question = Find $win 'Добавить запись?'
        if ((Get-Item $database).Length -ne 0) { throw 'The record was written before the answer.' }
        Picture "8-question-$button"
        # buttons of a system message box have no InvokePattern here: BM_CLICK
        if (-not [Test.Win]::PostMessage([IntPtr](Find $question $button).Current.NativeWindowHandle, 0xF5, [IntPtr]::Zero, [IntPtr]::Zero)) { throw 'The answer was not sent.' }
        $result = "$($job | Wait-Job -Timeout 30 | Receive-Job)"
        "answer ${button}: $result"
        if (($button -eq 'No') -ne $result.Contains('refused')) { throw 'Wrong result of the question.' }
    }
    if ((Get-Item $database).Length -eq 0) { throw 'The record was not written.' }
    Tab 'Журнал'; Picture '9-log'
    $log = Get-Content "$settings\logs\*.log" -Raw -Encoding UTF8
    if (-not $log.Contains('zet_add_record')) { throw 'The log file lacks the call.' }
    if ($log.Contains('Test Person') -or $log.Contains('window-test')) { throw 'The log file shows personal data or the token.' }
    'Window test passed.'
}
catch {
    if ($script:win) { try { Picture 'failure' } catch { } }
    throw
}
finally {
    Stop-Process -Id $zet.Id, $mcp.Id -Force -ErrorAction SilentlyContinue
}
