namespace ViaVerba.Delivery;

/// <summary>Cloud (OneDrive, Google Drive, Dropbox, Nextcloud) cez priecinok, ktory uz synchronizuje Windows. Bez prihlasenia v aplikacii.</summary>
public class FolderSender : IDictationSender
{
    private readonly string _targetDir;
    public FolderSender(string targetDir) => _targetDir = targetDir;

    public Task SendAsync(DictationPackage package, CancellationToken ct = default)
    {
        Directory.CreateDirectory(_targetDir);
        foreach (var f in package.Files)
        {
            ct.ThrowIfCancellationRequested();
            var dest = Path.Combine(_targetDir, Path.GetFileName(f));
            var tmp = dest + ".part";           // synchronizacny klient nesmie zachytit polozapisany subor
            File.Copy(f, tmp, true);
            File.Move(tmp, dest, true);
        }
        return Task.CompletedTask;
    }
}
