// Клиент: fetch к тому же origin (CORS не нужен), отрисовка DOM через createElement + textContent.
// Правило конфликта и все проверки V1–V12 живут на сервере; здесь только подсказки формы
// и отображение ответа. Единственная вычисляемая логика клиента — свободные прорези календаря
// и позиция блока по формуле left/width от минут окна 08:00–20:00.

const API = "/api";
const WINDOW_START = 480;  // 08:00 в минутах от полуночи
const WINDOW_LENGTH = 720; // длительность окна 08:00–20:00
const SLOT_STEP = 30;      // шаг предзаполнения формы, минут

const statusLine = document.querySelector("#status");
const auditoriumBody = document.querySelector("#auditoriums");
const bookingBody = document.querySelector("#bookings");
const calendar = document.querySelector("#calendar");
const audSelect = document.querySelector("#auditoriumId");
const dayInput = document.querySelector("#day");
const capacityInput = document.querySelector("#filter-capacity");
const equipmentInput = document.querySelector("#filter-equipment");
const bookingForm = document.querySelector("#booking-form");
const cancelButton = document.querySelector("#cancel-booking");

// Подсвеченная после 409 бронь и та, которую можно отменить кнопкой в форме.
let highlightId = null;
let selectedBookingId = null;

function message(text, ok) {
    statusLine.textContent = text;
    statusLine.className = ok ? "ok" : "error";
}

// Данные из API попадают в DOM как текст, поэтому кириллица и кавычки не могут ничего сломать.
function cell(value) {
    const td = document.createElement("td");
    td.textContent = value === null || value === undefined || value === "" ? "—" : value;
    return td;
}

function div(className, text) {
    const el = document.createElement("div");
    if (className) {
        el.className = className;
    }
    if (text !== undefined) {
        el.textContent = text;
    }
    return el;
}

function toMinutes(time) {
    const [hours, minutes] = time.split(":").map(Number);
    return hours * 60 + minutes;
}

function toTime(totalMinutes) {
    const clamped = Math.min(Math.max(totalMinutes, 0), 24 * 60 - 1);
    return `${String(Math.floor(clamped / 60)).padStart(2, "0")}:${String(clamped % 60).padStart(2, "0")}`;
}

function todayISO() {
    const now = new Date();
    return `${now.getFullYear()}-${String(now.getMonth() + 1).padStart(2, "0")}-${String(now.getDate()).padStart(2, "0")}`;
}

// Ошибку читаем из errors (валидация полей), затем из detail (ручные проверки) — контракт раздела 3.
class ApiFailure extends Error {
    constructor(text, conflictId) {
        super(text);
        this.conflictId = conflictId;
    }
}

async function request(url, options) {
    const response = await fetch(url, options);
    if (!response.ok) {
        let body = null;
        try {
            body = await response.json();
        } catch {
            // тело могло быть пустым или не-JSON — тогда остаётся только код статуса
        }
        const fieldText = Object.values(body?.errors ?? {}).flat().join(" ");
        throw new ApiFailure(
            fieldText || body?.detail || `Ошибка ${response.status}`,
            body?.conflict?.bookingId ?? null,
        );
    }
    return await response.json();
}

function queryDate() {
    return dayInput.value || todayISO();
}

async function loadAuditoriums() {
    const params = new URLSearchParams();
    if (capacityInput.value.trim()) {
        params.set("minCapacity", capacityInput.value.trim());
    }
    if (equipmentInput.value.trim()) {
        params.set("equipment", equipmentInput.value.trim());
    }

    const list = await request(`${API}/auditoriums?${params}`);
    renderAuditoriums(list);
    fillAuditoriumSelect(list);
    return list;
}

function renderAuditoriums(list) {
    auditoriumBody.replaceChildren();
    for (const auditorium of list) {
        const row = document.createElement("tr");
        row.append(
            cell(auditorium.number),
            cell(auditorium.capacity),
            cell(auditorium.equipment),
        );
        auditoriumBody.append(row);
    }
}

