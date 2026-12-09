namespace AuditoriumBooking.Models;

/// <summary>
/// Ответ GET /api/calendar: аудитория и её занятые интервалы на одну дату.
/// Свободные прорези сервер НЕ считает — их вычисляет клиент из сетки 08:00–20:00,
/// чтобы логика осталась в одном месте и не расходилась с картинкой (СПЕЦ, раздел 7).
/// Типизирован вместо anonymous object, чтобы Swagger показывал схему ответа.
/// </summary>
public class CalendarAuditorium
{
    public int AuditoriumId { get; set; }

    public required string Number { get; set; }

    public int Capacity { get; set; }

    public string? Equipment { get; set; }

    /// <summary>Пустой список, если в этот день занятий нет. Интервалы отсортированы по start_time.</summary>
    public List<CalendarBooking> Bookings { get; set; } = [];
}

/// <summary>Один блок календаря. Активные и отменённые различаются полем status — клиент рисует их по-разному.</summary>
public class CalendarBooking
{
    public int Id { get; set; }

    public required string StartTime { get; set; }

    public required string EndTime { get; set; }

    public required string TeacherName { get; set; }

    public required string Subject { get; set; }

    public required string Status { get; set; }
}
