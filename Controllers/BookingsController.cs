using System.Globalization;
using AuditoriumBooking.Models;
using AuditoriumBooking.Repositories;
using Microsoft.AspNetCore.Mvc;

namespace AuditoriumBooking.Controllers;

/// <summary>
/// Бронирования: список, просмотр, создание и мягкая отмена.
/// Здесь живут ВСЕ правила V1–V12 (СПЕЦ, раздел 6) — клиентские required/min/max только подсказки,
/// поэтому curl и Swagger дают ровно те же ответы, что и форма.
/// </summary>
[ApiController]
[Route("api/[controller]")]
public class BookingsController : ControllerBase
{
    private const int TeacherNameLimit = 100;
    private const int SubjectLimit = 150;

    private readonly BookingRepository _bookings;
    private readonly AuditoriumRepository _auditoriums;

    public BookingsController(BookingRepository bookings, AuditoriumRepository auditoriums)
    {
        _bookings = bookings;
        _auditoriums = auditoriums;
    }

    /// <summary>
    /// GET /api/bookings?date=&auditoriumId=&status= — «текущие бронирования».
    /// Все три параметра необязательны; по умолчанию status не фильтрует (видны и отменённые).
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(IEnumerable<Booking>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiError), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IEnumerable<Booking>>> GetAll(
        [FromQuery] string? date, [FromQuery] int? auditoriumId, [FromQuery] string? status)
    {
        string? canonicalDate = null;
        if (!string.IsNullOrWhiteSpace(date))
        {
            if (!Schedule.TryParseDate(date, out var parsed))
            {
                return ApiErrors.Build(StatusCodes.Status400BadRequest,
                    $"Параметр date должен быть существующей датой в формате {Schedule.DateFormat}");
            }

            canonicalDate = parsed.ToString(Schedule.DateFormat, CultureInfo.InvariantCulture);
        }

        string? statusFilter = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            statusFilter = status.Trim().ToLowerInvariant();
            if (statusFilter is not ("active" or "cancelled"))
            {
                return ApiErrors.Build(StatusCodes.Status400BadRequest,
                    "Параметр status принимает только active или cancelled");
            }
        }

