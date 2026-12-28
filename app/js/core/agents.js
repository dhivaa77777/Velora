/* Velora - core/agents.js (7.3.0): the agents, as this PC's own window sees them (core/AgentBoard.cs): what each has to say, as cards
   with their buttons. A button starting with "#" only goes to that page; the others ask the laptop to do the job. */
import { h, icon, clear } from './dom.js';
import { get, post } from './api.js';
import { go, onLeave } from './router.js';
import { toast } from './ui.js';

export const read = () => get('/api/v1/agents');
export const setOn = (id, on) => post('/api/v1/agents/set', { id, on: on ? '1' : '0' });

let last = { agents: [], notices: [] };                        // drawn at once when Home is drawn again, so nothing flickers

/** The card on Home: not there at all until an agent has something to say; it looks again every 10 seconds while on screen. */
export function noticesCard() {
  const box = h('section.card.dash-card.wide.dash-agents', { hidden: true, 'aria-label': 'From your agents' });
  let drawn = '';
  const draw = () => {
    const state = JSON.stringify(last.notices);
    if (state === drawn) return;
    drawn = state;
    box.hidden = !last.notices.length;
    clear(box).append(h('div.dash-head', icon('activity'), h('h2', 'From your agents'), h('a.dash-more', { href: '#/settings/agents' }, 'Agents', icon('chevron'))),
      ...last.notices.map(n => h('div.agent-note', { 'data-agent': n.agent },
        h('div', h('b', n.text), n.detail ? h('span.muted.small', n.detail) : null),
        h('div.row', n.buttons.map((b, i) => h('button.btn.sm' + (i === 0 && b.id !== 'dismiss' ? '.primary' : ''), { type: 'button', 'data-b': b.id, onclick: () => press(n, b.id) }, b.label))))));
  };
  const look = async () => { try { last = await read(); draw(); } catch { /* the next look tries again */ } };
  async function press(n, button) {
    if (button.startsWith('#')) return go(button);
    for (const b of box.querySelectorAll('button')) b.disabled = true;
    try { last = await post('/api/v1/agents/press', { id: n.agent, n: n.id, b: button }); } catch (e) { toast(e.message, true); }
    drawn = ''; look();
  }
  draw(); look();
  const timer = setInterval(look, 10000);
  onLeave(() => clearInterval(timer));
  return box;
}
