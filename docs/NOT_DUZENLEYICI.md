# Not düzenleyici: başlık, liste görünümü, Tab, kalın modu, yapıştırma (TEK-467 0.4.0, TEK-669 0.5.0)

## Kararlar

| Konu | Karar | Neden |
|---|---|---|
| Not içeriği | Markdown olarak **saklanır**; liste satırları ekranda görsel madde imli çizilir (0.5.0) | Kullanıcı Multica mesaj editörü gibi görünmesini istedi; Memos ile metin aynı kalır |
| Başlık | Ayrı alan (`content` JSON `title`), Memos'ta ilk satır **`# Başlık`** | Düz ilk satır olsaydı Memos'tan geri okurken başlık ile içeriğin ilk satırı ayırt edilemezdi |
| Başlıksız not | Şeritte ve Explorer'da oluşturma tarihi (`dd.MM.yyyy HH:mm`); Memos'a tarih **yazılmaz** | Memos'tan gelen not değişmeden kalır |
| Liste modu | Kaldırıldı; eski checklist notları `- [ ]` / `- [x]` metnine çevrilir | Tek düzenleyici |

## Başlık
- **F2** (not penceresi odaktayken, daraltılmışken de): şeritte başlık kutusu açılır. Enter ya da odağın başka yere geçmesi kaydeder, Esc vazgeçer, boş bırakmak başlığı kaldırır. Salt okunur notta çalışmaz.
- Memos → yerel: memonun ilk satırı `# X` ise başlık `X`, kalanı içerik. `##`, `#etiket` ya da sonraki satırlardaki başlıklar içerik sayılır.
- Yerel → Memos: başlık varsa `# Başlık` + içerik.
- Memos'tan gelen başlıksız notun tarihi memonun `createTime` değeridir (`notes.created_at`). Eski sürümün çektiği notlarda sonraki eşitlemede doldurulur.
- Çakışma kopyasında etiket başlıklı notta başlığa eklenir.

