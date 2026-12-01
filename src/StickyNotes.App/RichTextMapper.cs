using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using StickyNotes.Core;
using ListView = StickyNotes.Core.ListView;

namespace StickyNotes.App;

/// <summary>
/// FlowDocument ↔ (Markdown metni, biçim aralıkları) dönüşümü. Ofsetler Markdown metnindeki UTF-16 kod birimidir.
/// Her satır bir paragraftır. Liste satırı tek maddeli bir List içinde çizilir: işaret ("- ", "  1. ") belgede yazı olarak
/// bulunmaz, paragrafın Tag'inde aynen saklanır ve okurken geri eklenir; böylece aç-kaydet metni değiştirmez.
/// Read, GetOffset ve GetPointer aynı satır sayımını (<see cref="Lines"/>) kullanır.
/// </summary>
internal static class RichTextMapper
{
    private const int BoldFlag = 1, UnderlineFlag = 2, StrikeFlag = 4;
    private const double MarkerWidth = 18, LevelWidth = 18;

    /// <summary>Belgeyi metin + biçim aralıklarından baştan kurar.</summary>
    public static void Write(FlowDocument doc, string text, IReadOnlyList<Mark> marks)
    {
        doc.Blocks.Clear();
        foreach (var spec in Specs(text)) doc.Blocks.Add(Build(spec, marks));
    }

    /// <summary>
    /// Belgeyi hedef metne getirir; yalnızca değişen satırların bloklarını yeniler (geri alma ve imleç için küçük adım).
    /// Kullanıcının dönüşümü geri aldığı düz "- " satırları, değişmedikçe düz kalır; <paramref name="convertLine"/> hariç.
    /// </summary>
    public static void Update(FlowDocument doc, string text, IReadOnlyList<Mark> marks, int convertLine = -1)
    {
        var specs = Specs(text);
        var blocks = doc.Blocks.ToList();

        bool Same(Block block, int i)
        {
            var list = block as List;
            var p = block as Paragraph;
            if (list != null)
            {
                if (list.ListItems.Count != 1 || list.ListItems.FirstListItem.Blocks.Count != 1) return false;
                p = list.ListItems.FirstListItem.Blocks.FirstBlock as Paragraph;
            }
            if (p is null) return false;

            var spec = specs[i];
            var prefix = list != null ? p.Tag as string ?? "- " : "";
            var sb = new StringBuilder(prefix);
            var flags = new List<int>();
            foreach (var leaf in Leaves(p.Inlines))
            {
                if (leaf is not Run run) return false;
                sb.Append(run.Text);
                var f = FormatOf(run);
                for (var k = 0; k < run.Text.Length; k++) flags.Add(f);
            }
            if (sb.ToString() != spec.Line) return false;
            for (var k = 0; k < flags.Count; k++)
                if (FlagsAt(marks, spec.Start + prefix.Length + k) != flags[k]) return false;

            if (list is null) return i != convertLine;   // düz paragraf: metin aynıysa olduğu gibi kalır
            return spec.View is { } v && prefix == v.Marker.Prefix && list.Margin.Left == v.Level * LevelWidth
                   && list.MarkerStyle == StyleOf(v) && (v.Number == 0 || list.StartIndex == v.Number);
        }

        var head = 0;
        while (head < blocks.Count && head < specs.Count && Same(blocks[head], head)) head++;
        var tail = 0;
        while (tail < blocks.Count - head && tail < specs.Count - head && Same(blocks[blocks.Count - 1 - tail], specs.Count - 1 - tail)) tail++;

        var after = tail > 0 ? blocks[blocks.Count - tail] : null;
        for (var i = head; i < specs.Count - tail; i++)
        {
            var block = Build(specs[i], marks);
            if (after != null) doc.Blocks.InsertBefore(after, block);
            else doc.Blocks.Add(block);
        }
        for (var i = head; i < blocks.Count - tail; i++) doc.Blocks.Remove(blocks[i]);
    }

    private sealed record LineSpec(string Line, int Start, ListView? View);

    private static List<LineSpec> Specs(string text)
    {
        var lines = text.Split('\n');
        var views = MarkdownList.Views(lines);
        var result = new List<LineSpec>(lines.Length);
        var start = 0;
        for (var i = 0; i < lines.Length; i++)
        {
            result.Add(new LineSpec(lines[i], start, views[i]));
            start += lines[i].Length + 1;
        }
        return result;
    }

