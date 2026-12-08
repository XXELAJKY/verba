using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using ViaVerba.Ai;

namespace ViaVerba.Services;

/// <summary>Práca s dokumentom editora prepisu: zostavenie z výsledku AI, časti, hľadanie, export do DOCX.</summary>
public static class FlowDocHelper
{
    public const string H1 = "h1", H2 = "h2";
    public static readonly Brush ChangeBrush = new SolidColorBrush(Color.FromRgb(0xFF, 0xF3, 0xB0));
    public const double BodySize = 14.67, H1Size = 18.67, H2Size = 16;

    public static bool IsHeading(Paragraph p) => p.Tag is string t && (t == H1 || t == H2);

    public static void MakeHeading(Paragraph p, int level)
    {
        if (level == 0)
        {
            p.Tag = null; p.FontWeight = FontWeights.Normal; p.FontSize = BodySize; p.Margin = new Thickness(0, 0, 0, 6);
            return;
        }
        p.Tag = level == 1 ? H1 : H2;
        p.FontWeight = FontWeights.SemiBold; p.FontSize = level == 1 ? H1Size : H2Size;
        p.Foreground = new SolidColorBrush(Color.FromRgb(0x15, 0x23, 0x3B));
        p.Margin = new Thickness(0, 12, 0, 4);
    }

    /// <summary>Dokument z častí: nadpis časti (Nadpis 2) a jej text po odsekoch.</summary>
    public static FlowDocument Build(AiCorrectionResult r)
    {
        var doc = NewDoc();
        foreach (var s in r.Sections)
        {
            if (!string.IsNullOrWhiteSpace(s.Title))
            {
                var h = new Paragraph(new Run(s.Title.Trim())); MakeHeading(h, 2); doc.Blocks.Add(h);
            }
            var lines = (s.Text ?? "").Replace("\r\n", "\n").Split('\n');
            bool any = false;
            foreach (var line in lines)
            {
                if (line.Trim().Length == 0 && any) continue;
                var p = new Paragraph(new Run(line.TrimEnd())) { Margin = new Thickness(0, 0, 0, 6) };
                doc.Blocks.Add(p); any = true;
            }
            if (!any) doc.Blocks.Add(new Paragraph { Margin = new Thickness(0, 0, 0, 6) });
        }
        if (doc.Blocks.Count == 0) doc.Blocks.Add(new Paragraph());
        return doc;
    }

    public static FlowDocument NewDoc() => new() { FontFamily = new FontFamily(DocxWriter.DefaultFont), FontSize = BodySize, PagePadding = new Thickness(0), LineHeight = double.NaN };

    public static IEnumerable<Paragraph> Paragraphs(FlowDocument d) => Paragraphs(d.Blocks);

    private static IEnumerable<Paragraph> Paragraphs(BlockCollection blocks)
    {
        foreach (var b in blocks)
        {
            switch (b)
            {
                case Paragraph p: yield return p; break;
                case List l: foreach (var li in l.ListItems) foreach (var p in Paragraphs(li.Blocks)) yield return p; break;
                case Section s: foreach (var p in Paragraphs(s.Blocks)) yield return p; break;
                case Table t:
                    foreach (var g in t.RowGroups) foreach (var row in g.Rows) foreach (var c in row.Cells) foreach (var p in Paragraphs(c.Blocks)) yield return p;
                    break;
            }
        }
    }

    public static string Text(TextElement e) => new TextRange(e.ContentStart, e.ContentEnd).Text;

    /// <summary>Celý text (odseky oddelené novým riadkom).</summary>
    public static string PlainText(FlowDocument d, bool withHeadings = true) =>
        string.Join("\n", Paragraphs(d).Where(p => withHeadings || !IsHeading(p)).Select(p => Text(p).TrimEnd()));

    /// <summary>Časti podľa nadpisov: (nadpis, text). Bez nadpisov je jedna časť s celým textom.</summary>
    public static List<(string Title, string Text, Paragraph? Heading)> Parts(FlowDocument d)
    {
        var res = new List<(string, string, Paragraph?)>();
        string title = ""; Paragraph? head = null; var sb = new StringBuilder();
        void Flush() { if (head != null || sb.ToString().Trim().Length > 0) res.Add((title, sb.ToString().Trim(), head)); sb.Clear(); }
        foreach (var b in d.Blocks)
        {
            if (b is Paragraph p && IsHeading(p)) { Flush(); title = Text(p).Trim(); head = p; continue; }
            var t = BlockText(b);
            if (t.Length > 0) { if (sb.Length > 0) sb.Append('\n'); sb.Append(t); }
        }
        Flush();
        return res;
    }

