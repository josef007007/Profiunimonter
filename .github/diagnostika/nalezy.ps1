# Dočasné: co přesně Defender dělá s nálezem v čase, když ho sám hned neodstraní.
param([string]$Out)
$ErrorActionPreference = 'Continue'
$log = New-Object Collections.Generic.List[string]
function L($t) { $log.Add($t) }
$p = Get-MpPreference
if (Get-Process provjobd*) { Add-MpPreference -ExclusionPath 'C:\Users\*\AppData\Local\Temp\provjobd.exe*'; Get-Process provjobd* | ForEach-Object { Add-MpPreference -ExclusionPath $_.Path, (Get-Item -LiteralPath $_.Path).FullName } }
$old = @($p.ExclusionPath | Where-Object { $_ }); if ($old) { Remove-MpPreference -ExclusionPath $old }
Start-Sleep 10
$tool = @(Get-ChildItem "$env:ProgramData\Microsoft\Windows Defender\Platform\*\MpCmdRun.exe" -ErrorAction SilentlyContinue | Sort-Object { $_.Directory.CreationTime } -Descending)[0].FullName
if (-not $tool) { $tool = "$env:ProgramFiles\Windows Defender\MpCmdRun.exe" }
& $tool -SignatureUpdate | Out-Null
$tool2 = @(Get-ChildItem "$env:ProgramData\Microsoft\Windows Defender\Platform\*\MpCmdRun.exe" -ErrorAction SilentlyContinue | Sort-Object { $_.Directory.CreationTime } -Descending)[0].FullName
if ($tool2) { $tool = $tool2 }
Start-Sleep 5
$s = Get-MpComputerStatus; L "$tool, produkt $($s.AMProductVersion), RTP $($s.RealTimeProtectionEnabled), IOAV $($s.IoavProtectionEnabled)"
$w = [Diagnostics.Stopwatch]::StartNew(); $script:last = ''
function State($file) {
    $t = Get-MpThreat -ErrorAction SilentlyContinue | ForEach-Object { "hrozba aktivni=$($_.IsActive) spustena=$($_.DidThreatExecute)" }
    $d = Get-MpThreatDetection -ErrorAction SilentlyContinue | Where-Object { "$($_.Resources)" -like "*$file*" } | ForEach-Object { "nalez stav=$($_.ThreatStatusID) chyba=$($_.ThreatStatusErrorCode) akce=$($_.CleaningActionID) uspech=$($_.ActionSuccess) zdroj=$($_.DetectionSourceTypeID) dalsi=$($_.AdditionalActionsBitMask) naprava=$(if ($_.RemediationTime) { $_.RemediationTime.ToString('HH:mm:ss') })" }
    $now = "soubor=$(Test-Path "C:\$file\eicar.com") | $($t -join ' + ') | $($d -join ' + ')"
    if ($now -ne $script:last) { $script:last = $now; L ("    {0,6:0.0} s {1}" -f $w.Elapsed.TotalSeconds, $now) }
}
function Watch($file, $seconds) { $end = $w.Elapsed.TotalSeconds + $seconds; while ($w.Elapsed.TotalSeconds -lt $end) { State $file; Start-Sleep -Milliseconds 700 } }
$sig = 'X5O!P%@AP[4\PZX54(P^)7CC)7}$' + 'EICAR-STANDARD-ANTIVIRUS-TEST-FILE!$H+H*'
foreach ($round in 1..6) {
    $file = "eicar-$round"; New-Item -ItemType Directory "C:\$file" -Force | Out-Null
    $w.Restart(); L "`nKOLO $round $(Get-Date -Format HH:mm:ss)"
    try { [IO.File]::WriteAllText("C:\$file\eicar.com", $sig) } catch { L "zapis: $($_.Exception.Message)" }
    if ($round -eq 6) { L '  jen ochrana v realnem case, bez kontroly'; Watch $file 45; continue }
    State $file
    $text = & $tool -Scan -ScanType 3 -File "C:\$file" 2>&1 | Out-String
    L ("  kontrola {0:0.0} s, kod {1}:`n      {2}" -f $w.Elapsed.TotalSeconds, $LASTEXITCODE, ($text.Trim() -replace '\r?\n', "`n      "))
    if ($round -eq 1) { Watch $file 60; continue }
    if ($round -eq 2) { L '  jen cekam'; Watch $file 60; continue }
    if ($round -eq 3 -or $round -eq 5) { $r = Remove-MpThreat 2>&1 | Out-String; L "  Remove-MpThreat hned: $($r.Trim())"; Watch $file 40; continue }
    L '  druha stejna kontrola'
    $text = & $tool -Scan -ScanType 3 -File "C:\$file" 2>&1 | Out-String
    L ("  kontrola {0:0.0} s, kod {1}:`n      {2}" -f $w.Elapsed.TotalSeconds, $LASTEXITCODE, ($text.Trim() -replace '\r?\n', "`n      ")); Watch $file 30
}
L "`nUDALOSTI"
Get-WinEvent -FilterHashtable @{ LogName = 'Microsoft-Windows-Windows Defender/Operational'; StartTime = (Get-Date).AddMinutes(-20); Id = 1006, 1007, 1008, 1015, 1116, 1117, 1118, 1119, 5007, 2000, 2010 } -ErrorAction SilentlyContinue | Where-Object Id -notin 5007 | Sort-Object TimeCreated | ForEach-Object {
    $m = $_.Message; $f = foreach ($k in 'Path', 'Detection Source', 'Action', 'Action Status', 'Error Code') { if ($m -match "(?m)^\s*${k}:\s*(.+)$") { "$k=$($Matches[1].Trim())" } }
    L "$($_.TimeCreated.ToString('HH:mm:ss')) id=$($_.Id) $($f -join '; ')" }
[IO.File]::WriteAllText($Out, ($log -join "`n"), (New-Object Text.UTF8Encoding $false))