    private static TextMarkerStyle StyleOf(ListView v) =>
        v.Number > 0 ? TextMarkerStyle.Decimal
        : v.Level == 0 ? TextMarkerStyle.Disc
        : v.Level == 1 ? TextMarkerStyle.Circle
        : TextMarkerStyle.Square;

    private static Block Build(LineSpec spec, IReadOnlyList<Mark> marks)
    {
        var p = new Paragraph();
        var line = spec.Line;
        var i = spec.View?.Marker.PrefixLength ?? 0;
        while (i < line.Length)
        {
            var flags = FlagsAt(marks, spec.Start + i);
            var j = i + 1;
            while (j < line.Length && FlagsAt(marks, spec.Start + j) == flags) j++;

            var run = new Run(line.Substring(i, j - i));
            if ((flags & BoldFlag) != 0) run.FontWeight = FontWeights.Bold;
            var decos = new TextDecorationCollection();
            if ((flags & UnderlineFlag) != 0) foreach (var d in TextDecorations.Underline) decos.Add(d);
            if ((flags & StrikeFlag) != 0) foreach (var d in TextDecorations.Strikethrough) decos.Add(d);
            if (decos.Count > 0) run.TextDecorations = decos;
            p.Inlines.Add(run);
            i = j;
        }
        if (spec.View is not { } view) return p;

        p.Tag = view.Marker.Prefix;
        var list = new List(new ListItem(p) { Margin = new Thickness(0) })
        {
            Margin = new Thickness(view.Level * LevelWidth, 0, 0, 0),
            Padding = new Thickness(view.Number >= 10 ? MarkerWidth + 8 : MarkerWidth, 0, 0, 0),
            MarkerOffset = 6,
            MarkerStyle = StyleOf(view)
        };
        if (view.Number > 0) list.StartIndex = view.Number;
        return list;
    }

    /// <summary>Belgedeki satır: paragraf, gizli liste işareti (düz satırda "") ve Markdown metnindeki yeri.</summary>
    internal readonly record struct Line(Paragraph Paragraph, string Prefix, int Start, int Length)
    {
        public int ContentStart => Start + Prefix.Length;
        public int End => Start + Length;
    }

    public static List<Line> Lines(FlowDocument doc)
    {
        var result = new List<Line>();
        var start = 0;

        void Walk(IEnumerable<Block> blocks, bool inList)
        {
            foreach (var block in blocks)
            {
                if (block is Paragraph p)
                {
                    var prefix = inList ? p.Tag as string ?? "- " : "";
                    var length = prefix.Length + ParagraphLength(p);
                    result.Add(new Line(p, prefix, start, length));
                    start += length + 1;
                }
                else if (block is List list)
                {
                    foreach (var item in list.ListItems) Walk(item.Blocks, true);
                }
                else if (block is Section section) Walk(section.Blocks, inList);
            }
        }

        Walk(doc.Blocks, false);
        return result;
    }

    /// <summary>Belgeyi Markdown metni ve (normalize edilmiş) biçim aralıklarına çevirir.</summary>
    public static (string Text, List<Mark> Marks) Read(FlowDocument doc)
    {
        var sb = new StringBuilder();
        var raw = new List<Mark>();
        var first = true;
        foreach (var line in Lines(doc))
        {
            if (!first) sb.Append('\n');
            first = false;
            sb.Append(line.Prefix);
            foreach (var leaf in Leaves(line.Paragraph.Inlines))
            {
                if (leaf is Run run)
                {
                    var start = sb.Length;
                    sb.Append(run.Text);
                    var flags = FormatOf(run);
                    if (flags == 0 || run.Text.Length == 0) continue;
                    if ((flags & BoldFlag) != 0) raw.Add(new Mark(MarkTypes.Bold, start, sb.Length));
                    if ((flags & UnderlineFlag) != 0) raw.Add(new Mark(MarkTypes.Underline, start, sb.Length));
                    if ((flags & StrikeFlag) != 0) raw.Add(new Mark(MarkTypes.Strike, start, sb.Length));
                }
                else if (leaf is LineBreak) sb.Append('\n');
            }
        }
        var text = sb.ToString();
        return (text, RichText.Normalize(raw, text.Length));
    }

