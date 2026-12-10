using AuditoriumBooking.Models;
using AuditoriumBooking.Repositories;
using Microsoft.AspNetCore.Mvc;

namespace AuditoriumBooking.Controllers;

/// <summary>
/// Справочник аудиторий: только чтение (СПЕЦ, раздел 1 — CRUD аудиторий вне рамок варианта).
/// Здесь же фильтр вместимости, на котором демонстрируется seed.
/// </summary>
[ApiController]
[Route("api/auditoriums")]
public class AuditoriumsController : ControllerBase
{
    private readonly AuditoriumRepository _auditoriums;

    public AuditoriumsController(AuditoriumRepository auditoriums)
    {
        _auditoriums = auditoriums;
    }

    /// <summary>
    /// GET /api/auditoriums?minCapacity=30&equipment=проектор.
    /// minCapacity не проходит V11 → 400; пустая выборка → 200 [], а не 404.
    /// </summary>
    /// <param name="minCapacity">Минимальная вместимость, целое от 1 до 1000.</param>
    /// <param name="equipment">Подстрока в описании оборудования. Подбор без учёта регистра
    /// работает только для латиницы: LIKE в SQLite сворачивает в нижний регистр исключительно
    /// ASCII-буквы, поэтому «WI-FI» находится, а «Проектор» — нет. Кириллицу надо писать в том
    /// регистре, в котором оборудование записано в справочнике (строчные буквы).</param>
    [HttpGet]
    [ProducesResponseType(typeof(IEnumerable<Auditorium>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiError), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IEnumerable<Auditorium>>> GetAll(
        [FromQuery] int? minCapacity, [FromQuery] string? equipment)
    {
        if (!CapacityFilter.IsValid(minCapacity, out var detail))
        {
            return ApiErrors.Build(StatusCodes.Status400BadRequest, detail);
        }

        var filter = string.IsNullOrWhiteSpace(equipment) ? null : equipment.Trim();
        return Ok(await _auditoriums.GetAllAsync(minCapacity, filter));
    }

    /// <summary>GET /api/auditoriums/{id} — 200 либо 404 с detail на русском.</summary>
    [HttpGet("{id}")]
    [ProducesResponseType(typeof(Auditorium), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiError), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<Auditorium>> GetById(int id)
    {
        var auditorium = await _auditoriums.GetByIdAsync(id);
        if (auditorium is null)
        {
            return ApiErrors.Build(StatusCodes.Status404NotFound, $"Аудитории с идентификатором {id} нет");
        }

        return Ok(auditorium);
    }
}

/// <summary>
/// Проверка V11 вынесена из контроллеров, потому что один и тот же параметр minCapacity
/// принимают и /api/auditoriums, и /api/calendar — правило должно жить в одном месте.
/// </summary>
public static class CapacityFilter
{
    public const int Max = 1000;

    public static bool IsValid(int? minCapacity, out string detail)
    {
        detail = $"minCapacity должен быть целым числом от 1 до {Max}";
        return minCapacity is null || (minCapacity >= 1 && minCapacity <= Max);
    }
}
