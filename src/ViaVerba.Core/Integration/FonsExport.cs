namespace ViaVerba.Integration;

/// <summary>
/// Integracia s NIS STAPRO FONS Enterprise: FONS preberá diktaty z priecinka spravy DSS Playera.
/// Cesta je pevna. Via.Verba tam vklada kopiu nahravky; original zostava vo Via.Verba.
/// </summary>
public static class FonsExport
{
    public const string FixedPath = @"C:\Users\Public\Documents\DSSPlayer\Message\FolderA";

    /// <summary>Skopiruje WAV (volitelne aj JSON) do priecinka FONS. Zapisuje cez .part a premenuje, aby FONS nevzal nedokonceny subor.</summary>
    /// <returns>Cesta k suboru vo FONS.</returns>
    public static string Export(string wavPath, string targetDir, string? jsonPath = null)
    {
        Directory.CreateDirectory(targetDir);
        var dest = Path.Combine(targetDir, Path.GetFileName(wavPath));
        if (File.Exists(dest))
            dest = Path.Combine(targetDir, $"{Path.GetFileNameWithoutExtension(wavPath)}_{DateTime.Now:HHmmss}{Path.GetExtension(wavPath)}");
        if (jsonPath != null && File.Exists(jsonPath)) Copy(jsonPath, Path.ChangeExtension(dest, ".json"));
        Copy(wavPath, dest);
        return dest;
    }

    private static void Copy(string src, string dest)
    {
        var part = dest + ".part";
        File.Copy(src, part, true);
        File.Move(part, dest, true);
    }
}
