namespace AuditoriumBooking.Models;

/// <summary>
/// Тело POST /api/bookings. Строго те шесть полей, что требует задание: status, createdAt,
/// cancelledAt и id сервер назначает сам и не принимает извне.
/// Атрибуты DataAnnotations здесь не используются намеренно: правила V1–V9 проверяются
/// в BookingsController, чтобы порядок проверок и тексты ошибок были одними и теми же
/// и для формы, и для curl.
/// </summary>
public class CreateBookingRequest
{
    public int AuditoriumId { get; set; }

    /// <summary>"2026-12-15"</summary>
    public string? Date { get; set; }

    /// <summary>"10:00"</summary>
    public string? StartTime { get; set; }

    /// <summary>"11:30"</summary>
    public string? EndTime { get; set; }

    public string? TeacherName { get; set; }

    public string? Subject { get; set; }
}
