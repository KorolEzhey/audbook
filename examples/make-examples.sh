#!/usr/bin/env bash
# Пересобирает examples/*.json с нуля: даты вычисляются от сегодняшнего дня,
# поэтому скрипт идемпотентен — любой запуск в любой день даёт один и тот же
# корректный результат (в отличие от sed-правки, которая сдвигала даты повторно
# и переписывала «завтра» в «через пять дней» на тех же файлах).
#
# Запуск из Git Bash:  bash examples/make-examples.sh
set -euo pipefail

dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

# Единственный источник истины по датам.
TODAY="$(date +%F)"
SEED_DAY="$(date -d '+1 day' +%F)"   # день броней из Db/seed.sql
DEMO_DAY="$(date -d '+5 days' +%F)"  # день демонстрации конфликта
PAST_DAY="$(date -d '-1 day' +%F)"   # заведомо прошедший день для V6

# seed занимает только +1 и +2 дня, поэтому +5 всегда остаётся пустым днём,
# на котором 10:00–11:30 можно занять и проверить стык интервалов.
# ISO-даты сравниваются лексикографически (< и > внутри [[ ]]), а не -lt:
# арифметическое сравнение сводит «2026-12-11» к числу 2026 и всегда даёт ложь.
if [[ ! "$SEED_DAY" > "$TODAY" || ! "$DEMO_DAY" > "$TODAY" || ! "$PAST_DAY" < "$TODAY" || "$DEMO_DAY" == "$SEED_DAY" ]]; then
    echo "date arithmetic produced an unusable set: today=$TODAY seed=$SEED_DAY demo=$DEMO_DAY past=$PAST_DAY" >&2
    exit 1
fi

# Тело одной брони: $1 = аудитория, $2 = дата, $3 = начало, $4 = конец, $5 = ФИО, $6 = предмет.
body() {
    cat <<JSON
{
  "auditoriumId": $1,
  "date": "$2",
  "startTime": "$3",
  "endTime": "$4",
  "teacherName": "$5",
  "subject": "$6"
}
JSON
}

write() { body "$2" "$3" "$4" "$5" "$6" "$7" > "$dir/$1.json"; }

# Успешные случаи: создание и пограничные интервалы относительно 10:00–11:30.
write create          3 "$SEED_DAY" 18:00 19:00 "Трукан Е. А." "Консультация по веб-разработке"
write occupy          3 "$DEMO_DAY" 10:00 11:30 "Иванов И. И." "Дискретная математика"
write conflict        3 "$DEMO_DAY" 11:00 12:00 "Петрова А. С." "Web-разработка"
write touch-after     3 "$DEMO_DAY" 11:30 12:30 "Сидоров В. В." "Базы данных"
write touch-before    3 "$DEMO_DAY" 09:00 10:00 "Кузнецов Д. А." "Алгоритмы и структуры данных"
write inside          3 "$DEMO_DAY" 10:30 11:00 "Петрова А. С." "Курсовой проект"

# Ошибки: поля, формат, прошлое, окно, несуществующая аудитория.
write invalid-fields  3 "$SEED_DAY" 12:00 13:00 "   " ""
write outside-window  3 "$SEED_DAY" 07:00 21:00 "Иванов И. И." "Физика"
write unknown-auditorium 9999 "$SEED_DAY" 12:00 13:00 "Иванов И. И." "Физика"

# Формат-случаи V5 и V7: по одному нарушению в файле. Объединять их нельзя, потому что
# сервер проверяет правила по порядку (V5 — дата, V7 — время) и останавливается на первом:
# тело с кривой датой и кривым временем всегда даёт ответ только про дату, и проверить
# правило V7 таким примером невозможно. Даты-литералы здесь намеренно неправильные.
write bad-date        3 "2026-13-40" 12:00 13:00 "Иванов И. И." "Физика"
write bad-start       3 "$SEED_DAY" 9:00 10:00 "Иванов И. И." "Физика"
write bad-end         3 "$SEED_DAY" 12:00 12:70 "Иванов И. И." "Физика"

# Проверка V6: дата обязана быть валидной, но прошедшей.
write past-date       3 "$PAST_DAY" 12:00 13:00 "Иванов И. И." "Физика"

# Справочник аудиторий: POST /api/auditoriums. Даты в этих телах не участвуют,
# поэтому они постоянные, но пишутся целиком — как и бронированные случаи.
# auditorium-create.json даёт 201 только на чистой базе: на второй запуск номер 501
# уже занят, и это тот же 409, что показывает auditorium-duplicate.json.
cat > "$dir/auditorium-create.json" <<'JSON'
{
  "number": "501",
  "capacity": 18,
  "equipment": "проектор, Wi-Fi"
}
JSON

cat > "$dir/auditorium-duplicate.json" <<'JSON'
{
  "number": "201",
  "capacity": 40
}
JSON

cat > "$dir/auditorium-bad-capacity.json" <<'JSON'
{
  "number": "502",
  "capacity": 0
}
JSON

echo "regenerated $(ls "$dir"/*.json | wc -l) examples: today=$TODAY seed=$SEED_DAY demo=$DEMO_DAY past=$PAST_DAY"
