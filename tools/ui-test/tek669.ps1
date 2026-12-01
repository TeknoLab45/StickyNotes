# TEK-669: canlı liste görünümü, Tab girintisi ayarı, başlık sağ tuş menüsü.
# Ortam: APP_EXE, DATA_DIR, SHOT_DIR, TOOLS_DIR. Çalıştırma: ui.ps1 + lib150.ps1 + bu dosya (UTF-8) birlikte yüklenir.
Remove-Item $env:DATA_DIR -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force $env:SHOT_DIR | Out-Null
Start-App

$script:fail = 0
function Seed($opt) {
    Start-Sleep -Milliseconds 1200   # kayıt gecikmesi 500 ms
    (& dotnet run --no-build --project (Join-Path $env:TOOLS_DIR "..\seed") -- $opt $env:DATA_DIR) -join "`n"
}
function Note-Content { Seed "--content" | ConvertFrom-Json }
function Text { (Note-Content).text }
function Check($name, $ok, $detail) {
    if ($ok) { "GECTI  $name" } else { $script:fail++; "KALDI  $name :: $detail" }
}
function Esc-Show($s) { "$s" -replace "`r", '\r' -replace "`n", '\n' -replace "`t", '\t' }
function Expect($name, $exp) { $t = Text; Check $name ($t -ceq $exp) ("gelen=[" + (Esc-Show $t) + "] beklenen=[" + (Esc-Show $exp) + "]") }
function Keys($k) { [System.Windows.Forms.SendKeys]::SendWait($k); Start-Sleep -Milliseconds 300 }
function The-Note { @(Note-Windows)[0] }
function Focus-Editor {
    $te = Find-Id (The-Note) "TextEditor"
    $r = $te.Current.BoundingRectangle
    MClick ([int]($r.X + $r.Width - 40)) ([int]($r.Y + $r.Height - 40)); Start-Sleep -Milliseconds 300
}
function Reset-Editor { Focus-Editor; Keys "^a"; Keys "{DEL}" }
function Any-Id($id) {
    $c = New-Object System.Windows.Automation.PropertyCondition($AE::AutomationIdProperty, $id)
    foreach ($w in Get-AppWindows) {
        if ($w.Current.AutomationId -eq $id) { return $w }
        $e = $w.FindFirst($TS::Descendants, $c); if ($e) { return $e }
    }
    $null
}
function Click-El($el, [switch]$Right) { $c = Center $el; MClick $c[0] $c[1] -Right:$Right; Start-Sleep -Milliseconds 600 }
function Open-Menu($note) { Click-El (Find-Id $note "StripTitle") -Right }
function Menu-Click($id) { $e = Any-Id $id; if (-not $e) { throw "menu yok: $id" }; Click-El $e; Start-Sleep -Milliseconds 700 }
function Shot-Note($name) { CropEl $name (The-Note) 0 0 }

# ---------- 1) Başlık şeridi: yalnızca X ----------
$n = The-Note
$extra = @("ColorButton", "NewNoteButton", "CollapseButton", "DeleteButton") | Where-Object { Find-Id $n $_ }
Check "seritte yalnizca X" ((-not $extra) -and (Find-Id $n "HideButton")) "fazla: $extra"

# ---------- 2) Liste ----------
Reset-Editor
Keys "- not1"; Keys "{ENTER}"; Keys "not1"
Expect "- + bosluk liste" "- not1`n- not1"
Shot-Note "tek669-01-liste-basit"
Keys "{ENTER}"; Keys "{TAB}"; Keys "alt"; Keys "{ENTER}"; Keys "{TAB}"; Keys "alt alt"
Expect "Tab seviye indirir" "- not1`n- not1`n  - alt`n    - alt alt"
Keys "{ENTER}"; Keys "+{TAB}"; Keys "geri"
Expect "Shift+Tab seviye cikarir" "- not1`n- not1`n  - alt`n    - alt alt`n  - geri"
Keys "{ENTER}"; Keys "{ENTER}"; Keys "{ENTER}"; Keys "duz"
Expect "bos maddede Enter listeden cikar" "- not1`n- not1`n  - alt`n    - alt alt`n  - geri`nduz"
Keys "{ENTER}"; Keys "1. bir"; Keys "{ENTER}"; Keys "iki"; Keys "{ENTER}"; Keys "{TAB}"; Keys "ic"
Expect "numarali liste" "- not1`n- not1`n  - alt`n    - alt alt`n  - geri`nduz`n1. bir`n2. iki`n   1. ic"
Shot-Note "tek669-02-liste-seviyeli"

Reset-Editor
Keys "1. a"; Keys "{ENTER}"; Keys "c"; Keys "{UP}"; Keys "{END}"; Keys "{ENTER}"; Keys "b"
Expect "araya madde: numaralar kayar" "1. a`n2. b`n3. c"

