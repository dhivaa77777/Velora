/* Velora - views/settings/agents.js (7.3.0): Settings > Agents (PC only): the nine agents, each with its own switch. */
import { h, clear } from '../../core/dom.js';
import { toast } from '../../core/ui.js';
import { read, setOn } from '../../core/agents.js';
import { row } from './shared.js';

function card() {
  const box = h('section.card', h('p.muted', 'Loading…'));
  const draw = data => clear(box).append(...data.agents.map(a => {
    const sw = h('button.sw', { type: 'button', role: 'switch', 'aria-label': a.name, 'aria-checked': String(a.on), 'data-agent': a.id, onclick: async () => {
      sw.disabled = true;
      try { draw(await setOn(a.id, !a.on)); } catch (e) { toast(e.message, true); sw.disabled = false; }
    } }, h('i'));
    return row(a.name, a.what, sw, 'agent-' + a.id);
  }));
  read().then(draw).catch(e => clear(box).append(h('p.muted', e.message)));
  return box;
}

export const agents = {
  id: 'agents', title: 'Agents', icon: 'activity', where: 'pc',
  summary: () => 'Small helpers, each with one job',
  cards: () => [h('h2.section-title', 'Agents'), card(),
    h('p.small.muted', 'Small parts inside Velora itself: no AI and no internet. They rest when Velora rests, and they only look inside a folder while it is open.')]
};
