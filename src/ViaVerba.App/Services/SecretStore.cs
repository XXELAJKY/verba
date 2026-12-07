using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace ViaVerba.Services;

/// <summary>Hesla k e-mailu a FTP chrani Windows DPAPI (len pre aktualneho pouzivatela). Nikdy nie v settings.json.</summary>
public static class SecretStore
{
    private static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ViaVerba", "secrets");
    private static string FileFor(string key) => Path.Combine(Dir, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..24] + ".bin");

    public static void Set(string key, string value)
    {
        Directory.CreateDirectory(Dir);
        if (string.IsNullOrEmpty(value)) { Remove(key); return; }
        File.WriteAllBytes(FileFor(key), ProtectedData.Protect(Encoding.UTF8.GetBytes(value), null, DataProtectionScope.CurrentUser));
    }

    public static string? Get(string key)
    {
        try
        {
            var f = FileFor(key);
            return File.Exists(f) ? Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(f), null, DataProtectionScope.CurrentUser)) : null;
        }
        catch { return null; }
    }

    public static void Remove(string key) { try { File.Delete(FileFor(key)); } catch { } }
}
