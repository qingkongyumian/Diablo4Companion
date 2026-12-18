using System.IO;

namespace D4Companion.Services;

internal static class CommunityBuildFile
{
    public static void Save(string source, string id, string json)
    {
        if (string.IsNullOrWhiteSpace(id) || id.Length > 180 ||
            !id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
            throw new InvalidDataException("网站返回的构筑编号无效。");

        string directory = Path.Combine("Builds", source);
        Directory.CreateDirectory(directory);
        string temporary = Path.Combine(directory, Path.GetRandomFileName());
        try
        {
            File.WriteAllText(temporary, json);
            File.Move(temporary, Path.Combine(directory, id + ".json"), true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
