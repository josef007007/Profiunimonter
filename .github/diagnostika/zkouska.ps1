# Dočasné: totéž zatížení bez aplikace, jen rychlá kontrola Microsoftu třikrát po sobě.
$base = 'http://10.0.2.2:8123'
while (-not (Get-Process explorer -ErrorAction SilentlyContinue)) { Start-Sleep 2 }; Start-Sleep 30
function Say($t) { Invoke-RestMethod "$base/zprava" -Method Put -Body ([Text.Encoding]::UTF8.GetBytes($t)) | Out-Null }
try {
    powercfg /change monitor-timeout-ac 0; powercfg /change standby-timeout-ac 0
    $tool = "$env:ProgramFiles\Windows Defender\MpCmdRun.exe"
    & $tool -SignatureUpdate | Out-Null; Say 'aktualizovano'
    foreach ($i in 1..3) { $w = [Diagnostics.Stopwatch]::StartNew(); & $tool -Scan -ScanType 1 | Out-Null; Say "kontrola $i skoncila za $([int]$w.Elapsed.TotalSeconds) s, kod $LASTEXITCODE" }
    Invoke-RestMethod "$base/konec/ok" -Method Put -Body ok | Out-Null
} catch { Invoke-RestMethod "$base/konec/chyba" -Method Put -Body "$_" | Out-Null }
