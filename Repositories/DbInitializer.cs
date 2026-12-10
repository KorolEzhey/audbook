using Microsoft.Data.Sqlite;

namespace AuditoriumBooking.Repositories;

public static class DbInitializer
{
    public static async Task InitializeAsync(Db db, IHostEnvironment environment, ILogger logger)
    {
        // Файловой базе нужна существующая папка; сам файл SQLite создаёт при первом открытии.
        var directory = Path.GetDirectoryName(db.DataSourcePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        await using var connection = await db.OpenAsync();

        await ExecuteScriptAsync(connection, ResolveSql(environment, "schema.sql"));
        logger.LogInformation("Схема БД проверена: {Path}", db.DataSourcePath);

        await using (var count = connection.CreateCommand())
        {
            count.CommandText = "SELECT COUNT(*) FROM bookings";
            var bookings = Convert.ToInt64(await count.ExecuteScalarAsync());
            if (bookings > 0)
            {
                return;
            }
        }

        await ExecuteScriptAsync(connection, ResolveSql(environment, "seed.sql"));
        logger.LogInformation("Загружены демо-данные из Db/seed.sql");
    }

    private static string ResolveSql(IHostEnvironment environment, string fileName)
    {
        var candidates = new[]
        {
            Path.Combine(environment.ContentRootPath, "Db", fileName),
            Path.Combine(AppContext.BaseDirectory, "Db", fileName),
        };

        return candidates.FirstOrDefault(File.Exists)
            ?? throw new FileNotFoundException($"Не найден файл Db/{fileName}", candidates[0]);
    }

    private static async Task ExecuteScriptAsync(SqliteConnection connection, string path)
    {
        var script = await File.ReadAllTextAsync(path);
        await using var command = connection.CreateCommand();

        command.CommandText = script;
        await command.ExecuteNonQueryAsync();
    }
}