# dönüşümden hemen sonra geri alma
Reset-Editor
Keys "- "; Shot-Note "tek669-03-donusum"
Keys "{BS}"; Shot-Note "tek669-04-donusum-geri"
Keys "x"
Expect "donusum + Backspace: yazilan '- ' kalir" "- x"
Reset-Editor
Keys "- "; Keys "^z"; Keys "y"
Expect "donusum + Ctrl+Z" "- y"
Reset-Editor
Keys "- "; Keys "{BS}"; Keys "{BS}"; Keys "z"
Expect "geri alinan '- ' normal silinir" "-z"
Reset-Editor
Keys "- a"; Keys "{ENTER}"; Keys "b"; Keys "^z"; Keys "^y"
Expect "listede Ctrl+Z / Ctrl+Y" "- a`n- b"
Keys "^z"; Keys "^z"
Expect "listede iki geri alma" "- a"

# sınır tuşları
Reset-Editor
Keys "- a"; Keys "{ENTER}"; Keys "b"; Keys "{HOME}"; Keys "{BS}"
Expect "madde basinda Backspace imi kaldirir" "- a`nb"
Keys "{BS}"
Expect "duz satir ustteki maddeye katilir" "- ab"
Reset-Editor
Keys "- a"; Keys "{ENTER}"; Keys "b"; Keys "{UP}"; Keys "{END}"; Keys "{DEL}"
Expect "satir sonunda Delete maddeleri birlestirir" "- ab"
Reset-Editor
Keys "- abc"; Keys "{ENTER}"; Keys "def"; Keys "^{HOME}"; Keys "{RIGHT}"; Keys "+{DOWN}"; Keys "Z"
Expect "cok satirli secimin uzerine yazma" "- aZef"
Keys "^a"; Keys "{DEL}"
Expect "Ctrl+A Del bosaltir" ""
Keys "- sut"; Keys "{BS}{BS}{BS}"; Keys "bal"
Expect "madde metnini silmek maddeyi korur" "- bal"
Keys "{ENTER}"; Keys "{[} {]} gorev"; Keys "{ENTER}"; Keys "yeni"
Expect "gorev satiri bozulmaz" "- bal`n- [ ] gorev`n- [ ] yeni"

# kalın modu ve çok satırlı kalın
Reset-Editor
Keys "- a"; Keys "{ENTER}"; Keys "b"; Keys "^a"; Keys "^b"
$c = Note-Content
Check "listede tumunu kalin" ((@($c.marks).Count -eq 2) -and $c.text -eq "- a`n- b") (($c | ConvertTo-Json -Compress -Depth 4))
Keys "^a"; Keys "^b"
$c = Note-Content
Check "listede kalini kaldir" (-not $c.marks) (($c | ConvertTo-Json -Compress -Depth 4))

# kopyala / kes / yapıştır
Reset-Editor
Keys "- a"; Keys "{ENTER}"; Keys "{TAB}"; Keys "b"; Keys "^a"; Set-Clipboard -Value "bos"; Keys "^c"; Start-Sleep 1
$clip = (Get-Clipboard -Raw)
Check "kopyalamada Markdown korunur" ($clip -ceq "- a`r`n  - b") (Esc-Show $clip)
Keys "{DEL}"; Keys "^v"
Expect "yapistirmada liste korunur" "- a`n  - b"
Keys "^a"; Keys "^x"; Start-Sleep 1
Expect "kes: not bosalir" ""
Keys "- "; Keys "^+v"
Expect "bos maddeye liste yapistirma imi ikilemez" "- a`n  - b"

# aç-kaydet döngüsü
$sample = "- a`n    - dort bosluk`n* yildiz`n+ arti`n1. x`n1. y`n5) z`n- [x] bitti`n- [ ] acik`n-   uc bosluk`n- `nduz metin`n`ttab"
Reset-Editor
Set-Clipboard -Value ($sample -replace "`n", "`r`n"); Keys "^v"
Expect "ornek icerik" $sample
$before = Seed "--edited"
Start-App
Shot-Note "tek669-05-yeniden-acilis"
$r = (The-Note).Current.BoundingRectangle
Focus-Editor; Keys "^{HOME}"; Keys "{DOWN}{DOWN}{END}"
Start-Sleep 1
$after = Seed "--edited"
Check "ac-gez: edited_at degismez" ($before -eq $after) "$before -> $after"
Expect "ac-kaydet: metin ayni" $sample
Keys "^{END}"; Keys "!"
Expect "duzenlemeden sonra diger satirlar ayni" "$sample!"

