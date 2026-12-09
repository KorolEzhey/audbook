-- Демо-данные для варианта 7 (СПЕЦ, раздел 8).
-- Выполняется при старте только если таблица bookings пуста, поэтому INSERT OR IGNORE
-- по уникальному number делает скрипт идемпотентным.
-- Даты относительные (date('now','localtime','+1 day')), поэтому демо не «протухает»:
-- бронь всегда в будущем и не упирается в запрет V6 (прошлая дата).

INSERT OR IGNORE INTO auditoriums (number, capacity, equipment) VALUES
  ('104', 30, 'проектор, интерактивная доска, Wi-Fi'),
  ('112', 25, NULL),
  ('201', 60, 'лекционный зал, проектор, звуковая система'),
  ('215', 12, '12 ПК, интернет'),
  ('318', 16, 'интерактивная доска, принтер'),
  ('402', 40, 'проектор, Wi-Fi, флипчарт');

-- Брони завтрашнего дня. Строка 104 10:00–11:30 повторяет пример из методички,
-- её удобно переиспользовать на защите.
INSERT INTO bookings (auditorium_id, date, start_time, end_time, teacher_name, subject, status, created_at, cancelled_at)
SELECT id, date('now','localtime','+1 day'), '09:00', '10:30', 'Иванов И. И.', 'Математический анализ', 'active',
       strftime('%Y-%m-%d %H:%M','now','localtime'), NULL
FROM auditoriums WHERE number = '201';

INSERT INTO bookings (auditorium_id, date, start_time, end_time, teacher_name, subject, status, created_at, cancelled_at)
SELECT id, date('now','localtime','+1 day'), '11:00', '12:30', 'Петрова А. С.', 'Web-разработка', 'active',
       strftime('%Y-%m-%d %H:%M','now','localtime'), NULL
FROM auditoriums WHERE number = '201';

INSERT INTO bookings (auditorium_id, date, start_time, end_time, teacher_name, subject, status, created_at, cancelled_at)
SELECT id, date('now','localtime','+1 day'), '14:00', '15:30', 'Сидоров В. В.', 'Базы данных', 'active',
       strftime('%Y-%m-%d %H:%M','now','localtime'), NULL
FROM auditoriums WHERE number = '201';

INSERT INTO bookings (auditorium_id, date, start_time, end_time, teacher_name, subject, status, created_at, cancelled_at)
SELECT id, date('now','localtime','+1 day'), '08:00', '09:30', 'Иванов И. И.', 'Физика', 'active',
       strftime('%Y-%m-%d %H:%M','now','localtime'), NULL
FROM auditoriums WHERE number = '104';

INSERT INTO bookings (auditorium_id, date, start_time, end_time, teacher_name, subject, status, created_at, cancelled_at)
SELECT id, date('now','localtime','+1 day'), '10:00', '11:30', 'Кузнецов Д. А.', 'Алгоритмы', 'active',
       strftime('%Y-%m-%d %H:%M','now','localtime'), NULL
FROM auditoriums WHERE number = '104';

INSERT INTO bookings (auditorium_id, date, start_time, end_time, teacher_name, subject, status, created_at, cancelled_at)
SELECT id, date('now','localtime','+1 day'), '13:00', '14:00', 'Петрова А. С.', 'Консультация', 'active',
       strftime('%Y-%m-%d %H:%M','now','localtime'), NULL
FROM auditoriums WHERE number = '215';

INSERT INTO bookings (auditorium_id, date, start_time, end_time, teacher_name, subject, status, created_at, cancelled_at)
SELECT id, date('now','localtime','+1 day'), '16:00', '17:30', 'Сидоров В. В.', 'Операционные системы', 'active',
       strftime('%Y-%m-%d %H:%M','now','localtime'), NULL
FROM auditoriums WHERE number = '402';

-- Отменённая бронь: остаётся в базе (мягкая отмена) и видна в календаре серым зачёркнутым блоком.
INSERT INTO bookings (auditorium_id, date, start_time, end_time, teacher_name, subject, status, created_at, cancelled_at)
SELECT id, date('now','localtime','+1 day'), '11:00', '12:00', 'Кузнецов Д. А.', 'Курсовой проект', 'cancelled',
       strftime('%Y-%m-%d %H:%M','now','localtime','-2 hour'), strftime('%Y-%m-%d %H:%M','now','localtime')
FROM auditoriums WHERE number = '318';

-- Послезавтрашний день — чтобы фильтр по дате в списке и переключение дня в календаре были видны.
INSERT INTO bookings (auditorium_id, date, start_time, end_time, teacher_name, subject, status, created_at, cancelled_at)
SELECT id, date('now','localtime','+2 day'), '10:00', '11:30', 'Петрова А. С.', 'Веб-сервисы', 'active',
       strftime('%Y-%m-%d %H:%M','now','localtime'), NULL
FROM auditoriums WHERE number = '201';

INSERT INTO bookings (auditorium_id, date, start_time, end_time, teacher_name, subject, status, created_at, cancelled_at)
SELECT id, date('now','localtime','+2 day'), '15:00', '16:30', 'Сидоров В. В.', 'Компьютерные сети', 'active',
       strftime('%Y-%m-%d %H:%M','now','localtime'), NULL
FROM auditoriums WHERE number = '402';
