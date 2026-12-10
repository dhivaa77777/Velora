/* Velora - js/gallery/boards.js (6.1): BOARDS. Named collections that cross people and folders ("Trip 2025", "Best of the year", "For the album").
   A photo lives in its person's folder and in Favourites - a board is a third, free kind of place. A board is only a NAME written on photos
   (a mark in the folder's .velora, like a tag), so nothing is copied or moved and removing a board removes only the name. A photo can be on
   up to ten boards. You can add photos from the viewer (Boards button), from the selection basket, or from a Sketch search / Best shot result
   via the basket. Behind the Settings switch "Boards". Contact Sheet photos never join a board. Board names stay in this page - never in an address. */
import { h, icon } from '../core/dom.js';
import { onLeave } from '../core/router.js';
import { count, img, reduced } from './fx.js';
import { featOn } from '../core/features.js';
import { toast, confirm, choose, input } from '../core/ui.js';
import { basket } from './filters.js';
import * as K from './marks.js';

/** Asks which board these photos join (an existing one, or a new name) and adds them. Used by the viewer and the basket. */
export async function addDialog(photos) {
  const list = photos.filter(K.markable);
  if (!list.length) { toast('Photos from the Contact Sheet cannot join a board.', true); return false; }
  const boards = K.allBoards();
  let name = null;
  if (boards.length) {
    const v = await choose({ title: 'Add to a board', text: list.length === 1 ? 'Choose a board for this photo.' : 'Choose a board for these ' + list.length + ' photos.',
      options: [...boards.slice(0, 12).map(([n, c]) => ({ value: 'b:' + n, label: n, hint: count(c) + (c === 1 ? ' photo' : ' photos'), icon: 'basket' })), { value: '+', label: 'New board…', icon: 'plus' }] });
    if (v == null) return false;
    name = v === '+' ? null : v.slice(2);
  }
  if (name == null) { name = await input({ title: 'New board', text: 'A short name, for example “Trip 2025”.', label: 'Board name', ok: 'Create', max: 32 }); if (!name) return false; }
  try { await K.addToBoard(list, name); toast('Added ' + count(list.length) + (list.length === 1 ? ' photo' : ' photos') + ' to “' + name + '”.'); return true; }
  catch (e) { toast(e && /many/.test(e.message || '') ? 'A photo can be on ten boards at most.' : (e && e.message) || 'It could not be saved.', true); return false; }
}

let current = null;                                     // the board that is open (kept while you move around; not in the address)
let wanted = '';                                        // the Beat reel is told which board to take (kept out of the address on purpose)
export const takeWanted = () => { const w = wanted; wanted = ''; return w; };

const hue = s => { let n = 7; for (const c of s) n = (n * 31 + c.charCodeAt(0)) % 360; return n; };
const plural = n => count(n) + (n === 1 ? ' photo' : ' photos');

/** A little collage of up to four photos: one photo fills the frame, two sit side by side, three or four make a mosaic. */
function mosaic(list, eager) {
  const n = Math.min(4, list.length), box = h('div.bd-mosaic.m' + n);
  for (let i = 0; i < n; i++) box.append(img('t', list[i], '', eager));
  if (!n) box.append(h('span.bd-none', icon('basket')));
  return box;
}

