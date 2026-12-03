using Bagdar.Api.Content;
using Bagdar.Api.Contracts;
using Bagdar.Domain.Content;

namespace Bagdar.Api.Tests;

/// <summary>Карточка публикации (FR-1101, FR-1102, FR-1104): статусы, утверждение человеком, ссылка после утверждения.</summary>
public class ContentPlanTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 9, 0, 0, TimeSpan.Zero);

    private static Post NewPost(string? aiDraft = null, string? finalText = null)
    {
        var post = new Post { CodeWord = "ПОДБОР", Topic = "Как выбрать размер", AiDraft = aiDraft, FinalText = finalText };
        post.Status = PostWorkflow.DraftStatus(post);
        return post;
    }

    [Fact]
    public void CardWithoutTextIsIdeaAndCannotBeApproved()
    {
        var post = NewPost();

        Assert.Equal(PostStatus.Idea, post.Status);
        Assert.NotNull(PostWorkflow.ApproveBlocked(post));
        Assert.Throws<InvalidOperationException>(() => PostWorkflow.Approve(post, Guid.NewGuid(), Now));
    }

    [Fact]
    public void CardWithAiDraftIsInReview()
    {
        Assert.Equal(PostStatus.InReview, NewPost(aiDraft: "Напишите ПОДБОР в директ").Status);
        Assert.Equal(PostStatus.InReview, NewPost(finalText: "Напишите ПОДБОР в директ").Status);
    }

    [Fact]
    public void ApprovalFixesTheTextTheHumanSaw()
    {
        var post = NewPost(aiDraft: "Черновик ИИ с ПОДБОР");
        var user = Guid.NewGuid();

        PostWorkflow.Approve(post, user, Now);

        Assert.Equal(PostStatus.Approved, post.Status);
        Assert.Equal("Черновик ИИ с ПОДБОР", post.FinalText);
        Assert.Equal("Черновик ИИ с ПОДБОР", post.AiDraft);
        Assert.Equal(user, post.ApprovedByUserId);
        Assert.Equal(Now, post.ApprovedAt);
    }

    [Fact]
    public void HumanEditWinsOverAiDraft()
    {
        var post = NewPost(aiDraft: "Черновик ИИ", finalText: "Текст человека с ПОДБОР");

        PostWorkflow.Approve(post, Guid.NewGuid(), Now);

        Assert.Equal("Текст человека с ПОДБОР", post.FinalText);
        Assert.Equal("Черновик ИИ", post.AiDraft);
    }

    [Fact]
    public void EditAfterApprovalResetsApproval()
    {
        var post = NewPost(finalText: "Текст с ПОДБОР");
        PostWorkflow.Approve(post, Guid.NewGuid(), Now);

        post.FinalText = "Новый текст с ПОДБОР";
        PostWorkflow.ResetApproval(post);

        Assert.Equal(PostStatus.InReview, post.Status);
        Assert.Null(post.ApprovedByUserId);
        Assert.Null(post.ApprovedAt);
    }

    [Fact]
    public void LinkOnlyAfterApprovalAndPublishedCardIsLocked()
    {
        var post = NewPost(finalText: "Текст с ПОДБОР");
        Assert.NotNull(PostWorkflow.PublishBlocked(post));
        Assert.Throws<InvalidOperationException>(() => PostWorkflow.MarkPublished(post, "https://instagram.com/p/1", Now));

        PostWorkflow.Approve(post, Guid.NewGuid(), Now);
        PostWorkflow.MarkPublished(post, " https://instagram.com/p/1 ", Now);

        Assert.Equal(PostStatus.Published, post.Status);
        Assert.Equal("https://instagram.com/p/1", post.Link);
        Assert.Equal(Now, post.PublishedAt);
        Assert.NotNull(PostWorkflow.EditBlocked(post));
        Assert.NotNull(PostWorkflow.DeleteBlocked(post));
        Assert.NotNull(PostWorkflow.AiDraftBlocked(post));

        // Повторная отметка исправляет ссылку, но не время выхода
        PostWorkflow.MarkPublished(post, "https://instagram.com/p/2", Now.AddDays(1));
        Assert.Equal("https://instagram.com/p/2", post.Link);
        Assert.Equal(Now, post.PublishedAt);
    }

    [Fact]
    public void ApprovedCardCannotBeDeletedOrRedraftedByAi()
    {
        var post = NewPost(finalText: "Текст с ПОДБОР");
        Assert.Null(PostWorkflow.DeleteBlocked(post));
        Assert.Null(PostWorkflow.AiDraftBlocked(post));

        PostWorkflow.Approve(post, Guid.NewGuid(), Now);

        Assert.NotNull(PostWorkflow.DeleteBlocked(post));
        Assert.NotNull(PostWorkflow.AiDraftBlocked(post));
        Assert.NotNull(PostWorkflow.ApproveBlocked(post));
    }

    [Theory]
    [InlineData("reels", PostFormat.Reels)]
    [InlineData(" Carousel ", PostFormat.Carousel)]
    [InlineData("stories", PostFormat.Stories)]
    [InlineData("post", PostFormat.Post)]
    public void AiFormatIdsMapToFormats(string value, PostFormat expected) =>
        Assert.Equal(expected, PostWorkflow.ParseFormat(value));

    [Fact]
    public void UnknownAiIdsAreRejected()
    {
        Assert.Null(PostWorkflow.ParseFormat("tiktok"));
        Assert.Null(PostWorkflow.ParseGoal("likes"));
        Assert.Equal(PostGoal.Leads, PostWorkflow.ParseGoal("leads"));
    }

    [Theory]
    [InlineData("подбор", "ПОДБОР")]
    [InlineData("  Sale2026 ", "SALE2026")]
    public void CodeWordIsStoredUppercase(string input, string expected) =>
        Assert.Equal(expected, CodeWords.Normalize(input));

    [Theory]
    [InlineData("два слова")]
    [InlineData("аб")]
    [InlineData("код!")]
    public void CodeWordMustBeOneWord(string codeWord)
    {
        var request = new PostRequest(new DateOnly(2026, 12, 7), PostFormat.Reels, null, null, PostGoal.Leads, codeWord, "Тема", null, null, null);

        Assert.False(new PostRequestValidator().Validate(request).IsValid);
    }
}