function fillAuditoriumSelect(list) {
    const keep = audSelect.value;
    audSelect.replaceChildren();
    for (const auditorium of list) {
        const option = document.createElement("option");
        option.value = auditorium.id;
        option.textContent = `${auditorium.number} — ${auditorium.capacity} мест`;
        audSelect.append(option);
    }

    if (list.some((a) => String(a.id) === keep)) {
        audSelect.value = keep;
    }
}

async function loadSchedule() {
    const date = queryDate();
    const params = new URLSearchParams({ date });
    if (capacityInput.value.trim()) {
        params.set("minCapacity", capacityInput.value.trim());
    }
    // Оборудование уходит в календарь тем же параметром, что и в список аудиторий: строки
    // решётки и опции формы должны описывать один и тот же набор комнат.
    if (equipmentInput.value.trim()) {
        params.set("equipment", equipmentInput.value.trim());
    }

    const [days, bookings] = await Promise.all([
        request(`${API}/calendar?${params}`),
        request(`${API}/bookings?date=${date}`),
    ]);

    renderCalendar(days);
    renderBookings(bookings);
    // Запоминаем день, который действительно отрисован: предзаполнение формы обязано брать
    // дату отсюда, а не из фильтра дня (пустое поле «День» иначе молча даёт сегодня).
    calendar.dataset.date = date;
    highlightId = null;
}

// Сколько аудиторий показал календарь. Считается по нарисованным строкам, а не по списку
// выбора: цифра обязана описывать ровно ту сетку, которую видит пользователь (renderCalendar
// делает по строке на элемент payload, так что это тот же набор, что вернул /api/calendar).
function renderedAuditoriumCount() {
    return calendar.querySelectorAll(".cal-row").length;
}

function renderCalendar(days) {
    calendar.replaceChildren();

    const head = div("cal-head");
    head.append(div("corner", "Аудитория"));
    for (let hour = 8; hour < 20; hour += 1) {
        head.append(div("hour", `${String(hour).padStart(2, "0")}:00`));
    }
    calendar.append(head);

    for (const day of days) {
        calendar.append(calendarRow(day));
    }
}

function calendarRow(auditorium) {
    const row = div("cal-row");
    row.setAttribute("aria-label", `Аудитория ${auditorium.number}, вместимость ${auditorium.capacity}`);

    const label = div("cal-label");
    const number = document.createElement("b");
    number.textContent = auditorium.number;
    label.append(number, div(null, `${auditorium.capacity} мест`));

    const track = div("cal-track");
    track.dataset.auditoriumId = auditorium.auditoriumId;

    for (const booking of auditorium.bookings) {
        track.append(bookingBlock(auditorium, booking));
    }

    // Свободные прорези сервер не отдаёт — пустой день это просто пустой трек с подсказкой.
    if (auditorium.bookings.length === 0) {
        track.append(div("cal-empty", "Бронирований нет"));
    }

    // Клик по фону строки (не по блоку) предзаполняет форму — основное действие по разделу 7.
    track.addEventListener("click", (event) => {
        if (event.target !== track) {
            return;
        }
        const start = snapSlot(event.clientX, track);
        const end = Math.min(start + 60, WINDOW_START + WINDOW_LENGTH);
        if (!prefillForm(auditorium, start, end)) {
            return;
        }
        message(`Слот ${toTime(start)}–${toTime(end)} в аудитории ${auditorium.number}: проверьте предмет и ФИО.`, true);
    });

    row.append(label, track);
    return row;
}

// Позиция блока: left = (start - 480) / 720, width = (end - start) / 720 от ширины строки.
function placeBlock(booking) {
    const start = toMinutes(booking.startTime);
    const end = toMinutes(booking.endTime);
    const left = ((start - WINDOW_START) / WINDOW_LENGTH) * 100;
    const width = ((end - start) / WINDOW_LENGTH) * 100;
    return { left, width };
}

