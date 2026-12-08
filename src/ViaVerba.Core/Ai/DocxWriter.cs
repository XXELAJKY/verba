using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security;
using System.Text;

namespace ViaVerba.Ai;

/// <summary>Úsek textu s formátom.</summary>
public class DocRun
{
    public string Text { get; set; } = "";
    public bool Bold, Italic, Underline, Strike, Superscript, Subscript;
    public string? Color;       // RRGGBB
    public string? Highlight;   // yellow, green…
    public double? SizePt;
    public string? Font;
}

public enum DocAlign { Left, Center, Right, Justify }

/// <summary>Odsek dokumentu: nadpis (úroveň 1–2), zoznam alebo bežný text.</summary>
public class DocParagraph
{
    public List<DocRun> Runs { get; set; } = new();
    public int HeadingLevel { get; set; }
    public DocAlign Align { get; set; }
    public bool Bullet, Numbered;
    public int Indent;          // úroveň odsadenia
    /// <summary>Riadky tabuľky (ak nie je null, odsek je tabuľka).</summary>
    public List<List<string>>? Table { get; set; }

    public static DocParagraph Plain(string text, int heading = 0) => new() { HeadingLevel = heading, Runs = { new DocRun { Text = text } } };
}

/// <summary>Jednoduchý zapisovač .docx (WordprocessingML) bez externých knižníc: odseky, nadpisy, B/I/U, farby, zoznamy, tabuľky.</summary>
public static class DocxWriter
{
    public const string DefaultFont = "Segoe UI";

