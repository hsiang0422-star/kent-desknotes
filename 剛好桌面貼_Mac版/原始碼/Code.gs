/**
 * 剛好桌面貼：Google 行事曆連線程式
 * Made by 阿剛老師 https://kentxchang.blogspot.tw （創用 CC BY-NC-SA 3.0 台灣）
 *
 * 把全部內容貼到 Apps Script，部署成「網頁應用程式」：
 *   執行身分：我　　誰可以存取：所有人
 * 部署後的網址等於行事曆的鑰匙，請不要給別人。
 */
var VERSION = 1;

function doGet() {
  return ContentService.createTextOutput('連線程式已經部署成功。請複製這個網址，貼到「剛好桌面貼」。');
}

function doPost(e) {
  var result;
  try {
    var q = JSON.parse(e.postData.contents);
    var actions = { sync: sync_, add: add_, update: update_, remove: remove_ };
    if (!Object.prototype.hasOwnProperty.call(actions, q.action)) fail_('version', '連線程式的版本太舊，請重新貼上程式碼並部署新版本。');
    result = { ok: true, version: VERSION, data: actions[q.action](q) || null };
  } catch (err) {
    result = { ok: false, version: VERSION, code: err.code || 'error', message: String(err.message || err) };
  }
  return ContentService.createTextOutput(JSON.stringify(result)).setMimeType(ContentService.MimeType.JSON);
}

function fail_(code, message) { var e = new Error(message); e.code = code; throw e; }

/** 讀取行事曆清單，以及指定期間的活動。 */
function sync_(q) {
  var hidden = q.hidden || [], from = new Date(q.from), to = new Date(q.to), out = { calendars: [], events: [], failed: [] };
  CalendarApp.getAllCalendars().forEach(function (c) {
    var id = c.getId(), name = c.getName(), mine = c.isOwnedByMe();
    out.calendars.push({ id: id, name: name, color: c.getColor(), write: mine, primary: c.isMyPrimaryCalendar() });
    if (hidden.indexOf(id) >= 0) return;
    try {
      c.getEvents(from, to).forEach(function (v) { var x = read_(v, id); if (x) out.events.push(x); });
    } catch (err) { out.failed.push(id); }
  });
  return out;
}

function read_(v, calendarId) {
  var type = '';
  try { type = String(v.getEventType()); } catch (err) { }
  if (type === 'WORKING_LOCATION') return null;
  var allDay = v.isAllDayEvent(), guests = false;
  try { guests = v.getGuestList().length > 0; } catch (err) { }
  return {
    id: v.getId(), calendar: calendarId, title: v.getTitle() || '', place: v.getLocation() || '', notes: v.getDescription() || '',
    allDay: allDay, start: allDay ? day_(v.getAllDayStartDate()) : v.getStartTime().getTime(), end: allDay ? day_(v.getAllDayEndDate()) : v.getEndTime().getTime(),
    series: v.isRecurringEvent(), stamp: v.getLastUpdated().getTime(), guests: guests, locked: type === 'BIRTHDAY' || type === 'FROM_GMAIL'
  };
}

function add_(q) {
  var c = calendar_(q.calendar), n = q.event, options = { location: n.place, description: n.notes };
  if (n.allDay) fixDays_(c.createAllDayEvent(n.title, date_(n.start), date_(n.end), options), n);
  else c.createEvent(n.title, new Date(n.start), new Date(n.end), options);
}

/** q.changes 只包含有改變的欄位。 */
function update_(q) {
  var v = find_(q), n = q.changes, target = v;
  if (q.series) {
    if ('start' in n) fail_('series', '修改整個系列時不能改日期或時間。');
    target = v.getEventSeries();
  }
  if ('title' in n) target.setTitle(n.title);
  if ('place' in n) target.setLocation(n.place);
  if ('notes' in n) target.setDescription(n.notes);
  if ('start' in n) {
    if (n.allDay) { v.setAllDayDates(date_(n.start), date_(n.end)); fixDays_(v, n); }
    else v.setTime(new Date(n.start), new Date(n.end));
  }
}

function remove_(q) {
  var v = find_(q);
  if (q.series) v.getEventSeries().deleteEventSeries(); else v.deleteEvent();
}

function calendar_(id) { return CalendarApp.getCalendarById(id) || fail_('gone', '找不到這個行事曆。'); }

/** 重複活動每一次的 ID 都相同，所以用 ID 加上開始時間找出那一次。 */
function find_(q) {
  var o = q.event, a = o.allDay ? date_(o.start) : new Date(o.start), b = o.allDay ? date_(o.end) : new Date(o.end);
  var list = calendar_(q.calendar).getEvents(new Date(a.getTime() - 60000), new Date(b.getTime() + 60000)).filter(function (v) {
    if (v.getId() !== o.id || v.isAllDayEvent() !== o.allDay) return false;
    return o.allDay ? day_(v.getAllDayStartDate()) === o.start : v.getStartTime().getTime() === o.start;
  });
  if (!list.length) fail_('gone', '找不到這個活動，可能已經在別的地方修改或刪除。');
  if (list[0].getLastUpdated().getTime() !== o.stamp) fail_('changed', '這個活動剛剛在別的地方被修改過。');
  return list[0];
}

/** 確認全天活動的最後一天和要求的相同，不同就補正。 */
function fixDays_(v, n) {
  if (day_(v.getAllDayEndDate()) === n.end) return;
  var next = date_(n.end); next.setDate(next.getDate() + 1);
  v.setAllDayDates(date_(n.start), next);
}

function date_(s) { var p = s.split('-'); return new Date(+p[0], p[1] - 1, +p[2]); }
function day_(d) { return d.getFullYear() + '-' + ('0' + (d.getMonth() + 1)).slice(-2) + '-' + ('0' + d.getDate()).slice(-2); }
