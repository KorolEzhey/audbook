# Бронирование аудиторий (вариант 7)

## Назначение

Учебный проект по курсу «Web-разработка»: веб-приложение для бронирования университетских
аудиторий под занятия. Преподаватель выбирает аудиторию, дату и время, система проверяет,
свободен ли слот, и показывает расписание занятий на день.

Приложение — единый ASP.NET Core-процесс, который раздаёт и REST API, и статический клиент
со страницы `http://localhost:5079/`. Никакого внешнего сервера БД не требуется: данные лежат
в файловом SQLite `auditoriums.db`, который создаётся и наполняется демо-данными при первом запуске.

Что реализовано: список аудиторий с фильтрами, создание брони, проверка конфликта интервалов
на сервере, мягкая отмена брони, дневной календарь занятости (дополнительное задание) и Swagger
с описанием всех методов.

## Стек

| Слой | Технология |
|---|---|
| Сервер | ASP.NET Core Web API, `net10.0` (SDK 10.0.103), контроллеры + репозитории через DI |
| БД | SQLite, драйвер `Microsoft.Data.Sqlite` 10.0.16, ручные репозитории (EF Core не используется) |
| Клиент | статические HTML / CSS / vanilla JS в `wwwroot`, раздаются тем же приложением |
| Документация API | Swashbuckle (Swagger UI), только в окружении Development |
| Порт | `http://localhost:5079` |

Клиент и API на одном origin — `UseDefaultFiles` + `UseStaticFiles`, поэтому CORS не настраивается.

## Зависимости

Для сборки нужен только установленный .NET SDK 10.x. NuGet-пакеты подтягиваются автоматически:

| Пакет | Версия | Зачем |
|---|---|---|
| `Microsoft.Data.Sqlite` | 10.0.16 | доступ к SQLite из репозиториев (`SqliteConnection`, `SqliteCommand`) |
| `Swashbuckle.AspNetCore` | 10.3.1 | Swagger UI и `swagger.json` в Development |

Версия `Microsoft.Data.Sqlite` 10.0.16, а не 10.0.3: в 10.0.3 и 10.0.9 транзитивный
`SQLitePCLRaw.lib.e_sqlite3` 2.1.11 даёт предупреждение NU1903 (уязвимость), и сборка
перестаёт быть чистой.

## Установка и запуск

```bash
cd AuditoriumBooking
dotnet restore
dotnet run
```

Откроется `http://localhost:5079`. При первом запуске приложение само:

1. создаст файл `auditoriums.db` и выполнит `Db/schema.sql` (таблицы создаются `IF NOT EXISTS`,
   поэтому повторный запуск безопасен);
2. выполнит `Db/seed.sql`, если таблица `bookings` пуста, — 6 аудиторий и 10 демо-броней
   на завтра и послезавтра.

Ручных шагов с базой нет. Чтобы начать с чистого листа, остановите приложение и удалите
`auditoriums.db` — при следующем запуске схема и seed создадутся заново.

Адреса:

| Что | URL |
|---|---|
| Интерфейс | <http://localhost:5079/> |
| Swagger UI | <http://localhost:5079/swagger> |
| Схема OpenAPI | <http://localhost:5079/swagger/v1/swagger.json> |

## API

Все ответы — `application/json; charset=utf-8`. Пустая выборка — `200 []`, а не 404.
Правила проверки: `V1`–`V12` — все выполняются на сервере; формулировки — в комментариях `BookingsController`.

Даты в примерах — переменные оболочки, а не литералы: они вычисляются от сегодняшнего дня
тем же правилом, что и файлы в `examples/` (см. «Примеры запросов»). Заведите их один раз
в сессии, тогда команды ниже работают на любой свежей базе:

```bash
SEED_DAY=$(date -d "+1 day" +%F)    # завтра — день всех броней из Db/seed.sql
DEMO_DAY=$(date -d "+5 days" +%F)   # день, пустой после seed, на нём проверяют конфликт
```

`id` созданной брони тоже не константа: `Db/seed.sql` вставляет 10 строк с `id` 1–10, поэтому
первая бронь на чистой базе получает `11`. Значение всегда берётся из ответа — поле `id` или
заголовок `Location`. Числа в образцах вывода ниже помечены как вывод на чистой базе.

