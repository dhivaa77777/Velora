/* Velora - js/lib/peoplemath.js (7.0.0): the plain maths of PEOPLE INFO (Settings > People info). No page, no network, no folder: text in, text out, so it can be
   tested on its own (tests/ui/tools.mjs).
     TYPES        the ten kinds of column
     parseTSV     what Excel puts on the clipboard (tab separated, "quoted cells" may hold new lines) -> rows of cells
     parseDate    many ways of writing a date -> yyyy-MM-dd, yyyy-MM, yyyy or MM-dd
     normalise    one pasted or typed value -> exactly what the laptop keeps for that type (or null when it does not fit)
     guessType    looks at a pasted column (its heading and its values) and says which type it most likely is - a small set of rules, no model, nothing leaves
     planSheet    a whole pasted sheet -> which columns to make, which person each row is, which cells to set
     planBlock    a block pasted into the grid at one cell -> the cells to set
     toTSV        the table as text to paste back into Excel
   A "person" here is whatever the gallery lists from the open folder (a person, a group, a trip ...): nothing is specific to any kind of person. */

export const TYPES = [
  ['text', 'Text', 'A short line of words'],
  ['longtext', 'Long text', 'Notes over several lines'],
  ['date', 'Date', 'A day, a month or just a year'],
  ['number', 'Number', 'Height, count, age ...'],
  ['choice', 'Choice', 'One from a list (a group, a country ...)'],
  ['tags', 'Tags', 'Several from a list (roles, hobbies ...)'],
  ['yesno', 'Yes / No', 'A tick'],
  ['rating', 'Rating', 'One to five stars'],
  ['link', 'Link', 'A web address, shown as text'],
  ['colour', 'Colour', 'A colour']
];
export const typeName = id => (TYPES.find(t => t[0] === id) || [id, id])[1];
export const MAX = { text: 200, longtext: 2000, option: 60, tag: 40, tags: 20, name: 40, columns: 40 };

/** Excel / Sheets clipboard text -> rows of cells. Handles "quoted ""cells""" that contain tabs or new lines. */
export function parseTSV(text) {
  const rows = []; let row = [], cell = '', q = false;
  const s = String(text == null ? '' : text).replace(/\r\n?/g, '\n');
  for (let i = 0; i < s.length; i++) {
    const c = s[i];
    if (q) {
      if (c === '"') { if (s[i + 1] === '"') { cell += '"'; i++; } else q = false; } else cell += c;
    } else if (c === '"' && cell === '') q = true;
    else if (c === '\t') { row.push(cell); cell = ''; }
    else if (c === '\n') { row.push(cell); rows.push(row); row = []; cell = ''; }
    else cell += c;
  }
  if (cell !== '' || row.length) { row.push(cell); rows.push(row); }
  while (rows.length && rows[rows.length - 1].every(x => x === '')) rows.pop();      // Excel ends a copy with an empty line
  return rows;
}

