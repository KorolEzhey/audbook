using System.Globalization;

namespace AuditoriumBooking.Models;

/// <summary>
/// Разбор и смысл дат/времени. SQLite-проверка GLOB в schema.sql контролирует только ФОРМУ
/// строки: "2026-13-40", "2026-02-30", "24:00", "09:70" проходят такой CHECK и попадают в таблицу.
/// Поэтому смысловые проверки (месяц 01–12, день в пределах месяца с учётом високосности,
/// часы 00–23, минуты 00–59) делает здесь приложение — V5 и V7 из СПЕЦ, раздел 6.
/// CHECK остаётся вторым эшелоном против кривой ручной вставки, но не валидатором.
/// </summary>
public static class Schedule
{
    /// <summary>Учебное окно (V9). Правая граница 20:00 включается как возможный Конец брони,
    /// иначе блок на 20:00 уезжал бы за правый край решётки календаря.</summary>
    public static readonly TimeOnly WindowStart = new(8, 0);
    public static readonly TimeOnly WindowEnd = new(20, 0);

    public const string DateFormat = "yyyy-MM-dd";
    public const string TimeFormat = "HH:mm";
    public const string DateTimeFormat = "yyyy-MM-dd HH:mm";

    /// <summary>Форма "YYYY-MM-DD" И существующая календарная дата. "15.12.2026" и "2026-02-30" → false.</summary>
    public static bool TryParseDate(string? value, out DateOnly date)
    {
        date = default;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        if (!DateTime.TryParseExact(value, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
        {
            return false;
        }

        date = DateOnly.FromDateTime(parsed);
        return true;
    }

    /// <summary>Форма "HH:MM" с реальными значениями: "9:00", "24:00", "09:70" → false.</summary>
    public static bool TryParseTime(string? value, out TimeOnly time)
    {
        time = default;
        return !string.IsNullOrWhiteSpace(value)
            && TimeOnly.TryParseExact(value, TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out time);
    }

    /// <summary>Локальное время сервера для created_at / cancelled_at.</summary>
    public static string NowStamp() => DateTime.Now.ToString(DateTimeFormat, CultureInfo.InvariantCulture);

    public static DateOnly Today() => DateOnly.FromDateTime(DateTime.Now);
}
