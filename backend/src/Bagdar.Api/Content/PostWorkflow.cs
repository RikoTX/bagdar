using Bagdar.Domain.Content;

namespace Bagdar.Api.Content;

/// <summary>
/// Статусы карточки публикации (FR-1101, FR-1102, FR-1104): идея → на проверке → утверждено → опубликовано.
/// Карточка без текста — идея, с текстом (черновик ИИ или текст человека) — на проверке.
/// Утверждает человек; правка утверждённой карточки снимает утверждение, опубликованная не меняется.
/// </summary>
public static class PostWorkflow
{
    /// <summary>Статус неутверждённой карточки по её тексту.</summary>
    public static PostStatus DraftStatus(Post post)
    {
        ArgumentNullException.ThrowIfNull(post);
        return Text(post) is null ? PostStatus.Idea : PostStatus.InReview;
    }

    /// <summary>Текст, который уйдёт в публикацию: правка человека, а без неё — черновик ИИ.</summary>
    public static string? Text(Post post)
    {
        ArgumentNullException.ThrowIfNull(post);
        return string.IsNullOrWhiteSpace(post.FinalText) ? string.IsNullOrWhiteSpace(post.AiDraft) ? null : post.AiDraft : post.FinalText;
    }

    /// <summary>Причина, почему карточку нельзя менять; null — можно.</summary>
    public static string? EditBlocked(Post post)
    {
        ArgumentNullException.ThrowIfNull(post);
        return post.Status == PostStatus.Published ? "Публикация уже вышла: карточку не меняем, чтобы заявки и расходы остались связаны с тем, что опубликовано" : null;
    }

    /// <summary>После правки: утверждение снимается, статус — по тексту.</summary>
    public static void ResetApproval(Post post)
    {
        ArgumentNullException.ThrowIfNull(post);
        post.ApprovedByUserId = null;
        post.ApprovedAt = null;
        post.Status = DraftStatus(post);
    }

    public static string? ApproveBlocked(Post post)
    {
        ArgumentNullException.ThrowIfNull(post);
        return post.Status switch
        {
            PostStatus.Approved => "Карточка уже утверждена",
            PostStatus.Published => "Публикация уже вышла",
            _ when Text(post) is null => "Сначала напишите текст или попросите черновик у ИИ",
            _ => null,
        };
    }

    /// <summary>Утвердить: итоговым текстом становится то, что видел человек.</summary>
    public static void Approve(Post post, Guid userId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(post);
        if (ApproveBlocked(post) is { } reason)
        {
            throw new InvalidOperationException(reason);
        }

        post.FinalText = Text(post);
        post.Status = PostStatus.Approved;
        post.ApprovedByUserId = userId;
        post.ApprovedAt = now;
    }

    public static string? PublishBlocked(Post post)
    {
        ArgumentNullException.ThrowIfNull(post);
        return post.Status is PostStatus.Approved or PostStatus.Published ? null : "Ссылку можно добавить после утверждения карточки";
    }

    /// <summary>Отметить ручную публикацию. Повторная отметка исправляет ссылку и не меняет время выхода.</summary>
    public static void MarkPublished(Post post, string link, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(post);
        if (PublishBlocked(post) is { } reason)
        {
            throw new InvalidOperationException(reason);
        }

        post.Link = link.Trim();
        post.PublishedAt ??= now;
        post.Status = PostStatus.Published;
    }

    /// <summary>ИИ может переписать черновик только у неутверждённой карточки.</summary>
    public static string? AiDraftBlocked(Post post)
    {
        ArgumentNullException.ThrowIfNull(post);
        return post.Status switch
        {
            PostStatus.Approved => "Карточка утверждена. Чтобы получить новый черновик, сначала измените карточку",
            PostStatus.Published => "Публикация уже вышла",
            _ => null,
        };
    }

    /// <summary>Удалить можно только неутверждённую карточку: утверждённая и опубликованная связаны с решениями и заявками.</summary>
    public static string? DeleteBlocked(Post post)
    {
        ArgumentNullException.ThrowIfNull(post);
        return post.Status is PostStatus.Idea or PostStatus.InReview ? null : "Утверждённую или опубликованную карточку не удаляем";
    }

    public static PostFormat? ParseFormat(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "reels" => PostFormat.Reels,
        "post" => PostFormat.Post,
        "stories" => PostFormat.Stories,
        "carousel" => PostFormat.Carousel,
        _ => null,
    };

    public static PostGoal? ParseGoal(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "reach" => PostGoal.Reach,
        "leads" => PostGoal.Leads,
        "sales" => PostGoal.Sales,
        _ => null,
    };
}
