using AuditoriumBooking.Repositories;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddSwaggerGen();

//DAL: один Db держит строку подключения, репозитории — scoped, как в CarDealershipApi.
builder.Services.AddSingleton<Db>();
builder.Services.AddScoped<AuditoriumRepository>();
builder.Services.AddScoped<BookingRepository>();

var app = builder.Build();

// Схема и демо-данные применяются до приёма запросов: удалил auditoriums.db — запустил — всё создастся заново.
await DbInitializer.InitializeAsync(
    app.Services.GetRequiredService<Db>(),
    app.Environment,
    app.Logger);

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