# ---------- 3) Tab ----------
Reset-Editor
Keys "{TAB}x"
Expect "varsayilan Tab 4 bosluk" "    x"
Keys "+{TAB}"
Expect "Shift+Tab duz satirda geri alir" "x"
Reset-Editor
Keys "a{TAB}b{ENTER}{TAB}c{ENTER}{TAB}{TAB}d"
Shot-Note "tek669-06-tab-4"
Open-Menu (The-Note); Menu-Click "MenuSettings"
$combo = Any-Id "TabWidthCombo"
Check "ayarlarda Tab girintisi" ([bool]$combo) "TabWidthCombo yok"
$combo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand(); Start-Sleep 1
$set = Any-Id "CloseSettingsButton"
Shot "tek669-07-tab-ayari"
$cond = New-Object System.Windows.Automation.PropertyCondition($AE::NameProperty, "8 boşluk")
$item = $combo.FindFirst($TS::Descendants, $cond)
if (-not $item) { $item = $AE::RootElement.FindFirst($TS::Descendants, $cond) }
$item.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select(); Start-Sleep -Milliseconds 500
$combo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse(); Start-Sleep -Milliseconds 500
$settingsWin = Get-AppWindows | Where-Object { $_.Current.Name -eq "Sticky Notes - Ayarlar" } | Select-Object -First 1
CropEl "tek669-08-tab-ayari-8" $settingsWin
Click-Id $settingsWin "CloseSettingsButton"; Start-Sleep 1
Reset-Editor
Keys "{TAB}x"
Expect "acik nota 8 bosluk uygulanir" "        x"
Start-App
Reset-Editor
Keys "{TAB}y"
Expect "ayar yeniden acilista kalici" "        y"
Reset-Editor
Keys "- a{ENTER}{TAB}b"
Expect "Tab ayari liste girintisini etkilemez" "- a`n  - b"

# ---------- 4) Sağ tuş menüsü ----------
Open-Menu (The-Note)
$missing = @("MenuColor", "MenuNewNote", "MenuDeleteNote", "MenuHideNote", "MenuSettings", "MenuCollapse") | Where-Object { -not (Any-Id $_) }
Check "menu maddeleri" (-not $missing) "eksik: $missing"
Shot "tek669-09-sag-tik-menu"
Click-El (Any-Id "MenuColor"); Start-Sleep 1
Check "renk alt menusu: opaklik ve varsayilan" ((Any-Id "OpacityMenu") -and (Any-Id "MakeDefaultMenu")) "yok"
Shot "tek669-10-renk-alt-menu"
$green = $AE::RootElement.FindFirst($TS::Descendants, (New-Object System.Windows.Automation.PropertyCondition($AE::NameProperty, "Yeşil")))
if ($green) { Click-El $green }
$d = Seed "--dump"
Check "menuden renk degisir" ($d -match "\| green \|") $d

Open-Menu (The-Note); Menu-Click "MenuCollapse"
$h = (The-Note).Current.BoundingRectangle.Height
Check "menuden daraltma" ($h -lt 80) "yukseklik=$h"
Open-Menu (The-Note)
Check "daraltilmis notta menu" ([bool](Any-Id "MenuNewNote")) "menu yok"
Shot "tek669-11-daraltilmis-menu"
Keys "{ESC}"
Click-El (Find-Id (The-Note) "StripTitle"); Keys "{F2}"; Keys "Baslik"; Keys "{ENTER}"
$c = Note-Content
Check "daraltilmis notta F2" ($c.title -eq "Baslik") "title=$($c.title)"
Open-Menu (The-Note); Menu-Click "MenuCollapse"
$h = (The-Note).Current.BoundingRectangle.Height
Check "menuden genisletme" ($h -gt 120) "yukseklik=$h"
$c0 = Center (Find-Id (The-Note) "StripTitle")
MClick $c0[0] $c0[1] -Double; Start-Sleep 1
$h = (The-Note).Current.BoundingRectangle.Height
Check "cift tik daraltir" ($h -lt 80) "yukseklik=$h"
$c0 = Center (Find-Id (The-Note) "StripTitle")
Start-Sleep 1; MClick $c0[0] $c0[1] -Double; Start-Sleep 1
$r0 = (The-Note).Current.BoundingRectangle
$c0 = Center (Find-Id (The-Note) "StripTitle")
DragMouse $c0[0] $c0[1] ($c0[0] + 200) ($c0[1] + 80)
$r1 = (The-Note).Current.BoundingRectangle
Check "surukleme" ($r1.X - $r0.X -gt 150) "$($r0.X) -> $($r1.X)"

Open-Menu (The-Note); Menu-Click "MenuNewNote"; Start-Sleep 1
Check "menuden yeni not" (@(Note-Windows).Count -eq 2) "pencere=$(@(Note-Windows).Count)"
Open-Menu (The-Note); Menu-Click "MenuHideNote"
Check "menuden gizle" (@(Note-Windows).Count -eq 1) "pencere=$(@(Note-Windows).Count)"
Click-Id (The-Note) "HideButton"; Start-Sleep 1
Check "X notu gizler" (@(Note-Windows).Count -eq 0) "pencere=$(@(Note-Windows).Count)"
$d = Seed "--dump"
Check "gizlenen notlar silinmez" (@($d -split "`n" | Where-Object { $_ -match "open=0" }).Count -eq 2) $d
Start-App "" ; Get-Process StickyNotes | Stop-Process -Force
Remove-Item $env:DATA_DIR -Recurse -Force
Start-App
Open-Menu (The-Note); Menu-Click "MenuNewNote"; Start-Sleep 1
Open-Menu (The-Note); Menu-Click "MenuDeleteNote"
$d = Seed "--dump"
Check "menuden sil" ((@(Note-Windows).Count -eq 1) -and (@($d -split "`n" | Where-Object { $_ -match "^\w{6} \|" }).Count -eq 1)) $d

Get-Process StickyNotes -ErrorAction SilentlyContinue | Stop-Process -Force
"KALAN HATA: $script:fail"
