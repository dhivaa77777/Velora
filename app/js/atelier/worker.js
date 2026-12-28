/* Velora - js/atelier/worker.js (7.2.0): the looking and planning of a drawing, on its own thread, so the window never stands still. */
import { plan, mend } from './plan.js';
import { styleOf } from './styles.js';

onmessage = async e => {
  const { image, seed, style, faces, colouring, adapting, check } = e.data;
  try {
    const made = check ? mend(check.made, image, check.seen, styleOf(style), colouring).made      // the self-check of a painting already planned
      : await plan(image, { seed, style: styleOf(style), faces, colouring, adapting, step: at => postMessage({ step: at }) });
    postMessage({ plan: made }, made.stages.flatMap(s => [s.data.buffer, s.done.buffer]));
  } catch (x) { postMessage({ error: x.message || 'The drawing could not be planned.' }); }
};
