using Bagdar.Domain.Common;

namespace Bagdar.Domain.Businesses;

/// <summary>Вопрос и ответ из базы знаний бизнеса (9.1).</summary>
public sealed class FaqItem : BusinessEntity
{
    public required string Question { get; set; }

    public required string Answer { get; set; }

    public required string Language { get; set; }
}
