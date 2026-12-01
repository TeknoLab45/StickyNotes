# Sticky Notes — istemci (Windows)

## Kullanım
- Başlatınca tray'de ikon belirir (gizli simgeler okunun altında olabilir). İlk açılışta boş bir not açılır.
- **Tray**: çift tık = yeni not. Sağ tık menüsü (temalı): Yeni not, Tüm notları göster, Tüm notları gizle, Explorer, Ayarlar…, Tüm notları opak yap, Çöp kutusu, Çıkış.
- **Not penceresi**: çerçevesiz, saydam pencere + yumuşak gölge, her zaman üstte; üst şeritten sürüklenir. Boyutlandırma: görünür kenarın hemen dışındaki 12 px gölge payından ya da sağ-alt tutamaçtan.
- **Biçim**: **Ctrl+B** kalın (seçim yoksa yazarken kalın modu aç/kapat), **Ctrl+U** altı çizili; **üstü çizili** yalnızca metin sağ tık menüsünde. Altı/üstü çizili seçim ister. Biçim not içinde saklanır (`docs/BICIMLENDIRME.md`).
- **Başlık (F2), listeler, Tab girintisi, düz metin yapıştırma (Ctrl+Shift+V)**: `docs/NOT_DUZENLEYICI.md`.
  Kısıtlar: italik/renk/boyut/hizalama yok (Ctrl+I, Ctrl+E, Ctrl+], Ctrl+Shift+L bir şey yapmaz). Biçimi ya da başlığı bilmeyen eski sürümle düzenlenen not bunları kaybeder (metin korunur); tüm PC'ler aynı sürüme güncellenmeli.
  Şerit (soluk başlık; yoksa oluşturma tarihi): yalnızca **X** (gizle). **Sağ tık** menüsü: Renk ve opaklık, Yeni not, Notu sil, Notu gizle, Ayarlar, Daralt/Genişlet.
