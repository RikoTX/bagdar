namespace Bagdar.Domain.Common;

/// <summary>
/// Бизнес текущего запроса. Берётся из сессии пользователя, а не из запроса (раздел 10 ТЗ).
/// null — бизнес не определён: данные бизнесов недоступны.
/// </summary>
public interface IBusinessContext
{
    Guid? BusinessId { get; }
}
