using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ViaVerba.Services;

public static class OdmsConfigDiscovery
{
    public record DiscoveryResult(bool OdmsDetected, List<string> CandidateFolders, string SummaryMessage);

    public static DiscoveryResult DiscoverFromSystem()
    {
        var candidates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var roots = new List<string>
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Olympus"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OM Digital Solutions"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Olympus"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "OM Digital Solutions"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "ODMS")
        };

        bool detected = false;
        foreach (var root in roots.Where(Directory.Exists))
        {
            detected = true;
            if (root.EndsWith("ODMS", StringComparison.OrdinalIgnoreCase)) candidates.Add(root);
            try
            {
                foreach (var dir in Directory.EnumerateDirectories(root, "*", SearchOption.AllDirectories).Take(80))
                {
                    var name = Path.GetFileName(dir);
                    if (name.Contains("Dictat", StringComparison.OrdinalIgnoreCase) ||
                        name.Contains("Folder", StringComparison.OrdinalIgnoreCase) ||
                        name.Contains("Finish", StringComparison.OrdinalIgnoreCase) ||
                        name.Contains("Archiv", StringComparison.OrdinalIgnoreCase))
                    {
                        candidates.Add(dir);
                    }
                }
            }
            catch { }
        }

        var valid = candidates.Where(Directory.Exists).OrderBy(x => x).ToList();
        var msg = detected
            ? $"Najdena struktura ODMS. Pocet kandidatskych priecinkov: {valid.Count}."
            : "V standardnych cestach sa nenasla konfiguracia ODMS.";
        return new DiscoveryResult(detected, valid, msg);
    }
}
