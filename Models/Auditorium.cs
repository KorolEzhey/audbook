namespace AuditoriumBooking.Models;

/// <summary>Аудитория справочника: заполняется seed.sql и добавляется через POST /api/auditoriums.</summary>
public class Auditorium
{
    public int Id { get; set; }

    /// <summary>Номер, например "201".</summary>
    public required string Number { get; set; }

    /// <summary>Число мест.</summary>
    public int Capacity { get; set; }

    /// <summary>Свободный текст про оборудование; null = не указано, в UI показывается "—".</summary>
    public string? Equipment { get; set; }
}
