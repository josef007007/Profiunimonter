# Spustí se jednou po prvním přihlášení, ještě než Windows ukážou plochu. Zkouška začne až po restartu
# a běží na ploše uživatele s právy správce.
$ErrorActionPreference = 'Stop'
try {
    Expand-Archive "$PSScriptRoot\zkouska.zip" C:\zkouska -Force
    $action = New-ScheduledTaskAction -Execute powershell.exe -Argument '-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File C:\zkouska\zkouska.ps1'
    $who = New-ScheduledTaskPrincipal -UserId "$env:COMPUTERNAME\$env:USERNAME" -RunLevel Highest -LogonType Interactive
    $rules = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit ([TimeSpan]::Zero)
    $when = New-ScheduledTaskTrigger -AtLogOn
    Register-ScheduledTask -TaskName Zkouska -Action $action -Principal $who -Settings $rules -Trigger $when | Out-Null
    # České prostředí. Instalátor anglických Windows ho z Autounattend.xml nepřevezme.
    Set-Culture cs-CZ
    Set-WinSystemLocale cs-CZ
    Restart-Computer -Force
}
catch { Invoke-RestMethod "http://10.0.2.2:8123/konec/chyba" -Method Put -Body ([Text.Encoding]::UTF8.GetBytes("zacni.ps1: $_")) }