| Метод | Путь | Тело запроса | Успех | Ошибки |
|---|---|---|---|---|
| GET | `/api/auditoriums?minCapacity=30&equipment=проектор` | — | 200 `[{id,number,capacity,equipment}]` | 400 (V11) |
| GET | `/api/auditoriums/{id}` | — | 200 объект | 404 |
| GET | `/api/bookings?date=$SEED_DAY&auditoriumId=3&status=active` | — | 200 массив (все параметры необязательны) | 400 |
| GET | `/api/bookings/{id}` | — | 200 объект | 404 |
| POST | `/api/bookings` | `{auditoriumId, date, startTime, endTime, teacherName, subject}` | 201 + объект, заголовок `Location` | 400, 404 (V4), 409 (V10) |
| PUT | `/api/bookings/{id}/cancel` | — (пустое тело) | 200 объект со `status:"cancelled"` | 404, 409 (V12) |
| GET | `/api/calendar?date=$SEED_DAY&minCapacity=20&equipment=проектор` | — | 200 `[{auditoriumId,number,capacity,equipment,bookings:[…]}]` | 400 (нет или кривой `date`, некорректный `minCapacity`) |

### GET /api/auditoriums

```bash
curl -H "Content-Type: application/json; charset=utf-8" "http://localhost:5079/api/auditoriums?minCapacity=50"
```

```json
[
  {
    "id": 3,
    "number": "201",
    "capacity": 60,
    "equipment": "лекционный зал, проектор, звуковая система"
  }
]
```

У аудитории 112 поле `equipment` равно `null` — в интерфейсе оно показывается как «—».

Фильтр `equipment` — подстрока `LIKE`, спецсимволы шаблона (`%`, `_`) экранируются, поэтому
они ищутся как обычные символы. Учёт регистра работает только для латиницы: `LIKE` в SQLite
сворачивает в нижний регистр исключительно ASCII, поэтому `WI-FI` находит `Wi-Fi`, а `Проектор`
не находит `проектор` — кириллицу в этом фильтре пишут строчными буквами, как в справочнике.

### POST /api/bookings — успешное создание (201)

Сначала занимаем слот, относительно которого потом проверяем конфликт: аудитория 201
(`auditoriumId=3`), `$DEMO_DAY`, 10:00–11:30.

```bash
curl -i -X POST -H "Content-Type: application/json; charset=utf-8" \
     --data-binary @examples/occupy.json http://localhost:5079/api/bookings
```

Образец вывода на чистой базе: `id` = 11, потому что seed заполняет `id` 1–10, а `date` и
`createdAt` — значения на момент записи примера.

```
HTTP/1.1 201 Created
Location: http://localhost:5079/api/bookings/11
Content-Type: application/json; charset=utf-8

{
  "id": 11,
  "auditoriumId": 3,
  "date": "2026-12-14",
  "startTime": "10:00",
  "endTime": "11:30",
  "teacherName": "Иванов И. И.",
  "subject": "Дискретная математика",
  "status": "active",
  "createdAt": "2026-12-09 22:26",
  "cancelledAt": null,
  "auditoriumNumber": "201"
}
```

Номер созданной брони пригодится для отмены — зафиксируем его в переменную (на другой базе
он свой, возьмите из поля `id` или из заголовка `Location`):

```bash
BOOKING_ID=11
```

### POST /api/bookings — конфликт (409)

Та же аудитория и дата, интервал 11:00–12:00 пересекается с занятым 10:00–11:30. В `detail`
и `conflict.bookingId` — тот самый `$BOOKING_ID` из предыдущего ответа:

```bash
curl -i -X POST -H "Content-Type: application/json; charset=utf-8" \
     --data-binary @examples/conflict.json http://localhost:5079/api/bookings
```

```
HTTP/1.1 409 Conflict
Content-Type: application/json; charset=utf-8

{
  "detail": "Аудитория 201 занята 10:00–11:30 (бронь #11)",
  "conflict": {
    "bookingId": 11,
    "startTime": "10:00",
    "endTime": "11:30"
  }
}
```

