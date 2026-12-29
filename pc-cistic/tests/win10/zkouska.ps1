# Zkouška uvnitř virtuálních Windows 10. Hostitel (pocitac.py) na požádání fotí obrazovku, píše a kliká.
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$base = 'http://10.0.2.2:8123'
$part = (Get-Content C:\zkouska\cast.txt -Raw).Trim()

function Host-Do($path) { Invoke-RestMethod "$base/$path" -TimeoutSec 60 | Out-Null }
function Send-Text($name, $text) { Invoke-RestMethod "$base/soubor/$name" -Method Put -Body ([Text.Encoding]::UTF8.GetBytes($text)) | Out-Null }
function Send-File($file) { Invoke-RestMethod "$base/soubor/$([Uri]::EscapeDataString((Split-Path $file -Leaf)))" -Method Put -InFile $file | Out-Null }
function Say($text) { Invoke-RestMethod "$base/zprava" -Method Put -Body ([Text.Encoding]::UTF8.GetBytes($text)) | Out-Null }
function Photo($name) { Host-Do "snimek/$name" }

function Describe {
    $os = Get-CimInstance Win32_OperatingSystem
    $version = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion'
    $net = (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full').Release
    $defender = Get-MpComputerStatus
    @(
        "$($os.Caption) $($version.DisplayVersion), sestavení $($version.CurrentBuild).$($version.UBR), .NET $net"
        "Uživatel: $env:USERNAME, profil $env:USERPROFILE, jazyk $((Get-Culture).Name), konzole $([Console]::OutputEncoding.CodePage)"
        "UAC: $((Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System').EnableLUA)"
        "Defender: běží $($defender.AntivirusEnabled), ochrana v reálném čase $($defender.RealTimeProtectionEnabled), verze $($defender.AMProductVersion), databáze $($defender.AntivirusSignatureLastUpdated)"
        "Výjimky Defenderu: $((Get-MpPreference).ExclusionPath -join ', ')"
        "Disk: $(Get-PhysicalDisk | ForEach-Object { "$($_.FriendlyName) $($_.MediaType) $([int]($_.Size / 1GB)) GB" })"
        "Napájení: $(powercfg /getactivescheme)"
    ) -join "`n"
}

function Install-Programs {
    Start-Process C:\zkouska\7zip.exe /S -Wait
    Start-Process msiexec '/i C:\zkouska\putty.msi /qn' -Wait
}

function Run-Tests {
    $env:KLIMAMONSTER_JEDNORAZOVY_POCITAC = '1'
    $env:KLIMAMONSTER_ZAZNAMY = 'C:\zkouska\zaznamy'
    $env:KLIMAMONSTER_SNIMKY = 'C:\zkouska\snimky'
    $class = 'KlimaMonsterCistic.Tests.RealWindowsTests'
    $filter = switch ($part) {
        'malware' { '-method', "$class.DefenderFindsAndRemovesTestVirus" }
        'cely-beh' { '-method', "$class.WholePlanRunsUnattended" }
        default { '-nomethod', "$class.DefenderFindsAndRemovesTestVirus", '-nomethod', "$class.WholePlanRunsUnattended" }
    }
    if ($part -eq 'cely-beh') { Enable-ComputerRestore -Drive 'C:\' }
    if ($part -eq 'ostatni') { Install-Programs }
    & C:\zkouska\xunit\xunit.console.exe C:\zkouska\testy\KlimaMonsterCistic.Tests.dll -noshadow -xml C:\zkouska\testy.xml @filter | Out-Null
    foreach ($file in Get-ChildItem C:\zkouska\testy.xml, C:\zkouska\zaznamy\*, C:\zkouska\snimky\* -ErrorAction SilentlyContinue) { Send-File $file.FullName }
}

# --- Skutečná aplikace tak, jak ji spustí člověk: Win+R, SmartScreen, jedno potvrzení oprávnění, klikání myší.

$desktop = $null
function Find-Element($name, $seconds) {
    $match = New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::NameProperty), $name
    for ($until = (Get-Date).AddSeconds($seconds); (Get-Date) -lt $until; Start-Sleep -Milliseconds 700) {
        # Hledá se jen v oknech, která patří zkoušce, prohledávat celou plochu je pomalé.
        foreach ($window in $desktop.FindAll('Children', [Windows.Automation.Condition]::TrueCondition)) {
            try {
                if ($window.Current.ClassName -in 'Shell_TrayWnd', 'Progman', 'WorkerW') { continue }
                foreach ($found in $window.FindAll('Descendants', $match)) {
                    if ($found.Current.IsEnabled -and -not $found.Current.IsOffscreen) { return $found }
                }
            }
            catch [Windows.Automation.ElementNotAvailableException] { }
        }
    }
}
function Click-Element($element) {
    $r = $element.Current.BoundingRectangle
    Host-Do "klik/$([int]($r.X + $r.Width / 2))/$([int]($r.Y + $r.Height / 2))/$([int]$screen.Width)/$([int]$screen.Height)"
    Start-Sleep 2
}
function Click-Name($name, $seconds) {
    $element = Find-Element $name $seconds
    if (-not $element) { Photo "chybi-$($name -replace '\W', '')"; throw "Na obrazovce není: $name" }
    Click-Element $element
}

function Run-App {
    Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Windows.Forms
    $script:desktop = [Windows.Automation.AutomationElement]::RootElement
    $script:screen = [Windows.Forms.Screen]::PrimaryScreen.Bounds
    Install-Programs
    # Něco ke smazání, ať je na výsledku vidět práce: starý dočasný soubor smí zmizet, čerstvý musí zůstat.
    $old = "$env:TEMP\stary.tmp"; $new = "$env:TEMP\novy.tmp"
    [IO.File]::WriteAllBytes($old, (New-Object byte[] 50MB)); [IO.File]::WriteAllBytes($new, (New-Object byte[] 1MB))
    foreach ($p in 'CreationTime', 'LastWriteTime', 'LastAccessTime') { (Get-Item $old).$p = (Get-Date).AddDays(-10) }
    # Soubor označený jako stažený z internetu: Windows na něj reagují stejně jako u uživatele.
    Copy-Item C:\zkouska\KlimaMonsterCistic.exe C:\Users\Public\cistic.exe
    Set-Content C:\Users\Public\cistic.exe -Stream Zone.Identifier -Value "[ZoneTransfer]`r`nZoneId=3"

    Host-Do 'klavesy/esc'; Host-Do 'klavesy/meta_l-r'; Start-Sleep 3
    Host-Do 'text/c%3A%5Cusers%5Cpublic%5Ccistic.exe'; Start-Sleep 1
    Host-Do 'klavesy/ret'; Start-Sleep 8
    Photo '01-po-spusteni'
    $more = Find-Element 'More info' 6
    if ($more) { Click-Element $more; Photo '02-smartscreen'; Click-Name 'Run anyway' 10; Start-Sleep 6 }
    Photo '03-opravneni'
    Host-Do 'klavesy/alt-y'; Start-Sleep 5

    $watch = [Diagnostics.Stopwatch]::StartNew()
    $start = Find-Element 'Spustit vše' 120
    if (-not $start) { Photo 'okno-chybi'; throw 'Okno aplikace se neotevřelo.' }
    Say "Okno je připravené za $([int]$watch.Elapsed.TotalSeconds) s."
    Photo '04-okno'
    foreach ($tab in 'Programy', 'Aplikace Windows', 'Po startu') {
        $pill = 0..30 | ForEach-Object { Find-Element "$tab ($_)" 0.1 } | Select-Object -First 1
        if (-not $pill) { throw "Chybí karta $tab." }
        Click-Element $pill
        Photo "05-$($tab -replace ' ', '-')"
    }
    Click-Name 'Spustit vše' 5
    Photo '06-prubeh'
    Start-Sleep 60
    Photo '07-prubeh-po-minute'
    if (-not (Find-Element 'Zavřít' 3000)) { throw 'Čištění nedoběhlo.' }
    Say "Čištění doběhlo za $([int]$watch.Elapsed.TotalSeconds) s."
    Photo '08-vysledek'
    Get-ChildItem 'C:\Program Files\KlimaMonster\CisticPC\Zpravy\*.txt' | ForEach-Object { Send-Text 'zprava-aplikace.txt' (Get-Content $_.FullName -Raw -Encoding UTF8) }
    if (Test-Path $old) { throw 'Starý dočasný soubor nezmizel.' }
    if (-not (Test-Path $new)) { throw 'Čerstvý dočasný soubor zmizel.' }
    Click-Name 'Vrátit nastavení' 10
    Photo '09-vraceni'
    Click-Name 'Yes' 10
    Start-Sleep 5
    Photo '10-vraceno'
    Click-Name 'OK' 30
    Click-Name 'Zavřít' 10
    Start-Sleep 3
    if (Get-Process cistic -ErrorAction SilentlyContinue) { throw 'Aplikace se nezavřela.' }
}

try {
    # Po přihlášení chvíli trvá, než Windows ukážou plochu a rozběhnou služby.
    while (-not (Get-Process explorer -ErrorAction SilentlyContinue)) { Start-Sleep 2 }
    Start-Sleep 30
    powercfg /change monitor-timeout-ac 0; powercfg /change standby-timeout-ac 0
    Send-Text 'pocitac.txt' (Describe)
    Photo '00-plocha'
    if ($part -eq 'aplikace') { Run-App } else { Run-Tests }
    Invoke-RestMethod "$base/konec/ok" -Method Put -Body 'ok' | Out-Null
}
catch { Invoke-RestMethod "$base/konec/chyba" -Method Put -Body ([Text.Encoding]::UTF8.GetBytes("$_`n$($_.ScriptStackTrace)")) | Out-Null }