function bookingBlock(auditorium, booking) {
    const block = document.createElement("button");
    block.type = "button";
    const { left, width } = placeBlock(booking);
    block.style.setProperty("--left", `${left.toFixed(2)}%`);
    block.style.setProperty("--width", `${width.toFixed(2)}%`);
    block.className = booking.status === "cancelled" ? "block cancelled" : "block";
    if (booking.id === highlightId) {
        block.classList.add("conflict");
    }

    // Узкий блок (меньше 8% ширины строки) не вмещает текст — оставляем только интервал.
    block.textContent = width < 8
        ? `${booking.startTime}–${booking.endTime}`
        : `${booking.teacherName} · ${booking.subject}`;

    block.title = `${booking.startTime}–${booking.endTime} · ${booking.subject} · ${booking.teacherName} · ${booking.status === "cancelled" ? "отменена" : "активна"}`;
    block.setAttribute("aria-label", block.title);

    block.addEventListener("click", (event) => {
        event.stopPropagation();
        if (!prefillForm(auditorium, toMinutes(booking.startTime), toMinutes(booking.endTime), booking)) {
            return;
        }
        showCancel(booking);
        message(`Выбрано бронирование #${booking.id}: ${booking.teacherName}, ${booking.subject}.`, true);
    });

    return block;
}

// Координата клика → минуты окна, округлённые вниз до шага 30 минут.
function snapSlot(clientX, track) {
    const box = track.getBoundingClientRect();
    const ratio = Math.min(Math.max((clientX - box.left) / box.width, 0), 0.9999);
    // Клик ровно по границе часа даёт 779.999… из-за двоичной дроби — без допуска шаг назад на 30 минут.
    const raw = WINDOW_START + ratio * WINDOW_LENGTH;
    return Math.floor((raw + 0.01) / SLOT_STEP) * SLOT_STEP;
}

// Возвращает false, если аудиторию клика нельзя выбрать: форма остаётся нетронутой, а статус
// показывает ошибку. Молча оставлять прежний выбор нельзя — именно так бронь создавалась
// для другой комнаты (календарь и список фильтровались по-разному).
function prefillForm(auditorium, startMinutes, endMinutes, booking = null) {
    if (![...audSelect.options].some((option) => String(option.value) === String(auditorium.auditoriumId))) {
        message(`Аудитория ${auditorium.number} не входит в текущий фильтр: сбросьте фильтр оборудования, чтобы её забронировать.`, false);
        return false;
    }

    audSelect.value = String(auditorium.auditoriumId);

    // Клик и клавиатура относятся к показанному дню, поэтому дата берётся из отрисованного
    // календаря, а не из фильтра дня: пустое поле «День» иначе подставляет сегодняшнюю дату.
    document.querySelector("#date").value = calendar.dataset.date || queryDate();
    document.querySelector("#startTime").value = toTime(startMinutes);
    document.querySelector("#endTime").value = toTime(endMinutes);

    if (booking) {
        document.querySelector("#teacherName").value = booking.teacherName;
        document.querySelector("#subject").value = booking.subject;
    }

    document.querySelector("#subject").focus();
    return true;
}

function showCancel(booking) {
    if (booking.status !== "cancelled") {
        selectedBookingId = booking.id;
        cancelButton.hidden = false;
        cancelButton.textContent = `Отменить бронь #${booking.id}`;
    } else {
        selectedBookingId = null;
        cancelButton.hidden = true;
    }
}

function renderBookings(bookings) {
    bookingBody.replaceChildren();

    for (const booking of bookings) {
        const row = document.createElement("tr");
        if (booking.id === highlightId) {
            row.className = "conflict";
        }

        const badge = document.createElement("span");
        badge.className = booking.status === "cancelled" ? "badge cancelled" : "badge";
        badge.textContent = booking.status === "cancelled" ? "отменена" : "активна";
        const statusCell = document.createElement("td");
        statusCell.append(badge);

        const actions = document.createElement("td");
        if (booking.status === "active") {
            const cancel = document.createElement("button");
            cancel.className = "danger";
            cancel.textContent = "Отменить";
            cancel.onclick = () => cancelBooking(booking.id);
            actions.append(cancel);
        } else {
            actions.textContent = "—";
        }

        row.append(
            cell(booking.auditoriumNumber ?? booking.auditoriumId),
            cell(booking.date),
            cell(`${booking.startTime}–${booking.endTime}`),
            cell(booking.teacherName),
            cell(booking.subject),
            statusCell,
            actions,
        );
        bookingBody.append(row);
    }
}