Новая строка в базу не попала. Стык интервалов при этом разрешён: `examples/touch-after.json`
(11:30–12:30) и `examples/touch-before.json` (09:00–10:00) дают 201, а
`examples/inside.json` (10:30–11:00) — 409.

### PUT /api/bookings/{id}/cancel

```bash
curl -X PUT "http://localhost:5079/api/bookings/$BOOKING_ID/cancel"
```

Тот же объект, только `status` и `cancelledAt` заполнены (числа в образце — из примера выше):
```json
{
  "id": 11, "auditoriumId": 3, "date": "2026-12-14",
  "startTime": "10:00", "endTime": "11:30",
  "teacherName": "Иванов И. И.", "subject": "Дискретная математика",
  "status": "cancelled", "createdAt": "2026-12-09 22:26",
  "cancelledAt": "2026-12-09 22:27", "auditoriumNumber": "201"
}
```

Отмена мягкая: строка остаётся в базе, `id` сохраняется. Повторный вызов для той же брони —
409 «Бронирование уже отменено», для несуществующего `id` — 404. Отменённая бронь слот не
блокирует: после отмены 10:00–11:30 новая бронь 10:30–11:00 проходит с 201.

### GET /api/calendar

`minCapacity` и `equipment` необязательны и действуют ровно так же, как в `/api/auditoriums`:
календарь обязан показывать тот же набор аудиторий, что и список выбора формы, иначе клик по
строке относится к комнате, которой в выборе нет.

```bash
curl "http://localhost:5079/api/calendar?date=$DEMO_DAY"
# значение equipment в URL процентно-закодировано: Git Bash портит кириллицу в аргументах.
curl "http://localhost:5079/api/calendar?date=$DEMO_DAY&equipment=%D0%BF%D1%80%D0%BE%D0%B5%D0%BA%D1%82%D0%BE%D1%80"
```

Вывод за `$DEMO_DAY` после `occupy.json` и отмены — блок в занятом интервале с `status:
"cancelled"` (в образце это `$BOOKING_ID`):
```json
[
  {
    "auditoriumId": 3, "number": "201", "capacity": 60,
    "equipment": "лекционный зал, проектор, звуковая система",
    "bookings": [
      {
        "id": 11, "startTime": "10:00", "endTime": "11:30",
        "teacherName": "Иванов И. И.", "subject": "Дискретная математика",
        "status": "cancelled"
      }
    ]
  }
]
```

Сервер отдаёт только занятые интервалы; свободные прорези считает клиент.

### Ошибки валидации

`400` от `ModelState` — стандартный `ValidationProblemDetails`:

```json
{
  "title": "One or more validation errors occurred.",
  "status": 400,
  "errors": {
    "teacherName": ["Укажите ФИО преподавателя"],
    "subject": ["Укажите предмет или цель бронирования"]
  }
}
```

Ручные проверки (формат даты, окно, интервал) — `{"detail": "…"}` на русском:

```json
{ "detail": "Дата должна быть существующей и в формате yyyy-MM-dd" }
{ "detail": "Бронирование в прошлом невозможно" }
{ "detail": "Занятия планируются только в учебном окне 08:00–20:00" }
{ "detail": "Аудитории с идентификатором 9999 нет" }
```

Клиент читает сначала `errors`, затем `detail`.

## Примеры запросов

В каталоге `examples/` — готовые тела для `curl --data-binary @файл`, по одному случаю в файле:

- успешные и пограничные: `occupy.json` (201), `create.json`, `touch-after.json`,
  `touch-before.json` (стык интервалов разрешён);
- конфликт: `conflict.json`, `inside.json` (оба 409);
- ошибки 400, каждое тело нарушает ровно одно правило: `invalid-fields.json` (V1–V3),
  `bad-date.json` (V5), `bad-start.json` и `bad-end.json` (V7), `past-date.json` (V6),
  `outside-window.json` (V9);
- 404: `unknown-auditorium.json` (V4).

В файлах-ошибках сознательно по одному нарушению: сервер проверяет правила по порядку и
останавливается на первом, поэтому тело с кривой датой и кривым временем всегда даёт ответ
только про дату — проверить V7 таким примером нельзя.