    /// <summary>Belge konumunun metin ofseti (Read ile aynı sayım). Paragraftan önceki konum satır başıdır.</summary>
    public static int GetOffset(FlowDocument doc, TextPointer pointer)
    {
        var end = 0;
        foreach (var line in Lines(doc))
        {
            var p = line.Paragraph;
            if (pointer.CompareTo(p.ContentStart) < 0) return line.Start;
            if (pointer.CompareTo(p.ContentEnd) <= 0) return line.ContentStart + OffsetInParagraph(p, pointer);
            end = line.End;
        }
        return end;
    }

    /// <summary>Metin ofsetinin belge konumu (GetOffset'in tersi). Gizli işaretin içi madde metninin başıdır.</summary>
    public static TextPointer GetPointer(FlowDocument doc, int offset)
    {
        foreach (var line in Lines(doc))
            if (offset <= line.End) return PointerInParagraph(line.Paragraph, Math.Max(0, offset - line.ContentStart));
        return doc.ContentEnd;
    }

    private static int FlagsAt(IReadOnlyList<Mark> marks, int index)
    {
        var flags = 0;
        foreach (var m in marks)
        {
            if (m.Start > index || index >= m.End) continue;
            flags |= m.Type switch
            {
                MarkTypes.Bold => BoldFlag,
                MarkTypes.Underline => UnderlineFlag,
                MarkTypes.Strike => StrikeFlag,
                _ => 0
            };
        }
        return flags;
    }

    /// <summary>Run'dan paragrafa kadar zincirdeki YEREL biçim değerleri (miras alınan değerler sayılmaz).</summary>
    private static int FormatOf(Run run)
    {
        var flags = 0;
        var weightSeen = false;   // en yakın yerel kalınlık geçerlidir (yazarken kalın kapatılınca "Normal" yazılır)
        DependencyObject? node = run;
        while (node is not null)
        {
            if (!weightSeen && node.ReadLocalValue(TextElement.FontWeightProperty) is FontWeight w)
            {
                weightSeen = true;
                if (w.ToOpenTypeWeight() >= FontWeights.Bold.ToOpenTypeWeight()) flags |= BoldFlag;
            }

            if (node.ReadLocalValue(Inline.TextDecorationsProperty) is TextDecorationCollection decos)
            {
                foreach (var d in decos)
                {
                    if (d.Location == TextDecorationLocation.Underline) flags |= UnderlineFlag;
                    else if (d.Location == TextDecorationLocation.Strikethrough) flags |= StrikeFlag;
                }
            }

            if (node is Paragraph) break;
            node = LogicalTreeHelper.GetParent(node);
        }
        return flags;
    }

    /// <summary>Paragraftaki yaprak inline'lar (Span'ler açılmış), belge sırasında.</summary>
    private static IEnumerable<Inline> Leaves(InlineCollection inlines)
    {
        foreach (var inline in inlines)
        {
            if (inline is Span span)
            {
                foreach (var leaf in Leaves(span.Inlines)) yield return leaf;
            }
            else yield return inline;
        }
    }

    private static int LeafLength(Inline leaf) => leaf switch
    {
        Run run => run.Text.Length,
        LineBreak => 1,
        _ => 0
    };

    private static int ParagraphLength(Paragraph p)
    {
        var len = 0;
        foreach (var leaf in Leaves(p.Inlines)) len += LeafLength(leaf);
        return len;
    }

    private static int OffsetInParagraph(Paragraph p, TextPointer pointer)
    {
        var offset = 0;
        foreach (var leaf in Leaves(p.Inlines))
        {
            if (leaf is Run run)
            {
                if (pointer.CompareTo(run.ContentEnd) >= 0) { offset += run.Text.Length; continue; }
                if (pointer.CompareTo(run.ContentStart) <= 0) return offset;
                return offset + run.ContentStart.GetOffsetToPosition(pointer);
            }
            offset += LeafLength(leaf);
        }
        return offset;
    }

    private static TextPointer PointerInParagraph(Paragraph p, int k)
    {
        foreach (var leaf in Leaves(p.Inlines))
        {
            if (leaf is Run run)
            {
                if (k <= run.Text.Length)
                    return run.ContentStart.GetPositionAtOffset(k) ?? run.ContentEnd;
                k -= run.Text.Length;
            }
            else k -= LeafLength(leaf);
        }
        return p.ContentEnd.GetInsertionPosition(LogicalDirection.Backward) ?? p.ContentEnd;
    }
}