async function createBooking(event) {
    event.preventDefault();

    const body = {
        auditoriumId: Number(audSelect.value),
        date: document.querySelector("#date").value,
        startTime: document.querySelector("#startTime").value,
        endTime: document.querySelector("#endTime").value,
        teacherName: document.querySelector("#teacherName").value.trim(),
        subject: document.querySelector("#subject").value.trim(),
    };

    try {
        const created = await request(`${API}/bookings`, {
            method: "POST",
            headers: { "Content-Type": "application/json; charset=utf-8" },
            body: JSON.stringify(body),
        });
        selectedBookingId = null;
        cancelButton.hidden = true;
        message(`Бронирование #${created.id} создано: аудитория ${created.auditoriumNumber}, ${created.date} ${created.startTime}–${created.endTime}.`, true);
        await showDay(created.date);
    } catch (failure) {
        // 409: перечитать список и календарь и подсветить мешающую броню (V10).
        highlightId = failure.conflictId;
        message(`Бронирование отклонено: ${failure.message}`, false);
        await loadSchedule();
    }
}

// Список и календарь показываем за один день, поэтому после записи синхронизируем фильтр дня.
async function showDay(date) {
    if (date && date !== queryDate()) {
        dayInput.value = date;
    }
    await loadSchedule();
}

async function cancelBooking(id) {
    try {
        const cancelled = await request(`${API}/bookings/${id}/cancel`, { method: "PUT" });
        message(`Бронирование #${cancelled.id} отменено (${cancelled.startTime}–${cancelled.endTime}, ${cancelled.teacherName}). Слот освобождён.`, true);
        selectedBookingId = null;
        cancelButton.hidden = true;
        await showDay(cancelled.date);
    } catch (failure) {
        message(`Отмена: ${failure.message}`, false);
        await loadSchedule();
    }
}

async function applyFilters() {
    try {
        await loadAuditoriums();
        await loadSchedule();
        message("Списки обновлены.", true);
    } catch (failure) {
        message(`Фильтр: ${failure.message}`, false);
    }
}

async function init() {
    dayInput.value = todayISO();
    document.querySelector("#date").value = dayInput.value;

    try {
        await loadAuditoriums();
        await loadSchedule();
        message(`Аудиторий: ${renderedAuditoriumCount()}. День ${queryDate()}.`, true);
    } catch (failure) {
        message(`Не удалось загрузить данные: ${failure.message}`, false);
    }
}

document.querySelector("#filter-form").addEventListener("submit", (event) => {
    event.preventDefault();
    applyFilters();
});

document.querySelector("#filter-reset").addEventListener("click", () => {
    capacityInput.value = "";
    equipmentInput.value = "";
    applyFilters();
});

// Статус обязан показать именно выбранный день: loadSchedule() сама ничего не пишет,
// чтобы не затирать сообщения об успехе создания и отмены.
async function refreshDay() {
    await loadSchedule();
    message(`Аудиторий: ${renderedAuditoriumCount()}. День ${queryDate()}.`, true);
}

document.querySelector("#day-form").addEventListener("submit", (event) => {
    event.preventDefault();
    if (!dayInput.value) {
        message("Выберите день.", false);
        return;
    }
    document.querySelector("#date").value = dayInput.value;
    refreshDay();
});

dayInput.addEventListener("change", () => {
    if (dayInput.value) {
        document.querySelector("#date").value = dayInput.value;
        refreshDay();
    }
});

bookingForm.addEventListener("submit", createBooking);

cancelButton.addEventListener("click", () => {
    if (selectedBookingId !== null) {
        cancelBooking(selectedBookingId);
    }
});

init();