Даты в них обязаны быть относительными сегодняшнего дня, иначе V6 (`«Бронирование в прошлом
невозможно»`) начинает отклонять запросы, и примеры молча деградируют в бесполезные 400.
Перед демонстрацией пересоберите каталог из изначального текста:

```bash
bash examples/make-examples.sh
```

Скрипт единственный и задаёт даты от одного источника истины — `TODAY`, `SEED_DAY`, `DEMO_DAY`,
`PAST_DAY` — и записывает каждый файл целиком (`cat > файл`, а не правку по подстроке), поэтому
повторный запуск в любой день даёт тот же корректный результат:

| Переменная | Значение | Зачем |
|---|---|---|
| `SEED_DAY` | `+1 day` | совпадает с `date('now','localtime','+1 day')` в `Db/seed.sql` — день seed-броней |
| `DEMO_DAY` | `+5 days` | seed занимает только `+1` и `+2` дни, поэтому этот день всегда пуст и не сталкивается с seed |
| `PAST_DAY` | `-1 day` | день для `past-date.json`, чтобы V6 срабатывал честно |

Раньше здесь был цикл из двух `sed -i -E "s/2026-12-10/$TOMORROW/; s/2026-12-14/$DEMODAY/"`:
он не был идемпотентен (второй запуск сдвигал получившиеся даты ещё раз) и каскадно портил
файлы, когда `SEED_DAY` совпадал с прежним литералом дня демонстрации.

Проверить идемпотентность на своей машине:

```bash
cp -r examples /tmp/ex-a && bash examples/make-examples.sh && bash examples/make-examples.sh
diff -r /tmp/ex-a examples && echo "IDENTICAL"
```

**Кириллицу в теле нельзя передавать через `-d '...'` в Git Bash**: аргументы портятся, и сервер
возвращает ложный 400 вместо 201. Только файлом в UTF-8 (`--data-binary @examples/create.json`)
или через Swagger UI.

## Архитектура и принятые решения

Три слоя:

- **`wwwroot`** — статический клиент: `fetch` + отрисовка DOM. Никакой бизнес-логики, только
  подсказки (`required`, `min`/`max`) и позиционирование блоков календаря.
- **`Controllers/`** — контракты HTTP и коды ответов: `AuditoriumsController` (чтение аудиторий,
  фильтр V11), `BookingsController` (валидация V1–V10, создание, отмена), `CalendarController`
  (дневная выборка), `ApiErrors` (единый вид тела ошибки).
- **`Repositories/`** — единственный код, который знает SQL: `AuditoriumRepository`,
  `BookingRepository`, плюс `Db` (строка подключения, PRAGMA) и `DbInitializer` (схема и seed
  при старте).

`Program.cs` регистрирует репозитории в DI и включает `UseDefaultFiles`/`UseStaticFiles`, поэтому
страница и API живут на одном порту и CORS не нужен.

Ключевые решения:

- **Проверка конфликта — SQL-предикат на сервере, единственный источник истины.** Бронь —
  получинтервал `[startTime, endTime)`, поэтому пересечение — строгие неравенства
  `start_time < @endTime AND end_time > @startTime`; стык `end == next start` разрешён.
  Сравнения корректны лексикографически, так как время хранится в формате `HH:MM` с нулевым
  дополнением. Отменённые брони исключаются условием `status = 'active'`.
- **Атомарность.** Проверка и `INSERT` выполняются в одной транзакции `BEGIN IMMEDIATE` на одном
  соединении: WRITE-лок берётся до `SELECT`, поэтому два параллельных `POST` сериализуются и
  сценарий «оба прочитали свободно — оба вставили» невозможен. `PRAGMA busy_timeout = 5000`
  не даёт второму соединению падать сразу. Проверка живёт в `BookingRepository.FindConflictAsync`,
  а вызывается из `CreateAsync`, чтобы SELECT и INSERT были в одном транзакционном окне.
- **SQLite вместо EF Core.** Предикат всё равно писался бы сырым SQL; `schema.sql` закрывает
  требование «скрипт схемы» и показывает структуру целиком; на защите объясняется проще:
  connection → command → parameters.
