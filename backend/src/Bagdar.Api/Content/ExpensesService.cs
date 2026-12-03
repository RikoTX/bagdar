using System.Text.Json;
using Bagdar.Api.Contracts;
using Bagdar.Api.Errors;
using Bagdar.Domain.Audit;
using Bagdar.Domain.Content;
using Bagdar.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Bagdar.Api.Content;

/// <summary>
/// Расходы на публикации и кампании (6.12, FR-1203): их потом берут недельный отчёт и CPA.
/// Каждое добавление и удаление пишется в журнал с данными расхода.
/// </summary>
public sealed class ExpensesService(BagdarDbContext db)
{
    private const string ObjectType = "expense";
    private static readonly JsonSerializerOptions AuditJson = new(JsonSerializerDefaults.Web);

    /// <summary>Расходы за период, новые сверху. Без дат — всё.</summary>
    public async Task<IReadOnlyList<ExpenseResponse>> ListAsync(DateOnly? from, DateOnly? to, CancellationToken ct)
    {
        var query = db.Expenses.AsNoTracking();
        if (from is { } start)
        {
            query = query.Where(e => e.SpentOn >= start);
        }

        if (to is { } end)
        {
            query = query.Where(e => e.SpentOn <= end);
        }

        var expenses = await query
            .OrderByDescending(e => e.SpentOn)
            .ThenByDescending(e => e.CreatedAt)
            .Take(1000)
            .ToListAsync(ct);
        return await ToResponsesAsync(expenses, ct);
    }

    /// <summary>Публикации, на которые можно записать расход: свежие сверху.</summary>
    public async Task<IReadOnlyList<ExpensePostOption>> PostOptionsAsync(CancellationToken ct) =>
        await db.Posts.AsNoTracking()
            .OrderByDescending(p => p.PublishOn)
            .Take(200)
            .Select(p => new ExpensePostOption(p.Id, p.CodeWord, p.Topic, p.PublishOn))
            .ToListAsync(ct);

    public async Task<OperationResult<ExpenseResponse>> CreateAsync(ExpenseRequest request, Guid userId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.PostId is { } postId && !await db.Posts.AnyAsync(p => p.Id == postId, ct))
        {
            return OperationError.Invalid(nameof(ExpenseRequest.PostId), "Публикация не найдена");
        }

        var expense = new Expense
        {
            Kind = request.Kind,
            Amount = request.Amount,
            SpentOn = request.SpentOn,
            PostId = request.PostId,
            Campaign = string.IsNullOrWhiteSpace(request.Campaign) ? null : request.Campaign.Trim(),
            Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim(),
            EnteredByUserId = userId,
        };
        db.Expenses.Add(expense);
        db.AuditLog.Add(new AuditLogEntry
        {
            ActorType = AuditActorType.User,
            ActorUserId = userId,
            Action = "expense.created",
            ObjectType = ObjectType,
            ObjectId = expense.Id,
            AfterJson = Snapshot(expense),
        });
        await db.SaveChangesAsync(ct);
        return (await ToResponsesAsync([expense], ct))[0];
    }

    /// <summary>Удаление ошибочной записи. Сам расход уходит, а журнал хранит, что было.</summary>
    public async Task<OperationResult<bool>> DeleteAsync(Guid id, Guid userId, CancellationToken ct)
    {
        var expense = await db.Expenses.SingleOrDefaultAsync(e => e.Id == id, ct);
        if (expense is null)
        {
            return OperationError.NotFound("Расход не найден");
        }

        db.Expenses.Remove(expense);
        db.AuditLog.Add(new AuditLogEntry
        {
            ActorType = AuditActorType.User,
            ActorUserId = userId,
            Action = "expense.deleted",
            ObjectType = ObjectType,
            ObjectId = expense.Id,
            BeforeJson = Snapshot(expense),
        });
        await db.SaveChangesAsync(ct);
        return true;
    }

    private static string Snapshot(Expense e) => JsonSerializer.Serialize(
        new { kind = e.Kind.ToString(), e.Amount, e.SpentOn, e.PostId, e.Campaign, e.Note },
        AuditJson);

    private async Task<List<ExpenseResponse>> ToResponsesAsync(IReadOnlyList<Expense> expenses, CancellationToken ct)
    {
        var postIds = expenses.Where(e => e.PostId is not null).Select(e => e.PostId!.Value).Distinct().ToList();
        var posts = await db.Posts.AsNoTracking()
            .Where(p => postIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => new { p.CodeWord, p.Topic }, ct);
        var userIds = expenses.Select(e => e.EnteredByUserId).Distinct().ToList();
        var users = await db.Users.AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.Name, ct);

        return expenses.Select(e =>
        {
            var post = e.PostId is { } pid && posts.TryGetValue(pid, out var p) ? p : null;
            return new ExpenseResponse(
                e.Id,
                e.Kind,
                e.Amount,
                e.SpentOn,
                e.PostId,
                post?.CodeWord,
                post?.Topic,
                e.Campaign,
                e.Note,
                users.GetValueOrDefault(e.EnteredByUserId),
                e.CreatedAt);
        }).ToList();
    }
}
