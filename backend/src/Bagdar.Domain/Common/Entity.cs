namespace Bagdar.Domain.Common;

/// <summary>Общие поля всех таблиц (раздел 9 ТЗ). Время заполняет инфраструктура при сохранении.</summary>
public abstract class Entity
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}
