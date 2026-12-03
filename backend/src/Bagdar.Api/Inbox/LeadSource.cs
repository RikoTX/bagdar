using System.Text.RegularExpressions;
using Bagdar.Api.Content;

namespace Bagdar.Api.Inbox;

/// <summary>Публикация, по которой можно узнать источник лида.</summary>
public sealed record SourcePost(Guid Id, string CodeWord, string? Link);

/// <summary>
/// Источник лида (FR-302): кодовое слово из публикации в сообщении клиента, ссылка на бота из публикации
/// (t.me/бот?start=p…) или ссылка на саму публикацию. Ничего не нашлось — источник «неизвестен», его поправит человек.
/// </summary>
public static partial class LeadSource
{
    private const string StartPrefix = "p";

    /// <summary>
    /// Параметр start для ссылки на бота из публикации. В Telegram параметр — только латиница, цифры, «_» и «-»,
    /// поэтому в нём номер публикации, а не кодовое слово (оно бывает кириллицей).
    /// </summary>
    public static string StartPayload(Guid postId) => StartPrefix + postId.ToString("N");

    /// <summary>Ссылка на бота, которую вставляют в публикацию: переход открывает чат, и лид сразу получает источник.</summary>
    public static string? TelegramLink(string? botUsername, Guid postId) =>
        string.IsNullOrWhiteSpace(botUsername) ? null : $"https://t.me/{botUsername.Trim().TrimStart('@')}?start={StartPayload(postId)}";

    /// <summary>Найти публикацию по тексту сообщения клиента. Порядок: ссылка на бота, ссылка на публикацию, кодовое слово.</summary>
    public static SourcePost? Detect(string? text, IReadOnlyList<SourcePost> posts)
    {
        ArgumentNullException.ThrowIfNull(posts);
        if (string.IsNullOrWhiteSpace(text) || posts.Count == 0)
        {
            return null;
        }

        var start = Start().Match(text);
        if (start.Success && Guid.TryParseExact(start.Groups["id"].Value, "N", out var postId)
            && posts.FirstOrDefault(p => p.Id == postId) is { } fromLink)
        {
            return fromLink;
        }

        var byLink = posts.FirstOrDefault(p => NormalizedLink(p.Link) is { } link && NormalizedText(text).Contains(link, StringComparison.Ordinal));
        if (byLink is not null)
        {
            return byLink;
        }

        var code = CodeWords.Find(text, posts.Select(p => p.CodeWord));
        return code is null ? null : posts.First(p => p.CodeWord == code);
    }

    /// <summary>Ссылка без схемы, www, хвостового «/» и параметров: instagram.com/p/abc.</summary>
    private static string? NormalizedLink(string? link)
    {
        if (string.IsNullOrWhiteSpace(link))
        {
            return null;
        }

        var value = NormalizedText(link.Trim());
        var query = value.IndexOf('?', StringComparison.Ordinal);
        value = (query >= 0 ? value[..query] : value).TrimEnd('/');
        return value.Length >= 8 ? value : null;
    }

    private static string NormalizedText(string text) =>
        Scheme().Replace(text.ToLowerInvariant(), string.Empty);

    [GeneratedRegex(@"^\s*/start\s+p(?<id>[0-9a-fA-F]{32})\b")]
    private static partial Regex Start();

    [GeneratedRegex(@"https?://(?:www\.)?")]
    private static partial Regex Scheme();
}
