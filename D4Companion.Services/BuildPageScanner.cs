using System.Drawing;
using System.Text.RegularExpressions;
using D4Companion.Entities;

namespace D4Companion.Services;

// Capture only an explicitly requested game page. No screenshots are persisted.
public sealed class BuildPageScanner
{
    public static readonly string[] Pages = ["护身符", "技能", "巅峰与雕文", "战争计划"];
    private static readonly string[][] Anchors =
    [
        ["护身符", "赫拉迪姆封印", "护身符套装"],
        ["技能树", "可用技能点", "技能点数", "技能分配", "技能等级"],
        ["巅峰盘", "巅峰点数", "雕文等级", "巅峰节点", "传奇节点"],
        ["战争计划", "活动技能树", "泰瑞尔的恩赐", "战争计划战术"]
    ];
    private readonly RapidOcrLiteEngine _ocr = RapidOcrLiteEngine.Shared;
    private readonly List<string>[] _drafts = [[], [], [], []];
    public string Draft(int page) => string.Join("\n", _drafts[page]);
    public void Edit(int page, string text) => _drafts[page] = text.Split('\n', StringSplitOptions.RemoveEmptyEntries).ToList();
    public void Discard(int page) => _drafts[page].Clear();

    internal static int DetectPage(string text)
    {
        var lines = text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var scores = new int[Anchors.Length];
        for (int p = 0; p < Anchors.Length; p++)
        {
            foreach (string word in Anchors[p])
            {
                bool inHeader = lines.Take(4).Any(l => l.Contains(word, StringComparison.Ordinal));
                bool inBody = !inHeader && lines.Skip(4).Any(l => l.Contains(word, StringComparison.Ordinal));
                if (inHeader) scores[p] += 2;
                else if (inBody) scores[p] += 1;
            }
        }
        int best = scores.Max();
        return best == 0 || scores.Count(score => score == best) != 1 ? -1 : Array.IndexOf(scores, best);
    }

    public int Collect(string text, int requestedPage = -1)
    {
        var lines = text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(OcrTextNormalizer.NormalizeRawLine)
            .Select(line => Regex.Replace(line, @"(等级|点数|剩余)\s*([0-9](?:\s+[0-9]){1,3})$",
                m => m.Groups[1].Value + " " + Regex.Replace(m.Groups[2].Value, @"\s+", "")))
            .Where(line => line.Length is >= 2 and <= 100 && !Regex.IsMatch(line,
                @"[<>@#]|https?://|聊天|密语|好友|队伍频道|世界频道|公会|发送消息|战网|Ctrl\+Shift", RegexOptions.IgnoreCase))
            .ToArray();
        int page = DetectPage(string.Join("\n", lines));
        if (page < 0 || (requestedPage >= 0 && page != requestedPage)) return -1;
        var draft = _drafts[page];
        foreach (var line in lines)
        {
            if (draft.Count >= 64 || draft.Sum(l => l.Length + 1) + line.Length >= 3000) break;
            if (!draft.Contains(line) && Regex.IsMatch(line, @"[\u4e00-\u9fff]|\d+\s*/\s*\d+"))
                draft.Add(line);
        }
        return page;
    }

    public string ReadForeground()
    {
        using var frame = OcrFeedbackRecorder.CaptureForegroundGameWindow();
        if (frame == null) return "";
        return ReadPage(frame);
    }

    internal string ReadPage(Bitmap frame)
    {
        if (!_ocr.EnsureInitialized()) throw new InvalidOperationException("缺少 PP-OCRv6 模型文件，无法扫描页面。");
        // Omit the bottom chat / action bar and downsample 4K before inference.
        int height = frame.Height * 84 / 100;
        double scale = Math.Min(1, 2048d / frame.Width);
        using var page = new Bitmap((int)(frame.Width * scale), (int)(height * scale));
        using (var graphics = Graphics.FromImage(page))
            graphics.DrawImage(frame, new Rectangle(0, 0, page.Width, page.Height),
                0, 0, frame.Width, height, GraphicsUnit.Pixel);
        return _ocr.RecognizeText(page, preserveNewLines: true);
    }

    public static BuildSections Append(BuildSections current, int page, string reviewed)
    {
        string Merge(string old)
        {
            var merged = string.Join("\n", (old + "\n" + reviewed).Split('\n',
                StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Distinct());
            if (merged.Length > 4000) throw new InvalidOperationException("超过 4000 字，请精简后再确认。");
            return merged;
        }
        return page switch
        {
            0 => current with { Charms = Merge(current.Charms) },
            1 => current with { Skills = Merge(current.Skills) },
            2 => current with { Paragon = Merge(current.Paragon) },
            3 => current with { WarPlans = Merge(current.WarPlans) },
            _ => throw new ArgumentOutOfRangeException(nameof(page))
        };
    }
}