    private static string BlockText(Block b) => b switch
    {
        Paragraph p => Text(p).TrimEnd(),
        List l => string.Join("\n", l.ListItems.Select((li, i) => (l.MarkerStyle == TextMarkerStyle.Decimal ? $"{i + 1}. " : "• ") + string.Join(" ", li.Blocks.Select(BlockText)))),
        Table t => string.Join("\n", t.RowGroups.SelectMany(g => g.Rows).Select(r => string.Join("\t", r.Cells.Select(c => string.Join(" ", c.Blocks.Select(BlockText)))))),
        Section s => string.Join("\n", s.Blocks.Select(BlockText)),
        _ => ""
    };

    /// <summary>Pozícia v odseku po zadanom počte znakov textu.</summary>
    public static TextPointer? PointerAt(Paragraph p, int offset)
    {
        var nav = p.ContentStart; int left = offset;
        while (nav != null && nav.CompareTo(p.ContentEnd) < 0)
        {
            if (nav.GetPointerContext(LogicalDirection.Forward) == TextPointerContext.Text)
            {
                var run = nav.GetTextInRun(LogicalDirection.Forward);
                if (left <= run.Length) return nav.GetPositionAtOffset(left);
                left -= run.Length;
            }
            nav = nav.GetNextContextPosition(LogicalDirection.Forward);
        }
        return left == 0 ? p.ContentEnd : null;
    }

    /// <summary>Nájde text od pozície (v rámci odsekov). Vráti rozsah alebo null.</summary>
    public static TextRange? Find(FlowDocument d, string text, TextPointer? from = null, StringComparison cmp = StringComparison.CurrentCulture)
    {
        if (string.IsNullOrEmpty(text)) return null;
        foreach (var p in Paragraphs(d))
        {
            if (from != null && p.ContentEnd.CompareTo(from) <= 0) continue;
            var t = Text(p);
            int startAt = 0;
            if (from != null && p.ContentStart.CompareTo(from) < 0) startAt = new TextRange(p.ContentStart, from).Text.Length;
            int i = startAt <= t.Length ? t.IndexOf(text, startAt, cmp) : -1;
            if (i < 0) continue;
            var a = PointerAt(p, i); var b = PointerAt(p, i + text.Length);
            if (a != null && b != null) return new TextRange(a, b);
        }
        return null;
    }

    private static readonly Regex Field = new(@"\[[^\[\]\r\n]{1,60}\]");

    /// <summary>Označí ďalšie [pole] za kurzorom (Tab v editore). Vráti false, ak už žiadne nie je.</summary>
    public static bool SelectNextField(System.Windows.Controls.RichTextBox rtb, TextPointer from)
    {
        foreach (var p in Paragraphs(rtb.Document))
        {
            if (p.ContentEnd.CompareTo(from) <= 0) continue;
            var t = Text(p);
            int startAt = p.ContentStart.CompareTo(from) < 0 ? new TextRange(p.ContentStart, from).Text.Length : 0;
            var m = Field.Match(t, Math.Min(startAt, t.Length));
            if (!m.Success) continue;
            var a = PointerAt(p, m.Index); var b = PointerAt(p, m.Index + m.Length);
            if (a == null || b == null) continue;
            rtb.Selection.Select(a, b);
            rtb.Focus();
            (a.Paragraph ?? p).BringIntoView();
            return true;
        }
        return false;
    }

    /// <summary>Zvýrazní v texte opravené úseky od AI, ktoré ešte čakajú na rozhodnutie.</summary>
    public static void MarkChanges(FlowDocument d, IEnumerable<AiChange> changes)
    {
        foreach (var c in changes.Where(c => c.Accepted == null && !string.IsNullOrWhiteSpace(c.Corrected)))
        {
            var r = Find(d, c.Corrected.Trim());
            r?.ApplyPropertyValue(TextElement.BackgroundProperty, ChangeBrush);
        }
    }

