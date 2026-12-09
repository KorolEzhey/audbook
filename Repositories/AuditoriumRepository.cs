using AuditoriumBooking.Models;
using Microsoft.Data.Sqlite;

namespace AuditoriumBooking.Repositories;

/// <summary>
/// Репозиторий аудиторий. Аудитории только читаются: справочник заполняет seed.sql,
/// CRUD аудиторий вне рамок варианта 7 (СПЕЦ, раздел 1).
/// </summary>
public class AuditoriumRepository
{
    private const string Columns = "id, number, capacity, equipment";

    private readonly Db _db;

    public AuditoriumRepository(Db db)
    {
        _db = db;
    }

    /// <summary>
    /// Фильтры необязательны: minCapacity — «не меньше N мест», equipment — подстрока в описании.
    /// Оба проверяются на контроллере (V11), сюда приходят только корректные значения либо null.
    /// </summary>
    public async Task<List<Auditorium>> GetAllAsync(int? minCapacity, string? equipment)
    {
        await using var connection = await _db.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT id, number, capacity, equipment
            FROM auditoriums
            WHERE (@minCapacity IS NULL OR capacity >= @minCapacity)
              AND (@equipment IS NULL OR equipment LIKE '%' || @equipment || '%' ESCAPE '\')
            ORDER BY number
            """;
        command.Parameters.AddWithValue("minCapacity", (object?)minCapacity ?? DBNull.Value);
        command.Parameters.AddWithValue("equipment", (object?)EscapeLike(equipment) ?? DBNull.Value);

        await using var reader = await command.ExecuteReaderAsync();
        var auditoriums = new List<Auditorium>();
        while (await reader.ReadAsync())
        {
            auditoriums.Add(Read(reader));
        }

        return auditoriums;
    }

    public async Task<Auditorium?> GetByIdAsync(int id)
    {
        await using var connection = await _db.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT {Columns} FROM auditoriums WHERE id = @id";
        command.Parameters.AddWithValue("id", id);

        await using var reader = await command.ExecuteReaderAsync();
        return await reader.ReadAsync() ? Read(reader) : null;
    }

    /// <summary>Существование аудитории — ответ на V4 (идентификатор есть в справочнике или нет).</summary>
    public async Task<bool> ExistsAsync(int id)
    {
        await using var connection = await _db.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT EXISTS (SELECT 1 FROM auditoriums WHERE id = @id)";
        command.Parameters.AddWithValue("id", id);

        return Convert.ToBoolean(await command.ExecuteScalarAsync());
    }

    /// <summary>
    /// Календарь занятости за дату (СПЕЦ, раздел 7). Один запрос с LEFT JOIN: в ответ входят
    /// ВСЕ отфильтрованные аудитории, даже без броней, — иначе решётка потеряла бы пустые строки.
    /// Отменённые брони тоже отдаются: у блока должно быть второе визуальное состояние.
    /// Свободные прорези сервер не считает — это делает клиент, чтобы логика осталась в одном месте.
    /// </summary>
    public async Task<List<CalendarAuditorium>> GetCalendarAsync(string date, int? minCapacity)
    {
        await using var connection = await _db.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT a.id, a.number, a.capacity, a.equipment,
                   b.id, b.start_time, b.end_time, b.teacher_name, b.subject, b.status
            FROM auditoriums a
            LEFT JOIN bookings b ON b.auditorium_id = a.id AND b.date = @date
            WHERE (@minCapacity IS NULL OR a.capacity >= @minCapacity)
            ORDER BY a.number, b.start_time
            """;
        command.Parameters.AddWithValue("date", date);
        command.Parameters.AddWithValue("minCapacity", (object?)minCapacity ?? DBNull.Value);

        await using var reader = await command.ExecuteReaderAsync();

        // Строки отсортированы по аудитории, поэтому накапливаем текущую и дописываем при смене id.
        var calendar = new List<CalendarAuditorium>();
        CalendarAuditorium? current = null;

        while (await reader.ReadAsync())
        {
            var auditoriumId = reader.GetInt32(0);
            if (current is null || current.AuditoriumId != auditoriumId)
            {
                current = new CalendarAuditorium
                {
                    AuditoriumId = auditoriumId,
                    Number = reader.GetString(1),
                    Capacity = reader.GetInt32(2),
                    Equipment = reader.IsDBNull(3) ? null : reader.GetString(3),
                };
                calendar.Add(current);
            }

            // LEFT JOIN: b.id NULL, когда в этот день броней нет — строка аудитории всё равно нужна.
            if (reader.IsDBNull(4))
            {
                continue;
            }

            current.Bookings.Add(new CalendarBooking
            {
                Id = reader.GetInt32(4),
                StartTime = reader.GetString(5),
                EndTime = reader.GetString(6),
                TeacherName = reader.GetString(7),
                Subject = reader.GetString(8),
                Status = reader.GetString(9),
            });
        }

        return calendar;
    }

    /// <summary>
    /// Фильтр по оборудованию ищёт подстроку через LIKE, а LIKE трактует % и _ как шаблоны:
    /// без экранирования запрос equipment=% вернул бы все аудитории с непустым описанием,
    /// а equipment=проект_ — совпал бы и с «проектор». Экранируется и сам символ escaping,
    /// чтобы обратный слэш в запросе тоже искался буквально.
    /// </summary>
    private static string? EscapeLike(string? value) => value?
        .Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");

    private static Auditorium Read(SqliteDataReader reader) => new()
    {
        Id = reader.GetInt32(0),
        Number = reader.GetString(1),
        Capacity = reader.GetInt32(2),
        Equipment = reader.IsDBNull(3) ? null : reader.GetString(3),
    };
}
