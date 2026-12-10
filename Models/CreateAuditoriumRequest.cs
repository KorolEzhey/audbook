namespace AuditoriumBooking.Models;

/// <summary>
/// Тело POST /api/auditoriums. Поля id здесь нет: идентификатор назначает база,
/// и принимать его извне означало бы позволять перезаписать чужую аудиторию.
/// </summary>
public class CreateAuditoriumRequest
{
    /// <summary>Номер, например "201".</summary>
    public string? Number { get; set; }

    /// <summary>Число мест, целое от 1 до 1000.</summary>
    public int Capacity { get; set; }

    /// <summary>Свободное описание оборудования; пустая строка означает «не указано».</summary>
    public string? Equipment { get; set; }
}
