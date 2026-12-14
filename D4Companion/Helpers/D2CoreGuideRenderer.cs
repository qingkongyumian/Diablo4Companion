using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace D4Companion.Helpers;

/// <summary>
/// Converts D2Core rich-text HTML guide sections into styled WPF FlowDocuments
/// supporting headings, lists, horizontal rules, author RGB highlights, clickable links,
/// and interactive [Skill] mention pills backed by D2CoreCatalogCache.
/// </summary>
public static partial class D2CoreGuideRenderer
{
    private static readonly Brush DefaultTextBrush = Freeze("#E2DCD2");
    private static readonly Brush HeadingBrush = Freeze("#F2C97D");
    private static readonly Brush HeadingLineBrush = Freeze("#3D3221");
    private static readonly Brush BulletBrush = Freeze("#BD9B4E");
    private static readonly Brush DividerBrush = Freeze("#3A332D");
    private static readonly Brush LinkBrush = Freeze("#6EB5FF");
    private static readonly Brush MentionBgBrush = Freeze("#261F14");
    private static readonly Brush MentionBorderBrush = Freeze("#7D6333");
    private static readonly Brush MentionTextBrush = Freeze("#FFD47A");
    private static readonly Brush TipBgBrush = Freeze("#121115");

    [GeneratedRegex(@"<\s*(?<close>/?)\s*(?<tag>[a-zA-Z0-9]+)(?<attrs>[^>]*)>", RegexOptions.Singleline)]
    private static partial Regex HtmlTagRegex();

    [GeneratedRegex(@"(?<name>[a-zA-Z0-9_-]+)\s*=\s*(?:""(?<val>[^""]*)""|'(?<val>[^']*)'|(?<val>[^\s""'>]+))", RegexOptions.Singleline)]
    private static partial Regex HtmlAttrRegex();

    [GeneratedRegex(@"rgb\(\s*(?<r>\d+)\s*,\s*(?<g>\d+)\s*,\s*(?<b>\d+)\s*\)", RegexOptions.IgnoreCase)]
    private static partial Regex RgbColorRegex();

    [GeneratedRegex(@"https?://[^\s<>\u3000-\u303F\uFF00-\uFFEF\u4E00-\u9FFF）)]+", RegexOptions.IgnoreCase)]
    private static partial Regex BareUrlRegex();

    public static FlowDocument BuildFlowDocument(string? html)
    {
        var doc = new FlowDocument
        {
            Background = Brushes.Transparent,
            Foreground = DefaultTextBrush,
            FontSize = 12.5,
            PagePadding = new Thickness(0),
            TextAlignment = TextAlignment.Left
        };

        if (string.IsNullOrWhiteSpace(html))
            return doc;

        try
        {
            ParseHtmlIntoDocument(html, doc);
        }
        catch
        {
            string plain = WebUtility.HtmlDecode(Regex.Replace(html, @"<[^>]+>", string.Empty)).Trim();
            if (!string.IsNullOrWhiteSpace(plain))
                doc.Blocks.Add(CreateParagraph(plain));
        }

        if (doc.Blocks.Count == 0)
        {
            string plain = WebUtility.HtmlDecode(Regex.Replace(html, @"<[^>]+>", string.Empty)).Trim();
            if (!string.IsNullOrWhiteSpace(plain))
                doc.Blocks.Add(CreateParagraph(plain));
        }

        return doc;
    }

