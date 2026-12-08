using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace ViaVerba.Ai;

public enum DiffOp { Same, Removed, Added }

public record DiffPart(DiffOp Op, string Text);

/// <summary>Porovnanie po slovách (LCS). Slúži na zvýraznenie zmien a na samoučenie z opráv.</summary>
public static class TextDiff
{
    public static List<string> Words(string s) => Regex.Matches(s ?? "", @"\S+").Select(m => m.Value).ToList();

    public static List<DiffPart> Diff(string before, string after)
    {
        var a = Words(before); var b = Words(after);
        int n = a.Count, m = b.Count;
        // pri veľmi dlhých textoch obmedziť pamäť: bez spoločného začiatku a konca
        int pre = 0; while (pre < n && pre < m && a[pre] == b[pre]) pre++;
        int suf = 0; while (suf < n - pre && suf < m - pre && a[n - 1 - suf] == b[m - 1 - suf]) suf++;
        var aa = a.Skip(pre).Take(n - pre - suf).ToList(); var bb = b.Skip(pre).Take(m - pre - suf).ToList();
        var res = new List<DiffPart>();
        if (pre > 0) res.Add(new DiffPart(DiffOp.Same, string.Join(' ', a.Take(pre))));
        res.AddRange(Lcs(aa, bb));
        if (suf > 0) res.Add(new DiffPart(DiffOp.Same, string.Join(' ', a.Skip(n - suf))));
        return Merge(res);
    }

    private static IEnumerable<DiffPart> Lcs(List<string> a, List<string> b)
    {
        int n = a.Count, m = b.Count;
        if (n == 0) { if (m > 0) yield return new DiffPart(DiffOp.Added, string.Join(' ', b)); yield break; }
        if (m == 0) { yield return new DiffPart(DiffOp.Removed, string.Join(' ', a)); yield break; }
        if ((long)n * m > 4_000_000) { yield return new DiffPart(DiffOp.Removed, string.Join(' ', a)); yield return new DiffPart(DiffOp.Added, string.Join(' ', b)); yield break; }
        var t = new int[n + 1, m + 1];
        for (int i = n - 1; i >= 0; i--)
            for (int j = m - 1; j >= 0; j--)
                t[i, j] = a[i] == b[j] ? t[i + 1, j + 1] + 1 : Math.Max(t[i + 1, j], t[i, j + 1]);
        int x = 0, y = 0;
        while (x < n && y < m)
        {
            if (a[x] == b[y]) { yield return new DiffPart(DiffOp.Same, a[x]); x++; y++; }
            else if (t[x + 1, y] >= t[x, y + 1]) { yield return new DiffPart(DiffOp.Removed, a[x]); x++; }
            else { yield return new DiffPart(DiffOp.Added, b[y]); y++; }
        }
        while (x < n) yield return new DiffPart(DiffOp.Removed, a[x++]);
        while (y < m) yield return new DiffPart(DiffOp.Added, b[y++]);
    }

    private static List<DiffPart> Merge(List<DiffPart> parts)
    {
        var res = new List<DiffPart>();
        foreach (var p in parts)
        {
            if (res.Count > 0 && res[^1].Op == p.Op) res[^1] = new DiffPart(p.Op, res[^1].Text + " " + p.Text);
            else res.Add(p);
        }
        return res;
    }

    /// <summary>Nahradené úseky: (pôvodné, nové) pre každé Removed nasledované Added.</summary>
    public static List<(string From, string To)> Replacements(string before, string after)
    {
        var d = Diff(before, after); var res = new List<(string, string)>();
        for (int i = 0; i + 1 < d.Count; i++)
            if (d[i].Op == DiffOp.Removed && d[i + 1].Op == DiffOp.Added) res.Add((d[i].Text, d[i + 1].Text));
        return res;
    }
}