        return Ok(await _bookings.GetAllAsync(canonicalDate, auditoriumId, statusFilter));
    }

    /// <summary>GET /api/bookings/{id} — 200 либо 404.</summary>
    [HttpGet("{id}")]
    [ProducesResponseType(typeof(Booking), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiError), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<Booking>> GetById(int id)
    {
        var booking = await _bookings.GetByIdAsync(id);
        if (booking is null)
        {
            return ApiErrors.Build(StatusCodes.Status404NotFound, $"Бронирования с идентификатором {id} нет");
        }

        return Ok(booking);
    }

    /// <summary>
    /// POST /api/bookings — единственный путь создания.
    /// Порядок проверок: пустые/длинные поля (errors) → смысл даты и времени (detail) →
    /// существование аудитории (404) → свободен ли слот (409). Некорректные данные не «чинятся» молча.
    /// </summary>
    [HttpPost]
    [ProducesResponseType(typeof(Booking), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiError), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiError), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<Booking>> Create([FromBody] CreateBookingRequest request)
    {
        // V1, V2, V3 — поля: их отсут или длина. Ответ в форме ValidationProblemDetails,
        // чтобы клиент мог подсветить конкретное поле по имени.
        var fieldErrors = new Dictionary<string, string[]>();

        var teacherName = request.TeacherName?.Trim() ?? string.Empty;
        if (teacherName.Length == 0)
        {
            fieldErrors["teacherName"] = ["Укажите ФИО преподавателя"];
        }
        else if (teacherName.Length > TeacherNameLimit)
        {
            fieldErrors["teacherName"] = [$"ФИО преподавателя длиннее {TeacherNameLimit} символов"];
        }

        var subject = request.Subject?.Trim() ?? string.Empty;
        if (subject.Length == 0)
        {
            fieldErrors["subject"] = ["Укажите предмет или цель бронирования"];
        }
        else if (subject.Length > SubjectLimit)
        {
            fieldErrors["subject"] = [$"Предмет длиннее {SubjectLimit} символов"];
        }

        if (request.AuditoriumId <= 0)
        {
            fieldErrors["auditoriumId"] = ["Не выбрана аудитория"];
        }

        if (fieldErrors.Count > 0)
        {
            return ValidationProblem(new ValidationProblemDetails(fieldErrors));
        }

        // V5: форма И смысл. GLOB в схеме пропускает 2026-13-40 и 2026-02-30, поэтому дата проверяется здесь.
        if (!Schedule.TryParseDate(request.Date, out var date))
        {
            return ApiErrors.Build(StatusCodes.Status400BadRequest,
                $"Дата должна быть существующей и в формате {Schedule.DateFormat}");
        }

        // V6: бронирование задним числом бессмысленно в системе планирования.
        if (date < Schedule.Today())
        {
            return ApiErrors.Build(StatusCodes.Status400BadRequest, "Бронирование в прошлом невозможно");
        }

        // V7: те же часы/минуты реально существующие. "9:00", "24:00", "09:70" не проходят.
        if (!Schedule.TryParseTime(request.StartTime, out var startTime)
            || !Schedule.TryParseTime(request.EndTime, out var endTime))
        {
            return ApiErrors.Build(StatusCodes.Status400BadRequest,
                $"Время должно быть в формате {Schedule.TimeFormat} с реальными значениями (часы 00–23, минуты 00–59)");
        }

        // V8: требование п.7 — начало строго раньше конца; нулевая длительность запрещена.
        if (startTime >= endTime)
        {
            return ApiErrors.Build(StatusCodes.Status400BadRequest,
                "Начало брони должно быть раньше её окончания");
        }

        // V9: учебное окно. Нужна и правая граница: без неё блок на 20:00 уезжает за край решётки.
        if (startTime < Schedule.WindowStart || endTime > Schedule.WindowEnd)
        {
            return ApiErrors.Build(StatusCodes.Status400BadRequest,
                $"Занятия планируются только в учебном окне " +
                $"{Schedule.WindowStart:HH\\:mm}–{Schedule.WindowEnd:HH\\:mm}");
        }

        // V4: аудитории из справочника не существует → 404, а не 400: клиент указал верный формат, но нет такого объекта.
        var auditorium = await _auditoriums.GetByIdAsync(request.AuditoriumId);
        if (auditorium is null)
        {
            return ApiErrors.Build(StatusCodes.Status404NotFound,
                $"Аудитории с идентификатором {request.AuditoriumId} нет");
        }

        // V10: проверка конфликта и вставка — одной транзакцией в репозитории (единственный источник истины).
        var booking = new Booking
        {
            AuditoriumId = request.AuditoriumId,
            Date = date.ToString(Schedule.DateFormat, CultureInfo.InvariantCulture),
            StartTime = startTime.ToString(Schedule.TimeFormat, CultureInfo.InvariantCulture),
            EndTime = endTime.ToString(Schedule.TimeFormat, CultureInfo.InvariantCulture),
            TeacherName = teacherName,
            Subject = subject,
            Status = "active",
            CreatedAt = Schedule.NowStamp(),
        };

        var (created, conflict) = await _bookings.CreateAsync(booking);
        if (conflict is not null)
        {
            return ApiErrors.Build(
                StatusCodes.Status409Conflict,
                $"Аудитория {conflict.AuditoriumNumber} занята {conflict.StartTime}–{conflict.EndTime} (бронь #{conflict.BookingId})",
                new ConflictInfo
                {
                    BookingId = conflict.BookingId,
                    StartTime = conflict.StartTime,
                    EndTime = conflict.EndTime,
                });
        }

        return CreatedAtAction(nameof(GetById), new { id = created!.Id }, created);
    }

    /// <summary>
    /// PUT /api/bookings/{id}/cancel — мягкая отмена: строка остаётся в базе, слот освобождается.
    /// 404 для несуществующего id, 409 для уже отменённой (V12).
    /// </summary>
    [HttpPut("{id}/cancel")]
    [ProducesResponseType(typeof(Booking), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiError), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiError), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<Booking>> Cancel(int id)
    {
        var (result, booking) = await _bookings.CancelAsync(id);
        return result switch
        {
            CancelResult.Cancelled => Ok(booking),
            CancelResult.NotFound => ApiErrors.Build(StatusCodes.Status404NotFound,
                $"Бронирования с идентификатором {id} нет"),
            _ => ApiErrors.Build(StatusCodes.Status409Conflict, "Бронирование уже отменено"),
        };
    }
}