/** The table as tab separated text (people in the order given), for pasting back into Excel. */
export function toTSV(table, people) {
  // Excel would run a cell that starts with = + @ (or - and a letter) as a formula: such a cell is written with a leading ' so it stays plain text
  const safe = v => /^[=+@\t\r]/.test(v) || /^-(?![\d.])/.test(v) ? "'" + v : v;
  const q = raw => { const v = safe(String(raw)); return /[\t\n"]/.test(v) ? '"' + v.replace(/"/g, '""') + '"' : v; };
  const cols = table.columns, out = [['Name', ...cols.map(c => c.name)].map(q).join('\t')];
  for (const who of people) { const r = table.rows[who] || {}; out.push([who, ...cols.map(c => r[c.id] == null ? '' : shown(c, r[c.id]))].map(q).join('\t')); }
  return out.join('\n');
}
const shown = (c, v) => c.type === 'tags' ? v.split('|').join(', ') : c.type === 'yesno' ? (v === '1' ? 'Yes' : 'No') : c.type === 'date' ? showDash(v) : v;

/* ---------------------------------------------------------------- dates */
const MONTHS = { jan: 1, january: 1, feb: 2, february: 2, mar: 3, march: 3, apr: 4, april: 4, may: 5, jun: 6, june: 6, jul: 7, july: 7, aug: 8, august: 8, sep: 9, sept: 9, september: 9, oct: 10, october: 10, nov: 11, november: 11, dec: 12, december: 12 };
const dim = (y, m) => [31, (y % 4 === 0 && (y % 100 !== 0 || y % 400 === 0)) ? 29 : 28, 31, 30, 31, 30, 31, 31, 30, 31, 30, 31][m - 1];
const p2 = n => String(n).padStart(2, '0');
const okYear = y => y >= 1000 && y <= 2200;

/** A stored date the way the owner reads and types it: dd-mm-yyyy (a month and year: mm-yyyy; a birthday without its year: dd-mm; a year: yyyy). '' when there is none. */
export function showDash(iso) {
  const s = String(iso == null ? '' : iso);
  let m;
  if ((m = /^(\d{4})-(\d{2})-(\d{2})$/.exec(s))) return m[3] + '-' + m[2] + '-' + m[1];
  if ((m = /^(\d{4})-(\d{2})$/.exec(s))) return m[2] + '-' + m[1];
  if ((m = /^(\d{2})-(\d{2})$/.exec(s))) return m[2] + '-' + m[1];
  return s;
}

/** Many ways to write a date -> { iso: 'yyyy-MM-dd' | 'yyyy-MM' | 'yyyy' | 'MM-dd', ambiguous } or null. dayFirst decides 03/04/2001 (3 April when true). */
export function parseDate(raw, dayFirst = true) {
  let s = String(raw == null ? '' : raw).trim().replace(/(\d)(st|nd|rd|th)\b/i, '$1').replace(/\s+/g, ' ');
  if (!s) return null;
  let m, y, mo, d, amb = false;
  const ymd = (yy, mm, dd) => okYear(yy) && mm >= 1 && mm <= 12 && dd >= 1 && dd <= dim(yy, mm) ? { iso: yy + '-' + p2(mm) + '-' + p2(dd), ambiguous: amb } : null;
  if ((m = /^(\d{4})$/.exec(s))) return okYear(+m[1]) ? { iso: m[1], ambiguous: false } : null;
  if ((m = /^(\d{4})[-/.](\d{1,2})$/.exec(s))) return okYear(+m[1]) && +m[2] >= 1 && +m[2] <= 12 ? { iso: m[1] + '-' + p2(+m[2]), ambiguous: false } : null;
  if ((m = /^(\d{4})[-/.](\d{1,2})[-/.](\d{1,2})$/.exec(s))) return ymd(+m[1], +m[2], +m[3]);
  if ((m = /^(\d{1,2})[-/.](\d{1,2})[-/.](\d{4})$/.exec(s))) {
    const a = +m[1], b = +m[2]; y = +m[3];
    if (a > 12) { d = a; mo = b; } else if (b > 12) { mo = a; d = b; } else { amb = a !== b; if (dayFirst) { d = a; mo = b; } else { mo = a; d = b; } }
    return ymd(y, mo, d);
  }
  if ((m = /^(\d{1,2})[-/.](\d{1,2})$/.exec(s))) {                              // no year: a birthday
    const a = +m[1], b = +m[2];
    if (a > 12) { d = a; mo = b; } else if (b > 12) { mo = a; d = b; } else { amb = a !== b; if (dayFirst) { d = a; mo = b; } else { mo = a; d = b; } }
    return mo >= 1 && mo <= 12 && d >= 1 && d <= dim(2024, mo) ? { iso: p2(mo) + '-' + p2(d), ambiguous: amb } : null;
  }
  if ((m = /^(\d{1,2}) ([A-Za-z]{3,9})\.?,? (\d{4})$/.exec(s)) && MONTHS[m[2].toLowerCase()]) return ymd(+m[3], MONTHS[m[2].toLowerCase()], +m[1]);
  if ((m = /^([A-Za-z]{3,9})\.? (\d{1,2}),? (\d{4})$/.exec(s)) && MONTHS[m[1].toLowerCase()]) return ymd(+m[3], MONTHS[m[1].toLowerCase()], +m[2]);
  if ((m = /^([A-Za-z]{3,9})\.?,? (\d{4})$/.exec(s)) && MONTHS[m[1].toLowerCase()]) return okYear(+m[2]) ? { iso: m[2] + '-' + p2(MONTHS[m[1].toLowerCase()]), ambiguous: false } : null;
  if ((m = /^(\d{1,2}) ([A-Za-z]{3,9})\.?$/.exec(s)) && MONTHS[m[2].toLowerCase()]) { mo = MONTHS[m[2].toLowerCase()]; d = +m[1]; return d >= 1 && d <= dim(2024, mo) ? { iso: p2(mo) + '-' + p2(d), ambiguous: false } : null; }
  if ((m = /^([A-Za-z]{3,9})\.? (\d{1,2})$/.exec(s)) && MONTHS[m[1].toLowerCase()]) { mo = MONTHS[m[1].toLowerCase()]; d = +m[2]; return d >= 1 && d <= dim(2024, mo) ? { iso: p2(mo) + '-' + p2(d), ambiguous: false } : null; }
  return null;
}

/* ---------------------------------------------------------------- values */
const YES = new Set(['yes', 'y', 'true', 't', '1', 'x', '✓', '✔', 'ok', 'on']), NO = new Set(['no', 'n', 'false', 'f', '0', '-', '✗', '✘', 'off']);
const COLOURS = { red: '#e53935', orange: '#fb8c00', yellow: '#fdd835', green: '#43a047', blue: '#1e88e5', purple: '#8e24aa', pink: '#ec407a', black: '#000000', white: '#ffffff', grey: '#9e9e9e', gray: '#9e9e9e', brown: '#6d4c41', teal: '#00897b', cyan: '#00acc1' };

/** One value -> what the laptop keeps for this type. '' = empty (clears the cell), null = does not fit. opts: { dayFirst } */
export function normalise(type, raw, opts = {}) {
  let v = String(raw == null ? '' : raw).trim().replace(/^'(?=[=+@-])/, '');                      // the leading ' that Copy as text adds to stay safe in Excel is not part of the value
  if (v === '') return '';
  switch (type) {
    case 'text': v = v.replace(/[\r\n\t]+/g, ' ').replace(/ {2,}/g, ' ').trim(); return v.length <= MAX.text ? v : null;
    case 'longtext': v = v.replace(/\r\n?/g, '\n'); return v.length <= MAX.longtext ? v : null;
    case 'date': { const d = parseDate(v, opts.dayFirst !== false); return d ? d.iso : null; }
    case 'number': {
      v = v.replace(/[\s ₹$€£%]/g, '');
      const lastDot = v.lastIndexOf('.'), lastComma = v.lastIndexOf(',');
      if (lastDot >= 0 && lastComma >= 0) v = lastComma > lastDot ? v.replace(/\./g, '').replace(',', '.') : v.replace(/,/g, '');
      else if (lastComma >= 0) v = /^-?\d{1,3}(,\d{3})+$/.test(v) || /^-?\d{1,2}(,\d{2})+,\d{3}$/.test(v) ? v.replace(/,/g, '') : v.replace(',', '.');   // 1,234 and 1,20,000 are thousands; 170,5 is a decimal comma
      const n = Number(v);
      return v !== '' && /^-?\d*\.?\d+(e[-+]?\d+)?$/i.test(v) && isFinite(n) && Math.abs(n) <= 1e15 ? String(+n.toFixed(10)) : null;
    }
    case 'yesno': { const k = v.toLowerCase(); return YES.has(k) ? '1' : NO.has(k) ? '0' : null; }
    case 'rating': {
      if (/^[★⭐]+☆*$/.test(v)) { const n = [...v].filter(c => c === '★' || c === '⭐').length; return n >= 1 && n <= 5 ? String(n) : null; }
      const m = /^([1-5])(?:\s*\/\s*5)?$/.exec(v); return m ? m[1] : null;
    }
    case 'colour': {
      const k = v.toLowerCase();
      if (COLOURS[k]) return COLOURS[k];
      let m = /^#?([0-9a-f]{6})$/i.exec(v); if (m) return '#' + m[1].toLowerCase();
      m = /^#?([0-9a-f])([0-9a-f])([0-9a-f])$/i.exec(v); return m ? ('#' + m[1] + m[1] + m[2] + m[2] + m[3] + m[3]).toLowerCase() : null;
    }
    case 'link': { if (/^www\./i.test(v)) v = 'https://' + v; return /^https?:\/\/\S+$/i.test(v) && v.length <= 300 ? v : null; }
    case 'choice': v = v.replace(/[\r\n\t]+/g, ' ').replace(/ {2,}/g, ' ').trim(); return v.length <= MAX.option ? v : null;
    case 'tags': {
      const parts = v.split(/[,;|\n/]+/).map(x => x.trim()).filter(Boolean), seen = new Set(), out = [];
      for (const t of parts) { const k = t.toLowerCase(); if (t.length > MAX.tag) return null; if (!seen.has(k)) { seen.add(k); out.push(t); } }
      return out.length && out.length <= MAX.tags ? out.join('|') : (out.length ? null : '');
    }
  }
  return null;
}

/* ---------------------------------------------------------------- guessing the type of a pasted column */
const HEAD = [
  [/rating|stars?|score|rank/i, 'rating'], [/colou?r/i, 'colour'], [/link|url|website|web ?page|page|insta|twitter|youtube/i, 'link'],
  [/birth|born on|dob|debut|since|formed|founded|anniversary|date|joined|released/i, 'date'], [/height|weight|age|number|count|no\.?$|size|cm$|kg$|members?$/i, 'number'],
  [/^(is|has|active|still|met|favou?rite|yes)/i, 'yesno'], [/note|about|bio|description|comment|remarks?|story/i, 'longtext'], [/tags?|roles?|skills?|hobbies|genres?|positions?/i, 'tags']
];
/** Which type does this column look like? header = the heading text ('' when none), values = the cells. Returns { type, options, dayFirst, ambiguous }. */
export function guessType(header, values) {
  const vals = values.map(v => String(v == null ? '' : v).trim()).filter(Boolean), n = vals.length;
  const hint = (HEAD.find(h => h[0].test(header || '')) || [])[1];
  const res = (type, options = [], extra = {}) => ({ type, options, dayFirst: true, ambiguous: false, ...extra });
  if (!n) return res(hint && ['date', 'number', 'yesno', 'rating', 'link', 'colour', 'longtext', 'tags'].includes(hint) ? hint : 'text');
  const frac = fn => vals.filter(fn).length / n;
  // dates: decide the order (day first / month first) from any date that is only possible one way
  const dateFor = df => vals.map(v => parseDate(v, df));
  let dayFirst = true, asDates = dateFor(true);
  const firstOnly = vals.filter(v => /^(\d{1,2})[-/.](\d{1,2})/.test(v)).map(v => v.match(/^(\d{1,2})[-/.](\d{1,2})/));
  if (firstOnly.some(m => +m[2] > 12 && +m[1] <= 12)) { dayFirst = false; asDates = dateFor(false); }
  const dateShare = asDates.filter(Boolean).length / n;
  const yearsOnly = frac(v => /^\d{4}$/.test(v) && okYear(+v)) === 1;
  if (dateShare >= .8 && (!yearsOnly || hint === 'date')) return res('date', [], { dayFirst, ambiguous: asDates.some(d => d && d.ambiguous) });
  if (frac(v => normalise('yesno', v) !== null) === 1 && new Set(vals.map(v => v.toLowerCase())).size <= 4) return res('yesno');
  if (frac(v => /^#?[0-9a-f]{6}$/i.test(v) && /#|[a-f]/i.test(v)) === 1 || frac(v => !!COLOURS[v.toLowerCase()]) === 1) return res('colour');
  if (frac(v => /^(https?:\/\/|www\.)\S+$/i.test(v)) >= .8) return res('link');
  if (frac(v => /^[★⭐]+☆*$/.test(v) || /^[1-5]\s*\/\s*5$/.test(v)) === 1 || (hint === 'rating' && frac(v => /^[1-5]$/.test(v)) === 1)) return res('rating');
  if (frac(v => normalise('number', v) !== null && /\d/.test(v)) === 1) return res('number');
  if (vals.some(v => v.length > 100 || /\n/.test(v))) return res('longtext');
  // a short list of repeated words = a choice; words joined by commas / slashes that repeat = tags
  const distinct = [...new Set(vals.map(v => v.toLowerCase()))];
  const shortAll = vals.every(v => v.length <= 30);
  const sep = vals.filter(v => /[,;|/]/.test(v)).length;
  if (shortAll && sep / n >= .3) {
    const parts = vals.flatMap(v => v.split(/[,;|/]+/).map(x => x.trim()).filter(Boolean));
    const dp = [...new Set(parts.map(x => x.toLowerCase()))];
    if (dp.length <= 40 && dp.length <= parts.length * .7) return res('tags', pretty(parts));
  }
  if (shortAll && n >= 3 && distinct.length <= 30 && distinct.length <= n * .6) return res('choice', pretty(vals));
  if (hint === 'tags' && shortAll) return res('tags', []);
  if (hint === 'longtext') return res('longtext');
  return res('text');
}
const pretty = list => { const seen = new Map(); for (const v of list) { const k = v.toLowerCase(); if (!seen.has(k)) seen.set(k, v); } return [...seen.values()].slice(0, 200); };

/* ---------------------------------------------------------------- matching people and planning a paste */
/** A name made comparable: no accents, no case, only letters and numbers (Hangul, Kanji ... are kept). */
export const nameKey = s => String(s == null ? '' : s).normalize('NFKD').replace(/[̀-ͯ]/g, '').toLowerCase().replace(/[^\p{L}\p{N}]+/gu, ' ').trim();

/** A pasted block into the grid at (row, col): cols = the columns from the one clicked, rows = the people from the one clicked. Returns { cells, rejected, ignored }. */
export function planBlock(grid, rows, cols, opts = {}) {
  const cells = []; let rejected = 0, ignored = 0;
  grid.forEach((line, r) => line.forEach((v, c) => {
    const who = rows[r], col = cols[c];
    if (!who || !col) { if (String(v).trim() !== '') ignored++; return; }
    if (col.id === '_on') { const k = normalise('yesno', v); if (k === null) { if (String(v).trim() !== '') rejected++; } else if (String(v).trim() !== '') cells.push({ who, col: '_on', value: k }); return; }
    const val = normalise(col.type, v, opts);
    if (val === null) { rejected++; return; }
    cells.push({ who, col: col.id, value: val, type: col.type });
  }));
  return { cells, rejected, ignored };
}

/** A whole pasted sheet. table = { columns, ... } as the laptop sent it, people = the names the gallery lists. opts: { header: true|false|undefined (auto), dayFirst }.
    Returns { header, nameCol, columns: [{ src, header, existing, type, options, dayFirst, ambiguous }], cells: [{ who, col (existing id or 'new:<index>'), value }],
    unmatched: [names], matched, rejected } or { error }. */
export function planSheet(grid, table, people, opts = {}) {
  const rows = grid.filter(r => r.some(x => String(x).trim() !== ''));
  if (!rows.length) return { error: 'Nothing was pasted.' };
  const want = new Map(people.map(p => [nameKey(p), p]));
  const width = Math.max(...rows.map(r => r.length));
  // the name column: the one whose cells match the most people
  let nameCol = -1, best = 0;
  for (let c = 0; c < width; c++) { const hit = rows.filter(r => want.has(nameKey(r[c]))).length; if (hit > best) { best = hit; nameCol = c; } }
  if (nameCol < 0) return { error: 'None of the names matched the people in this folder. The first column (or any column) should hold their names.' };
  const first = rows[0], firstIsName = want.has(nameKey(first[nameCol]));
  const header = opts.header === undefined ? !firstIsName : !!opts.header;
  const body = header ? rows.slice(1) : rows;
  const names = header ? first : [];
  const existingBy = new Map(table.columns.map(c => [nameKey(c.name), c]));
  const columns = []; const srcCols = [];
  for (let c = 0; c < width; c++) {
    if (c === nameCol) continue;
    const head = header ? String(names[c] == null ? '' : names[c]).trim() : '';
    const vals = body.map(r => r[c]);
    if (!vals.some(v => String(v == null ? '' : v).trim() !== '') && !head) continue;       // an empty column
    const ex = head ? existingBy.get(nameKey(head)) : null;
    if (ex) columns.push({ src: c, header: head, existing: ex.id, type: ex.type, options: [], dayFirst: opts.dayFirst !== false, ambiguous: false });
    else { const g = guessType(head, vals); columns.push({ src: c, header: head || 'Column ' + (columns.length + 1), existing: null, type: g.type, options: g.options, dayFirst: opts.dayFirst !== undefined ? opts.dayFirst : g.dayFirst, ambiguous: g.ambiguous }); }
    srcCols.push(c);
  }
  const out = finishSheet(body, nameCol, columns, want, opts);
  out.header = header; out.body = body; out.want = want;
  return out;
}

/** Builds the cells of a sheet plan (again) once the owner has changed a column's type or the date order. */
export function finishSheet(body, nameCol, columns, want, opts = {}) {
  const cells = [], unmatched = []; let rejected = 0, matched = 0;
  for (const r of body) {
    const nm = String(r[nameCol] == null ? '' : r[nameCol]).trim(); if (!nm) continue;
    const who = want.get(nameKey(nm));
    if (!who) { if (!unmatched.includes(nm)) unmatched.push(nm); continue; }
    matched++;
    columns.forEach((col, i) => {
      if (col.skip) return;
      const v = normalise(col.type, r[col.src], { dayFirst: col.dayFirst });
      if (v === null) { rejected++; return; }
      if (v === '') return;
      cells.push({ who, col: col.existing || 'new:' + i, value: v });
    });
  }
  return { columns, cells, unmatched, matched, rejected, nameCol };
}
