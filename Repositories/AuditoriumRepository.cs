using AuditoriumBooking.Models;
using Microsoft.Data.Sqlite;

namespace AuditoriumBooking.Repositories;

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

    /// <summary>
    /// Создание аудитории: поиск дубликата и INSERT в одной BEGIN IMMEDIATE, как в BookingRepository,
    /// — иначе два параллельных POST с одним номером пройдут проверку и упадут на UNIQUE.
    /// Возвращает либо готовую аудиторию, либо ту, что заняла номер.
    /// </summary>
    public async Task<(Auditorium? Created, Auditorium? Existing)> CreateAsync(Auditorium auditorium)
    {
        await using var connection = await _db.OpenAsync();
        await ExecuteAsync(connection, "BEGIN IMMEDIATE");
        var committed = false;

        try
        {
            var existing = await FindByNumberAsync(connection, auditorium.Number);
            if (existing is not null)
            {
                await ExecuteAsync(connection, "ROLLBACK");
                return (null, existing);
            }

            await using (var insert = connection.CreateCommand())
            {
                insert.CommandText =
                    """
                    INSERT INTO auditoriums (number, capacity, equipment)
                    VALUES (@number, @capacity, @equipment)
                    RETURNING id
                    """;
                insert.Parameters.AddWithValue("number", auditorium.Number);
                insert.Parameters.AddWithValue("capacity", auditorium.Capacity);
                insert.Parameters.AddWithValue("equipment", (object?)auditorium.Equipment ?? DBNull.Value);

                auditorium.Id = Convert.ToInt32(await insert.ExecuteScalarAsync());
            }

            await ExecuteAsync(connection, "COMMIT");
            committed = true;

            return (await GetByIdAsync(auditorium.Id), null);
        }
        catch
        {
            if (!committed)
            {
                await ExecuteAsync(connection, "ROLLBACK");
            }

            throw;
        }
    }

    /// <summary>Точное сравнение после trim — то же, что контролирует UNIQUE в схеме.</summary>
    public async Task<Auditorium?> FindByNumberAsync(SqliteConnection connection, string number)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT {Columns} FROM auditoriums WHERE number = @number";
        command.Parameters.AddWithValue("number", number);

        await using var reader = await command.ExecuteReaderAsync();
        return await reader.ReadAsync() ? Read(reader) : null;
    }

    public async Task<List<CalendarAuditorium>> GetCalendarAsync(string date, int? minCapacity, string? equipment)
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
              AND (@equipment IS NULL OR a.equipment LIKE '%' || @equipment || '%' ESCAPE '\')
            ORDER BY a.number, b.start_time
            """;
        command.Parameters.AddWithValue("date", date);
        command.Parameters.AddWithValue("minCapacity", (object?)minCapacity ?? DBNull.Value);
        command.Parameters.AddWithValue("equipment", (object?)EscapeLike(equipment) ?? DBNull.Value);

        await using var reader = await command.ExecuteReaderAsync();

        // Строки отсортированы по аудитории, поэтому накапливаем текущую и дописываем при смене id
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

    private static async Task ExecuteAsync(SqliteConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// Фильтр по оборудованию ищет подстроку через LIKE, а LIKE трактует % и _ как шаблоны:
    /// без экранирования запрос equipment=% вернул бы все аудитории с непустым описанием,
    /// а equipment=проект_ — совпал бы и с «проектор». Экранируется и сам символ экранирования
    /// — обратный слэш, — чтобы он в запросе тоже искался буквально.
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
