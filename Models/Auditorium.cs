namespace AuditoriumBooking.Models;

/// <summary>Аудитория. Читается из БД (seed), CRUD аудиторий вне рамок варианта 7.</summary>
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