    // ----- export do DOCX -----
    public static List<DocParagraph> ToDocx(FlowDocument d)
    {
        var res = new List<DocParagraph>();
        foreach (var b in d.Blocks) AddBlock(res, b, 0);
        return res;
    }

    private static void AddBlock(List<DocParagraph> res, Block b, int indent)
    {
        switch (b)
        {
            case Paragraph p: res.Add(ToDoc(p, indent)); break;
            case List l:
                foreach (var li in l.ListItems)
                    foreach (var inner in li.Blocks)
                    {
                        if (inner is Paragraph ip)
                        {
                            var dp = ToDoc(ip, indent);
                            dp.Bullet = l.MarkerStyle is not (TextMarkerStyle.Decimal or TextMarkerStyle.LowerLatin or TextMarkerStyle.UpperLatin or TextMarkerStyle.LowerRoman or TextMarkerStyle.UpperRoman);
                            dp.Numbered = !dp.Bullet;
                            res.Add(dp);
                        }
                        else AddBlock(res, inner, indent + 1);
                    }
                break;
            case Table t:
                res.Add(new DocParagraph { Table = t.RowGroups.SelectMany(g => g.Rows).Select(r => r.Cells.Select(c => string.Join(" ", c.Blocks.Select(BlockText))).ToList()).ToList() });
                break;
            case Section s: foreach (var x in s.Blocks) AddBlock(res, x, indent); break;
        }
    }

    private static DocParagraph ToDoc(Paragraph p, int indent)
    {
        var dp = new DocParagraph
        {
            HeadingLevel = p.Tag as string == H1 ? 1 : p.Tag as string == H2 ? 2 : 0,
            Align = p.TextAlignment switch { TextAlignment.Center => DocAlign.Center, TextAlignment.Right => DocAlign.Right, TextAlignment.Justify => DocAlign.Justify, _ => DocAlign.Left },
            Indent = indent + (int)Math.Round(p.TextIndent > 0 ? 0 : p.Margin.Left / 24)
        };
        foreach (var inl in p.Inlines) AddInline(dp, inl);
        if (dp.HeadingLevel > 0) foreach (var r in dp.Runs) { r.Bold = false; r.SizePt = null; r.Color = null; }
        return dp;
    }

    private static void AddInline(DocParagraph dp, Inline inl)
    {
        switch (inl)
        {
            case Run r:
                dp.Runs.Add(new DocRun
                {
                    Text = r.Text,
                    Bold = r.FontWeight >= FontWeights.SemiBold,
                    Italic = r.FontStyle == FontStyles.Italic,
                    Underline = HasDeco(r, TextDecorationLocation.Underline),
                    Strike = HasDeco(r, TextDecorationLocation.Strikethrough),
                    Superscript = r.BaselineAlignment == BaselineAlignment.Superscript,
                    Subscript = r.BaselineAlignment == BaselineAlignment.Subscript,
                    Color = r.Foreground is SolidColorBrush fb && !IsDefaultInk(fb.Color) ? $"{fb.Color.R:X2}{fb.Color.G:X2}{fb.Color.B:X2}" : null,
                    Highlight = r.Background is SolidColorBrush bb && bb.Color.A > 0 && !SameColor(bb, ChangeBrush) && bb.Color != Colors.White ? "yellow" : null,
                    SizePt = Math.Abs(r.FontSize - BodySize) > 0.5 ? Math.Round(r.FontSize * 0.75 * 2) / 2 : null,
                    Font = r.FontFamily.Source != DocxWriter.DefaultFont ? r.FontFamily.Source : null
                });
                break;
            case LineBreak: dp.Runs.Add(new DocRun { Text = "\n" }); break;
            case Span s: foreach (var x in s.Inlines) AddInline(dp, x); break;
        }
    }

    private static bool HasDeco(Inline r, TextDecorationLocation loc)
    {
        for (DependencyObject? e = r; e is Inline i; e = i.Parent)
            if (i.TextDecorations?.Any(t => t.Location == loc) == true) return true;
        return false;
    }

    private static bool IsDefaultInk(Color c) => c == Colors.Black || (c.R < 0x40 && c.G < 0x50 && c.B < 0x60);
    private static bool SameColor(SolidColorBrush a, Brush b) => b is SolidColorBrush s && s.Color == a.Color;
}
