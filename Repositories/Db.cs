using Microsoft.Data.Sqlite;

namespace AuditoriumBooking.Repositories;

/// <summary>
/// Точка подключения к файловой базе. Строка берётся из ConnectionStrings:AuditoriumDb
/// (appsettings.json либо переменная окружения ConnectionStrings__AuditoriumDb),
/// значение по умолчанию — локальный файл auditoriums.db рядом с проектом.
/// Относительный путь разбираем от корня проекта, а не от текущей папки процесса,
/// чтобы запуск из любой директории давал одну и ту же базу.
/// </summary>
public class Db
{
    public string ConnectionString { get; }

    /// <summary>Полный путь к файлу БД — нужен инициализатору и для сообщений в лог.</summary>
    public string DataSourcePath { get; }

    public Db(IConfiguration configuration, IHostEnvironment environment)
    {
        var raw = configuration.GetConnectionString("AuditoriumDb");
        if (string.IsNullOrWhiteSpace(raw))
        {
            raw = "Data Source=auditoriums.db";
        }

        var parsed = new SqliteConnectionStringBuilder(raw);
        if (string.IsNullOrWhiteSpace(parsed.DataSource))
        {
            throw new InvalidOperationException("Строка подключения к SQLite не содержит Data Source");
        }

        DataSourcePath = Path.IsPathRooted(parsed.DataSource)
            ? parsed.DataSource
            : Path.GetFullPath(Path.Combine(environment.ContentRootPath, parsed.DataSource));
        parsed.DataSource = DataSourcePath;
        ConnectionString = parsed.ToString();
    }

    /// <summary>Открыть соединение с нужными PRAGMA. Каждое обращение к БД — своё короткое соединение.</summary>
    public async Task<SqliteConnection> OpenAsync()
    {
        var connection = new SqliteConnection(ConnectionString);
        await connection.OpenAsync();

        // busy_timeout: второй параллельный POST ждёт WRITE-лок до 5 секунд, а не падает с SQLITE_BUSY.
        // foreign_keys по умолчанию выключен в SQLite — включаем, чтобы REFERENCES работал.
        await using var pragma = connection.CreateCommand();
        pragma.CommandText = "PRAGMA busy_timeout = 5000; PRAGMA foreign_keys = ON;";
        await pragma.ExecuteNonQueryAsync();

        return connection;
    }
}
