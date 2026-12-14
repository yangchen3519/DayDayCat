import { tags, weekdays, dayKey, dateFromKey, addDays, shiftMonth, weekStart, eventsFor, layoutEvents, curatedNews } from './data.js';

const element = (id) => document.getElementById(id);
const calendarView = element('calendar-view');
const weekStrip = element('week-strip');
const eventDialog = element('event-dialog');
const newsDialog = element('news-dialog');
const form = element('event-form');
const fields = form.elements;
const storageKey = 'daydayup.calendar.v1';
const viewNames = { day: '天', week: '周', month: '月', year: '年' };
const step = 15;
const minutesPerDay = 24 * 60;
let toastTimer;
let today = dayKey(new Date());
let state = loadCalendar();
let selected = dateFromKey(today);
let view = 'day';
let editing = null;
let training = null;
let showCurated = false;
let feedArticles = curatedNews;
let feedStatus = '';

function node(name, classes, text) {
  const result = document.createElement(name);
  if (classes) result.className = classes;
  if (text !== undefined) result.textContent = text;
  return result;
}

function button(classes, text, action) {
  const result = node('button', classes, text);
  result.type = 'button';
  result.addEventListener('click', action);
  return result;
}

function loadCalendar() {
  const initial = { anchor: today, edits: {} };
  try {
    const saved = JSON.parse(localStorage.getItem(storageKey));
    if (saved && /^\d{4}-\d{2}-\d{2}$/.test(saved.anchor) && saved.edits && typeof saved.edits === 'object' && !Array.isArray(saved.edits)) return saved;
    localStorage.setItem(storageKey, JSON.stringify(initial));
  } catch {
    showToast('暂时无法读取本机日程数据');
  }
  return initial;
}

function showToast(message) {
  const toast = element('toast');
  clearTimeout(toastTimer);
  toast.textContent = message;
  toast.hidden = false;
  toastTimer = setTimeout(() => { toast.hidden = true; }, 2600);
}

async function storeEdit(id, event) {
  function write() {
    const current = loadCalendar();
    const edits = { ...current.edits };
    if (event || id.startsWith('training-')) edits[id] = event;
    else delete edits[id];
    const nextState = { ...current, edits };
    localStorage.setItem(storageKey, JSON.stringify(nextState));
    state = nextState;
  }
  try {
    if (navigator.locks) await navigator.locks.request(storageKey, write);
    else write();
    return true;
  } catch {
    formError('无法保存到本机，请检查浏览器存储设置后重试。');
    return false;
  }
}

function timeText(minute) {
  return `${String(Math.floor(minute / 60)).padStart(2, '0')}:${String(minute % 60).padStart(2, '0')}`;
}

function timeValue(value) {
  const [hour, minute] = value.split(':').map(Number);
  return hour * 60 + minute;
}

const shortDate = (date) => `${date.getMonth() + 1}月${date.getDate()}日`;
const weekDay = (date) => weekdays[(date.getDay() + 6) % 7];
const fullDate = (date) => `${date.getFullYear()}年${shortDate(date)}`;

function dates(first, length) {
  return Array.from({ length }, (_, index) => addDays(first, index));
}

function pick(date, targetView = 'day') {
  selected = date;
  view = targetView;
  renderCalendar();
}

function navigate(direction) {
  if (view === 'day' || view === 'week') selected = addDays(selected, direction * (view === 'week' ? 7 : 1));
  else selected = shiftMonth(selected, direction * (view === 'year' ? 12 : 1));
  renderCalendar();
}

function dateDots(events) {
  const dots = node('span', 'date-dots');
  dots.setAttribute('aria-hidden', 'true');
  for (const tag of new Set(events.map((event) => event.tag))) {
    const dot = node('i');
    dot.dataset.tag = tag;
    dots.append(dot);
  }
  return dots;
}

function renderStrip() {
  weekStrip.replaceChildren();
  if (view !== 'day') return;
  for (const date of dates(weekStart(selected), 7)) {
    const key = dayKey(date);
    const events = eventsFor(key, state);
    const control = button('strip-day', undefined, () => pick(date));
    control.setAttribute('aria-pressed', `${key === dayKey(selected)}`);
    control.setAttribute('aria-label', `${fullDate(date)}，周${weekDay(date)}，${events.length} 项日程`);
    control.classList.toggle('is-today', key === today);
    control.append(node('span', 'strip-weekday', `周${weekDay(date)}`), node('strong', 'strip-date', date.getDate()), dateDots(events));
    weekStrip.append(control);
  }
}

