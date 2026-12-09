-- Схема базы «Бронирование аудиторий» (вариант 7).
-- Единственный источник схемы: выполняется приложением при старте, если таблиц нет.
-- Имена в БД — snake_case, в JSON они становятся camelCase по умолчанию.

CREATE TABLE IF NOT EXISTS auditoriums (
  id        INTEGER PRIMARY KEY AUTOINCREMENT,
  number    TEXT    NOT NULL UNIQUE,              -- "201"
  capacity  INTEGER NOT NULL CHECK (capacity > 0), -- мест
  equipment TEXT                                     -- NULL = не указано, в UI показывается "—"
);

CREATE TABLE IF NOT EXISTS bookings (
  id            INTEGER PRIMARY KEY AUTOINCREMENT,
  auditorium_id INTEGER NOT NULL REFERENCES auditoriums(id),
  date          TEXT    NOT NULL CHECK (date    GLOB '[0-9][0-9][0-9][0-9]-[0-9][0-9]-[0-9][0-9]'), -- "2026-12-15"
  start_time    TEXT    NOT NULL CHECK (start_time GLOB '[0-9][0-9]:[0-9][0-9]'),                    -- "10:00"
  end_time      TEXT    NOT NULL CHECK (end_time   GLOB '[0-9][0-9]:[0-9][0-9]'),                    -- "11:30"
  teacher_name  TEXT    NOT NULL CHECK (trim(teacher_name) <> ''),  -- ФИО преподавателя
  subject       TEXT    NOT NULL CHECK (trim(subject)      <> ''),  -- сведения о бронировании
  status        TEXT    NOT NULL DEFAULT 'active' CHECK (status IN ('active','cancelled')),
  created_at    TEXT    NOT NULL,                                   -- локальное время сервера "YYYY-MM-DD HH:MM"
  cancelled_at  TEXT,                                               -- NULL, пока активна
  CHECK (start_time < end_time)                                     -- второй эшелон защиты от перевёрнутого интервала
);

CREATE INDEX IF NOT EXISTS ix_bookings_slot ON bookings (auditorium_id, date, status);
