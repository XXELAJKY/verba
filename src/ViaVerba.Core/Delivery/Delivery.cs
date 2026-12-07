#pragma warning disable SYSLIB0014
using System.Net;
using System.Net.Mail;
using System.Xml.Linq;
using ViaVerba.Crypto;
using ViaVerba.Models;

namespace ViaVerba.Delivery;

/// <summary>Balik na odoslanie: zvukovy subor (volitelne zasifrovany) + XML manifest s metadatami.</summary>
/// <summary>Zvuk (volitelne .venc) + subor vlastnosti .json (vzdy) + volitelny XML manifest.</summary>
public record DictationPackage(string AudioPath, string MetadataPath, string? ManifestPath, bool Encrypted)
{
    public IEnumerable<string> Files => new[] { AudioPath, MetadataPath, ManifestPath }.Where(f => !string.IsNullOrEmpty(f))!;
}

public static class PackageBuilder
{
    public static string BuildManifest(DictationMetadata meta, bool encrypted)
        => new XDocument(new XElement("Dictation",
            new XElement("FileName", meta.FileName),
            new XElement("Author", meta.Author),
            new XElement("Priority", meta.Priority),
            new XElement("RecordType", meta.RecordType),
            new XElement("Note", meta.Note),
            new XElement("DurationSeconds", meta.DurationSeconds),
            new XElement("SampleRate", meta.SampleRate),
            new XElement("Channels", meta.Channels),
            new XElement("CreatedAt", meta.CreatedAt.ToString("s")),
            new XElement("Encrypted", encrypted),
            new XElement("IndexMarkersSec", meta.IndexMarkersSec.Select(m => new XElement("Mark", m)))
        )).ToString();

    public static DictationPackage Build(string wavPath, DictationMetadata meta, string workDir, string? password, bool includeXml = true)
    {
        Directory.CreateDirectory(workDir);
        bool enc = !string.IsNullOrEmpty(password);
        var audio = Path.Combine(workDir, Path.GetFileName(wavPath) + (enc ? ".venc" : ""));
        if (enc) DictationCrypto.EncryptFile(wavPath, audio, password!);
        else File.Copy(wavPath, audio, true);
        var json = Path.Combine(workDir, Path.GetFileNameWithoutExtension(wavPath) + ".json");
        File.WriteAllText(json, System.Text.Json.JsonSerializer.Serialize(meta, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        string? manifest = null;
        if (includeXml)
        {
            manifest = Path.Combine(workDir, Path.GetFileNameWithoutExtension(wavPath) + ".xml");
            File.WriteAllText(manifest, BuildManifest(meta, enc));
        }
        return new DictationPackage(audio, json, manifest, enc);
    }
}

public interface IDictationSender { Task SendAsync(DictationPackage package, CancellationToken ct = default); }

public record EmailOptions(string Host, int Port, bool UseSsl, string? User, string? Password, string From, string To);

public class EmailSender : IDictationSender
{
    private readonly EmailOptions _o;
    public EmailSender(EmailOptions o) => _o = o;

    public async Task SendAsync(DictationPackage package, CancellationToken ct = default)
    {
        using var msg = new MailMessage(_o.From, _o.To) { Subject = $"Diktat {Path.GetFileName(package.AudioPath)}", Body = "Diktat v prilohe." };
        foreach (var f in package.Files) msg.Attachments.Add(new Attachment(f));
        using var smtp = new SmtpClient(_o.Host, _o.Port) { EnableSsl = _o.UseSsl };
        if (!string.IsNullOrEmpty(_o.User)) smtp.Credentials = new NetworkCredential(_o.User, _o.Password);
        await smtp.SendMailAsync(msg, ct);
    }
}

public record FtpOptions(string BaseUrl, string? User, string? Password);

public class FtpSender : IDictationSender
{
    private readonly FtpOptions _o;
    public FtpSender(FtpOptions o) => _o = o;

    public async Task SendAsync(DictationPackage package, CancellationToken ct = default)
    {
        foreach (var path in package.Files)
        {
            var url = _o.BaseUrl.TrimEnd('/') + "/" + Uri.EscapeDataString(Path.GetFileName(path));
            var req = (FtpWebRequest)WebRequest.Create(url);
            req.Method = WebRequestMethods.Ftp.UploadFile;
            if (!string.IsNullOrEmpty(_o.User)) req.Credentials = new NetworkCredential(_o.User, _o.Password);
            using var src = File.OpenRead(path);
            using var dst = await req.GetRequestStreamAsync();
            await src.CopyToAsync(dst, ct);
        }
    }
}
