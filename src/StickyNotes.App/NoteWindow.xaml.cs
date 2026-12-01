using System;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using CommunityToolkit.Mvvm.Input;
using StickyNotes.Core;

namespace StickyNotes.App;

public partial class NoteWindow : Window
{
    private readonly NoteManager _manager;
    private readonly DispatcherTimer _saveTimer;
    private bool _forceClose;
    private bool _restoring;
    private double _expandedHeight = 260;   // GÖRÜNÜR not yüksekliği (gölge payı hariç)
    private bool _applyingCollapse;
    private bool _syncingEditor;   // düzenleyici belgesi kodla yazılırken TextChanged'i yok say
    private bool _justConverted;   // son tuş "- " dönüşümü yaptı: Backspace dönüşümü geri alır
    private int _tabWidth = AppSettings.DefaultTabWidth;

    /// <summary>Her kenarda gölge payı (px). Pencere = görünür not + 2*Pad; kaydedilen konum/boyut görünür dikdörtgendir.</summary>
    public const double Pad = 12;
    private const double StripHeight = 30;
    private const double CollapsedHeight = StripHeight + 2;   // şerit + 1px kenarlık x2 (görünür)
    private const double MinExpandedHeight = 110;             // görünür

    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool ReleaseCapture();

    // Görünür (gölgesiz) dikdörtgen
    public double VisibleLeft => Left + Pad;
    public double VisibleTop => Top + Pad;
    public double VisibleWidth => (ActualWidth > 0 ? ActualWidth : Width) - 2 * Pad;
    public double VisibleHeight => (ActualHeight > 0 ? ActualHeight : Height) - 2 * Pad;

    public NoteViewModel Vm { get; }
    public string NoteId => Vm.Id;
    public bool IsCollapsed => Vm.IsCollapsed;

    /// <summary>Genişletilince dönülecek yükseklik (daraltılmışken de doğru kalır).</summary>
    public double ExpandedHeight => _expandedHeight;

