using System;
using System.Text.RegularExpressions;

/// <summary>
/// Разметка ссылок Codex для TMP: <c>&lt;link="codex:id"&gt;</c> с золотым
/// подчёркнутым жирным текстом. Также умеет превращать маркеры
/// <c>[[codex:id|текст]]</c> (и короткие <c>[[codex:id]]</c>) в готовые теги.
/// </summary>
public static class CodexRichText
{
    public const string LinkScheme = "codex:";
    public const string LinkColor = "#C8A45C";

    private static readonly Regex LinkifyRegex = new Regex(
        @"\[\[(?:codex:)?([^\]\|]+)(?:\|([^\]]+))?\]\]",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex OpenCodexLinkRegex = new Regex(
        @"<link\s*=\s*""codex:[^""]*""\s*>",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex CloseLinkRegex = new Regex(
        @"</link\s*>",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Собирает TMP-ссылку на статью Codex с видимым текстом.</summary>
    public static string Link(string id, string text)
    {
        string cleanId = ResolveLinkId(id);
        if (string.IsNullOrEmpty(cleanId)) cleanId = string.IsNullOrWhiteSpace(id) ? string.Empty : id.Trim();
        string label = string.IsNullOrEmpty(text) ? cleanId : text;
        return "<link=\"" + LinkScheme + cleanId + "\"><color=" + LinkColor + "><u><b>" +
               label + "</b></u></color></link>";
    }

    /// <summary>
    /// Превращает маркеры <c>[[codex:id|текст]]</c> / <c>[[id|текст]]</c> / <c>[[id]]</c>
    /// в TMP-ссылки Codex. Текст без маркеров возвращается без изменений.
    /// </summary>
    public static string Linkify(string text)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        if (text.IndexOf("[[", StringComparison.Ordinal) < 0) return text;

        return LinkifyRegex.Replace(text, match =>
        {
            string id = match.Groups[1].Success ? match.Groups[1].Value.Trim() : string.Empty;
            string label = match.Groups[2].Success ? match.Groups[2].Value : id;
            return Link(id, label);
        });
    }

    /// <summary>Снимает префикс <c>codex:</c> и пробелы, возвращает чистый id статьи.</summary>
    public static string ResolveLinkId(string linkId)
    {
        if (string.IsNullOrWhiteSpace(linkId)) return string.Empty;
        string value = linkId.Trim();
        if (value.StartsWith(LinkScheme, StringComparison.OrdinalIgnoreCase))
            value = value.Substring(LinkScheme.Length).Trim();
        return value;
    }

    /// <summary>Убирает теги &lt;link&gt; Codex, оставляя видимый текст (для поиска и тестов).</summary>
    public static string StripCodexLinks(string text)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        string withoutOpen = OpenCodexLinkRegex.Replace(text, string.Empty);
        return CloseLinkRegex.Replace(withoutOpen, string.Empty);
    }
}
