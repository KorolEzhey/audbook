using AuditoriumBooking.Models;
using AuditoriumBooking.Repositories;
using Microsoft.AspNetCore.Mvc;

namespace AuditoriumBooking.Controllers;

/// <summary>
/// Справочник аудиторий: список с фильтрами и добавление новой аудитории.
/// </summary>
[ApiController]
[Route("api/auditoriums")]
public class AuditoriumsController : ControllerBase
{
    private const int NumberLimit = 20;
    private const int EquipmentLimit = 200;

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

    /// <summary>
    /// POST /api/auditoriums — добавление аудитории в справочник.
    /// Порядок проверок: поля (V13–V15, errors) → свободен ли номер (V16, 409).
    /// </summary>
    [HttpPost]
    [ProducesResponseType(typeof(Auditorium), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiError), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<Auditorium>> Create([FromBody] CreateAuditoriumRequest request)
    {
        var fieldErrors = new Dictionary<string, string[]>();

        var number = request.Number?.Trim() ?? string.Empty;
        if (number.Length == 0)
        {
            fieldErrors["number"] = ["Укажите номер аудитории"];
        }
        else if (number.Length > NumberLimit)
        {
            fieldErrors["number"] = [$"Номер длиннее {NumberLimit} символов"];
        }

        if (request.Capacity < 1 || request.Capacity > CapacityFilter.Max)
        {
            fieldErrors["capacity"] = [$"Вместимость должна быть целым числом от 1 до {CapacityFilter.Max}"];
        }

        var equipment = string.IsNullOrWhiteSpace(request.Equipment) ? null : request.Equipment.Trim();
        if (equipment is not null && equipment.Length > EquipmentLimit)
        {
            fieldErrors["equipment"] = [$"Описание оборудования длиннее {EquipmentLimit} символов"];
        }

        if (fieldErrors.Count > 0)
        {
            return ValidationProblem(new ValidationProblemDetails(fieldErrors));
        }

        var (created, existing) = await _auditoriums.CreateAsync(new Auditorium
        {
            Number = number,
            Capacity = request.Capacity,
            Equipment = equipment,
        });

        if (existing is not null)
        {
            return ApiErrors.Build(StatusCodes.Status409Conflict,
                $"Аудитория {existing.Number} уже есть в справочнике (id {existing.Id})");
        }

        return StatusCode(StatusCodes.Status201Created, created);
    }
}

/// <summary>
/// Проверка V11 вынесена из контроллеров, потому что один и тот же параметр minCapacity
/// принимают и /api/auditoriums, и /api/calendar — правило должно жить в одном месте.
/// Потолок общий: он же ограничивает и вместимость новой аудитории (V14) — комната за пределом
/// фильтра была бы недостижима для minCapacity.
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
