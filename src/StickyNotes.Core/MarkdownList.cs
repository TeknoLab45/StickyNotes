using System.Globalization;
using System.Text.RegularExpressions;

namespace StickyNotes.Core;

/// <summary>Markdown liste satırı: işaretin uzunluğu, Enter'da yeni satıra yazılacak işaret, maddenin boş olup olmadığı.</summary>
public sealed record ListLine(int PrefixLength, string NextPrefix, bool IsEmpty);

/// <summary>
/// Ekranda gizlenen kısım: girinti + işaret + boşluklar (görev kutusu "[ ]" maddenin metni sayılır).
/// <see cref="Number"/> numaralı maddede kaynaktaki sayı, madde imlide null.
/// </summary>
public sealed record ListMarker(string Indent, string Marker, string Spaces, long? Number)
{
    public int PrefixLength => Indent.Length + Marker.Length + Spaces.Length;
    public string Prefix => Indent + Marker + Spaces;
    public int Column => ColumnOf(Indent);
    public static int ColumnOf(string indent) => indent.Sum(c => c == '\t' ? 4 : 1);
}

/// <summary>Satırın görünümü: iç içelik düzeyi (0..) ve numaralı maddede ekranda gösterilecek sayı (madde imlide 0).</summary>
public sealed record ListView(ListMarker Marker, int Level, int Number);

/// <summary>Bir düzenlemenin sonucu: yeni metin, biçimler ve seçim.</summary>
public sealed record TextEdit(string Text, List<Mark> Marks, int Start, int End);

/// <summary>Editördeki liste davranışının saf mantığı: "- ", "* ", "+ ", "1. ", "1) " ve görev "- [ ] ".</summary>
public static partial class MarkdownList
{
    [GeneratedRegex(@"^([ \t]*)([-*+]|\d{1,9}[.)])( +)(\[[ xX]\](?: +|$))?")]
    private static partial Regex Prefix();

    /// <summary>Boşluk tuşuna basıldığında listeye dönüşecek satır başı ("-", "1.").</summary>
    [GeneratedRegex(@"^[ \t]*([-*+]|[1-9]\d{0,8}[.)])$")]
    private static partial Regex Trigger();

    public static bool IsTrigger(string beforeCaret) => Trigger().IsMatch(beforeCaret);

    /// <summary>Satır liste maddesi değilse null.</summary>
    public static ListLine? Parse(string line)
    {
        var m = Prefix().Match(line);
        if (!m.Success) return null;
        var marker = m.Groups[2].Value;
        if (char.IsDigit(marker[0]))
            marker = (long.Parse(marker[..^1], CultureInfo.InvariantCulture) + 1).ToString(CultureInfo.InvariantCulture) + marker[^1];
        var next = m.Groups[1].Value + marker + " " + (m.Groups[4].Success ? "[ ] " : "");
        return new ListLine(m.Length, next, string.IsNullOrWhiteSpace(line[m.Length..]));
    }

    /// <summary>Satırın ekranda madde imine dönüşen kısmı; liste maddesi değilse null.</summary>
    public static ListMarker? MarkerOf(string line)
    {
        var m = Prefix().Match(line);
        if (!m.Success) return null;
        var marker = m.Groups[2].Value;
        long? number = char.IsDigit(marker[0]) ? long.Parse(marker[..^1], CultureInfo.InvariantCulture) : null;
        return new ListMarker(m.Groups[1].Value, marker, m.Groups[3].Value, number);
    }

    /// <summary>
    /// Her satır için görünüm (liste değilse null). Düzey, önceki maddelere göre girintiden çıkar (2, 3 ya da 4 boşluk fark etmez).
    /// Numaralar Markdown'daki gibi ilk maddeden itibaren sırayla gösterilir; kaynak metin değişmez.
    /// </summary>
    public static List<ListView?> Views(IReadOnlyList<string> lines)
    {
        var result = new List<ListView?>(lines.Count);
        var stack = new List<(int Column, int Next)>();   // Next: sıradaki numaralı maddenin sayısı, 0 = madde imli
        foreach (var line in lines)
        {
            var m = MarkerOf(line);
            if (m is null)
            {
                if (line.Length > 0 && !char.IsWhiteSpace(line[0])) stack.Clear();
                result.Add(null);
                continue;
            }
            while (stack.Count > 0 && stack[^1].Column > m.Column) stack.RemoveAt(stack.Count - 1);
            var sibling = stack.Count > 0 && stack[^1].Column == m.Column;
            var number = 0;
            if (m.Number is { } n)
                number = sibling && stack[^1].Next > 0 ? stack[^1].Next : (int)Math.Max(1, n);
            var entry = (m.Column, number > 0 ? number + 1 : 0);
            if (sibling) stack[^1] = entry;
            else stack.Add(entry);
            result.Add(new ListView(m, stack.Count - 1, number));
        }
        return result;
    }

