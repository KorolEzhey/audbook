namespace AuditoriumBooking.Models;

/// <summary>
/// Бронирование — получинтервал [startTime, endTime) на одну аудиторию в одну дату.
/// Поля date/startTime/endTime локальные, без таймзоны; сервер нигде не конвертирует.
/// </summary>
public class Booking
{
    public int Id { get; set; }

    public int AuditoriumId { get; set; }

    /// <summary>"2026-12-15"</summary>
    public required string Date { get; set; }

    /// <summary>"10:00", минуты без секунд, с нулевым дополнением.</summary>
    public required string StartTime { get; set; }

    /// <summary>"11:30"</summary>
    public required string EndTime { get; set; }

    public required string TeacherName { get; set; }

    /// <summary>Сведения о бронировании (предмет занятия).</summary>
    public required string Subject { get; set; }

    /// <summary>"active" либо "cancelled" — отмена мягкая, строка остаётся в БД.
    /// init: сеттер никем не используется — статус задаётся литералом 'active' в INSERT,
    /// а отмена меняет колонку SQL-запросом, не пересоздавая объект.</summary>
    public string Status { get; init; } = "active";

    /// <summary>Локальное время сервера "YYYY-MM-DD HH:MM".</summary>
    public required string CreatedAt { get; set; }

    /// <summary>NULL, пока бронь активна.</summary>
    public string? CancelledAt { get; set; }

    /// <summary>Вычисляемое поле: номер аудитории из JOIN, чтобы клиент не склеивал сам.</summary>
    public string? AuditoriumNumber { get; set; }
}
