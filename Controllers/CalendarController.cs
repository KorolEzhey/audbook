using System.Globalization;
using AuditoriumBooking.Models;
using AuditoriumBooking.Repositories;
using Microsoft.AspNetCore.Mvc;

namespace AuditoriumBooking.Controllers;

/// <summary>
/// Дополнительное задание — календарь занятости (СПЕЦ, раздел 7).
/// Отдельный контроллер, а не действие внутри /api/bookings: у ресурса другой контракт
/// (агрегат «аудитория + её интервалы»), и на защите его проще показать как отдельный метод.
/// </summary>
[ApiController]
[Route("api/[controller]")]
public class CalendarController : ControllerBase
{
    private readonly AuditoriumRepository _auditoriums;

    public CalendarController(AuditoriumRepository auditoriums)
    {
        _auditoriums = auditoriums;
    }

    /// <summary>
    /// GET /api/calendar?date=2026-12-15&minCapacity=20.
    /// date обязателен и проверяется так же, как V5: GLOB пропускает бессмысленные даты,
    /// поэтому «несуществующая дата» — это ошибка 400, а не пустой календарь.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(IEnumerable<CalendarAuditorium>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiError), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IEnumerable<CalendarAuditorium>>> Get(
        [FromQuery] string? date, [FromQuery] int? minCapacity)
    {
        if (!Schedule.TryParseDate(date, out var parsedDate))
        {
            return ApiErrors.Build(StatusCodes.Status400BadRequest,
                $"Параметр date обязателен и должен быть существующей датой в формате {Schedule.DateFormat}");
        }

        if (!CapacityFilter.IsValid(minCapacity, out var detail))
        {
            return ApiErrors.Build(StatusCodes.Status400BadRequest, detail);
        }

        // Канонический вид строки для сравнения с TEXT-колонкой: "2026-12-4" иначе не совпало бы с "2026-12-04".
        var canonical = parsedDate.ToString(Schedule.DateFormat, CultureInfo.InvariantCulture);
        return Ok(await _auditoriums.GetCalendarAsync(canonical, minCapacity));
    }
}
