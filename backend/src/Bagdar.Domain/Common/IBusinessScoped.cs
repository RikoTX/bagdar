namespace Bagdar.Domain.Common;

/// <summary>Данные, принадлежащие одному бизнесу. На них действует глобальный фильтр по business_id (DATA-9.0, ROLE-03).</summary>
public interface IBusinessScoped
{
    Guid BusinessId { get; set; }
}