    /// <summary>
    /// Liste maddesinde Enter. Boş maddede bir düzey dışarı alır, en dışta listeden çıkar; dolu maddede yeni madde açar.
    /// İmlecin satırı liste maddesi değilse null.
    /// </summary>
    public static TextEdit? Enter(string text, IReadOnlyList<Mark> marks, int caret)
    {
        var (start, end) = LineAt(text, caret);
        var line = text[start..end];
        var item = Parse(line);
        var marker = MarkerOf(line);
        if (item is null || marker is null) return null;

        if (item.IsEmpty)
        {
            if (marker.Column > 0) return Outdent(text, marks, caret, caret);
            var (t, m) = RichText.Replace(text, marks, start, end, "");
            return new TextEdit(t, m, start, start);
        }

        // İmleç görev kutusunun önündeyse yeni madde kutusuz açılır (kutu metinle birlikte alt satıra iner).
        var at = Math.Max(caret, start + marker.PrefixLength);
        var next = at - start >= item.PrefixLength ? item.NextPrefix : MarkerOf(item.NextPrefix)!.Prefix;
        var (newText, newMarks) = RichText.Replace(text, marks, at, at, "\n" + next);
        var edit = new TextEdit(newText, newMarks, at + 1 + next.Length, at + 1 + next.Length);
        return marker.Number is null ? edit : RenumberAfter(edit, at + 1);
    }

    /// <summary>Tab: seçimdeki liste satırlarını bir düzey içeri alır. Liste satırı yoksa null.</summary>
    public static TextEdit? Indent(string text, IReadOnlyList<Mark> marks, int start, int end) =>
        Shift(text, marks, start, end, outdent: false);

    /// <summary>Shift+Tab: seçimdeki liste satırlarını üst maddenin girintisine alır. Liste satırı yoksa null.</summary>
    public static TextEdit? Outdent(string text, IReadOnlyList<Mark> marks, int start, int end) =>
        Shift(text, marks, start, end, outdent: true);

    private static TextEdit? Shift(string text, IReadOnlyList<Mark> marks, int start, int end, bool outdent)
    {
        var first = LineAt(text, start).Start;
        var count = text[first..Math.Max(first, end)].Count(c => c == '\n') + 1;
        var index = text[..first].Count(c => c == '\n');
        var edit = new TextEdit(text, marks.ToList(), start, end);
        var any = false;
        for (var i = index; i < index + count; i++)
        {
            var lines = edit.Text.Split('\n');
            var marker = MarkerOf(lines[i]);
            if (marker is null) continue;
            any = true;
            var at = lines.Take(i).Sum(l => l.Length + 1);

            string indent;
            if (outdent)
            {
                if (marker.Column == 0) continue;
                indent = Previous(lines, i, m => m.Column < marker.Column)?.Indent ?? "";
            }
            else indent = marker.Indent + new string(' ', marker.Marker.Length + 1);
            var column = ListMarker.ColumnOf(indent);

            var newMarker = marker.Marker;
            if (marker.Number is not null)
            {
                // Yeni düzeyde önceki kardeş varsa onun devamı, yoksa 1.
                var sibling = Previous(lines, i, m => m.Column <= column);
                var number = sibling is { Number: { } n } && sibling.Column == column ? n + 1 : 1;
                newMarker = number.ToString(CultureInfo.InvariantCulture) + marker.Marker[^1];
            }
            edit = ReplaceRange(edit, at, marker.Indent.Length + marker.Marker.Length, indent + newMarker);

            if (marker.Number is { } old)
            {
                // İçeri alınca eski düzeydeki boşluk kapanır; dışarı alınca yeni düzeydeki sonrakiler devam eder.
                edit = outdent ? RenumberAfter(edit, at) : Renumber(edit, i + 1, marker.Column, old);
            }
        }
        return any ? edit : null;
    }

