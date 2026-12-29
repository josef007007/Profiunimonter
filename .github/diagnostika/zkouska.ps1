$base = 'http://10.0.2.2:8123'
while (-not (Get-Process explorer -ErrorAction SilentlyContinue)) { Start-Sleep 2 }; Start-Sleep 30
try {
    & C:\zkouska\nalezy.ps1 -Out C:\zkouska\nalezy.txt *> C:\zkouska\chyby.log
    foreach ($f in 'nalezy.txt') { Invoke-RestMethod "$base/soubor/$f" -Method Put -InFile C:\zkouska\$f | Out-Null }
    Invoke-RestMethod "$base/konec/ok" -Method Put -Body ok | Out-Null
} catch { Invoke-RestMethod "$base/konec/chyba" -Method Put -Body "$_" | Out-Null }