    private static void ParseHtmlIntoDocument(string html, FlowDocument doc)
    {
        var colorStack = new Stack<Brush>();
        var listModeStack = new Stack<(bool IsOrdered, int Index)>();
        bool isBold = false;
        bool isHeading = false;
        int headingLevel = 0;
        string? activeLinkHref = null;

        bool insideMention = false;
        string? mentionTooltip = null;
        string? mentionValue = null;

        Paragraph? currentPara = null;
        List? currentList = null;

        void FlushParagraph()
        {
            if (currentPara == null)
                return;

            if (currentPara.Inlines.Count == 0)
            {
                currentPara = null;
                return;
            }

            if (listModeStack.Count > 0)
            {
                currentList ??= new List
                {
                    Margin = new Thickness(0, 2, 0, 6),
                    Padding = new Thickness(18, 0, 0, 0),
                    MarkerStyle = listModeStack.Peek().IsOrdered ? TextMarkerStyle.Decimal : TextMarkerStyle.Disc,
                    MarkerOffset = 6
                };
                currentList.ListItems.Add(new ListItem(currentPara));
            }
            else
            {
                FlushList();
                doc.Blocks.Add(currentPara);
                if (isHeading)
                {
                    doc.Blocks.Add(new BlockUIContainer(new Border
                    {
                        Height = 1,
                        Background = HeadingLineBrush,
                        Margin = new Thickness(0, 0, 0, 6)
                    }));
                }
            }

            currentPara = null;
        }

        void FlushList()
        {
            if (currentList != null && currentList.ListItems.Count > 0)
                doc.Blocks.Add(currentList);
            currentList = null;
        }

        Paragraph EnsurePara()
        {
            if (currentPara != null) return currentPara;
            currentPara = new Paragraph
            {
                Margin = isHeading
                    ? new Thickness(0, 10, 0, 4)
                    : (listModeStack.Count > 0 ? new Thickness(0, 2, 0, 3) : new Thickness(0, 3, 0, 5)),
                LineHeight = isHeading ? 24 : 21
            };
            return currentPara;
        }

        void AppendStyledText(string rawText)
        {
            string text = WebUtility.HtmlDecode(rawText).Replace('\u00A0', ' ');
            if (string.IsNullOrEmpty(text))
                return;
            if (string.IsNullOrWhiteSpace(text) && (currentPara == null || currentPara.Inlines.Count == 0))
                return;

            var para = EnsurePara();

            if (!string.IsNullOrWhiteSpace(activeLinkHref))
            {
                string display = text.Trim().StartsWith("http", StringComparison.OrdinalIgnoreCase)
                    ? ShortenUrlDisplay(text.Trim())
                    : text;
                para.Inlines.Add(CreateHyperlink(activeLinkHref, display));
                return;
            }

            int last = 0;
            foreach (Match m in BareUrlRegex().Matches(text))
            {
                if (m.Index > last)
                    para.Inlines.Add(CreateRun(text[last..m.Index]));
                para.Inlines.Add(CreateHyperlink(m.Value, ShortenUrlDisplay(m.Value)));
                last = m.Index + m.Length;
            }
            if (last < text.Length)
                para.Inlines.Add(CreateRun(text[last..]));
        }

        Run CreateRun(string text)
        {
            Brush fg = colorStack.Count > 0 ? colorStack.Peek() : (isHeading ? HeadingBrush : DefaultTextBrush);
            return new Run(text)
            {
                Foreground = fg,
                FontWeight = (isBold || isHeading) ? FontWeights.SemiBold : FontWeights.Normal,
                FontSize = isHeading ? (headingLevel <= 1 ? 15.0 : 13.8) : 12.5
            };
        }

        int pos = 0;
        foreach (Match tagMatch in HtmlTagRegex().Matches(html))
        {
            if (tagMatch.Index > pos)
            {
                string segment = html[pos..tagMatch.Index];
                if (!insideMention)
                    AppendStyledText(segment);
            }

            bool isClose = tagMatch.Groups["close"].Value == "/";
            string tag = tagMatch.Groups["tag"].Value.ToLowerInvariant();
            string attrsRaw = tagMatch.Groups["attrs"].Value;

            if (!isClose)
            {
                switch (tag)
                {
                    case "h1" or "h2" or "h3" or "h4":
                        FlushParagraph();
                        isHeading = true;
                        headingLevel = tag[1] - '0';
                        break;
                    case "p" or "div" or "blockquote":
                        FlushParagraph();
                        break;
                    case "ul":
                        FlushParagraph();
                        FlushList();
                        listModeStack.Push((false, 0));
                        break;
                    case "ol":
                        FlushParagraph();
                        FlushList();
                        listModeStack.Push((true, 0));
                        break;
                    case "li":
                        FlushParagraph();
                        EnsurePara();
                        break;
                    case "br":
                        if (currentPara != null)
                            currentPara.Inlines.Add(new LineBreak());
                        break;
                    case "hr":
                        FlushParagraph();
                        FlushList();
                        doc.Blocks.Add(new BlockUIContainer(new Border
                        {
                            Height = 1,
                            Background = DividerBrush,
                            Margin = new Thickness(0, 6, 0, 6)
                        }));
                        break;
                    case "strong" or "b":
                        isBold = true;
                        break;
                    case "a":
                        activeLinkHref = ExtractAttr(attrsRaw, "href");
                        break;
                    case "span":
                        string? wType = ExtractAttr(attrsRaw, "data-w-e-type");
                        if (string.Equals(wType, "mention", StringComparison.OrdinalIgnoreCase))
                        {
                            insideMention = true;
                            mentionTooltip = ExtractAttr(attrsRaw, "tooltip");
                            mentionValue = ExtractAttr(attrsRaw, "data-value");
                            var p = EnsurePara();
                            p.Inlines.Add(CreateMentionPill(mentionValue, mentionTooltip));
                            // Self-closing void spans still have </span> in WangEditor HTML; skip inner text until </span>
                        }
                        else
                        {
                            string? style = ExtractAttr(attrsRaw, "style");
                            colorStack.Push(ParseStyleBrush(style) ?? (colorStack.Count > 0 ? colorStack.Peek() : DefaultTextBrush));
                        }
                        break;
                }
            }
            else
            {
                switch (tag)
                {
                    case "h1" or "h2" or "h3" or "h4":
                        FlushParagraph();
                        isHeading = false;
                        headingLevel = 0;
                        break;
                    case "p" or "div" or "blockquote" or "li":
                        FlushParagraph();
                        break;
                    case "ul" or "ol":
                        FlushParagraph();
                        FlushList();
                        if (listModeStack.Count > 0) listModeStack.Pop();
                        break;
                    case "strong" or "b":
                        isBold = false;
                        break;
                    case "a":
                        activeLinkHref = null;
                        break;
                    case "span":
                        if (insideMention)
                            insideMention = false;
                        else if (colorStack.Count > 0)
                            colorStack.Pop();
                        break;
                }
            }

            pos = tagMatch.Index + tagMatch.Length;
        }

        if (pos < html.Length && !insideMention)
            AppendStyledText(html[pos..]);

        FlushParagraph();
        FlushList();
    }