export function page(root, _arg, ctx) {
  ctx.list = [];
  let quiet = false, filter = '';
  const body = h('div.bd-body');
  root.append(h('header.g-head', h('div', h('div.kicker', 'Photo tools'), h('h1', 'Boards'), h('p.muted', 'Your own collections across people and folders. A board is only a name on photos - nothing is copied or moved.'))), body);
  const off = K.onMarks(kind => { if (kind === 'b' && !quiet) draw(); });
  onLeave(off);
  const bk = basket.on(() => { if (!document.activeElement || !document.activeElement.closest || !document.activeElement.closest('.bd-search')) draw(); }); onLeave(bk);
  const keys = e => { if (current && e.key === 'Escape' && !document.querySelector('.scrim, .viewer') && !/input|select|textarea/i.test((e.target && e.target.tagName) || '')) { current = null; draw(); } };
  addEventListener('keydown', keys); onLeave(() => removeEventListener('keydown', keys));
  draw();

  const fail = (e, d) => toast((e && e.message) || d, true);

  function draw() {
    body.replaceChildren();
    if (current && K.boardPhotos(current).length) return drawBoard(current);
    current = null; ctx.list = [];
    const boards = K.allBoards(), picked = basket.size();
    body.append(h('div.row.bd-bar',
      h('button.btn.sm', { type: 'button', disabled: !picked || null, onclick: async () => { if (await addDialog(basket.photos())) basket.clear(); } }, icon('plus'), picked ? 'New board from the ' + count(picked) + ' picked' : 'New board from picked photos'),
      boards.length > 6 ? h('input.bd-search', { type: 'search', placeholder: 'Find a board', 'aria-label': 'Find a board', value: filter, oninput: e => { filter = e.target.value; list(); } }) : null,
      h('span.grow'),
      picked ? null : h('span.small.muted', 'Pick photos with “Select several” (press and hold, or Ctrl-click), or press Boards in the viewer.')));
    if (!boards.length) {
      body.append(h('section.card.empty.bd-empty.tool-in', h('div.bd-art', h('i'), h('i'), h('i'), icon('basket')), h('h2', 'No boards yet'),
        h('p', 'Open a photo and press Boards, or pick several photos and press “New board from picked photos”. A photo can sit on up to ten boards.')));
      return;
    }
    const grid = h('div.bd-grid'); body.append(grid);
    function list() {
      grid.replaceChildren();
      const f = filter.trim().toLowerCase(), shown = boards.filter(([n]) => !f || n.toLowerCase().includes(f));
      if (!shown.length) grid.append(h('p.muted', 'No board has that name.'));
      shown.forEach(([name, n], i) => {
        const photos = K.boardPhotos(name);
        grid.append(h('button.card.bd-card.tool-in', { type: 'button', style: { '--i': Math.min(i, 14), '--hue': hue(name) }, 'aria-label': 'Open board ' + name + ', ' + plural(n), onclick: () => { current = name; draw(); } },
          mosaic(photos, i < 6), h('div.bd-info', h('b', name), h('span.small.muted', plural(n)))));
      });
    }
    list();
  }

  function drawBoard(name) {
    const list = K.boardPhotos(name); ctx.list = list;
    const picked = basket.size(), others = K.allBoards().filter(([n]) => n !== name);
    const sub = h('span.small.muted', plural(list.length));
    const upd = () => { sub.textContent = plural(list.length); };
    const act = (label, ic, fn, cls = 'btn.sm.ghost', extra) => h('button.' + cls, Object.assign({ type: 'button', onclick: fn }, extra || {}), ic ? icon(ic) : null, label);
    body.append(h('section.bd-hero.tool-in', { style: { '--hue': hue(name) } }, mosaic(list, true),
      h('div.bd-herotext', h('button.btn.sm.ghost', { type: 'button', onclick: () => { current = null; draw(); } }, icon('close'), 'All boards'), h('h2.bd-title', name), sub,
        h('div.row.bd-acts',
          act('Play', 'play', () => { window.__veloraBasket = list.slice(); location.hash = '#/gallery/reel/basket'; }, 'btn.sm.primary'),
          featOn('beatreel') ? act('Beat reel', 'music', () => { wanted = 'b:' + name; location.hash = '#/gallery/beatreel'; }, 'btn.sm') : null,
          act(picked ? 'Add the ' + count(picked) + ' picked' : 'Add picked', 'plus', async () => { try { await K.addToBoard(basket.photos(), name); toast('Added the picked photos to “' + name + '”.'); basket.clear(); } catch (e) { fail(e, 'It could not be saved.'); } }, 'btn.sm.ghost', { disabled: !picked || null, title: 'Add the photos you picked with Select several' }),
          act('Rename', null, async () => { const to = await input({ title: 'Rename this board', label: 'Board name', value: name, ok: 'Rename', max: 32 }); if (!to) return; try { if (await K.renameBoard(name, to)) current = to.slice(0, 32); } catch (e) { fail(e, 'It could not be renamed.'); } draw(); }),
          others.length ? act('Merge into…', null, async () => {
            const v = await choose({ title: 'Merge “' + name + '” into', text: 'Its photos join the other board and this name goes away.', options: others.slice(0, 12).map(([n, c]) => ({ value: 'b:' + n, label: n, hint: plural(c), icon: 'basket' })) });
            if (v == null) return; try { await K.renameBoard(name, v.slice(2)); current = v.slice(2); toast('Merged into “' + v.slice(2) + '”.'); } catch (e) { fail(e, 'It could not be merged (a photo can be on ten boards at most).'); } draw();
          }) : null,
          act('Remove board', null, async () => {
            if (!(await confirm({ title: 'Remove the board “' + name + '”?', text: 'Only the board name is removed. Every photo stays exactly where it is.', ok: 'Remove board', danger: true }))) return;
            const was = list.slice();
            try { await K.deleteBoard(name); current = null; undoBar(name, was); } catch (e) { fail(e, 'It could not be removed.'); }
            draw();
          })))));
    const grid = h('div.bd-photos'); body.append(grid);
    list.forEach((p, i) => {
      const cell = h('div.bd-cell.tool-in', { style: { '--i': Math.min(i, 20) } },
        h('button.bd-pic', { type: 'button', 'aria-label': 'Open photo ' + (i + 1) + ' of ' + name, onclick: e => ctx.open(list, list.indexOf(p), e.currentTarget) }, img('t', p, '', i < 16)),
        h('button.bd-x', { type: 'button', title: 'Take off this board', 'aria-label': 'Take off this board', onclick: async () => {
          quiet = true;
          try {
            await K.removeFromBoard([p], name);
            const at = list.indexOf(p); if (at >= 0) list.splice(at, 1);
            cell.classList.add('gone'); setTimeout(() => cell.remove(), reduced() ? 0 : 280); upd();
            toast('Taken off “' + name + '”.');
            if (!list.length) setTimeout(() => { quiet = false; current = null; draw(); }, 320);
          } catch (e) { fail(e, 'It could not be saved.'); }
          quiet = false;
        } }, icon('close')));
      grid.append(cell);
    });
  }
}

/** After removing a whole board, a small bar on the page for a few seconds that puts it back. */
function undoBar(name, photos) {
  const bar = h('div.bd-undo.tool-in', h('span', 'Board “' + name + '” removed.'), h('button.btn.sm', { type: 'button', onclick: async () => { bar.remove(); try { await K.addToBoard(photos, name); toast('Board “' + name + '” is back.'); } catch (e) { toast((e && e.message) || 'It could not be restored.', true); } } }, icon('undo'), 'Undo'));
  document.body.append(bar); setTimeout(() => bar.remove(), 9000);
  const gone = () => { bar.remove(); removeEventListener('hashchange', gone); }; addEventListener('hashchange', gone);
}