function renderCalendar(options = {}) {
  const key = dayKey(selected);
  const year = selected.getFullYear();
  const month = selected.getMonth();
  const monday = weekStart(selected);
  const sunday = addDays(monday, 6);
  const yearRange = monday.getFullYear() === sunday.getFullYear() ? `${monday.getFullYear()}年` : `${monday.getFullYear()}–${sunday.getFullYear()}年`;
  const range = `${monday.getMonth() + 1}月${monday.getDate()}日 – ${sunday.getMonth() === monday.getMonth() ? `${sunday.getDate()}日` : shortDate(sunday)}`;
  const headings = {
    day: [`${year}年 / 周${weekDay(selected)}`, shortDate(selected), key === today ? '今日日程' : '当日日程'],
    week: [yearRange, range, '本周日程'],
    month: [`${year}年`, `${month + 1}月`, '月度概览'],
    year: ['日程概览', `${year}年`, '年度概览'],
  };
  const [context, title, label] = headings[view];
  element('period-context').textContent = context;
  element('period-title').textContent = title;
  element('schedule-title').textContent = label;
  for (const [id, prefix] of [['previous', '上'], ['next', '下']]) {
    const description = `${prefix}一${viewNames[view]}`;
    element(id).setAttribute('aria-label', description);
    element(id).title = description;
  }
  for (const tab of document.querySelectorAll('[data-view]')) tab.setAttribute('aria-pressed', `${tab.dataset.view === view}`);
  renderStrip();
  if (view === 'day' || view === 'week') {
    const dayList = view === 'day' ? [selected] : dates(monday, 7);
    const entries = dayList.map((date) => eventsFor(dayKey(date), state));
    showCount(entries.flat().length);
    element('calendar-help').textContent = '拖拽时间格创建';
    renderTimeline(dayList, entries, options.minute);
  } else if (view === 'month') {
    element('calendar-help').textContent = '选择日期查看日程';
    renderMonth(year, month);
  } else {
    element('calendar-help').textContent = '选择月份查看日程';
    renderYear(year);
  }
}

function showCount(count) {
  element('schedule-count').textContent = `${count} 项`;
}

function renderTimeline(dayList, entries, focusMinute) {
  const frame = node('div', `timeline-frame ${view}`);
  if (view === 'week') {
    const labels = node('div', 'week-labels');
    labels.append(node('span'));
    for (const date of dayList) {
      const label = button(dayKey(date) === today ? 'is-today' : '', `${weekDay(date)} ${date.getDate()}`, () => pick(date));
      label.title = fullDate(date);
      labels.append(label);
    }
    frame.append(labels);
  }
  const scroll = node('div', 'timeline-scroll');
  scroll.tabIndex = 0;
  scroll.setAttribute('aria-label', '时间轴，可滚动查看全天');
  const grid = node('div', 'timeline-grid');
  const ruler = node('div', 'time-ruler');
  ruler.setAttribute('aria-hidden', 'true');
  for (let hour = 0; hour < 24; hour += 1) {
    const mark = node('span', '', timeText(hour * 60));
    mark.style.top = `calc(${hour} * var(--hour))`;
    ruler.append(mark);
  }
  grid.append(ruler);
  dayList.forEach((date, index) => {
    const column = node('div', 'timeline-day');
    column.dataset.date = dayKey(date);
    column.dataset.today = `${column.dataset.date === today}`;
    for (const item of layoutEvents(entries[index])) column.append(eventBlock(item));
    grid.append(column);
  });
  scroll.append(grid);
  frame.append(scroll);
  calendarView.replaceChildren(frame);
  bindSelection(grid, scroll);
  renderNowLine();

  const index = dayList.findIndex((date) => dayKey(date) === dayKey(selected));
  const firstEvent = entries[index]?.[0] || entries.flat()[0];
  const minute = focusMinute ?? firstEvent?.start ?? 9 * 60;
  scroll.scrollTop = (Math.max(0, minute - 30) / minutesPerDay) * grid.offsetHeight;
}