    public static void Write(string path, IEnumerable<DocParagraph> paragraphs, string title = "")
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var tmp = path + ".part";
        using (var fs = File.Create(tmp))
        using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
        {
            Add(zip, "[Content_Types].xml", ContentTypes);
            Add(zip, "_rels/.rels", Rels);
            Add(zip, "word/_rels/document.xml.rels", DocRels);
            Add(zip, "word/styles.xml", Styles);
            Add(zip, "word/numbering.xml", Numbering);
            Add(zip, "docProps/core.xml", Core(title));
            Add(zip, "word/document.xml", Document(paragraphs));
        }
        File.Move(tmp, path, true);
    }

    private static void Add(ZipArchive z, string name, string content)
    {
        using var w = new StreamWriter(z.CreateEntry(name, CompressionLevel.Optimal).Open(), new UTF8Encoding(false));
        w.Write(content);
    }

    private static string X(string s) => SecurityElement.Escape(s) ?? "";

    public static string Document(IEnumerable<DocParagraph> paragraphs)
    {
        var sb = new StringBuilder();
        sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
        sb.Append("<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body>");
        foreach (var p in paragraphs)
        {
            if (p.Table != null) { sb.Append(Table(p.Table)); continue; }
            sb.Append("<w:p><w:pPr>");
            if (p.HeadingLevel > 0) sb.Append($"<w:pStyle w:val=\"Heading{Math.Clamp(p.HeadingLevel, 1, 2)}\"/>");
            if (p.Bullet || p.Numbered) sb.Append($"<w:numPr><w:ilvl w:val=\"{Math.Clamp(p.Indent, 0, 4)}\"/><w:numId w:val=\"{(p.Bullet ? 1 : 2)}\"/></w:numPr>");
            else if (p.Indent > 0) sb.Append($"<w:ind w:left=\"{p.Indent * 567}\"/>");
            if (p.Align != DocAlign.Left) sb.Append($"<w:jc w:val=\"{p.Align switch { DocAlign.Center => "center", DocAlign.Right => "right", _ => "both" }}\"/>");
            sb.Append("</w:pPr>");
            foreach (var r in p.Runs) sb.Append(Run(r));
            sb.Append("</w:p>");
        }
        sb.Append("<w:sectPr><w:pgSz w:w=\"11906\" w:h=\"16838\"/><w:pgMar w:top=\"1134\" w:right=\"1134\" w:bottom=\"1134\" w:left=\"1134\" w:header=\"708\" w:footer=\"708\" w:gutter=\"0\"/></w:sectPr>");
        sb.Append("</w:body></w:document>");
        return sb.ToString();
    }

    private static string Run(DocRun r)
    {
        var sb = new StringBuilder("<w:r><w:rPr>");
        if (r.Font != null) sb.Append($"<w:rFonts w:ascii=\"{X(r.Font)}\" w:hAnsi=\"{X(r.Font)}\" w:cs=\"{X(r.Font)}\"/>");
        if (r.Bold) sb.Append("<w:b/>");
        if (r.Italic) sb.Append("<w:i/>");
        if (r.Strike) sb.Append("<w:strike/>");
        if (r.Color != null) sb.Append($"<w:color w:val=\"{X(r.Color)}\"/>");
        if (r.SizePt is double pt) sb.Append($"<w:sz w:val=\"{(int)Math.Round(pt * 2)}\"/>");
        if (r.Highlight != null) sb.Append($"<w:highlight w:val=\"{X(r.Highlight)}\"/>");
        if (r.Underline) sb.Append("<w:u w:val=\"single\"/>");
        if (r.Superscript) sb.Append("<w:vertAlign w:val=\"superscript\"/>");
        else if (r.Subscript) sb.Append("<w:vertAlign w:val=\"subscript\"/>");
        sb.Append("</w:rPr>");
        var lines = r.Text.Replace("\r\n", "\n").Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            if (i > 0) sb.Append("<w:br/>");
            var parts = lines[i].Split('\t');
            for (int k = 0; k < parts.Length; k++)
            {
                if (k > 0) sb.Append("<w:tab/>");
                if (parts[k].Length > 0) sb.Append($"<w:t xml:space=\"preserve\">{X(parts[k])}</w:t>");
            }
        }
        sb.Append("</w:r>");
        return sb.ToString();
    }

    private static string Table(List<List<string>> rows)
    {
        int cols = rows.Count == 0 ? 1 : rows.Max(r => r.Count);
        var sb = new StringBuilder("<w:tbl><w:tblPr><w:tblStyle w:val=\"TableGrid\"/><w:tblW w:w=\"0\" w:type=\"auto\"/>");
        sb.Append("<w:tblBorders><w:top w:val=\"single\" w:sz=\"4\" w:color=\"A0A0A0\"/><w:left w:val=\"single\" w:sz=\"4\" w:color=\"A0A0A0\"/><w:bottom w:val=\"single\" w:sz=\"4\" w:color=\"A0A0A0\"/><w:right w:val=\"single\" w:sz=\"4\" w:color=\"A0A0A0\"/><w:insideH w:val=\"single\" w:sz=\"4\" w:color=\"A0A0A0\"/><w:insideV w:val=\"single\" w:sz=\"4\" w:color=\"A0A0A0\"/></w:tblBorders></w:tblPr><w:tblGrid>");
        for (int c = 0; c < cols; c++) sb.Append("<w:gridCol/>");
        sb.Append("</w:tblGrid>");
        foreach (var row in rows)
        {
            sb.Append("<w:tr>");
            for (int c = 0; c < cols; c++)
                sb.Append($"<w:tc><w:p><w:r><w:t xml:space=\"preserve\">{X(c < row.Count ? row[c] : "")}</w:t></w:r></w:p></w:tc>");
            sb.Append("</w:tr>");
        }
        sb.Append("</w:tbl><w:p/>");
        return sb.ToString();
    }

    private const string ContentTypes = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/word/document.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml\"/><Override PartName=\"/word/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.styles+xml\"/><Override PartName=\"/word/numbering.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.numbering+xml\"/><Override PartName=\"/docProps/core.xml\" ContentType=\"application/vnd.openxmlformats-package.core-properties+xml\"/></Types>";
    private const string Rels = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"word/document.xml\"/><Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties\" Target=\"docProps/core.xml\"/></Relationships>";
    private const string DocRels = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/><Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/numbering\" Target=\"numbering.xml\"/></Relationships>";

    private static string Core(string title) => "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><cp:coreProperties xmlns:cp=\"http://schemas.openxmlformats.org/package/2006/metadata/core-properties\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\" xmlns:dcterms=\"http://purl.org/dc/terms/\" xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\">" +
        $"<dc:title>{X(title)}</dc:title><dc:creator>Via.Verba</dc:creator><dcterms:created xsi:type=\"dcterms:W3CDTF\">{DateTime.UtcNow:yyyy-MM-ddTHH:mm:ssZ}</dcterms:created></cp:coreProperties>";

    private static readonly string Styles = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><w:styles xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\">" +
        $"<w:docDefaults><w:rPrDefault><w:rPr><w:rFonts w:ascii=\"{DefaultFont}\" w:hAnsi=\"{DefaultFont}\" w:cs=\"{DefaultFont}\"/><w:sz w:val=\"22\"/><w:lang w:val=\"sk-SK\"/></w:rPr></w:rPrDefault><w:pPrDefault><w:pPr><w:spacing w:after=\"120\" w:line=\"276\" w:lineRule=\"auto\"/></w:pPr></w:pPrDefault></w:docDefaults>" +
        "<w:style w:type=\"paragraph\" w:default=\"1\" w:styleId=\"Normal\"><w:name w:val=\"Normal\"/></w:style>" +
        "<w:style w:type=\"paragraph\" w:styleId=\"Heading1\"><w:name w:val=\"heading 1\"/><w:basedOn w:val=\"Normal\"/><w:next w:val=\"Normal\"/><w:pPr><w:keepNext/><w:spacing w:before=\"240\" w:after=\"80\"/><w:outlineLvl w:val=\"0\"/></w:pPr><w:rPr><w:b/><w:sz w:val=\"28\"/></w:rPr></w:style>" +
        "<w:style w:type=\"paragraph\" w:styleId=\"Heading2\"><w:name w:val=\"heading 2\"/><w:basedOn w:val=\"Normal\"/><w:next w:val=\"Normal\"/><w:pPr><w:keepNext/><w:spacing w:before=\"200\" w:after=\"60\"/><w:outlineLvl w:val=\"1\"/></w:pPr><w:rPr><w:b/><w:sz w:val=\"24\"/></w:rPr></w:style>" +
        "<w:style w:type=\"table\" w:styleId=\"TableGrid\"><w:name w:val=\"Table Grid\"/></w:style></w:styles>";

    private const string Numbering = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><w:numbering xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\">" +
        "<w:abstractNum w:abstractNumId=\"0\"><w:lvl w:ilvl=\"0\"><w:start w:val=\"1\"/><w:numFmt w:val=\"bullet\"/><w:lvlText w:val=\"•\"/><w:lvlJc w:val=\"left\"/><w:pPr><w:ind w:left=\"720\" w:hanging=\"360\"/></w:pPr></w:lvl><w:lvl w:ilvl=\"1\"><w:start w:val=\"1\"/><w:numFmt w:val=\"bullet\"/><w:lvlText w:val=\"–\"/><w:lvlJc w:val=\"left\"/><w:pPr><w:ind w:left=\"1440\" w:hanging=\"360\"/></w:pPr></w:lvl></w:abstractNum>" +
        "<w:abstractNum w:abstractNumId=\"1\"><w:lvl w:ilvl=\"0\"><w:start w:val=\"1\"/><w:numFmt w:val=\"decimal\"/><w:lvlText w:val=\"%1.\"/><w:lvlJc w:val=\"left\"/><w:pPr><w:ind w:left=\"720\" w:hanging=\"360\"/></w:pPr></w:lvl><w:lvl w:ilvl=\"1\"><w:start w:val=\"1\"/><w:numFmt w:val=\"lowerLetter\"/><w:lvlText w:val=\"%2)\"/><w:lvlJc w:val=\"left\"/><w:pPr><w:ind w:left=\"1440\" w:hanging=\"360\"/></w:pPr></w:lvl></w:abstractNum>" +
        "<w:num w:numId=\"1\"><w:abstractNumId w:val=\"0\"/></w:num><w:num w:numId=\"2\"><w:abstractNumId w:val=\"1\"/></w:num></w:numbering>";
}
