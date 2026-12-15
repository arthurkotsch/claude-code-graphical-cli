# Erzeugt Beispieldaten (drei erfundene Konten, Projekte, Nutzung, Limits) in einem Ordner.
# Start der App damit, z. B. für Screenshots:
#   .\Tools\make-demo-data.ps1 -Root C:\ccgui-demo
#   $env:CCGUI_DEMO_DIR = 'C:\ccgui-demo'; .\dist\ClaudeCodeGraphicalCLI.exe
# Es werden keine echten Konten, Mails oder Verläufe gelesen oder geschrieben.
param([string]$Root = 'C:\ccgui-demo')

$ErrorActionPreference = 'Stop'
$rnd = [System.Random]::new(42)
$utf8 = New-Object System.Text.UTF8Encoding $false
function Save($path, $text) { New-Item -ItemType Directory -Force -Path (Split-Path $path) | Out-Null; [IO.File]::WriteAllText($path, $text, $utf8) }

if (Test-Path $Root) { Remove-Item $Root -Recurse -Force }
$home1 = Join-Path $Root 'home'
$app = Join-Path $Root 'appdata'
$work = Join-Path $Root 'Projekte'

$accounts = @(
    @{ Id = 'demo0001'; Name = 'Privat';    Dir = '';                                     Color = '#D97757'; Mail = 'anna.beispiel@example.com'; Tier = 'default_claude_max_5x'; Type = 'max'; Pct5 = 34; Pct7 = 52; Scale = 1.0;
       Projects = @('webshop-relaunch', 'ios-habit-tracker', 'portfolio-seite') },
    @{ Id = 'demo0002'; Name = 'Agentur';   Dir = (Join-Path $home1 '.claude-agentur');   Color = '#B9825F'; Mail = 'team@agentur-beispiel.example'; Tier = 'default_claude_pro'; Type = 'pro'; Pct5 = 71; Pct7 = 38; Scale = 0.55;
       Projects = @('rechnungs-api', 'daten-pipeline') },
    @{ Id = 'demo0003'; Name = 'Forschung'; Dir = (Join-Path $home1 '.claude-forschung'); Color = '#8A7F73'; Mail = ''; Tier = ''; Type = ''; Pct5 = 0; Pct7 = 0; Scale = 0.0;
       Projects = @('bachelor-notizen') }
)
$models = @('claude-sonnet-5-5', 'claude-sonnet-5-5', 'claude-opus-5-5', 'claude-haiku-5-5')
$now = Get-Date
$epoch = [DateTimeOffset]::new($now.ToUniversalTime()).ToUnixTimeSeconds()

foreach ($a in $accounts) {
    $cfgDir = if ($a.Dir) { $a.Dir } else { Join-Path $home1 '.claude' }
    $jsonFile = if ($a.Dir) { Join-Path $cfgDir '.claude.json' } else { Join-Path $home1 '.claude.json' }
    New-Item -ItemType Directory -Force -Path $cfgDir | Out-Null
    foreach ($p in $a.Projects) { New-Item -ItemType Directory -Force -Path (Join-Path $work $p) | Out-Null }
    if (-not $a.Mail) { continue }

    Save $jsonFile ('{"oauthAccount":{"emailAddress":"' + $a.Mail + '"}}')
    Save (Join-Path $cfgDir '.credentials.json') ('{"claudeAiOauth":{"accessToken":"demo","subscriptionType":"' + $a.Type + '","rateLimitTier":"' + $a.Tier + '"}}')
    Save (Join-Path $app ('limits-' + $a.Id + '.json')) ('{"at":' + $epoch + ',"five_hour":{"pct":' + $a.Pct5 + ',"resets":' + ($epoch + 6300) + '},"seven_day":{"pct":' + $a.Pct7 + ',"resets":' + ($epoch + 3 * 86400 + 4000) + '}}')

    $wi = 0
    foreach ($p in $a.Projects) {
        $weight = 1.0 / (1 + $wi * 0.7); $wi++
        $cwd = (Join-Path $work $p).Replace('\', '\\')
        $slug = (Join-Path $work $p) -replace '[:\\/]', '-'
        for ($day = 0; $day -lt 34; $day++) {
            if ($rnd.NextDouble() -gt (0.55 * $weight + 0.25) -and $day -gt 0) { continue }
            $d = $now.Date.AddDays(-$day)
            $sb = New-Object Text.StringBuilder
            $n = [int](($rnd.Next(6, 40)) * $a.Scale * $weight) + 2
            for ($i = 0; $i -lt $n; $i++) {
                $t = $d.AddHours(8 + $rnd.NextDouble() * 10).ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ss.fffZ')
                if ($day -eq 0 -and $d.AddHours(9) -gt $now) { $t = $now.AddMinutes(-$rnd.Next(1, 300)).ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ss.fffZ') }
                $m = $models[$rnd.Next($models.Count)]
                $in = $rnd.Next(3, 60); $out = $rnd.Next(150, 2600)
                $cr = $rnd.Next(20000, 160000); $cc = $rnd.Next(500, 9000)
                $id = 'msg_' + [Guid]::NewGuid().ToString('N').Substring(0, 20)
                [void]$sb.AppendLine('{"type":"assistant","cwd":"' + $cwd + '","timestamp":"' + $t + '","message":{"id":"' + $id + '","role":"assistant","model":"' + $m + '","usage":{"input_tokens":' + $in + ',"output_tokens":' + $out + ',"cache_read_input_tokens":' + $cr + ',"cache_creation_input_tokens":' + $cc + '}}}')
            }
            $file = Join-Path $cfgDir ('projects\' + $slug + '\' + [Guid]::NewGuid().ToString() + '.jsonl')
            Save $file $sb.ToString()
            (Get-Item $file).LastWriteTime = $d.AddHours(18)
        }
    }
}

$cfg = [ordered]@{
    Accounts = @($accounts | ForEach-Object {
        [ordered]@{ Id = $_.Id; Name = $_.Name; Dir = $_.Dir; Color = $_.Color; Image = ''; Projects = @($_.Projects | ForEach-Object { Join-Path $work $_ }); Pinned = @(Join-Path $work $_.Projects[0]); Hidden = @() }
    })
    Last = 'demo0001'; Session = 'new'; Model = 'def'; Perm = 'def'; Terminal = 'ps'; ClaudePath = ''; PrivateLogin = $true
    Mode = 'wt'; Theme = 'dark'; ProbeOn = $false
}
Save (Join-Path $app 'config.json') ($cfg | ConvertTo-Json -Depth 6)
Write-Host "Beispieldaten in $Root"