function eventBlock({ event, lane, columns }) {
  const duration = event.end - event.start;
  const size = duration < 35 ? ' short' : duration < 55 ? ' medium' : '';
  const block = button(`event${size}`, undefined, () => openEvent(event));
  block.dataset.tag = event.tag;
  block.style.top = `calc(${event.start * 100 / minutesPerDay}% + 1px)`;
  block.style.height = `calc(${duration * 100 / minutesPerDay}% - 2px)`;
  block.style.left = `calc(${lane * 100 / columns}% + 2px)`;
  block.style.width = `calc(${100 / columns}% - 4px)`;
  const time = `${timeText(event.start)} – ${timeText(event.end)}`;
  block.setAttribute('aria-label', `${event.title}，${time}，${tags[event.tag]}`);
  block.title = `${event.title} · ${time}`;
  const kicker = node('div', 'event-kicker');
  kicker.append(node('span', '', time), node('span', '', tags[event.tag]));
  block.append(kicker, node('span', 'event-name', event.title));
  if (event.preview) block.append(node('span', 'event-preview', event.preview));
  return block;
}

function renderNowLine() {
  const column = calendarView.querySelector('.timeline-day[data-today="true"]');
  if (!column) return;
  const now = new Date();
  const minute = now.getHours() * 60 + now.getMinutes();
  const line = column.querySelector('.now-line') || column.appendChild(node('span', 'now-line'));
  line.title = `当前时间 ${timeText(minute)}`;
  line.style.top = `${minute * 100 / minutesPerDay}%`;
}

function bindSelection(grid, scroll) {
  let selection;
  let frame;
  const lastSlot = minutesPerDay - step;
  const minuteAt = (y) => {
    const minute = (y - grid.getBoundingClientRect().top) * minutesPerDay / grid.offsetHeight;
    return Math.min(lastSlot, Math.max(0, Math.floor(minute / step) * step));
  };
  function update() {
    const current = minuteAt(selection.y);
    selection.start = Math.min(selection.origin, current);
    selection.end = Math.max(selection.origin, current) + step;
    selection.preview.style.top = `${selection.start * 100 / minutesPerDay}%`;
    selection.preview.style.height = `${(selection.end - selection.start) * 100 / minutesPerDay}%`;
    selection.preview.textContent = `${timeText(selection.start)} – ${timeText(selection.end)}`;
  }
  function autoScroll() {
    if (!selection?.moved) return;
    const bounds = scroll.getBoundingClientRect();
    if (selection.y < bounds.top + 18) scroll.scrollTop -= 5;
    else if (selection.y > bounds.bottom - 18) scroll.scrollTop += 5;
    update();
    frame = requestAnimationFrame(autoScroll);
  }
  function clear() {
    if (!selection) return;
    selection.preview.remove();
    selection = null;
    grid.classList.remove('dragging');
    scroll.classList.remove('selecting');
    cancelAnimationFrame(frame);
  }
  grid.addEventListener('pointerdown', (event) => {
    const column = event.target.closest('.timeline-day');
    if (!event.isPrimary || event.button !== 0 || !column || event.target.closest('.event')) return;
    if (event.pointerType === 'mouse') event.preventDefault();
    const origin = minuteAt(event.clientY);
    const preview = node('div', 'time-selection');
    preview.setAttribute('aria-hidden', 'true');
    column.append(preview);
    selection = { column, preview, origin, fromY: event.clientY, y: event.clientY, pointer: event.pointerId, moved: false };
    grid.setPointerCapture(event.pointerId);
    grid.classList.add('dragging');
    update();
  });
  grid.addEventListener('pointermove', (event) => {
    if (selection?.pointer !== event.pointerId) return;
    selection.y = event.clientY;
    if (!selection.moved && Math.abs(selection.y - selection.fromY) >= 4) {
      selection.moved = true;
      scroll.classList.add('selecting');
      frame = requestAnimationFrame(autoScroll);
    }
    update();
  });
  grid.addEventListener('pointerup', (event) => {
    if (selection?.pointer !== event.pointerId) return;
    selection.y = event.clientY;
    update();
    const { column, start, end, moved } = selection;
    clear();
    openEvent({ date: column.dataset.date, start, end: moved ? end : Math.min(minutesPerDay, start + 30) });
  });
  grid.addEventListener('pointercancel', clear);
  grid.addEventListener('lostpointercapture', clear);
}