    private static Paragraph CreateParagraph(string text) => new(new Run(text) { Foreground = DefaultTextBrush })
    {
        Margin = new Thickness(0, 2, 0, 4),
        LineHeight = 20
    };

    private static Hyperlink CreateHyperlink(string url, string label)
    {
        var link = new Hyperlink(new Run(label))
        {
            Foreground = LinkBrush,
            TextDecorations = TextDecorations.Underline,
            Cursor = Cursors.Hand,
            ToolTip = url
        };
        link.Click += (_, _) =>
        {
            try
            {
                if (Uri.TryCreate(url, UriKind.Absolute, out var uri)
                    && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
                {
                    Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
                }
            }
            catch
            {
                // Ignore browser launch failures
            }
        };
        return link;
    }

    private static Inline CreateMentionPill(string? labelRaw, string? tooltipAttr)
    {
        string label = string.IsNullOrWhiteSpace(labelRaw) ? "技能" : labelRaw.Trim();
        object? tip = null;

        if (!string.IsNullOrWhiteSpace(tooltipAttr) && tooltipAttr.StartsWith("skill:", StringComparison.OrdinalIgnoreCase))
        {
            string skillId = tooltipAttr["skill:".Length..].Trim();
            var info = D2CoreCatalogCache.TryGetSkillById(skillId);
            if (info != null)
            {
                label = string.IsNullOrWhiteSpace(info.Name) ? label : info.Name;
                var sp = new StackPanel();
                sp.Children.Add(new TextBlock
                {
                    Text = $"{info.Name}" + (string.IsNullOrWhiteSpace(info.PrimaryCategory) ? string.Empty : $" · {info.PrimaryCategory}"),
                    Foreground = HeadingBrush,
                    FontSize = 12.5,
                    FontWeight = FontWeights.Bold
                });
                string desc = info.GetRankedDescription(1);
                if (!string.IsNullOrWhiteSpace(desc))
                {
                    sp.Children.Add(new TextBlock
                    {
                        Text = desc,
                        Foreground = DefaultTextBrush,
                        FontSize = 11.5,
                        TextWrapping = TextWrapping.Wrap,
                        MaxWidth = 260,
                        Margin = new Thickness(0, 4, 0, 0)
                    });
                }
                tip = new ToolTip
                {
                    Background = TipBgBrush,
                    BorderBrush = MentionBorderBrush,
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(10, 7, 10, 7),
                    Content = sp
                };
            }
        }

        var badge = new Border
        {
            Background = MentionBgBrush,
            BorderBrush = MentionBorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(3),
            Padding = new Thickness(5, 0, 5, 1),
            Margin = new Thickness(2, 0, 2, -2),
            Cursor = tip != null ? Cursors.Hand : Cursors.Arrow,
            ToolTip = tip,
            Child = new TextBlock
            {
                Text = $"[{label}]",
                Foreground = MentionTextBrush,
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold
            }
        };
        return new InlineUIContainer(badge) { BaselineAlignment = BaselineAlignment.Center };
    }

    private static string? ExtractAttr(string attrs, string name)
    {
        foreach (Match m in HtmlAttrRegex().Matches(attrs))
        {
            if (string.Equals(m.Groups["name"].Value, name, StringComparison.OrdinalIgnoreCase))
                return WebUtility.HtmlDecode(m.Groups["val"].Value);
        }
        return null;
    }

    private static Brush? ParseStyleBrush(string? style)
    {
        if (string.IsNullOrWhiteSpace(style)) return null;
        int colorIdx = style.IndexOf("color:", StringComparison.OrdinalIgnoreCase);
        if (colorIdx < 0) return null;

        string sub = style[colorIdx..];
        var m = RgbColorRegex().Match(sub);
        if (!m.Success) return null;

        byte r = byte.Parse(m.Groups["r"].Value, CultureInfo.InvariantCulture);
        byte g = byte.Parse(m.Groups["g"].Value, CultureInfo.InvariantCulture);
        byte b = byte.Parse(m.Groups["b"].Value, CultureInfo.InvariantCulture);
        // Ensure bright enough legibility on dark D2Core surface
        if (r < 90 && g < 90 && b < 90)
            return DefaultTextBrush;

        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    private static string ShortenUrlDisplay(string url)
    {
        if (url.Length <= 46) return url;
        return Uri.TryCreate(url, UriKind.Absolute, out var uri)
            ? $"{uri.Host}{uri.AbsolutePath[..Math.Min(22, uri.AbsolutePath.Length)]}…"
            : url[..44] + "…";
    }

    private static SolidColorBrush Freeze(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }
}
