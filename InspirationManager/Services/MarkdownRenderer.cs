using System.Diagnostics;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Markdig;
using Markdig.Extensions.EmphasisExtras;
using Markdig.Extensions.Tables;
using Markdig.Extensions.TaskLists;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace InspirationManager.Services;

public static class MarkdownRenderer
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UseAdvancedExtensions()
        .Build();

    private static readonly FontFamily MonoFont = new("Consolas, Microsoft YaHei UI, Segoe UI");

    public static FlowDocument ToFlowDocument(string? markdown, ResourceDictionary resources)
    {
        var doc = new FlowDocument
        {
            FontFamily = GetFont(resources, "AppFont"),
            FontSize = 14,
            Foreground = GetBrush(resources, "InkBrush"),
            Background = Brushes.Transparent,
            PagePadding = new Thickness(0),
            LineHeight = 22
        };
        var md = Markdown.Parse(markdown ?? "", Pipeline);
        AppendBlocks(doc.Blocks, md, resources, quoteDepth: 0);
        return doc;
    }

    /// <summary>去掉 Markdown 标记，用于列表 / 回顾卡片的纯文本摘要。</summary>
    public static string StripMarkdown(string? markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown)) return "";
        var md = Markdown.Parse(markdown, Pipeline);
        var sb = new StringBuilder();
        CollectPlainText(md, sb);
        return sb.ToString().Trim();
    }

    private static void CollectPlainText(MarkdownObject obj, StringBuilder sb)
    {
        switch (obj)
        {
            case LiteralInline lit:
                sb.Append(lit.Content.ToString());
                return;
            case CodeInline code:
                sb.Append(code.Content);
                return;
            case LineBreakInline:
                sb.Append(' ');
                return;
            case HtmlEntityInline ent:
                sb.Append(ent.Transcoded.ToString());
                return;
            case HtmlInline html:
                sb.Append(html.Tag);
                return;
            case AutolinkInline autolink:
                sb.Append(autolink.Url ?? "");
                return;
            case ContainerInline inlineContainer:
                foreach (var child in inlineContainer)
                {
                    if (child is LinkInline link && link.IsImage)
                    {
                        var alt = link.FirstChild is LiteralInline altLit ? altLit.Content.ToString() : "";
                        sb.Append('[').Append(string.IsNullOrWhiteSpace(alt) ? "图片" : alt).Append(']');
                        continue;
                    }
                    CollectPlainText(child, sb);
                }
                return;
        }
        if (obj is LeafBlock leaf)
        {
            if (leaf.Inline != null) CollectPlainText(leaf.Inline, sb);
            else if (leaf.Lines.Count > 0)
            {
                var code = leaf.Lines.ToString().Trim();
                if (code.Length > 0) sb.Append(code);
            }
            if (sb.Length > 0 && sb[^1] != ' ') sb.Append(' ');
            return;
        }
        if (obj is ContainerBlock container)
        {
            foreach (var child in container) CollectPlainText(child, sb);
            if (sb.Length > 0 && sb[^1] != ' ') sb.Append(' ');
        }
    }

    private static void AppendBlocks(BlockCollection target, ContainerBlock container, ResourceDictionary res, int quoteDepth)
    {
        foreach (var block in container)
        {
            switch (block)
            {
                case HeadingBlock heading:
                {
                    var p = new Paragraph
                    {
                        FontSize = heading.Level switch { 1 => 22, 2 => 18, 3 => 15.5, 4 => 14.5, _ => 14 },
                        FontWeight = heading.Level <= 2 ? FontWeights.SemiBold : FontWeights.Medium,
                        Margin = new Thickness(0, heading.Level <= 2 ? 10 : 8, 0, 6),
                        LineHeight = double.NaN
                    };
                    if (heading.Inline != null) AppendInlines(p.Inlines, heading.Inline, res, isBold: false, isItalic: false);
                    target.Add(p);
                    break;
                }
                case ParagraphBlock para:
                {
                    var p = new Paragraph { Margin = new Thickness(0, 0, 0, 10) };
                    if (para.Inline != null) AppendInlines(p.Inlines, para.Inline, res, isBold: false, isItalic: false);
                    target.Add(p);
                    break;
                }
                case FencedCodeBlock fenced:
                    target.Add(BuildCodeBlock(GetCodeText(fenced), res));
                    break;
                case CodeBlock codeBlock:
                    target.Add(BuildCodeBlock(GetCodeText(codeBlock), res));
                    break;
                case QuoteBlock quote:
                {
                    var wrapper = new Border
                    {
                        BorderBrush = GetBrush(res, "LineBrush"),
                        BorderThickness = new Thickness(3, 0, 0, 0),
                        Padding = new Thickness(14, 2, 0, 2),
                        Margin = new Thickness(0, 0, 0, 10)
                    };
                    var inner = new FlowDocument
                    {
                        FontFamily = GetFont(res, "AppFont"), FontSize = 14,
                        Foreground = GetBrush(res, "MutedBrush"), PagePadding = new Thickness(0), LineHeight = 22
                    };
                    AppendBlocks(inner.Blocks, quote, res, quoteDepth + 1);
                    wrapper.Child = new FlowDocumentScrollViewer
                    {
                        Document = inner, IsToolBarVisible = false, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Padding = new Thickness(0), BorderThickness = new Thickness(0),
                        Background = Brushes.Transparent, Focusable = false
                    };
                    target.Add(new BlockUIContainer(wrapper) { Margin = new Thickness(0) });
                    break;
                }
                case ThematicBreakBlock:
                    target.Add(new Paragraph
                    {
                        BorderBrush = GetBrush(res, "LineBrush"), BorderThickness = new Thickness(0, 1, 0, 0),
                        Margin = new Thickness(0, 8, 0, 12), LineHeight = 1, FontSize = 1
                    });
                    break;
                case ListBlock list:
                    target.Add(BuildList(list, res));
                    break;
                case Markdig.Extensions.Tables.Table table:
                    target.Add(BuildTable(table, res));
                    break;
                case HtmlBlock html:
                    target.Add(new Paragraph(new Run(html.Lines.ToString()))
                    {
                        FontFamily = MonoFont, FontSize = 12.5, Foreground = GetBrush(res, "MutedBrush"),
                        Margin = new Thickness(0, 0, 0, 10)
                    });
                    break;
                case LeafBlock leaf when leaf.Inline != null:
                {
                    var p = new Paragraph { Margin = new Thickness(0, 0, 0, 10) };
                    AppendInlines(p.Inlines, leaf.Inline, res, false, false);
                    target.Add(p);
                    break;
                }
            }
        }
    }

    private static string GetCodeText(LeafBlock block)
    {
        var sb = new StringBuilder();
        foreach (var line in block.Lines.Lines)
        {
            if (line.Slice.Length == 0 && line.Slice.Text == null) continue;
            sb.AppendLine(line.ToString());
        }
        return sb.ToString().TrimEnd('\r', '\n');
    }

    private static System.Windows.Documents.Block BuildCodeBlock(string code, ResourceDictionary res)
    {
        var p = new Paragraph(new Run(code))
        {
            FontFamily = MonoFont, FontSize = 12.5, Foreground = GetBrush(res, "InkBrush"),
            Margin = new Thickness(0), LineHeight = 19
        };
        var border = new Border
        {
            Background = GetBrush(res, "HoverBrush"),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12, 9, 12, 9),
            Margin = new Thickness(0, 0, 0, 10),
            Child = new FlowDocumentScrollViewer
            {
                Document = new FlowDocument(p) { PagePadding = new Thickness(0), FontFamily = MonoFont, FontSize = 12.5 },
                IsToolBarVisible = false, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, BorderThickness = new Thickness(0),
                Padding = new Thickness(0), Background = Brushes.Transparent, Focusable = false
            }
        };
        return new BlockUIContainer(border) { Margin = new Thickness(0) };
    }

    private static System.Windows.Documents.Block BuildList(ListBlock list, ResourceDictionary res)
    {
        var wpfList = new List
        {
            Margin = new Thickness(0, 0, 0, 10),
            MarkerOffset = 14,
            Padding = new Thickness(24, 0, 0, 0),
            MarkerStyle = list.IsOrdered ? TextMarkerStyle.Decimal : TextMarkerStyle.Disc
        };
        if (list.IsOrdered && list.OrderedStart != null && int.TryParse(list.OrderedStart, out var start) && start > 0)
            wpfList.StartIndex = start;
        foreach (var item in list)
        {
            if (item is not ListItemBlock li) continue;
            var lsi = new ListItem();
            AppendBlocks(lsi.Blocks, li, res, 0);
            wpfList.ListItems.Add(lsi);
        }
        return wpfList;
    }

    private static System.Windows.Documents.Block BuildTable(Markdig.Extensions.Tables.Table table, ResourceDictionary res)
    {
        var wpfTable = new System.Windows.Documents.Table { CellSpacing = 0, Margin = new Thickness(0, 0, 0, 12) };
        var borderBrush = GetBrush(res, "LineBrush");
        var maxCols = table.OfType<Markdig.Extensions.Tables.TableRow>().Max(r => r.Count);
        for (int c = 0; c < maxCols; c++) wpfTable.Columns.Add(new TableColumn());
        var rg = new TableRowGroup();
        wpfTable.RowGroups.Add(rg);
        foreach (var rowObj in table.OfType<Markdig.Extensions.Tables.TableRow>())
        {
            var tr = new System.Windows.Documents.TableRow();
            rg.Rows.Add(tr);
            foreach (var cellObj in rowObj.OfType<Markdig.Extensions.Tables.TableCell>())
            {
                var tc = new System.Windows.Documents.TableCell
                {
                    BorderBrush = borderBrush, BorderThickness = new Thickness(0, 0, 1, 1),
                    Padding = new Thickness(8, 5, 8, 5),
                    Background = rowObj.IsHeader ? GetBrush(res, "HoverBrush") : Brushes.Transparent
                };
                var tmp = new FlowDocument();
                AppendBlocks(tmp.Blocks, cellObj, res, 0);
                foreach (var b in tmp.Blocks.ToList()) { tmp.Blocks.Remove(b); tc.Blocks.Add(b); }
                if (rowObj.IsHeader) foreach (var p in tc.Blocks.OfType<Paragraph>()) p.FontWeight = FontWeights.SemiBold;
                tr.Cells.Add(tc);
            }
        }
        return wpfTable;
    }

    private static void AppendInlines(InlineCollection target, ContainerInline container, ResourceDictionary res, bool isBold, bool isItalic)
    {
        foreach (var inline in container)
        {
            switch (inline)
            {
                case LiteralInline lit:
                    target.Add(new Run(lit.Content.ToString()) { FontWeight = isBold ? FontWeights.Bold : FontWeights.Normal, FontStyle = isItalic ? FontStyles.Italic : FontStyles.Normal });
                    break;
                case CodeInline code:
                    target.Add(new Run(code.Content)
                    {
                        FontFamily = MonoFont, Background = GetBrush(res, "HoverBrush"),
                        Foreground = GetBrush(res, "InkBrush"), FontSize = 13
                    });
                    break;
                case EmphasisInline em:
                    var bold = isBold || em.DelimiterChar == '*' && em.DelimiterCount >= 2 || em.DelimiterChar == '_' && em.DelimiterCount >= 2;
                    var italic = isItalic || em.DelimiterChar == '*' && em.DelimiterCount == 1 || em.DelimiterChar == '_' && em.DelimiterCount == 1;
                    var strike = em.DelimiterChar == '~' && em.DelimiterCount >= 2;
                    AppendInlines(target, em, res, bold, italic);
                    if (strike)
                        foreach (var run in target.OfType<Run>()) run.TextDecorations = TextDecorations.Strikethrough;
                    break;
                case LinkInline link:
                    if (link.IsImage)
                    {
                        var alt = string.IsNullOrWhiteSpace(link.Title) ? "图片" : link.Title;
                        if (link.FirstChild is LiteralInline altLit) alt = altLit.Content.ToString();
                        target.Add(new Run($"[{alt}]") { Foreground = GetBrush(res, "MutedBrush") });
                    }
                    else
                    {
                        var hl = new Hyperlink { Foreground = GetBrush(res, "AccentBrush"), TextDecorations = TextDecorations.Underline };
                        if (link.FirstChild != null) AppendInlines(hl.Inlines, link, res, isBold, isItalic);
                        else hl.Inlines.Add(new Run(link.Url ?? ""));
                        if (IsSafeUrl(link.Url))
                        {
                            var url = link.Url!;
                            hl.Click += (_, _) => { try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { } };
                        }
                        target.Add(hl);
                    }
                    break;
                case AutolinkInline auto:
                    var autoUrl = auto.Url ?? "";
                    var autoHl = new Hyperlink(new Run(autoUrl)) { Foreground = GetBrush(res, "AccentBrush"), TextDecorations = TextDecorations.Underline };
                    if (IsSafeUrl(autoUrl)) autoHl.Click += (_, _) => { try { Process.Start(new ProcessStartInfo(autoUrl) { UseShellExecute = true }); } catch { } };
                    target.Add(autoHl);
                    break;
                case LineBreakInline br:
                    target.Add(br.IsHard ? new LineBreak() : new Run(" "));
                    break;
                case TaskList task:
                    target.Add(new Run(task.Checked ? "☑ " : "☐ "));
                    break;
                case HtmlEntityInline ent:
                    target.Add(new Run(ent.Transcoded.ToString()));
                    break;
                case HtmlInline html:
                    target.Add(new Run(html.Tag) { Foreground = GetBrush(res, "MutedBrush") });
                    break;
                case ContainerInline cont:
                    AppendInlines(target, cont, res, isBold, isItalic);
                    break;
            }
        }
    }

    private static bool IsSafeUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return false;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
        return uri.Scheme is "http" or "https" or "mailto";
    }

    private static Brush GetBrush(ResourceDictionary res, string key) =>
        res[key] as Brush ?? Brushes.Black;

    private static FontFamily GetFont(ResourceDictionary res, string key) =>
        res[key] as FontFamily ?? new FontFamily("Microsoft YaHei UI, Segoe UI");
}
