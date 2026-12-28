/* Velora - js/gallery/terralook.js (7.0.0): the "Globe look" choice of Terra - what shows between the photos: Theme colour, Ocean, Earth, Night, Sunset.
   One small control used in two places (the Terra page and Settings > Gallery); it saves on this device at once (preference terra_look).
   It only changes the colours of the ball under the photos: no photo, no filter, no folder is touched. */
import { h } from '../core/dom.js';
import { prefs, setPref } from '../core/ui.js';
import { LOOKS, LOOK_IDS } from '../lib/terramath.js';

/** 7.1.0 (owner): the globe shows photos alone; the names that used to sit on top of them are a switch (Settings > Gallery > Terra globe), off by default. */
export const namesOn = () => prefs().terra_names === 'on';
export const lookNow = () => { const v = prefs().terra_look; return LOOKS[v] ? v : LOOK_IDS[0]; };

/** A row of round swatches, one for each look (a radio group). onPick(id) is told after the choice is saved. */
export function lookPicker(onPick) {
  const box = h('div.tr-looks', { role: 'radiogroup', 'aria-label': 'Globe look' });
  const draw = () => {
    const now = lookNow();
    box.replaceChildren(...LOOK_IDS.map(id => h('button.tr-sw', {
      type: 'button', role: 'radio', 'aria-checked': String(id === now), 'aria-label': LOOKS[id].label, 'data-terra-look': id, title: LOOKS[id].label + ' - ' + LOOKS[id].note,
      onclick: () => { if (id === lookNow()) return; setPref('terra_look', id); draw(); if (onPick) onPick(id); }
    }, h('span.tr-sw-name', LOOKS[id].label))));
  };
  draw();
  return box;
}