## Listeler (0.5.0)
- Satır başında `- `, `* `, `+ `, `1. `, `1) ` + boşluk → satır hemen listeye dönüşür. Hemen ardından **Backspace** ya da **Ctrl+Z** yazılan `- ` metnini geri getirir (not kaydedilip yeniden açılınca yine liste görünür; saklanan metin aynı).
- **Enter** yeni madde açar (numara artar, sonraki numaralar kayar). Boş maddede Enter: iç düzeydeyse bir düzey dışarı, en dıştaysa listeden çıkar.
- **Tab / Shift+Tab** seviye değiştirir (bullet 2, `1. ` 3 boşluk; CommonMark iç içe liste kuralı). Madde başında **Backspace** bir düzey dışarı alır, en dışta imi kaldırır.
- **Kopyalama/kesme** ve düz metin yapıştırma Markdown işaretlerini korur. Ctrl+V de liste satırlarını liste olarak gösterir.
- Görev satırları (`- [ ] `, `- [x] `) madde imi + `[ ]` / `[x]` metni olarak görünür; saklanan metin değişmez.
- Numaralar ekranda Markdown gibi ilk numaradan sırayla gösterilir (`1. 1.` → 1, 2); kaynak metin yalnızca Enter/Tab ile düzenlenince yeniden numaralanır. `1)` ekranda `1.` görünür.
- Aç-kaydet metni değiştirmez; yalnızca açıp gezmek `edited_at` değerini oynatmaz.
- Kod: `Core/MarkdownList.cs` (saf mantık), `App/RichTextMapper.cs` (her liste satırı tek maddeli bir WPF `List`; gizli işaret paragrafın `Tag`'inde), `NoteWindow.xaml.cs` (tuşlar, pano).
- RichTextBox yazılan karakterleri kuyrukta tutar; Boşluk/Enter/Tab öncesi kuyruk WPF'in iç metodu `TextEditorTyping._FlushPendingInputItems` ile boşaltılır (yansıma). .NET yükseltmesinde `tek669.ps1` koşulmalı; metot kaybolursa `app.log`'a yazılır.

## Tab girintisi (0.5.0)
- Liste dışında Tab, Ayarlar → **Tab girintisi** kadar (2 / 4 / 8, varsayılan 4) **boşluk** yazar; Shift+Tab satır başından o kadar boşluk ya da bir sekme siler. Ayar `settings.tab_width`, açık notlara anında uygulanır.
- Neden sekme karakteri değil: WPF RichTextBox sekme durağı genişliğini ayarlatmıyor.
- Önceden yazılmış sekme karakterleri değiştirilmez, eski genişliğiyle görünür. Ayarı değiştirmek var olan metni değiştirmez.
- Memos/CommonMark satır başındaki 4+ boşluğu kod bloğu sayar (eski sekme karakterinde de böyleydi).

## Başlık şeridi (0.5.0)
- Şeritte yalnızca **X** (notu gizler; kilit simgesi salt okunur notta kalır).
- Başlığa **sağ tuş**: Renk ve opaklık ▸ (renkler, Opaklık ▸, Bu notu varsayılan yap), Yeni not, Notu sil, Notu gizle, Ayarlar, Daralt/Genişlet. Daraltılmış notta da çalışır. Çift tık daraltma, sürükleme ve F2 aynı.
- "Notu sil" önceki çöp düğmesi gibi onaysız çöpe atar (Explorer → Çöp'ten geri alınır).

## Kalın modu
- Seçim yokken **Ctrl+B** (ya da sağ tık → Kalın): bundan sonra yazılanlar kalın; tekrar Ctrl+B normale döner. İmleç taşınınca mod, imlecin bulunduğu yerin biçimine döner. Liste maddesinde Enter modu korur.
- Seçim varken davranış eskisi gibi. Altı çizili / üstü çizili yalnızca seçili yazıya uygulanır.
- Markdown'a yazarken `**` işaretleri boşlukların ve liste işaretinin dışında kalır (`- **madde** `).

## Düz metin yapıştırma
- **Ctrl+Shift+V** (sol ya da sağ Shift) ve sağ tık → "Düz metin olarak yapıştır": panodaki metin hiçbir biçim almadan (kalın modu açık olsa da) eklenir.
- Ctrl+V de kaynak biçimini zaten atar; farkı imleçteki biçimi (kalın modu) devralmasıdır.

## Uyumluluk
- `notes` tablosuna `created_at` sütunu eklenir; checklist satırları açılışta metne çevrilir (`edited_at` değişmez, Memos'a yazma doğurmaz).
- Eski sürüm başlığı bilmez: eski sürümde düzenlenen notun başlığı düşer. Tüm PC'ler güncellenmeli.
- Eşitlemede `**`/`~~` içeren bir satır aynen geri üretilemiyorsa (ör. `2 ** 3 ** 4`) biçim sayılmaz, metin olarak kalır.

## Doğrulama (Windows 10 VM, .NET SDK 10, 2026-11-26)
- `dotnet build` → 0 uyarı, 0 hata. `dotnet test` → 175 geçti, 1 atlandı (`MemosLiveTests`).
- `tools/ui-test/tek467.ps1` (gerçek pencere, SendKeys) → 16/16 geçti. Ayrıca elle betikle: daraltılmış notta F2, Ctrl+Z ile liste devamını geri alma, Ayarlar ve Explorer ekran görüntüsü.

## Doğrulama (0.5.0, Windows 10 VM, 2026-12-01)
- `dotnet build` → 0 uyarı, 0 hata. `dotnet test` → 204 geçti, 1 atlandı (`MemosLiveTests`).
- `tools/ui-test/tek669.ps1` (gerçek pencere, SendKeys/fare) → 49/49; `tek467.ps1` → 16/16. Elle betik: açılıştan hemen sonra Ctrl+Z içeriği değiştirmiyor.

## Açık kalanlar / kısıtlar
- Onay kutusu çizimi, başlık boyutu gibi diğer görsel Markdown yok; onay kutusu tıklanmaz, `[x]` elle yazılır.
- Fareyle sürükle-bırak ile metin taşıma liste satırları arasında denenmedi.
- Gerçek Memos sunucusuyla canlı test yapılmadı (bu makinede Docker yok).
- Eski UI betikleri (`tek149*`, `tek150*`, `tek151*`) kaldırılan şerit düğmelerini (ColorButton vb.) kullanıyor; güncellenmedi ve koşulmadı.
- Depodaki `StickyNotes.exe` yeniden derlenmedi; yeni sürüm Release'teki kurulum dosyasıdır.
