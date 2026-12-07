using ViaVerba.Models;

namespace ViaVerba.Services;

public record MaintenanceResult(int Archived, int TrashEmptied, int SkippedPending);

/// <summary>
/// Automaticka udrzba priecinkov podla ich nastaveni (ako v ODMS): archivacia po N dnoch a vysypanie Kosa po N dnoch.
/// Nespracovane diktaty (Nove, Rozpracovane, Caka na prepis) sa automaticky nikdy nearchivuju ani nemazu.
/// </summary>
public static class FolderMaintenance
{
    public static MaintenanceResult Run(DictationStorageService storage, AppSettings s, DateTime now)
    {
        int archived = 0, emptied = 0, skipped = 0;
        foreach (var key in new[] { "folderA", "folderB", "prepis", "finished" })
        {
            var p = s.Policy(key);
            if (!p.AutoArchive || p.ArchiveAfterDays <= 0) continue;
            var cutoff = now.AddDays(-p.ArchiveAfterDays);
            var others = AppSettings.FolderKeys.Where(k => k != key).Select(k => FolderValidation.Norm(s.PathOf(k))).Where(x => x.Length > 0).ToList();
            foreach (var it in storage.LoadDirectoryItems(s.PathOf(key), key, recursive: true))
            {
                var d = FolderValidation.Norm(Path.GetDirectoryName(it.FullWavPath) ?? "");
                if (others.Any(o => d == o || d.StartsWith(o + Path.DirectorySeparatorChar) || d.StartsWith(o + "\\"))) continue;   // iny priecinok vnoreny v tomto
                if ((it.InFolderSince ?? it.CreatedAt) > cutoff) continue;
                if (key != "finished" && it.IsPending) { skipped++; continue; }
                storage.MoveItemToFolder(it, "archive");
                archived++;
            }
        }

        var t = s.Policy("trash");
        if (t.EmptyTrashAfterDays > 0)
        {
            var cutoff = now.AddDays(-t.EmptyTrashAfterDays);
            foreach (var it in storage.LoadFolderItems("trash"))
            {
                if ((it.TrashedAt ?? it.InFolderSince ?? it.CreatedAt) > cutoff) continue;
                if (it.IsPending) { skipped++; continue; }
                storage.DeletePermanently(it);
                emptied++;
            }
        }
        return new MaintenanceResult(archived, emptied, skipped);
    }
}
