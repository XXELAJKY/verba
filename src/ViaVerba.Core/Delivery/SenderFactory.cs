using ViaVerba.Models;

namespace ViaVerba.Delivery;

public static class SenderFactory
{
    /// <summary>Zostavi odosielac z nastaveneho ciela. Heslo dodava volajuci (v aplikacii z DPAPI), nikdy sa neuklada v nastaveniach.</summary>
    public static IDictationSender Create(DeliveryTarget t, string? password) => t.Kind switch
    {
        DeliveryKind.Email => new EmailSender(new EmailOptions(t.Host, t.Port, t.UseSsl, string.IsNullOrEmpty(t.User) ? null : t.User, password, t.From, t.To)),
        DeliveryKind.Ftp => new FtpSender(new FtpOptions(t.UrlOrPath, string.IsNullOrEmpty(t.User) ? null : t.User, password)),
        DeliveryKind.Folder => new FolderSender(t.UrlOrPath),
        _ => throw new NotSupportedException()
    };
}
