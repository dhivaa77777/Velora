/* Velora - views/settings/songs.js (6.4): the Settings topic MY SONGS. Laptop only: the songs folders can be chosen on the PC alone.
   You choose one or more folders on this PC (a native Velora window, never the page, picks them); their songs join Velora's music player and
   the Beat reel next to the music Velora writes itself, which stays as it is. The SONG ANALYSER (sound/analyser.js) then listens to each song once -
   tempo, every beat, loud and quiet parts, key and feel - so the beat functions follow the real songs. Nothing is copied, changed or sent anywhere. */
import { h, icon } from '../../core/dom.js';
import { toast, nativeAsk, prefs } from '../../core/ui.js';
import * as P from '../../sound/player.js';
import * as An from '../../sound/analyser.js';
import { row, seg } from './shared.js';

const plural = (n, w) => n + ' ' + w + (n === 1 ? '' : 's');
const get = async path => { const r = await fetch('/api/v1' + path, { cache: 'no-store', credentials: 'same-origin' }); if (!r.ok) throw new Error((await r.json().catch(() => ({}))).error || 'Velora could not answer.'); return r.json(); };

function card() {
  const box = h('section.card.sg-set');
  let off = null;
  const draw = async () => {
    let f, lib;
    try { [f, lib] = await Promise.all([get('/music/folders'), P.loadMine(true), An.loadKept(true)]); lib = P.mine; }
    catch (e) { box.replaceChildren(row('My songs', e.message || 'Velora could not read the songs just now.', h('span.muted', ''))); return; }
    const tracks = lib.list || [], heard = tracks.filter(t => An.kept.has(t.id)).length, j = An.job;

    const folders = f.folders.length
      ? h('ul.sg-folders', f.folders.map((d, i) => h('li', { 'data-folder': String(i) },
        h('div.sg-f', h('b', d.name), h('span.small.muted', d.path), h('span.small' + (d.note ? '.sg-warn' : '.muted'), d.note ? d.note : plural(d.songs, 'song'))),
        h('button.btn.ghost.sm', { type: 'button', 'aria-label': 'Take ' + d.name + ' off the list', onclick: async () => {
          const r = await fetch('/api/v1/music/folders/remove?i=' + i, { method: 'POST', credentials: 'same-origin', headers: { 'X-Velora': '1', 'X-Muse': '1' } });
          if (!r.ok) { toast((await r.json().catch(() => ({}))).error || 'That did not work.', true); return; }
          toast('Taken off the list. Your songs were not touched.'); draw();
        } }, 'Take off'))))
      : h('p.muted.small', 'No folder yet. Velora plays only the music it writes itself until you add one.');
    const add = h('button.btn.sm', { type: 'button', 'data-songs-add': '', disabled: f.folders.length >= f.max || null, onclick: async () => {
      const a = await nativeAsk('music-add', null, 'Choose your songs folder');
      if (a.state === 'allowed') {
        toast('The folder is added.');
        await draw();
        if ((prefs().songs_analyse || 'on') === 'on') start(false);        // listening begins by itself (the switch below turns this off)
      } else draw();
    } }, icon('folder'), f.folders.length ? 'Add another folder' : 'Add a songs folder');

    const status = j.running
      ? h('div.sg-prog', h('div.sg-bar', h('i', { style: { width: Math.round(100 * j.done / Math.max(1, j.total)) + '%' } })), h('span.small', 'Listening: ' + j.done + ' of ' + j.total + (j.name ? ' · ' + j.name : '')))
      : h('p.small.muted', tracks.length ? plural(heard, 'song') + ' heard of ' + tracks.length + '.' + (j.note ? ' ' + j.note : '') : 'Add a folder first.');
    const failed = !j.running && j.failed.length ? h('details.small', h('summary', plural(j.failed.length, 'song') + ' could not be heard'), h('ul', j.failed.slice(0, 20).map(x => h('li', x)))) : null;
    const listen = j.running
      ? h('button.btn.ghost.sm', { type: 'button', onclick: () => { An.stopListening(); } }, 'Stop')
      : h('div.row', { style: { gap: '8px', flexWrap: 'wrap' } },
        h('button.btn.sm', { type: 'button', 'data-songs-listen': '', disabled: !tracks.length || null, onclick: () => start(false) }, icon('music'), heard < tracks.length ? 'Listen to the new songs' : 'All songs are heard'),
        heard ? h('button.btn.ghost.sm', { type: 'button', onclick: () => start(true) }, 'Listen again to all') : null);

    const list = tracks.length ? h('div.sg-list', { role: 'list' }, tracks.slice(0, 200).map(t => {
      const k = An.kept.get(t.id);
      return h('div.sg-song', { role: 'listitem', 'data-song': t.id },
        h('span.sg-t', h('b', t.title), t.artist ? h('span.muted', ' · ' + t.artist) : null),
        k ? h('span.sg-tags', h('i', k.bpm + ' bpm'), k.key ? h('i', k.key) : null, h('i.' + k.feel, k.feel)) : h('span.small.muted', 'not heard yet'));
    })) : null;

    box.replaceChildren(...[
      row('My songs folders', 'Songs from these folders join the music player and the Beat reel. Chosen on this PC only - a phone cannot change them.', add, 'songsfolders'),
      folders,
      row('Listen to my songs', 'The analyser listens to each song once and keeps a few numbers: the tempo, every beat, the loud parts, the key and how it feels. Beat functions then follow the real songs.', listen, 'songsanalyse'),
      status, failed,
      row('Use what was heard', 'On: the Beat reel cuts on the beats Velora heard, starts at the real loud part and picks its pace from the song, and a new folder is listened to by itself. Off: nothing is analysed unless you press Listen.',
        seg('songs_analyse', [['on', 'On'], ['off', 'Off']], 'Use what was heard'), 'songsuse'),
      list].filter(Boolean));
  };
  const start = async force => {
    const lib = P.mine; await An.listenAll(lib.list || [], force); draw();
  };
  off = An.onJob(j => { if (!box.isConnected) { off && off(); return; } if (j.running) draw(); });
  draw();
  return box;
}

function safetyCard() {
  return h('section.card', h('details.safe-fold', h('summary', 'How My songs keeps you safe'), h('ul.bm-safe',
    h('li', 'Only this PC can choose, add or take off a folder, in a Velora window - a phone and this page can only ask.'),
    h('li', 'A protected folder, a Windows folder or a network folder is refused, and music never reads inside a protected folder.'),
    h('li', 'Songs are reached by a private number, never by a path, and only audio files of the chosen folders (two levels down at most; links are skipped).'),
    h('li', 'Velora only reads your songs. It never copies, changes or deletes one - “Take off” only removes the folder from Velora’s list.'),
    h('li', 'The analyser keeps a few numbers per song, next to the list of folders. Nothing leaves this PC. A song that changes is listened to again.'))));
}

export const songs = {
  id: 'songs', title: 'My songs', icon: 'music', where: 'pc',
  summary: () => 'Your own songs folders and the song analyser',
  cards: () => [h('h2.section-title', 'My songs'), card(), safetyCard()]
};
