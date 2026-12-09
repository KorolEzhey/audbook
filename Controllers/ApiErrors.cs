using AuditoriumBooking.Models;
using Microsoft.AspNetCore.Mvc;

namespace AuditoriumBooking.Controllers;

/// <summary>
/// Построение ответов с контрактом {"detail":"строка на русском"} (СПЕЦ, раздел 3).
/// Помощник живёт в слое контроллеров, а не в Models: модели остаются чистыми DTO
/// без зависимости от MVC, а текст ошибки остаётся ответственностью HTTP-контракта.
/// </summary>
internal static class ApiErrors
{
    /// <summary>conflict передаётся только для 409 — по нему клиент подсвечивает мешающую бронь.</summary>
    public static ObjectResult Build(int statusCode, string detail, ConflictInfo? conflict = null)
        => new(new ApiError { Detail = detail, Conflict = conflict }) { StatusCode = statusCode };
}
