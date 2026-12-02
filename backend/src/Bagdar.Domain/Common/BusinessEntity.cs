namespace Bagdar.Domain.Common;

/// <summary>Сущность бизнеса: общие поля плюс business_id.</summary>
public abstract class BusinessEntity : Entity, IBusinessScoped
{
    public Guid BusinessId { get; set; }
}
