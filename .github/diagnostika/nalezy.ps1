# Dočasné: co Windows vracejí při vytvoření bodu obnovení.
param([string]$Out)
$log = New-Object Collections.Generic.List[string]
$w = [Diagnostics.Stopwatch]::StartNew()
function L($t) { $log.Add(("{0,6:0.0} s {1}" -f $w.Elapsed.TotalSeconds, $t)) }
function Points($what) {
    try { $a = @(Get-WmiObject -Namespace root\default -Query $what -ErrorAction Stop); L "  $what => $($a.Count): $(($a | ForEach-Object { "$($_.SequenceNumber)|$($_.CreationTime)|$($_.Description)|$($_.EventType)|$($_.RestorePointType)" }) -join ' ; ')" }
    catch { L "  $what => CHYBA $($_.Exception.GetType().Name) $($_.Exception.Message)" }
}
function Settings { $k = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore' -ErrorAction SilentlyContinue; L "  registr: RPSessionInterval=$($k.RPSessionInterval) DisableSR=$($k.DisableSR) FirstRun=$($k.FirstRun) Frequency=$($k.SystemRestorePointCreationFrequency)" }
function Create($name) {
    try { $r = ([wmiclass]'\\.\root\default:SystemRestore').CreateRestorePoint($name, 12, 100); L "  CreateRestorePoint '$name' => $($r.ReturnValue)" }
    catch { L "  CreateRestorePoint '$name' => CHYBA $($_.Exception.Message)" }
}
L (Get-CimInstance Win32_OperatingSystem).Caption
L 'PRED ZAPNUTIM'; Settings; Points 'SELECT * FROM SystemRestore'; Create 'vypnuto'; Points 'SELECT CreationTime FROM SystemRestore'
L 'ZAPNUTI'; try { Enable-ComputerRestore -Drive 'C:\' -ErrorAction Stop; L '  zapnuto' } catch { L "  CHYBA $_" }
Settings; L "  $((vssadmin list shadowstorage | Out-String).Trim() -replace '\s+', ' ')"
Create 'prvni'
foreach ($i in 1..12) { Points 'SELECT CreationTime FROM SystemRestore'; if ($i -eq 1) { Points 'SELECT * FROM SystemRestore' }; Start-Sleep 3 }
Points 'SELECT * FROM SystemRestore'
Create 'druhy'; Points 'SELECT * FROM SystemRestore'
try { L "  Get-ComputerRestorePoint: $((Get-ComputerRestorePoint -ErrorAction Stop | Out-String).Trim() -replace '\s+', ' ')" } catch { L "  CHYBA $_" }
Settings; L "  $((vssadmin list shadowstorage | Out-String).Trim() -replace '\s+', ' ')"; L "  $((vssadmin list shadows | Out-String).Trim() -replace '\s+', ' ')"
Get-WinEvent -FilterHashtable @{ LogName = 'Application'; ProviderName = 'System Restore', 'VSS'; StartTime = (Get-Date).AddMinutes(-15) } -ErrorAction SilentlyContinue | Sort-Object TimeCreated | ForEach-Object { L "  udalost $($_.TimeCreated.ToString('HH:mm:ss')) $($_.ProviderName) $($_.Id) $(($_.Message -replace '\s+', ' ') | ForEach-Object { $_.Substring(0, [Math]::Min(250, $_.Length)) })" }
[IO.File]::WriteAllText($Out, ($log -join "`n"), (New-Object Text.UTF8Encoding $false))