    /// <summary>i'den önceki, koşula uyan en yakın liste maddesi (aynı liste bloğu içinde).</summary>
    private static ListMarker? Previous(string[] lines, int i, Func<ListMarker, bool> match)
    {
        for (var j = i - 1; j >= 0; j--)
        {
            var m = MarkerOf(lines[j]);
            if (m is null) return null;
            if (match(m)) return m;
        }
        return null;
    }

    /// <summary><paramref name="at"/> konumundaki numaralı maddeden sonraki kardeşleri sırayla numaralar.</summary>
    private static TextEdit RenumberAfter(TextEdit edit, int at)
    {
        var index = edit.Text[..at].Count(c => c == '\n');
        var marker = MarkerOf(edit.Text.Split('\n')[index]);
        return marker?.Number is { } n ? Renumber(edit, index + 1, marker.Column, n + 1) : edit;
    }

    private static TextEdit Renumber(TextEdit edit, int index, int column, long number)
    {
        for (var i = index; ; i++)
        {
            var lines = edit.Text.Split('\n');
            if (i >= lines.Length) break;
            var m = MarkerOf(lines[i]);
            if (m is null || m.Column < column) break;
            if (m.Column > column) continue;
            if (m.Number is null) break;
            var at = lines.Take(i).Sum(l => l.Length + 1) + m.Indent.Length;
            edit = ReplaceRange(edit, at, m.Marker.Length, number.ToString(CultureInfo.InvariantCulture) + m.Marker[^1]);
            number++;
        }
        return edit;
    }

    private static TextEdit ReplaceRange(TextEdit edit, int at, int length, string insert)
    {
        var (text, marks) = RichText.Replace(edit.Text, edit.Marks, at, at + length, insert);
        int Move(int p) => p < at ? p : Math.Max(at + insert.Length, p + insert.Length - length);
        return new TextEdit(text, marks, Move(edit.Start), Move(edit.End));
    }

    /// <summary>Konumun bulunduğu satırın [başlangıç, bitiş) aralığı (bitiş '\n' hariç).</summary>
    public static (int Start, int End) LineAt(string text, int position)
    {
        var start = position <= 0 ? 0 : text.LastIndexOf('\n', position - 1) + 1;
        var end = text.IndexOf('\n', Math.Max(0, position));
        return (start, end < 0 ? text.Length : end);
    }

    /// <summary>
    /// Kopyalanacak/silinecek aralık: seçim bir maddenin metninin başında başlayıp satır sonunu aşıyor ya da maddenin
    /// metninin tamamını kapsıyorsa gizli işaret de aralığa katılır. <paramref name="wholeLineOnly"/> (silme): yalnızca
    /// birden çok satır tam seçiliyse katılır, böylece tek maddenin metnini silmek maddeyi kaldırmaz.
    /// </summary>
    public static (int Start, int End) WithMarker(string text, int start, int end, bool wholeLineOnly = false)
    {
        if (start >= end) return (start, end);
        var line = LineAt(text, start);
        var marker = MarkerOf(text[line.Start..line.End]);
        if (marker is null || start > line.Start + marker.PrefixLength) return (start, end);
        var include = wholeLineOnly
            ? end > line.End && end == LineAt(text, end).End
            : end >= line.End;
        return include ? (line.Start, end) : (start, end);
    }

    /// <summary>
    /// Yapıştırma: [start,end) yerine metin. Boş bir maddeye liste metni yapıştırılırsa işaret iki kez yazılmaz.
    /// </summary>
    public static TextEdit Paste(string text, IReadOnlyList<Mark> marks, int start, int end, string insert)
    {
        var line = LineAt(text, start);
        var marker = MarkerOf(text[line.Start..line.End]);
        if (marker is not null && start == line.Start + marker.PrefixLength && MarkerOf(insert.Split('\n')[0]) is not null)
            start = line.Start;
        var (t, m) = RichText.Replace(text, marks, start, end, insert);
        return new TextEdit(t, m, start + insert.Length, start + insert.Length);
    }
}