- **Семантическая валидация даты и времени в C#, а не в CHECK.** `GLOB` в схеме проверяет только
  форму: `2026-13-40`, `2026-02-30`, `24:00`, `09:70` через него проходят. Поэтому сервер
  разбирает значения через `DateTime.TryParseExact("yyyy-MM-dd")` и
  `TimeOnly.TryParseExact("HH:mm")` — несуществующие даты отклоняются с 400.
- **Отмена мягкая.** Требование звучит как «отмена», а не «удаление»; история занятий нужна
  календарю (второе визуальное состояние) и объяснению, почему слот освободился.
- **Учебное окно 08:00–20:00** ограничено сверху 20:00 в том числе поэтому: без него бронь на
  20:00 даёт `left = 100%` и уезжает за край решётки.
- **Календарь — дневная решётка на CSS Grid**: фиксированная первая колонка + 12 часовых
  колонок, блоки позиционируются абсолютно по формуле
  `left = (startMin − 480) / 720 × 100%`, `width = (endMin − startMin) / 720 × 100%`.
  Пример: 09:00–10:30 → `left 8.33%`, `width 12.50%`. Активный блок — сплошная синяя заливка,
  отменённый — серый, пунктирная рамка, зачёркнутый текст (состояния различимы и без цвета).
  Клик по свободному месту заполняет форму шагом 30 минут, клик по блоку подставляет его данные
  и кнопку отмены. Блоки — `<button>`, строка читается как «Аудитория 201, вместимость 60»,
  на узких экранах календарь листается (`overflow-x: auto`).
- **Визуальное направление** — профиль «Quiet workspace»: светлая палитра (`#F5F7F8` / `#FFFFFF`),
  основной текст `#202A32`, акцент `#1F5FBF`, разделители вместо теней, ряды таблиц 40–44 px.

## Структура

```
AuditoriumBooking/
├── Controllers/   AuditoriumsController, BookingsController, CalendarController, ApiErrors
├── Models/        Auditorium, Booking, CreateBookingRequest, CalendarAuditorium, ApiError, Schedule
├── Repositories/  Db, DbInitializer, AuditoriumRepository, BookingRepository
├── Db/            schema.sql, seed.sql
├── wwwroot/       index.html, styles.css, app.js
├── examples/      тела запросов для curl + make-examples.sh (пересборка дат)
�└── Program.cs     DI, статические файлы, Swagger, инициализация БД
```

## Как проверить руками

Шаги рассчитаны на чистую базу и свежие даты в `examples/`, поэтому начинайте с них — иначе
первый же `POST` не будет тем, что заявлено в комментарии.

```bash
bash examples/make-examples.sh          # 1. даты примеров пересобраны от сегодняшнего дня
rm -f auditoriums.db                    # 2. чистая база (при остановленном приложении)
dotnet run                              # 3. поднимает схему + seed: 6 аудиторий, 10 броней
```

Дальше — из второго терминала:

```bash
DEMO_DAY=$(date -d "+5 days" +%F)
curl "http://localhost:5079/api/auditoriums"
curl -X POST -H "Content-Type: application/json; charset=utf-8" \
     --data-binary @examples/occupy.json http://localhost:5079/api/bookings     # 201
curl -X POST -H "Content-Type: application/json; charset=utf-8" \
     --data-binary @examples/conflict.json http://localhost:5079/api/bookings   # 409
curl "http://localhost:5079/api/calendar?date=$DEMO_DAY"
```

Если пропустить шаги 1–2, видно подмену результата, а не ошибку приложения:

- база не чищена, и `occupy.json` уже занят с прошлой проверки → оба запроса дают `409`,
  и пара «201, затем 409» не демонстрируется; на пустом месте вместо этого проверьте
  `curl "http://localhost:5079/api/bookings?date=$DEMO_DAY"` — там не должно быть строк;
- `examples/` не пересобраны и даты устарели → вместо 201 приходит
  `400 {"detail":"Бронирование в прошлом невозможно"}`.

Календарь за `$DEMO_DAY` после этих двух запросов показывает аудиторию 201 с одним активным
блоком 10:00–11:30; `conflict.json` новой строки не добавил.

В интерфейсе: откройте <http://localhost:5079/>, выберите дату в календаре, кликните по
свободному слоту — форма заполнится сама; забронируйте аудиторию, и блок появится без
перезагрузки страницы.