function daysInMonth(year, month) {
  const first = dateFromKey(`${String(year).padStart(4, '0')}-${String(month + 1).padStart(2, '0')}-01`);
  const end = addDays(shiftMonth(first, 1), -1);
  return dates(first, end.getDate());
}

function renderMonth(year, month) {
  const monthDates = daysInMonth(year, month);
  const first = weekStart(monthDates[0]);
  const length = Math.ceil((((monthDates[0].getDay() + 6) % 7) + monthDates.length) / 7) * 7;
  const grid = node('div', 'month-grid');
  for (const day of weekdays) grid.append(node('span', 'month-weekday', day));
  let count = 0;
  for (const date of dates(first, length)) {
    const key = dayKey(date);
    const events = eventsFor(key, state);
    const outside = date.getMonth() !== month;
    if (!outside) count += events.length;
    const cell = button('month-cell', undefined, () => pick(date));
    cell.classList.toggle('outside', outside);
    cell.classList.toggle('is-today', key === today);
    cell.setAttribute('aria-label', `${fullDate(date)}，${events.length} 项日程`);
    cell.append(node('span', '', date.getDate()), dateDots(events));
    grid.append(cell);
  }
  showCount(count);
  calendarView.replaceChildren(grid);
}

function renderYear(year) {
  const grid = node('div', 'year-grid');
  let total = 0;
  for (let month = 0; month < 12; month += 1) {
    const monthDates = daysInMonth(year, month);
    const count = monthDates.reduce((sum, date) => sum + eventsFor(dayKey(date), state).length, 0);
    const control = button('year-month', undefined, () => pick(monthDates[0], 'month'));
    control.classList.toggle('is-today', today.slice(0, 7) === dayKey(monthDates[0]).slice(0, 7));
    control.append(node('strong', '', `${month + 1}月`), node('span', '', `${count} 项日程`));
    grid.append(control);
    total += count;
  }
  showCount(total);
  calendarView.replaceChildren(grid);
}

function formError(error) {
  element('event-error').textContent = error;
  element('event-error').hidden = !error;
}

function openEvent(event) {
  editing = event.id || null;
  training = event.reference || event.preview ? event : null;
  element('event-heading').textContent = editing ? '编辑日程' : '新建日程';
  element('delete-event').hidden = !editing;
  fields.title.value = event.title || '';
  fields.date.value = event.date;
  fields.start.value = timeText(event.start);
  fields.end.value = timeText(event.end % minutesPerDay);
  fields.tag.value = event.tag || 'group';
  fields.notes.value = event.notes || '';
  const reference = element('event-reference');
  reference.hidden = !event.reference;
  reference.href = event.reference || '#';
  formError('');
  eventDialog.showModal();
}

form.addEventListener('submit', async (event) => {
  event.preventDefault();
  const title = fields.title.value.trim();
  const date = fields.date.value;
  const start = timeValue(fields.start.value);
  const endTime = timeValue(fields.end.value);
  const end = endTime === 0 && start > 0 ? minutesPerDay : endTime;
  if (!title || !/^\d{4}-\d{2}-\d{2}$/.test(date) || end <= start) {
    formError('请填写标题和有效日期，结束时间需晚于开始时间。');
    return;
  }
  const id = editing || crypto.randomUUID();
  const notes = fields.notes.value.trim();
  const preview = training && notes === training.notes ? training.preview : '';
  const reference = training?.reference;
  if (!await storeEdit(id, { id, title, date, start, end, tag: fields.tag.value, notes, preview, reference })) return;
  eventDialog.close();
  selected = dateFromKey(date);
  renderCalendar({ minute: start });
  showToast('日程已保存');
});

element('delete-event').addEventListener('click', async () => {
  if (!editing || !window.confirm('删除这项日程？')) return;
  if (!await storeEdit(editing, null)) return;
  eventDialog.close();
  renderCalendar();
  showToast('日程已删除');
});

function newsMeta(article) {
  const meta = node('div', 'article-meta');
  meta.append(node('span', 'article-topic', article.topic), node('span', '', `${article.source} · ${shortDate(dateFromKey(article.date))}`));
  return meta;
}

