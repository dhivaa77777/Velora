/* Velora - views/settings/atelier.js (7.5.0, owner): the Settings topic for ATELIER, apart from the Gallery's - as Beam has its
   own. It is there only on a PC that has Atelier. Every change applies at once. */
import { h, clear } from '../../core/dom.js';
import { toast } from '../../core/ui.js';
import { read, setOn } from '../../core/agents.js';
import { STYLES } from '../../atelier/styles.js';
import * as Choices from '../../atelier/choices.js';
import { row } from './shared.js';

const pick = (label, options, now, set, name) => {
  const box = h('div.seg.at-setseg', { role: 'group', 'aria-label': label }, options.map(([v, t]) =>
    h('button', { type: 'button', ['data-' + name]: String(v), 'aria-pressed': String(v === now), onclick: e => {
      set(v); for (const b of box.children) b.setAttribute('aria-pressed', String(b === e.currentTarget));
    } }, t)));
  return box;
};
const toggle = (label, on, flip, data) => {
  const b = h('button.sw', { type: 'button', role: 'switch', 'aria-label': label, 'aria-checked': String(on), ...data, onclick: () => flip(b) }, h('i'));
  return b;
};

function paintCard() {
  const music = toggle('Music while you watch', !Choices.quiet(), b => { const on = b.getAttribute('aria-checked') !== 'true'; Choices.setQuiet(!on); b.setAttribute('aria-checked', String(on)); }, { 'data-at-music': '' });
  return h('section.card',
    row('Paint style', 'What Atelier starts with. Picking another under a drawing changes it here too.', pick('Paint style', STYLES.map(s => [s.id, s.name]), Choices.paint(), Choices.setPaint, 'paint'), 'atpaint'),
    row('Drawing time', 'How long a drawing takes while you watch. A saved video is always Normal.', pick('Drawing time', Choices.LENGTHS.map(([t, v]) => [v, t]), Choices.length(), Choices.setLength, 'length'), 'atlength'),
    row('Music while you watch', 'Each paint style has its own. A saved video always has it.', music, 'atmusic'));
}

/** The three agents that work for Atelier: the same switches as under Settings → Agents. */
function agentsCard() {
  const box = h('section.card', h('p.muted', 'Loading…'));
  const draw = data => clear(box).append(...['adapt', 'colour', 'atelier'].map(id => data.agents.find(a => a.id === id)).filter(Boolean).map(a =>
    row(a.name, a.what, toggle(a.name, a.on, async b => {
      b.disabled = true;
      try { draw(await setOn(a.id, !a.on)); } catch (e) { toast(e.message, true); b.disabled = false; }
    }, { 'data-agent': a.id }), 'at-' + a.id)));
  read().then(draw).catch(e => clear(box).append(h('p.muted', e.message)));
  return box;
}

export const atelier = {
  id: 'atelier', title: 'Atelier', icon: 'atelier', where: 'pc',
  summary: () => 'Paint, drawing time, music and the three Atelier agents',
  cards: () => [h('h2.section-title', 'Atelier'), paintCard(), h('h2.section-title', 'Atelier agents'), agentsCard(),
    h('p.small.muted', 'Saving a video asks where every time. Nothing is saved by itself.')]
};