    public NoteWindow(NoteManager manager, NoteViewModel vm)
    {
        _manager = manager;
        Vm = vm;
        InitializeComponent();
        DataContext = vm;
        Title = "Sticky Note";

        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); Flush(); };

        vm.Changed += ScheduleSave;
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(NoteViewModel.Color)) ApplyColor();
            if (e.PropertyName == nameof(NoteViewModel.NoteOpacity)) UpdateWindowOpacity();
        };
        LocationChanged += (_, _) => { if (!_restoring) ScheduleSave(); };
        SizeChanged += (_, _) =>
        {
            if (_restoring) return;
            if (!_applyingCollapse && !Vm.IsCollapsed && VisibleHeight >= MinExpandedHeight) _expandedHeight = VisibleHeight;
            ScheduleSave();
        };
        IsVisibleChanged += (_, _) => { if (!_restoring && IsLoaded) ScheduleSave(); };

        InputBindings.Add(new KeyBinding(new RelayCommand(_manager.NewNote), Key.N, ModifierKeys.Control));
        InputBindings.Add(new KeyBinding(new RelayCommand(() => _manager.ShowExplorer()), Key.X, ModifierKeys.Alt));
        InputBindings.Add(new KeyBinding(new RelayCommand(() => _manager.ShowExplorer(true)), Key.F, ModifierKeys.Control));

        LoadEditor();
        if (FlushInput is null || EditorCore is null) AppLog.Error("WPF yazma kuyruğu metodu bulunamadı", null);
        TextEditor.TextChanged += Editor_TextChanged;
        DataObject.AddPastingHandler(TextEditor, Editor_Pasting);
        RegisterEditorCommands();
        TextEditor.PreviewKeyDown += Editor_PreviewKeyDown;
        TextEditor.PreviewTextInput += (_, _) => { _justConverted = false; DeleteLineSpanningSelection(); };
        TextEditor.PreviewMouseDown += (_, _) => _justConverted = false;
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.F2 || Keyboard.Modifiers != ModifierKeys.None) return;
            BeginTitleEdit();
            e.Handled = true;
        };

        MinHeight = MinExpandedHeight + 2 * Pad;
        ApplyColor();
        UpdateWindowOpacity();
    }

    // ---------- Opaklık ----------

    private void Window_MouseEnterLeave(object sender, MouseEventArgs e) => UpdateWindowOpacity();
    private void Window_ActiveChanged(object? sender, EventArgs e) => UpdateWindowOpacity();

    /// <summary>Fare üzerindeyken ya da not odaktayken %100; aksi halde notun seçili opaklığı.</summary>
    public void UpdateWindowOpacity()
    {
        Opacity = IsMouseOver || IsActive ? 1.0 : NoteOpacity.Normalize(Vm.NoteOpacity);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        UpdateWindowOpacity();
        // Kenara yapışma: sürükleme (WM_MOVING) ve boyutlandırma (WM_SIZING)
        var src = PresentationSource.FromVisual(this) as HwndSource;
        src?.AddHook(SnapHook);
        // Windows'un kendi kenar yapışması (Aero Snap: ekran kenarına sürükleyince yarım/çeyrek ekran) devre dışı:
        // WS_MAXIMIZEBOX olmayan pencere Aero Snap almaz; yapışmayı yalnızca biz yaparız.
        if (src != null)
        {
            const int GWL_STYLE = -16; const long WS_MAXIMIZEBOX = 0x10000;
            var style = GetWindowLongPtr(src.Handle, GWL_STYLE).ToInt64();
            SetWindowLongPtr(src.Handle, GWL_STYLE, new IntPtr(style & ~WS_MAXIMIZEBOX));
        }
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    private bool _inMoveLoop, _movingDrag;

    private IntPtr SnapHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        if (msg == NativeSnap.WM_ENTERSIZEMOVE) _inMoveLoop = true;
        else if (msg == NativeSnap.WM_EXITSIZEMOVE)
        {
            _inMoveLoop = false;
            NativeSnap.FixUp(hwnd, scale, Pad);   // döngü bittikten sonra son kez yapıştır/içeri al
        }
        else if (msg == NativeSnap.WM_WINDOWPOSCHANGING && _inMoveLoop && _movingDrag)
        {
            // İşletim sistemi sürükleme sırasında pencerenin üstünü çalışma alanı üstüne sıkıştırıyor (gölge payı yüzünden
            // görünür kenar 12 px aşağıda kalırdı); son sözü burada söyleriz.
            NativeSnap.HandlePos(lParam, scale, Pad);
            return IntPtr.Zero;
        }
        else if (msg == NativeSnap.WM_MOVING) _movingDrag = true;
        else if (msg == NativeSnap.WM_SIZING) _movingDrag = false;
        if (msg != NativeSnap.WM_MOVING && msg != NativeSnap.WM_SIZING) return IntPtr.Zero;
        if (NativeSnap.Handle(msg, wParam, lParam, scale, Pad, MinWidth - 2 * Pad, MinHeight - 2 * Pad))
            handled = true;
        return handled ? (IntPtr)1 : IntPtr.Zero;
    }

    // ---------- Ortak yazı ayarları ----------

    /// <summary>Yazı tipi/boyutu/stili (tüm notlar için ortak). Anında uygulanır.</summary>
    public void ApplySettings(AppSettings s)
    {
        _tabWidth = s.TabWidth;
        TextElement.SetFontFamily(BodyHost, new FontFamily(s.FontFamily));
        TextElement.SetFontSize(BodyHost, s.FontSize);
        TextElement.SetFontWeight(BodyHost, s.FontStyle == NoteFontStyle.Bold ? FontWeights.Bold : FontWeights.Normal);
        TextElement.SetFontStyle(BodyHost, s.FontStyle == NoteFontStyle.Italic ? FontStyles.Italic : FontStyles.Normal);
    }

    // ---------- Kenar/köşe boyutlandırma (AllowsTransparency + WindowChrome çalışmadığı için) ----------

    private void Resize_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement fe || !int.TryParse(fe.Tag?.ToString(), out var dir)) return;
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        e.Handled = true;
        ReleaseCapture();
        SendMessage(hwnd, 0x0112 /*WM_SYSCOMMAND*/, (IntPtr)(0xF000 + dir) /*SC_SIZE + WMSZ_*/, IntPtr.Zero);
    }

    private void ApplyColor()
    {
        BodyBorder.Background = NoteTheme.Body(Vm.Color);
        StripBg.Background = NoteTheme.Strip(Vm.Color);
    }

    /// <summary>Kayıtlı konum/boyutu uygular (ekran dışına taşmışsa içeri alır).</summary>
    public void Restore(NoteWindowState? ws, int cascadeIndex, AppSettings settings)
    {
        _restoring = true;
        try
        {
            var area = SystemParameters.WorkArea;
            if (ws != null)
            {
                // Kayıtlı değerler görünür dikdörtgendir; gölge payı eklenir (açılışta kayma olmaz)
                _expandedHeight = Math.Max(MinExpandedHeight, ws.ExpandedHeight > 0 ? ws.ExpandedHeight : ws.Height);
                Width = Math.Max(MinWidth, ws.Width + 2 * Pad);
                Height = _expandedHeight + 2 * Pad;
                Left = ws.X - Pad;
                Top = ws.Y - Pad;
                if (ws.Collapsed) ApplyCollapsed(true);
            }
            else
            {
                // Yeni not: varsayılan boyut (ayarlardan)
                _expandedHeight = Math.Max(MinExpandedHeight, settings.DefaultHeight);
                Width = Math.Max(MinWidth, settings.DefaultWidth + 2 * Pad);
                Height = _expandedHeight + 2 * Pad;
                var off = (cascadeIndex % 10) * 30;
                Left = area.Left + 108 + off;
                Top = area.Top + 108 + off;
            }
            // Çalışma alanı içinde tut + kenara yapış (sürüklemedekiyle aynı yardımcı); kaydedilen değerler görünür dikdörtgendir
            var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
            var vis = NativeSnap.SnapDip(new RectD(Left + Pad, Top + Pad, Width - 2 * Pad, Height - 2 * Pad), scale);
            Left = vis.X - Pad;
            Top = vis.Y - Pad;
            if (Math.Abs(vis.Width - (Width - 2 * Pad)) > 0.5)   // çalışma alanından büyükse küçült
            {
                Width = vis.Width + 2 * Pad;
                Height = vis.Height + 2 * Pad;
            }
        }
        finally { _restoring = false; }
    }

    private void ScheduleSave()
    {
        if (_forceClose) return;
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    /// <summary>Bekleyen değişiklikleri hemen yazar.</summary>
    public void Flush()
    {
        _saveTimer.Stop();
        _manager.SaveNote(Vm, this);
    }

    /// <summary>Uzaktan yüklenen içeriği düzenleyiciye yansıtır (VM zaten güncellenmiş olmalı).</summary>
    public void ReloadFromNote(Core.Note note)
    {
        Vm.ReloadFrom(note);
        LoadEditor();
    }

    public void FocusBody()
    {
        TextEditor.Focus();
        TextEditor.CaretPosition = TextEditor.Document.ContentEnd;
    }

    // ---------- Başlık (F2) ----------

    private bool _editingTitle;

    private void BeginTitleEdit()
    {
        if (Vm.IsReadOnly || _editingTitle) return;
        _editingTitle = true;
        TitleEditor.Text = Vm.NoteTitle;
        StripTitle.Visibility = Visibility.Hidden;
        TitleEditor.Visibility = Visibility.Visible;
        TitleEditor.UpdateLayout();
        Keyboard.Focus(TitleEditor);
        TitleEditor.SelectAll();
    }

    private void EndTitleEdit(bool save)
    {
        if (!_editingTitle) return;
        _editingTitle = false;
        if (save && !Vm.IsReadOnly) Vm.NoteTitle = NoteContent.NormalizeTitle(TitleEditor.Text);
        TitleEditor.Visibility = Visibility.Collapsed;
        StripTitle.Visibility = Visibility.Visible;
    }

    /// <summary>Açık başlık düzenlemesini kaydeder (gizleme, silme ve çıkıştan önce).</summary>
    public void CommitTitleEdit() => EndTitleEdit(save: true);

    private void TitleEditor_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Escape)) return;
        EndTitleEdit(save: e.Key == Key.Enter);
        e.Handled = true;
        if (!Vm.IsCollapsed) TextEditor.Focus();
    }

    private void TitleEditor_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e) => EndTitleEdit(save: true);

    // ---------- Metin düzenleyici (RichTextBox) ----------

    /// <summary>VM'deki metin + biçimi düzenleyiciye yazar. VM'ye geri yazmaz (eski notu açmak edited_at'i değiştirmez).</summary>
    private void LoadEditor()
    {
        _syncingEditor = true;
        TextEditor.BeginChange();
        try { RichTextMapper.Write(TextEditor.Document, RichText.NormalizeNewlines(Vm.Text), Vm.Marks); }
        finally
        {
            TextEditor.EndChange();
            _syncingEditor = false;
        }
    }

    private void Editor_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_syncingEditor) return;
        var (text, marks) = RichTextMapper.Read(TextEditor.Document);
        Vm.SetRich(text, marks);
    }

    /// <summary>Yalnızca düz metin yapıştırılır (biçim, resim ve dosya yapıştırılmaz).</summary>
    private void Editor_Pasting(object sender, DataObjectPastingEventArgs e)
    {
        if (e.DataObject.GetDataPresent(DataFormats.UnicodeText))
        {
            var s = RichText.NormalizeNewlines((string)e.DataObject.GetData(DataFormats.UnicodeText));
            e.DataObject = new DataObject(DataFormats.UnicodeText, s);
        }
        else e.CancelCommand();
    }

    // ---------- Kalın modu, düz metin yapıştırma, Markdown listeleri ----------

    private bool IsCaretBold() =>
        TextEditor.Selection.GetPropertyValue(TextElement.FontWeightProperty) is FontWeight w
        && w.ToOpenTypeWeight() >= FontWeights.Bold.ToOpenTypeWeight();

    /// <summary>Seçim varsa seçili yazıyı kalın yapar/açar; yoksa bundan sonra yazılacaklar için kalın modunu değiştirir.</summary>
    private void ToggleBold()
    {
        if (Vm.IsReadOnly) return;
        if (!TextEditor.Selection.IsEmpty) ToggleMark(MarkTypes.Bold);
        else TextEditor.Selection.ApplyPropertyValue(TextElement.FontWeightProperty, IsCaretBold() ? FontWeights.Normal : FontWeights.Bold);
    }

    private (string Text, System.Collections.Generic.List<Mark> Marks, int Start, int End) EditorState()
    {
        var doc = TextEditor.Document;
        var (text, marks) = RichTextMapper.Read(doc);
        return (text, marks, RichTextMapper.GetOffset(doc, TextEditor.Selection.Start), RichTextMapper.GetOffset(doc, TextEditor.Selection.End));
    }

    /// <summary>Belgeyi verilen metin/biçime getirir (tek geri alma adımı) ve seçimi ayarlar.</summary>
    private void Rewrite(string text, System.Collections.Generic.IReadOnlyList<Mark> marks, int selStart, int selEnd, int convertLine = -1)
    {
        var doc = TextEditor.Document;
        TextEditor.BeginChange();
        _syncingEditor = true;
        try
        {
            RichTextMapper.Update(doc, text, marks, convertLine);
            TextEditor.Selection.Select(RichTextMapper.GetPointer(doc, selStart), RichTextMapper.GetPointer(doc, selEnd));
        }
        finally
        {
            TextEditor.EndChange();
            _syncingEditor = false;
        }
        var read = RichTextMapper.Read(doc);
        Vm.SetRich(read.Text, read.Marks);
    }

    private void Apply(TextEdit edit) => Rewrite(edit.Text, edit.Marks, edit.Start, edit.End);

    /// <summary>Seçimin başının bulunduğu satır.</summary>
    private RichTextMapper.Line? CaretLine()
    {
        var offset = RichTextMapper.GetOffset(TextEditor.Document, TextEditor.Selection.Start);
        foreach (var line in RichTextMapper.Lines(TextEditor.Document))
            if (offset <= line.End) return line;
        return null;
    }

    private bool SpansLines()
    {
        if (TextEditor.Selection.IsEmpty) return false;
        var (text, _, start, end) = EditorState();
        return text[start..end].Contains('\n');
    }

    /// <summary>
    /// Birden çok satıra yayılan seçimi metin üzerinden siler (RichTextBox'ın liste bloklarını kendi birleştirmesine
    /// bırakılmaz). Silme yapıldıysa true.
    /// </summary>
    private bool DeleteLineSpanningSelection()
    {
        if (Vm.IsReadOnly || !SpansLines()) return false;
        DeleteSelection();
        return true;
    }

    private void DeleteSelection()
    {
        if (TextEditor.Selection.IsEmpty) return;
        var (text, marks, start, end) = EditorState();
        (start, end) = MarkdownList.WithMarker(text, start, end, wholeLineOnly: true);
        var (newText, newMarks) = RichText.Replace(text, marks, start, end, "");
        Rewrite(newText, newMarks, start, start);
    }

    /// <summary>Panodaki metni biçimsiz yapıştırır (imleçteki kalın modu da uygulanmaz).</summary>
    private void PastePlain() => Paste(keepCaretFormat: false);

    /// <summary>Yalnızca düz metin yapıştırılır; liste satırları liste olarak görünür.</summary>
    private void Paste(bool keepCaretFormat)
    {
        if (Vm.IsReadOnly) return;
        string clip;
        try { clip = Clipboard.GetText(TextDataFormat.UnicodeText); }
        catch (ExternalException ex) { AppLog.Error("Pano okunamadı", ex); return; }
        if (clip.Length == 0) return;
        var insert = RichText.NormalizeNewlines(clip);
        var bold = keepCaretFormat && IsCaretBold();
        var (text, marks, start, end) = EditorState();
        var edit = MarkdownList.Paste(text, marks, start, end, insert);
        if (bold)
        {
            var added = new System.Collections.Generic.List<Mark>(edit.Marks) { new(MarkTypes.Bold, edit.Start - insert.Length, edit.Start) };
            edit = edit with { Marks = RichText.Normalize(added, edit.Text.Length) };
        }
        Apply(edit);
        ScrollToCaret();
    }

    /// <summary>Panoya Markdown metni yazılır: liste işaretleri korunur.</summary>
    private void CopySelection(bool cut)
    {
        if (TextEditor.Selection.IsEmpty) return;
        var (text, _, start, end) = EditorState();
        var range = MarkdownList.WithMarker(text, start, end);
        try { Clipboard.SetDataObject(new DataObject(DataFormats.UnicodeText, text[range.Start..range.End].Replace("\n", "\r\n")), true); }
        catch (ExternalException ex) { AppLog.Error("Panoya yazılamadı", ex); return; }
        if (cut && !Vm.IsReadOnly) DeleteSelection();
    }

    private void Editor_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        var mods = Keyboard.Modifiers;
        var key = e.Key;
        if (key is Key.LeftShift or Key.RightShift or Key.LeftCtrl or Key.RightCtrl) return;
        var justConverted = _justConverted;
        _justConverted = false;
        if (key is Key.Space or Key.Enter or Key.Tab or Key.Back or Key.Delete || mods.HasFlag(ModifierKeys.Control)) FlushTyping();

        if (key == Key.V && mods == (ModifierKeys.Control | ModifierKeys.Shift))
        {
            PastePlain();
            e.Handled = true;
        }
        else if (Vm.IsReadOnly) return;
        else if (key == Key.Space && (mods == ModifierKeys.None || mods == ModifierKeys.Shift))
        {
            DeleteLineSpanningSelection();
            e.Handled = ConvertToList();
        }
        else if (key == Key.Enter && (mods == ModifierKeys.None || mods == ModifierKeys.Shift))
        {
            e.Handled = ContinueList();
        }
        else if (key == Key.Tab && (mods == ModifierKeys.None || mods == ModifierKeys.Shift))
        {
            IndentLines(outdent: mods == ModifierKeys.Shift);
            e.Handled = true;
        }
        else if (key is Key.Back or Key.Delete && (mods & ~(ModifierKeys.Control | ModifierKeys.Shift)) == 0)
        {
            if (key == Key.Delete && mods == ModifierKeys.Shift) return;   // kes
            // Dönüşümden hemen sonra Backspace: yazılan "- " geri gelir.
            if (key == Key.Back && justConverted && TextEditor.CanUndo)
            {
                TextEditor.Undo();
                e.Handled = true;
            }
            else if (!TextEditor.Selection.IsEmpty) e.Handled = DeleteLineSpanningSelection();
            else e.Handled = key == Key.Back ? BackspaceAtLineStart() : DeleteAtLineEnd();
        }
    }

    /// <summary>
    /// RichTextBox yazılan karakterleri kuyruğa alıp sonra belgeye işler; hızlı yazarken Boşluk/Enter geldiğinde "-" henüz
    /// belgede olmayabilir. Kuyruğu hemen boşaltan genel bir API yok, WPF'in iç metodu çağrılır (bulunamazsa günlüğe yazılır).
    /// </summary>
    private void FlushTyping()
    {
        if (FlushInput is null || EditorCore is null) return;
        FlushInput.Invoke(null, new[] { EditorCore.GetValue(TextEditor) });
    }

    private static readonly MethodInfo? FlushInput = typeof(TextElement).Assembly
        .GetType("System.Windows.Documents.TextEditorTyping")?
        .GetMethod("_FlushPendingInputItems", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);

    private static readonly PropertyInfo? EditorCore = typeof(System.Windows.Controls.Primitives.TextBoxBase)
        .GetProperty("TextEditor", BindingFlags.Instance | BindingFlags.NonPublic);

    /// <summary>Satır başındaki "-" ya da "1." sonrasında boşluk: satır görsel listeye dönüşür.</summary>
    private bool ConvertToList()
    {
        if (!TextEditor.Selection.IsEmpty || CaretLine() is not { } line || line.Prefix.Length > 0) return false;
        var (text, _, caret, _) = EditorState();
        if (!MarkdownList.IsTrigger(text[line.Start..caret])) return false;

        var bold = IsCaretBold();
        // Önce boşluk yazılır, sonra ayrı adımda dönüştürülür: Ctrl+Z / Backspace yalnızca dönüşümü geri alır.
        TextEditor.Selection.Text = " ";
        var after = TextEditor.Selection.End;
        TextEditor.Selection.Select(after, after);
        var (withSpace, spaceMarks) = RichTextMapper.Read(TextEditor.Document);
        var index = withSpace[..line.Start].Split('\n').Length - 1;
        Rewrite(withSpace, spaceMarks, caret + 1, caret + 1, convertLine: index);
        KeepBold(bold);
        _justConverted = true;
        return true;
    }

    /// <summary>Liste maddesinde Enter: yeni madde açar; boş maddede dışarı alır ya da listeden çıkar.</summary>
    private bool ContinueList()
    {
        DeleteLineSpanningSelection();
        if (CaretLine() is not { } line || line.Prefix.Length == 0) return false;
        var bold = IsCaretBold();
        if (!TextEditor.Selection.IsEmpty) DeleteSelection();
        var (text, marks, caret, _) = EditorState();
        if (MarkdownList.Enter(text, marks, caret) is not { } edit) return false;
        Apply(edit);
        KeepBold(bold);   // yazarken kalın modu yeni satırda da sürer
        ScrollToCaret();
        return true;
    }

    private void KeepBold(bool bold)
    {
        if (bold != IsCaretBold())
            TextEditor.Selection.ApplyPropertyValue(TextElement.FontWeightProperty, bold ? FontWeights.Bold : FontWeights.Normal);
    }

    /// <summary>Madde başında Backspace: bir düzey dışarı, en dışta düz satır. Liste komşusuyla birleşme metin üzerinden yapılır.</summary>
    private bool BackspaceAtLineStart()
    {
        var doc = TextEditor.Document;
        var caret = RichTextMapper.GetOffset(doc, TextEditor.CaretPosition);
        var lines = RichTextMapper.Lines(doc);
        var i = lines.FindIndex(l => caret <= l.End);
        if (i < 0 || caret > lines[i].ContentStart) return false;
        var line = lines[i];
        var (text, marks) = RichTextMapper.Read(doc);

        if (line.Prefix.Length > 0)
        {
            if (MarkdownList.MarkerOf(line.Prefix) is { Column: > 0 } && MarkdownList.Outdent(text, marks, caret, caret) is { } edit)
            {
                Apply(edit);
                return true;
            }
            var (t, m) = RichText.Replace(text, marks, line.Start, line.ContentStart, "");
            Rewrite(t, m, line.Start, line.Start);
            return true;
        }
        if (i == 0 || lines[i - 1].Prefix.Length == 0) return false;
        var (joined, joinedMarks) = RichText.Replace(text, marks, line.Start - 1, line.Start, "");
        Rewrite(joined, joinedMarks, line.Start - 1, line.Start - 1);
        return true;
    }

    /// <summary>Satır sonunda Delete: sonraki satır (gizli işareti atılarak) bu satıra katılır.</summary>
    private bool DeleteAtLineEnd()
    {
        var doc = TextEditor.Document;
        var caret = RichTextMapper.GetOffset(doc, TextEditor.CaretPosition);
        var lines = RichTextMapper.Lines(doc);
        var i = lines.FindIndex(l => caret <= l.End);
        if (i < 0 || i + 1 >= lines.Count || caret < lines[i].End) return false;
        var next = lines[i + 1];
        if (lines[i].Prefix.Length == 0 && next.Prefix.Length == 0) return false;
        var (text, marks) = RichTextMapper.Read(doc);
        var (t, m) = RichText.Replace(text, marks, caret, next.ContentStart, "");
        Rewrite(t, m, caret, caret);
        return true;
    }

    private void ScrollToCaret()
    {
        TextEditor.UpdateLayout();
        var r = TextEditor.CaretPosition.GetCharacterRect(LogicalDirection.Forward);
        if (r.Bottom > TextEditor.ViewportHeight) TextEditor.ScrollToVerticalOffset(TextEditor.VerticalOffset + r.Bottom - TextEditor.ViewportHeight + 8);
        else if (r.Top < 0) TextEditor.ScrollToVerticalOffset(TextEditor.VerticalOffset + r.Top);
    }

    /// <summary>
    /// Tab / Shift+Tab: liste satırlarında düzey değiştirir. Liste dışında Tab ayardaki sayıda boşluk yazar
    /// (RichTextBox'ın sekme genişliği değiştirilemez), Shift+Tab satır başından o kadar boşluk (ya da bir sekme) siler.
    /// </summary>
    private void IndentLines(bool outdent)
    {
        var (text, marks, start, end) = EditorState();
        var inList = SpansLines() || CaretLine() is { Prefix.Length: > 0 };
        var edit = !inList ? null
            : outdent ? MarkdownList.Outdent(text, marks, start, end)
            : MarkdownList.Indent(text, marks, start, end);
        if (edit != null)
        {
            if (edit.Text != text) Apply(edit);
            return;
        }

        if (!outdent)
        {
            var spaces = new string(' ', _tabWidth);
            var (t, m) = RichText.Replace(text, marks, start, end, spaces);
            Rewrite(t, m, start + spaces.Length, start + spaces.Length);
            return;
        }

        var at = MarkdownList.LineAt(text, start).Start;
        var remove = 0;
        if (at < text.Length && text[at] == '\t') remove = 1;
        else while (remove < _tabWidth && at + remove < text.Length && text[at + remove] == ' ') remove++;
        if (remove == 0) return;
        var (cut, cutMarks) = RichText.Replace(text, marks, at, at + remove, "");
        Rewrite(cut, cutMarks, Math.Max(at, start - remove), Math.Max(at, end - remove));
    }

    private void MenuPastePlain_Click(object sender, RoutedEventArgs e) => PastePlain();

    /// <summary>Ctrl+B / Ctrl+U bizim biçim mantığımızı çalıştırır; desteklenmeyen RichTextBox komutları engellenir.</summary>
    private void RegisterEditorCommands()
    {
        TextEditor.CommandBindings.Add(new CommandBinding(ApplicationCommands.Copy,
            (_, e) => { CopySelection(cut: false); e.Handled = true; },
            (_, e) => { e.CanExecute = !TextEditor.Selection.IsEmpty; e.Handled = true; }));
        TextEditor.CommandBindings.Add(new CommandBinding(ApplicationCommands.Cut,
            (_, e) => { CopySelection(cut: true); e.Handled = true; },
            (_, e) => { e.CanExecute = !Vm.IsReadOnly && !TextEditor.Selection.IsEmpty; e.Handled = true; }));
        TextEditor.CommandBindings.Add(new CommandBinding(ApplicationCommands.Paste,
            (_, e) => { Paste(keepCaretFormat: true); e.Handled = true; },
            (_, e) => { e.CanExecute = !Vm.IsReadOnly && Clipboard.ContainsText(); e.Handled = true; }));
        TextEditor.CommandBindings.Add(new CommandBinding(EditingCommands.ToggleBold,
            (_, e) => { ToggleBold(); e.Handled = true; }));
        TextEditor.CommandBindings.Add(new CommandBinding(EditingCommands.ToggleUnderline,
            (_, e) => { ToggleMark(MarkTypes.Underline); e.Handled = true; }));

        foreach (var cmd in BlockedEditorCommands)
        {
            TextEditor.CommandBindings.Add(new CommandBinding(cmd,
                (_, e) => e.Handled = true,
                (_, e) => { e.CanExecute = false; e.Handled = true; }));
        }
    }

    private static readonly ICommand[] BlockedEditorCommands =
    {
        EditingCommands.ToggleItalic, EditingCommands.IncreaseFontSize, EditingCommands.DecreaseFontSize,
        EditingCommands.AlignLeft, EditingCommands.AlignCenter, EditingCommands.AlignRight, EditingCommands.AlignJustify,
        EditingCommands.ToggleBullets, EditingCommands.ToggleNumbering,
        EditingCommands.IncreaseIndentation, EditingCommands.DecreaseIndentation,
        EditingCommands.ToggleSubscript, EditingCommands.ToggleSuperscript
    };

    /// <summary>Seçili yazının biçimini açar/kapatır (seçim yoksa hiçbir şey yapmaz).</summary>
    private void ToggleMark(string type)
    {
        if (Vm.IsReadOnly || TextEditor.Selection.IsEmpty) return;
        var (text, marks, start, end) = EditorState();
        Rewrite(text, RichText.ToggleRanges(marks, type, SelectedContent(start, end), text.Length), start, end);
    }

    /// <summary>Seçimin satır satır yazı aralıkları (satır sonları ve gizli liste işaretleri hariç).</summary>
    private System.Collections.Generic.List<(int Start, int End)> SelectedContent(int start, int end)
    {
        var result = new System.Collections.Generic.List<(int Start, int End)>();
        foreach (var line in RichTextMapper.Lines(TextEditor.Document))
        {
            var a = Math.Max(start, line.ContentStart);
            var b = Math.Min(end, line.End);
            if (a < b) result.Add((a, b));
        }
        return result;
    }

    private void EditorMenu_Opened(object sender, RoutedEventArgs e)
    {
        var hasSelection = !TextEditor.Selection.IsEmpty;
        MenuPastePlain.IsEnabled = !Vm.IsReadOnly && Clipboard.ContainsText();
        MenuBold.IsEnabled = !Vm.IsReadOnly;
        MenuUnderline.IsEnabled = hasSelection;
        MenuStrike.IsEnabled = hasSelection;
        MenuBold.IsChecked = MenuUnderline.IsChecked = MenuStrike.IsChecked = false;
        if (!hasSelection)
        {
            MenuBold.IsChecked = IsCaretBold();
            return;
        }

        var doc = TextEditor.Document;
        var (text, marks) = RichTextMapper.Read(doc);
        var start = RichTextMapper.GetOffset(doc, TextEditor.Selection.Start);
        var end = RichTextMapper.GetOffset(doc, TextEditor.Selection.End);
        var ranges = SelectedContent(start, end);
        bool All(string type) => ranges.Count > 0 && ranges.TrueForAll(x => RichText.IsFullyMarked(marks, type, x.Start, x.End));
        MenuBold.IsChecked = All(MarkTypes.Bold);
        MenuUnderline.IsChecked = All(MarkTypes.Underline);
        MenuStrike.IsChecked = All(MarkTypes.Strike);
    }

    private void MenuBold_Click(object sender, RoutedEventArgs e) => ToggleBold();
    private void MenuUnderline_Click(object sender, RoutedEventArgs e) => ToggleMark(MarkTypes.Underline);
    private void MenuStrike_Click(object sender, RoutedEventArgs e) => ToggleMark(MarkTypes.Strike);

    public void CloseForReal()
    {
        _forceClose = true;
        _saveTimer.Stop();
        Close();
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (!_forceClose)
        {
            // Alt+F4 vb. = gizle
            e.Cancel = true;
            HideNote();
            return;
        }
        base.OnClosing(e);
    }

    public void HideNote()
    {
        CommitTitleEdit();
        Hide();
        Flush();
        _manager.NotifyChanged();
    }

    private void Strip_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is Button || e.ButtonState != MouseButtonState.Pressed) return;
        if (e.ClickCount == 2)
        {
            ToggleCollapsed();
            e.Handled = true;
            return;
        }
        try { DragMove(); } catch (InvalidOperationException) { }
    }

    /// <summary>Daralt: yalnızca başlık satırı kalır. Genişlet: eski yüksekliğe döner.</summary>
    public void ToggleCollapsed() => SetCollapsed(!Vm.IsCollapsed);

    public void SetCollapsed(bool collapsed)
    {
        if (collapsed == Vm.IsCollapsed) return;
        if (collapsed && VisibleHeight >= MinExpandedHeight) _expandedHeight = VisibleHeight;
        ApplyCollapsed(collapsed);
        ScheduleSave();
    }

    private void ApplyCollapsed(bool collapsed)
    {
        _applyingCollapse = true;
        try { ApplyCollapsedCore(collapsed); }
        finally { _applyingCollapse = false; }
    }

    private void ApplyCollapsedCore(bool collapsed)
    {
        var target = _expandedHeight;
        Vm.IsCollapsed = collapsed;
        if (collapsed)
        {
            MinHeight = CollapsedHeight + 2 * Pad;
            MaxHeight = CollapsedHeight + 2 * Pad;   // daraltılmışken dikey boyutlanamaz
            Height = CollapsedHeight + 2 * Pad;
            StripBg.CornerRadius = new CornerRadius(5);
        }
        else
        {
            MaxHeight = double.PositiveInfinity;
            MinHeight = MinExpandedHeight + 2 * Pad;
            Height = target + 2 * Pad;
            StripBg.CornerRadius = new CornerRadius(5, 5, 0, 0);
            _expandedHeight = target;
        }
        if (!collapsed) Dispatcher.BeginInvoke(FocusBody, DispatcherPriority.Input);
    }

    private void HideButton_Click(object sender, RoutedEventArgs e) => HideNote();

    // ---------- Başlık şeridi sağ tuş menüsü ----------

    /// <summary>Menü her açılışta baştan kurulur (seçili renk/opaklık ve daraltma durumu güncel olsun).</summary>
    private void Strip_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        var menu = Strip.ContextMenu!;
        menu.Items.Clear();
        menu.Items.Add(ColorMenu());
        menu.Items.Add(Item("Yeni not", "MenuNewNote", _manager.NewNote, "Ctrl+N"));
        menu.Items.Add(Item("Notu sil", "MenuDeleteNote", () => _manager.DeleteNote(Vm.Id)));
        menu.Items.Add(Item("Notu gizle", "MenuHideNote", HideNote));
        menu.Items.Add(Item("Ayarlar", "MenuSettings", _manager.ShowSettings));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item(Vm.IsCollapsed ? "Genişlet" : "Daralt", "MenuCollapse", ToggleCollapsed, "Çift tık"));
    }

    private static MenuItem Item(string header, string automationId, Action run, string gesture = "")
    {
        var item = new MenuItem { Header = header, InputGestureText = gesture };
        AutomationProperties.SetAutomationId(item, automationId);
        item.Click += (_, _) => run();
        return item;
    }

    private MenuItem ColorMenu()
    {
        var menu = new MenuItem { Header = "Renk ve opaklık" };
        AutomationProperties.SetAutomationId(menu, "MenuColor");
        foreach (var c in NoteColors.All)
        {
            var color = c;
            var item = new MenuItem
            {
                Header = NoteTheme.Label(color),
                IsChecked = Vm.Color == color,
                Icon = new System.Windows.Shapes.Ellipse { Width = 16, Height = 16, Fill = NoteTheme.Strip(color), Stroke = new SolidColorBrush(Color.FromArgb(0x40, 0, 0, 0)), StrokeThickness = 1 },
                Tag = color
            };
            item.Click += (_, _) => Vm.Color = color;
            menu.Items.Add(item);
        }
        menu.Items.Add(new Separator());
        // %100 → %20, 10'ar adım; 9 seviye menüyü uzatacağı için alt menüde
        var opMenu = new MenuItem { Header = "Opaklık  (%" + (int)Math.Round(Vm.NoteOpacity * 100) + ") " };
        AutomationProperties.SetAutomationId(opMenu, "OpacityMenu");
        foreach (var lvl in NoteOpacity.Levels)
        {
            var level = lvl;
            var oi = new MenuItem
            {
                Header = "%" + (int)Math.Round(level * 100),
                IsChecked = Math.Abs(Vm.NoteOpacity - level) < 0.005,
                Tag = level
            };
            oi.Click += (_, _) => Vm.NoteOpacity = level;
            opMenu.Items.Add(oi);
        }
        menu.Items.Add(opMenu);
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Bu notu varsayılan yap", "MakeDefaultMenu", () => _manager.MakeDefault(this)));
        return menu;
    }

}
