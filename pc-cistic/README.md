# KlimaMonster Čistič PC

Aplikace pro Windows 10 a 11, která na jedno potvrzení vyčistí počítač, najde malware, odinstaluje
nepotřebné programy a zrychlí ho. Je to jeden soubor `KlimaMonsterCistic.exe`, nic se neinstaluje.

## Použití

1. Uložte si práci, zavřete prohlížeč a spusťte `KlimaMonsterCistic.exe`.
2. Windows se jednou zeptá na oprávnění správce. Potvrďte.
3. Projděte záložky a upravte, co se má provést. Rozumný výběr je předvyplněný.
4. Klikněte na **Spustit vše**. Od té chvíle se aplikace na nic neptá a na konci ukáže výsledek.

Soubor není digitálně podepsaný, takže Windows může ukázat modré okno „Systém Windows ochránil váš počítač“.
Pokračuje se přes **Další informace → Přesto spustit**. Trvale to odstraní jen placený podpisový certifikát.

## Co dělá

| Oblast | Co se provede |
| --- | --- |
| Čištění | dočasné soubory starší než 24 hodin, mezipaměť prohlížečů, hlášení o chybách starší než 7 dnů, položky v koši starší než 30 dnů, stažené aktualizace a staré součásti Windows |
| Malware | aktualizace databáze a kontrola programem Microsoft Defender včetně odstranění nálezů, potom druhá kontrola nástrojem MRT |
| Odinstalace | programy, které zaškrtnete, a předinstalované reklamní aplikace |
| Výkon | vypnutí zbytečných programů po startu, optimalizace disků (TRIM/defragmentace), napájení Vysoký výkon na stolních počítačích, volitelně vypnutí animací |
| Pravidelnost | volitelně samočinná údržba každou neděli, už bez dotazu na oprávnění |

Pokud má Defender nastavené výjimky, tedy složky, které nekontroluje, aplikace je ve výsledku vypíše.
Malware se mezi ně rád zapisuje sám, takže neznámé výjimky odeberte.

## Co nedělá

- Nemaže dokumenty, fotky, stažené soubory, hesla, historii ani cookies.
- Neodinstaluje běžný program, který jste nezaškrtli. Předvybrané jsou jen známé nevyžádané programy.
- Nečistí registr a „neuvolňuje RAM“. Zrychlení to nepřináší a čištění registru umí Windows poškodit.
- Nenahrazuje antivirus. Když počítač chrání jiný antivirus, Defender je vypnutý a úplnou kontrolu je potřeba spustit v něm.

## Vrácení změn

Tlačítko **Vrátit změny nastavení** obnoví programy po startu, napájení, vzhled a nastavení Defenderu.
Smazané soubory a odinstalované programy se nevrátí. Před prací aplikace navíc vytvoří bod obnovení,
pokud je ve Windows zapnutá Ochrana systému.

Zprávy o posledních 20 bězích jsou v `C:\Program Files\KlimaMonster\CisticPC\Zpravy`.

## Pro vývojáře

C# a WinForms pro .NET Framework 4.8, který je součástí Windows. Sestavení (funguje i na Linuxu):

```
dotnet build pc-cistic/src -c Release
```

Barvy a písma jsou v `src/Ui/Theme.cs`. Příšeru vystřihuje z návrhu polepu vozu `assets/priprav_priseru.py`,
logo, ikonu aplikace a obrázky úkonů kreslí `assets/vykresli.js`.

Workflow `.github/workflows/pc-cistic.yml` aplikaci sestaví a spustí naostro na jednorázových počítačích
s Windows Server a Windows 11. Workflow `pc-cistic-windows10.yml` nainstaluje zkušební Windows 10 do virtuálního
počítače, pustí v nich stejné testy a aplikaci jednou projde myší jako uživatel (`tests/win10`).

Testy, které skutečně mažou a odinstalovávají, se bez proměnné `KLIMAMONSTER_JEDNORAZOVY_POCITAC=1` přeskočí. Na vlastním počítači ji nenastavujte.
