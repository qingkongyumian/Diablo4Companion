using D4Companion.Entities;
using System;
using System.Collections.Generic;
using System.Linq;

namespace D4Companion.WebBridge.Handlers;

public sealed partial class BuildsRpcHandler
{
    private static readonly Lazy<Dictionary<string, string>> BoardNames = new(() =>
        BuildNameIndex(ReadCatalog<ParagonBoardInfo>("ParagonBoards", "enUS").Select(b => (b.IdName, b.Name)),
            ReadCatalog<ParagonBoardInfo>("ParagonBoards").Select(b => (b.IdName, b.Name))));

    private static readonly Lazy<Dictionary<string, string>> GlyphNames = new(() =>
        BuildNameIndex(ReadCatalog<ParagonGlyphInfo>("ParagonGlyphs", "enUS").Select(g => (g.IdName, g.Name)),
            ReadCatalog<ParagonGlyphInfo>("ParagonGlyphs").Select(g => (g.IdName, g.Name))));

    // Several classes share English labels. Accept a label only if all matching
    // catalog IDs agree on its translation. Never match by partial name.
    internal static Dictionary<string, string> BuildNameIndex(
        IEnumerable<(string Id, string Name)> english, IEnumerable<(string Id, string Name)> chinese)
    {
        var names = from en in english
                    join zh in chinese on en.Id equals zh.Id
                    where en.Name.Length > 0 && zh.Name.Length > 0
                    from key in new[] { en.Id, en.Name, en.Name.Replace(' ', '-') }
                    select (key, zh.Name);
        return names.GroupBy(n => n.key, StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Select(n => n.Name).Distinct().Count() == 1)
            .ToDictionary(group => group.Key, group => group.First().Name, StringComparer.OrdinalIgnoreCase);
    }

    internal static string ImportedParagonName(string raw, string classKey, bool glyph)
    {
        if (string.IsNullOrWhiteSpace(raw)) return raw;
        var key = raw.Trim();
        if (classKey.Length > 0 && key.StartsWith(classKey + "-", StringComparison.OrdinalIgnoreCase))
            key = key[(classKey.Length + 1)..];
        if (!glyph && key is "Starting Board" or "starter-board") key = "Start";
        return (glyph ? GlyphNames : BoardNames).Value.GetValueOrDefault(key, raw);
    }
}
