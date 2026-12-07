/* Velora - js/gallery/music.js: the pages that have a music button (slideshow, Orbit, Swipe) now share Velora's one music player
   (js/sound/*). This file keeps the old small interface: musicFor(cls) -> { button, mood, level, leave }. The music itself keeps
   playing when you leave the page; the next page just brings its own kind of music. */
import * as P from '../sound/player.js';
import { pageButton } from '../sound/ui.js';

export const level = () => P.level();
export const toggle = () => P.toggle();
export const isOn = () => P.st.playing;
export const mood = () => { /* the genre is chosen by the page / person now */ };
export function musicFor(cls) {
  const { button, off } = pageButton(cls);
  return { button, mood, level, leave() { off(); } };
}