function showArticle(article) {
  element('article-meta').replaceChildren(...newsMeta(article).children);
  element('article-title').textContent = article.title;
  element('article-intro').textContent = article.summary;
  const body = element('article-body');
  body.replaceChildren();
  for (const [title, content] of article.sections) body.append(node('h3', '', title), node('p', '', content));
  element('article-link').href = article.url;
  newsDialog.showModal();
}

function renderNews(articles) {
  const list = element('news-list');
  list.replaceChildren();
  for (const article of articles.slice(0, 3)) {
    const row = button('news-item', undefined, () => showArticle(article));
    const content = node('div', 'news-copy');
    content.append(newsMeta(article), node('strong', '', article.title), node('p', '', article.summary));
    const icon = node('span', 'arrow');
    icon.setAttribute('aria-hidden', 'true');
    row.append(content, icon);
    list.append(row);
  }
}

function updateNews() {
  const label = showCurated ? '论文精选' : feedStatus;
  element('news-status').textContent = ['AI 芯片与计算架构', label].filter(Boolean).join(' · ');
  element('toggle-news').setAttribute('aria-pressed', `${showCurated}`);
  renderNews(showCurated ? curatedNews : feedArticles);
}

async function refreshNews(manual = false) {
  const refresh = element('refresh-news');
  if (refresh.disabled) return;
  refresh.disabled = true;
  try {
    const response = await fetch(`/api/news${manual ? '?refresh=1' : ''}`, { signal: AbortSignal.timeout(16000) });
    if (!response.ok) throw new Error('News request failed');
    const { items, status } = await response.json();
    const articles = [...curatedNews, ...items.filter((item) => /^https:\/\//.test(item.url))];
    articles.sort((a, b) => b.date.localeCompare(a.date));
    feedArticles = articles.filter((article, index) => articles.findIndex((other) => other.url === article.url) === index);
    feedStatus = status === 'live' ? '来源更新' : status === 'cache' ? '上次更新的缓存' : '离线精选';
    if (manual) showToast(status === 'live' ? '已检查行业来源' : `已载入${feedStatus}`);
  } catch {
    feedStatus = feedArticles === curatedNews ? '离线精选' : '上次更新的缓存';
    if (manual) showToast('暂时无法连接行业来源');
  } finally {
    updateNews();
    refresh.disabled = false;
  }
}

for (const [id, label] of Object.entries(tags)) {
  const option = node('option', '', label);
  option.value = id;
  fields.tag.append(option);
  const legend = node('span');
  const dot = node('i');
  dot.dataset.tag = id;
  dot.setAttribute('aria-hidden', 'true');
  legend.append(dot, label);
  element('legend').append(legend);
}
for (const control of document.querySelectorAll('[data-close]')) control.addEventListener('click', () => control.closest('dialog').close());
for (const tab of document.querySelectorAll('[data-view]')) tab.addEventListener('click', () => pick(selected, tab.dataset.view));
element('previous').addEventListener('click', () => navigate(-1));
element('next').addEventListener('click', () => navigate(1));
element('today').addEventListener('click', () => pick(dateFromKey(today)));
element('new-event').addEventListener('click', () => openEvent({ date: dayKey(selected), start: 9 * 60, end: 9 * 60 + 30 }));
element('toggle-news').addEventListener('click', () => {
  showCurated = !showCurated;
  updateNews();
});
element('refresh-news').addEventListener('click', () => refreshNews(true));
addEventListener('storage', (event) => {
  if (event.key !== storageKey) return;
  state = loadCalendar();
  renderCalendar();
});

function tick() {
  const localDate = dayKey(new Date());
  if (localDate !== today && !eventDialog.open) {
    if (view === 'day' && dayKey(selected) === today) selected = dateFromKey(localDate);
    today = localDate;
    renderCalendar();
  }
  renderNowLine();
  fetch('/api/health', { cache: 'no-store' }).catch(() => {});
}

renderCalendar();
updateNews();
refreshNews();
setInterval(refreshNews, 60 * 60 * 1000);
setInterval(tick, 40 * 1000);
document.addEventListener('visibilitychange', () => { if (!document.hidden) tick(); });
