using AuditoriumBooking.Models;
using Microsoft.Data.Sqlite;

namespace AuditoriumBooking.Repositories;

public sealed record BookingConflict(int BookingId, string AuditoriumNumber, string StartTime, string EndTime);

public enum CancelResult
{
    NotFound,
    AlreadyCancelled,
    Cancelled,
}

/// <summary>
/// Репозиторий броней. Единственный код, который знает про фильтрацию, вставку и отмену;
/// конфликтная проверка — ядро задания, см. FindConflictAsync.
/// </summary>
public class BookingRepository
{
    private readonly Db _db;

    public BookingRepository(Db db)
    {
        _db = db;
    }

    /// <summary>
    /// Правило конфликта броней. Бронь — полуинтервал [startTime, endTime),
    /// поэтому пересечение — СТРОГИЕ неравенства: стык end == next start разрешён.
    /// </summary>
    public async Task<BookingConflict?> FindConflictAsync(
        SqliteConnection connection, int auditoriumId, string date, string startTime, string endTime)
    {
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT b.id, b.start_time, b.end_time, a.number
            FROM bookings b
            JOIN auditoriums a ON a.id = b.auditorium_id
            WHERE b.auditorium_id = @auditoriumId
              AND b.date          = @date
              AND b.status        = 'active'
              AND b.start_time    <  @endTime
              AND b.end_time      >  @startTime
            ORDER BY b.start_time
            LIMIT 1
            """;
        command.Parameters.AddWithValue("auditoriumId", auditoriumId);
        command.Parameters.AddWithValue("date", date);
        command.Parameters.AddWithValue("endTime", endTime);
        command.Parameters.AddWithValue("startTime", startTime);

        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
        {
            return null;
        }

        return new BookingConflict(
            reader.GetInt32(0),
            reader.GetString(3),
            reader.GetString(1),
            reader.GetString(2));
    }

    public async Task<(Booking? Booking, BookingConflict? Conflict)> CreateAsync(Booking booking)
    {
        await using var connection = await _db.OpenAsync();
        await BeginImmediateAsync(connection);
        var committed = false;

        try
        {
            var conflict = await FindConflictAsync(
                connection, booking.AuditoriumId, booking.Date, booking.StartTime, booking.EndTime);
            if (conflict is not null)
            {
                await ExecuteAsync(connection, "ROLLBACK");
                return (null, conflict);
            }

            await using (var insert = connection.CreateCommand())
            {
                insert.CommandText =
                    """
                    INSERT INTO bookings
                        (auditorium_id, date, start_time, end_time, teacher_name, subject, status, created_at, cancelled_at)
                    VALUES
                        (@auditorium_id, @date, @start_time, @end_time, @teacher_name, @subject, 'active', @created_at, NULL)
                    RETURNING id
                    """;
                insert.Parameters.AddWithValue("auditorium_id", booking.AuditoriumId);
                insert.Parameters.AddWithValue("date", booking.Date);
                insert.Parameters.AddWithValue("start_time", booking.StartTime);
                insert.Parameters.AddWithValue("end_time", booking.EndTime);
                insert.Parameters.AddWithValue("teacher_name", booking.TeacherName);
                insert.Parameters.AddWithValue("subject", booking.Subject);
                insert.Parameters.AddWithValue("created_at", booking.CreatedAt);

                booking.Id = Convert.ToInt32(await insert.ExecuteScalarAsync());
            }

            await ExecuteAsync(connection, "COMMIT");
            committed = true;

            return (await GetByIdAsync(booking.Id), null);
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

    public async Task<List<Booking>> GetAllAsync(string? date, int? auditoriumId, string? status)
    {
        const string sql =
            """
            SELECT b.id, b.auditorium_id, b.date, b.start_time, b.end_time,
                   b.teacher_name, b.subject, b.status, b.created_at, b.cancelled_at, a.number
            FROM bookings b
            JOIN auditoriums a ON a.id = b.auditorium_id
            WHERE (@date IS NULL OR b.date = @date)
              AND (@auditoriumId IS NULL OR b.auditorium_id = @auditoriumId)
              AND (@status IS NULL OR b.status = @status)
            ORDER BY b.date, b.start_time, a.number
            """;

        await using var connection = await _db.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("date", (object?)date ?? DBNull.Value);
        command.Parameters.AddWithValue("auditoriumId", (object?)auditoriumId ?? DBNull.Value);
        command.Parameters.AddWithValue("status", (object?)status ?? DBNull.Value);

        return await ReadBookingsAsync(connection, command);
    }

    public async Task<Booking?> GetByIdAsync(int id)
    {
        const string sql =
            """
            SELECT b.id, b.auditorium_id, b.date, b.start_time, b.end_time,
                   b.teacher_name, b.subject, b.status, b.created_at, b.cancelled_at, a.number
            FROM bookings b
            JOIN auditoriums a ON a.id = b.auditorium_id
            WHERE b.id = @id
            """;

        await using var connection = await _db.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("id", id);

        var bookings = await ReadBookingsAsync(connection, command);
        return bookings.Count > 0 ? bookings[0] : null;
    }

    public async Task<(CancelResult Result, Booking? Booking)> CancelAsync(int id)
    {
        await using var connection = await _db.OpenAsync();
        await BeginImmediateAsync(connection);

        var committed = false;

        try
        {
            int changed;
            await using (var update = connection.CreateCommand())
            {
                update.CommandText =
                    """
                    UPDATE bookings
                    SET status = 'cancelled', cancelled_at = @cancelled_at
                    WHERE id = @id AND status = 'active'
                    """;
                update.Parameters.AddWithValue("id", id);
                update.Parameters.AddWithValue("cancelled_at", Schedule.NowStamp());
                changed = await update.ExecuteNonQueryAsync();
            }

            if (changed == 0)
            {
                // Ноль строк — это либо «такой брони нет» (404), либо «уже отменена» (409): различаем их здесь.
                await using var probe = connection.CreateCommand();
                probe.CommandText = "SELECT status FROM bookings WHERE id = @id";
                probe.Parameters.AddWithValue("id", id);
                var status = await probe.ExecuteScalarAsync();

                await ExecuteAsync(connection, "ROLLBACK");
                return status is null or DBNull
                    ? (CancelResult.NotFound, null)
                    : (CancelResult.AlreadyCancelled, null);
            }

            await ExecuteAsync(connection, "COMMIT");
            committed = true;
            return (CancelResult.Cancelled, await GetByIdAsync(id));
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

    private static async Task BeginImmediateAsync(SqliteConnection connection)
    {
        await ExecuteAsync(connection, "BEGIN IMMEDIATE");
    }

    private static async Task ExecuteAsync(SqliteConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<List<Booking>> ReadBookingsAsync(SqliteConnection connection, SqliteCommand command)
    {
        await using var reader = await command.ExecuteReaderAsync();
        var bookings = new List<Booking>();
        while (await reader.ReadAsync())
        {
            bookings.Add(new Booking
            {
                Id = reader.GetInt32(0),
                AuditoriumId = reader.GetInt32(1),
                Date = reader.GetString(2),
                StartTime = reader.GetString(3),
                EndTime = reader.GetString(4),
                TeacherName = reader.GetString(5),
                Subject = reader.GetString(6),
                Status = reader.GetString(7),
                CreatedAt = reader.GetString(8),
                CancelledAt = reader.IsDBNull(9) ? null : reader.GetString(9),
                AuditoriumNumber = reader.IsDBNull(10) ? null : reader.GetString(10),
            });
        }

        return bookings;
    }
}