- **Opaklık**: başlık sağ tık → Renk ve opaklık → "Opaklık ▸" alt menüsü: %100'den %20'ye 10'ar adım; her notun ayarı ayrı ve kalıcıdır (`notes.opacity`). Fare notun üzerindeyken ya da not odaktayken %100, ayrılınca seçili değere döner. Tray: "Tüm notları opak yap". Ctrl+F: Explorer arama kutusuna gider.
- **Daralt/genişlet**: şeride çift tık ya da başlık sağ tık menüsü. Daraltılınca yalnızca başlık satırı kalır; tekrar tıklayınca eski boyuta döner. Durum SQLite'a (`window_state.collapsed`, `expanded_height`) yazılır, yeniden açılışta korunur.
- **Tema**: tüm pencereler `src/StickyNotes.App/Themes/Theme.xaml` içindeki ortak stilleri kullanır (tek tema; seçici yok). Kalıcı sil / Çöpü boşalt onayları temalı özel diyalogdur (Enter/Esc = Vazgeç).
- **Explorer** (Alt+X): Notlar / Çöp sekmeleri, arama kutusu (düz metinde, büyük/küçük harf duyarsız; Ctrl+F), sekme rozetlerinde sayılar ("Notlar 6 · Çöp 3"), sıralama (son düzenlenen / oluşturma), renk filtresi noktaları. Satır = renk, başlık (yoksa oluşturma tarihi), soluk içerik önizlemesi, göreli tarih ("bugün 18:05").
  Çift tık notu açar. Çöpte: Geri al, Kalıcı sil, Çöpü boşalt (onay sorar; Memos ile eşlenen not Memos'tan da silinir, aşağıya bakın).
- **Kısayollar** — global (başka program öndeyken de çalışır; Ayarlar'dan değiştirilir/kapatılır): `Alt+H` tüm notları gizle (kalıcı, `is_open=0`), `Alt+S` tümünü göster (tek tek gizlenmişler dahil), `Alt+X` Explorer, `Alt+N` yeni not.
  Başka program aynı kısayolu tutuyorsa uygulama çökmez; `app.log`'a yazar ve tray'de tek seferlik uyarı gösterir. Not penceresi odaktayken ayrıca Ctrl+N yeni not, Ctrl+F Explorer araması.
- **Kenara yapışma**: sürükleme ve boyutlandırmada görünür not kenarı çalışma alanı kenarına ≤ 12 px (DPI ile ölçeklenir) yaklaşınca oturur; not çalışma alanı dışına çıkamaz. Açılışta konum geri yüklenirken de uygulanır. (Windows'un kendi Aero Snap'i bu pencerelerde kapalıdır.)
- **Ayarlar** (tray → Ayarlar…, değişiklikler anında uygulanır, bu PC'ye özeldir — SQLite `settings` tablosu, senkronizasyona girmez):
  yazı tipi / boyutu (10–24) / stili (normal-kalın-italik), Tab girintisi (2/4/8) → TÜM notlara anında; renk, opaklık, boyut (varsayılan 260×260) → yalnızca YENİ notlar için varsayılan; 4 global kısayol.
  Başlık sağ tık → Renk ve opaklık → "Bu notu varsayılan yap" o notun renk/opaklık/boyutunu varsayılan yapar.
- Pencere konumu/boyutu/açık-gizli durumu ve içerik kaydedilir; yeniden açılışta geri gelir.

## Memos eşitleme (TEK-168)
Ayarlar → **Memos eşitleme** (bu PC'ye özel; `settings` tablosundaki `memos_*` anahtarları):
1. **Sunucu adresi**: örn. `http://192.168.1.10:5230`.
2. **Token al**: tarayıcıda Memos'un `/setting#access-token` sayfasını açar; orada token oluşturup kopyalayın (`memos_pat_…`), sonra **Token** kutusuna yapıştırıp **Kaydet**'e basın. Token DPAPI ile şifrelenir (bu Windows hesabına bağlı); düz metin olarak saklanmaz, günlüğe yazılmaz.
3. **Bağlantıyı test et**: sunucu kökünü algılar (Memos 26.x `/api`, 0.31 `/api/v1`), kimliği doğrular, üyesi olunan Space'leri listeler. Memos **0.31 veya üstü** gerekir.
4. **Alan (Space)** seçin. Space seçilmeden "Eşitleme açık" işaretlenmez. **Görünürlük**: varsayılan "Alan üyeleri (SPACE)", isteğe bağlı "Özel (PRIVATE)". **Eşitleme aralığı**: 1–60 dk (varsayılan 2).
- Eşitleme tetikleyicileri: uygulama açılışı, aralık, **Şimdi eşitle** (ayarlarda ve tray'de), kayıttan 5 sn sonra. "Yine de eşitle" yalnızca eşitleme duraklatıldıysa görünür.
- Duraklatma: token geçersizse (401), Space bulunamazsa, ya da sunucuda çok sayıda memo "kayıp" görünürse eşitleme durur; tray'de tek seferlik uyarı çıkar. Düzeltince "Yine de eşitle" ile devam edin.

**Eşitlenenler ve kurallar**
- Seçilen Space'teki tüm memolar (yazarı kim olursa olsun) yerel nota gelir. Yerelde yazdığınız notlar Space'e gönderilir.
- Başka kullanıcının notu **salt okunur** açılır: metin, başlık, biçim ve yapıştırma kapalıdır; renk, opaklık, konum, daralt ve çöpe atma (yalnızca bu PC'den gizler) açıktır. Şeritte kilit simgesi görünür.
- İki tarafta da değişen not çakışırsa yerel sürüm korunur, sunucu sürümü "(çakışma kopyası)" adıyla yeni not olur.
- **Çöpe atmak** yalnızca bu PC'yi etkiler: Memos'a hiçbir şey gönderilmez, memo listede kalır; not eşitlemeyle çöpten geri gelmez.
- **Kalıcı sil / Çöpü boşalt** memoyu Memos'tan da **siler** (arşivlemez, geri alınamaz). Çevrimdışıysanız ya da istek başarısızsa silme bekler ve sonraki turlarda yeniden denenir. Başkasının salt okunur notu (ve sunucunun yetki vermediği memo) asla silinmez, yalnızca bu PC'de silinir. Başka Space'e bağlı ("bağlantısız") notun memosu, o Space yeniden seçilene kadar silinmez. Bu sürüme güncellemeden önce kalıcı silinmiş notların memoları silinmez.
- **Geri al**: aynı memoyla eşleme sürer. Not çöpteyken memo web'de değiştiyse not çöpte kalır; geri alınca web içeriği gelir. Çöpe atmadan önce gönderilmemiş yerel yazı da varsa yerel sürüm korunur, web sürümü "(çakışma kopyası)" olur. Memo arşivdeyse (ör. eski sürümün çöpe attığı not) geri alınca NORMAL olur.
- Memos'ta (web) arşivlenen ya da silinen not yerelde çöpe gider; arşivden çıkarılan geri gelir.
- Çevrimdışıyken değişiklikler yerelde kalır; tray "Çevrimdışı · N değişiklik bekliyor" yazar, bağlantı gelince tek turda gönderilir.
- **Space değiştirilirse** eski Space'teki notlar yerelde kalır ama artık eşitlenmez (onay sorulur).
- **Uyarı:** bir Space Memos'ta silinirse içindeki memolar sunucuda kalıcı olarak silinir. Eşitleme bu durumu algılayıp duraklatır, yerel notları silmez.

Düzenlediğiniz (odakta ya da kaydedilmemiş yazısı olan) nota gelen uzak değişiklik, not bırakılana kadar ertelenir; bir sonraki turda uygulanır. Explorer'da salt okunur notlar kilit simgesiyle, eski Space'e bağlı notlar "bağlantısız" etiketiyle görünür. Uzaktan yeni gelen notlar için pencere açılmaz (Explorer'dan açılır). Ayrıntı ve Docker doğrulama bulguları: `docs/SENKRON.md`.

## Veri ve log
- Varsayılan: `%LOCALAPPDATA%\StickyNotes\notes.db`, log: `%LOCALAPPDATA%\StickyNotes\logs\app.log`.
- `StickyNotes.exe --data-dir <yol>` ile değiştirilir (db ve log o klasörde).
- Tek örnek: aynı data-dir için ikinci başlatma sessizce çıkar.

## Derleme, test, publish (kaynak kök dizininde)
```
dotnet build
dotnet test
dotnet publish src/StickyNotes.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:PublishTrimmed=false -o dist/win-x64
dotnet publish src/StickyNotes.App -c Release -r win-arm64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:PublishTrimmed=false -o dist/win-arm64
# küçük sürüm (hedefte .NET 10 Desktop Runtime gerekir):
dotnet publish src/StickyNotes.App -c Release -r win-x64 --no-self-contained -p:PublishSingleFile=true -o dist/fdd-x64
```
Linux'ta yalnızca derleme kontrolü (WPF çalışmaz): `dotnet build src/StickyNotes.App -p:EnableWindowsTargeting=true`.
Gereksinim: .NET SDK 10 (net10.0-windows). İkonu yeniden üretmek için `tools/make-icon.ps1`.

## Kurulum
- GitHub Release sayfasından `StickyNotes-Setup-<sürüm>.exe` dosyasını indirip çalıştırın (yalnızca Windows x64; repo private olduğundan indirmek için repoya erişim gerekir).
- Varsayılan kurulum kullanıcı başınadır (yönetici izni istemez): `%LOCALAPPDATA%\Programs\StickyNotes`. İsterseniz kurulum penceresinde tüm kullanıcılar için kurmayı seçebilirsiniz.
- Kurulumda isteğe bağlı: masaüstü kısayolu ve "Windows açılışında başlat" (varsayılan işaretsiz; Başlangıç klasörüne kısayol koyar, kaldırmak için kısayolu silin ya da uygulamayı kaldırın).
- Uygulama açıkken kurulum, kapatmanızı ister (tray'den Çıkış). Yeni sürüm aynı klasöre kurulur ve eskisinin üzerine yazar.
- Kaldırma `%LOCALAPPDATA%\StickyNotes` içindeki notları, ayarları ve logu silmez.
- Exe imzasızdır; Windows SmartScreen "tanınmayan uygulama" uyarısı verebilir.
- Kurulum Windows'ta henüz elle denenmedi (TEK-460); ilk doğrulama CI derlemesidir.

## Sürüm çıkarma (GitHub Actions)
`v*` tag'i push edilince `.github/workflows/release.yml` çalışır: tag ile csproj `<Version>` değerini karşılaştırır, testleri koşar, win-x64 self-contained tek dosya `StickyNotes.exe` üretir, Inno Setup ile `installer/StickyNotes.iss`'i derler ve tag'in GitHub Release'ine **yalnızca** `StickyNotes-Setup-<sürüm>.exe` asset'ini yükler (Release yoksa oluşturur). Release notu `CHANGELOG.md`'deki o sürümün bölümünden alınır; bölüm yoksa job hata verir.
1. `src/StickyNotes.App/StickyNotes.App.csproj` içindeki `<Version>` değerini güncelle.
2. `CHANGELOG.md`'ye `## [<sürüm>] - <tarih>` bölümü ekle (kısa, kullanıcı diliyle). Teknik kayıt `docs/DEGISIKLIKLER.md`'ye.
3. `main`'e al, sonra `git tag v<sürüm> && git push origin main v<sürüm>` (örn. `v0.3.0`).
4. Actions'ta `release` çalışmasını ve Release sayfasındaki asset'i kontrol et. Başarısızsa: `gh run list --workflow release` / `gh run view <id> --log-failed`. Yayınlanmış tag silinmez ya da yeniden atılmaz; düzeltip bir sonraki sürümü (örn. `v0.3.1`) çıkar.
Yerel derleme (Windows, Inno Setup 6): `iscc /DAppVersion=0.3.0 /DPublishDir=<dist\win-x64 tam yol> installer\StickyNotes.iss` → `installer\Output\`.

## Test verisi ve elle UI testi
`dotnet run --project tools/seed -- <data-dir> [adet] [opaque]` gerçekçi test notları yazar (`--dump <data-dir>` kayıtlı opaklıkları listeler). `StickyNotes.exe --show-tray-menu` tray menüsünü ekranda açar. Memos: `tools/ui-test/tek166.ps1` (Docker Memos ve `MEMOS_TEST_URL`/`MEMOS_TEST_TOKEN`/`MEMOS_TEST_SPACE` gerekir; Ayarlar'ı tray'den açın). Senaryolar: `tools/ui-test/tek150a/b/d/e.ps1`, `tek151a/b/c/d.ps1`, biçim için `tek152.ps1` (+`lib150.ps1`, `backdrop.ps1`, `holdkey.ps1` = başka programın kısayolu tutmasını taklit eder). RichTextBox'a yazmak için `Set-Editor` (ui.ps1) kullanılır. `--dump` tür, pencere durumu ve ayarları da yazar; `--content <data-dir>` son notun içerik JSON'unu yazar. TEK-467 senaryosu: `tek467.ps1`, TEK-669: `tek669.ps1` (`ui.ps1` + `lib150.ps1` ile). `--edited <data-dir>` son notun `edited_at` değerini yazar.

`tools/ui-test/ui.ps1` UI Automation + SendKeys yardımcılarını içerir (ekran görüntüleri `SHOT_DIR` ortam değişkenindeki klasöre, yoksa temp klasörüne yazılır) (`run.sh <senaryo.ps1>` ile yüklenir).
