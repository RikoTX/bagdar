using Bagdar.Domain.Common;

namespace Bagdar.Domain.Businesses;

/// <summary>Акция. Агент упоминает скидки только отсюда (9.1, 7.4).</summary>
public sealed class Promotion : BusinessEntity
{
    /// <summary>Короткое название, например «Скидка 10% на второе платье».</summary>
    public required string Title { get; set; }

    /// <summary>Условия: на что, сколько, для кого.</summary>
    public required string Terms { get; set; }

    /// <summary>Первый день действия включительно. Null — с момента создания.</summary>
    public DateOnly? StartsOn { get; set; }

    /// <summary>Последний день действия включительно. Null — без срока.</summary>
    public DateOnly? EndsOn { get; set; }
}
