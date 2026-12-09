using System.Text.Json.Serialization;

namespace AuditoriumBooking.Models;

/// <summary>
/// Контракт «ручных» ошибок (СПЕЦ, раздел 3): {"detail":"строка на русском"},
/// а у 409 дополнительно {"conflict":{...}} — по нему клиент подсвечивает мешающую бронь.
/// Ошибки вида «пустое поле» идут не сюда, а в стандартный ValidationProblemDetails
/// с секцией errors, потому что их порождают атрибуты модели.
/// Типизирован, чтобы Swagger показывал схему ошибки, а не пустой answer.
/// </summary>
public sealed class ApiError
{
    public required string Detail { get; set; }

    /// <summary>
    /// Заполнено только для 409. Атрибут нужен, чтобы в 400/404 не появлялось "conflict":null —
    /// контракт этих кодов ограничивается полем detail. Глобально null не скрываем: у Auditorium
    /// поле equipment обязано присутствовать как null (AC-1), и cancelledAt у активной брони тоже.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ConflictInfo? Conflict { get; set; }
}

/// <summary>Мешающее бронирование в ответе 409.</summary>
public sealed class ConflictInfo
{
    public int BookingId { get; set; }

    public required string StartTime { get; set; }

    public required string EndTime { get; set; }
}
