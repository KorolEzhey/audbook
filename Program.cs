using AuditoriumBooking.Models;
using AuditoriumBooking.Repositories;

var builder = WebApplication.CreateBuilder(args);

// Потолок тела запроса — одно место на всё приложение, не атрибуты на контроллерах.
// Легитимное тело тут ровно одно: POST /api/bookings с шестью полями, где teacherName ≤100 и
// subject ≤150 символов (V1–V2). Худший случай в UTF-8 — кириллица по 2 байта на символ плюс
// экранирование кавычек: ~700 байт значений, ~950 байт вместе с именами полей и JSON-служебными.
// 16 КиБ — запас примерно ×16 над этой оценкой: реальному клиенту лимит не мешает ни при каком
// валидном вводе, а поток мусора обрывается сразу вместо 30 МБ по умолчанию. Превышение Kestrel
// отдаёт как BadHttpRequestException(413), а терминальный обработчик ниже — как {"detail":"…"}.
const long MaxRequestBodyBytes = 16 * 1024;
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = MaxRequestBodyBytes);

builder.Services.AddControllers();
builder.Services.AddSwaggerGen();

//DAL: один Db держит строку подключения, репозитории — scoped, как в CarDealershipApi.
builder.Services.AddSingleton<Db>();
builder.Services.AddScoped<AuditoriumRepository>();
builder.Services.AddScoped<BookingRepository>();

var app = builder.Build();

// Терминальный обработчик ошибок. Ни один ответ не должен нести стек-трейс, имя типа
// исключения, заголовки запроса, текст SQL или путь к файлу базы: без него в Development
// работает страница исключений, а она пишет в тело и исключение со стеком, и весь запрос.
// WebApplication вставляет эту страницу самым внешним слоем пользовательского конвейера,
// поэтому обработчик, зарегистрированный первым, оказывается от неё внутри и перехватывает
// сбой раньше неё — страница не отрисовывается ни в Development, ни в Production.
app.Use(async (context, next) =>
{
    try
    {
        await next(context);
    }
    catch (Exception failure)
    {
        // Диагностика остаётся на сервере: ILogger пишет исключение целиком, со стеком и
        // inner-исключениями, — в консоли видно ровно то же, что раньше улетало в ответ.
        app.Logger.LogError(failure, "Необработанная ошибка запроса {Method} {Path}",
            context.Request.Method, context.Request.Path);

        // Начатый ответ переписать нельзя (статус уже отправлен) — пусть достраивается как есть.
        if (context.Response.HasStarted)
        {
            throw;
        }

        // Лимит тела Kestrel отдаёт как BadHttpRequestException со статусом 413:
        // код сохраняем, текст отдаём свой — контракт detail, который понимает errorText() клиента,
        // понимает errorText() клиента, вместо текста и стека фреймворка.
        var tooLarge = failure is BadHttpRequestException { StatusCode: StatusCodes.Status413PayloadTooLarge };
        context.Response.Clear();
        context.Response.StatusCode = tooLarge
            ? StatusCodes.Status413PayloadTooLarge
            : StatusCodes.Status500InternalServerError;

        await context.Response.WriteAsJsonAsync(new ApiError
        {
            Detail = tooLarge
                ? "Тело запроса слишком большое — сервер остановил его чтение."
                : "Сервер не смог обработать запрос. Попробуйте позже.",
        });
    }
});

// Схема и демо-данные применяются до приёма запросов: удалил auditoriums.db — запустил — всё создастся заново.
// Здесь стек-трейс намеренно не печатаем: ошибка случается на старте, до конвейера, и клиенту она
// не уходит вовсе — её видно только в консоли того, кто запускает приложение. Одна строка с
// сообщением исключения читается быстрее фреймворкового дампа, а причина (нет файла, нет прав, путь
// занят файлом) всегда есть в сообщении. Уровень LogCritical сохранён, чтобы в логе было видно
// «приложение не стартовало», а не только строка из Console.Error.
try
{
    await DbInitializer.InitializeAsync(
        app.Services.GetRequiredService<Db>(),
        app.Environment,
        app.Logger);
}
catch (Exception failure)
{
    app.Logger.LogCritical("Не удалось подготовить базу данных: {Message}", failure.Message);
    Console.Error.WriteLine($"Не удалось подготовить базу данных: {failure.Message}");
    Environment.Exit(1);
}

// Swagger включаем только в Development: на защите он демонстрируется как описание API.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// Статический клиент из wwwroot раздаётся тем же приложением: страница и API на одном origin,
// поэтому CORS не нужен.
app.UseDefaultFiles();
app.UseStaticFiles();

app.UseRouting();
app.MapControllers();

app.Run();
