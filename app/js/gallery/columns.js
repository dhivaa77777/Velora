/* Velora - js/gallery/columns.js (7.6.2): the photo columns of a person's page (gallery, Atelier, favourites). A PHOTO THAT HAS
   ITS PLACE KEEPS IT. CSS columns re-balance on every new batch, so photos already on screen jumped to other columns while you
   scrolled - it looked like flickering and reloading. Here the columns are a grid of 2px rows: each tile takes as many rows as
   it is tall and the grid puts the next one in the shortest column, so adding at the end never moves what is above. */
const ROW = 2;                                  // the same as grid-auto-rows of .masonry (css/gallery.css)

export function columns(box) {
  let width = 0, asked = 0;
  const fit = tiles => {
    if (!tiles.length) return;
    const gap = parseFloat(getComputedStyle(tiles[0]).marginBottom) || 0, high = tiles.map(t => t.offsetHeight);     // read all, then write
    tiles.forEach((t, i) => { if (high[i]) t.style.gridRowEnd = 'span ' + Math.ceil((high[i] + gap) / ROW); });
  };
  const all = () => fit([...box.children].filter(t => t.classList.contains('gm')));
  // new tiles: placed before the screen is drawn
  new MutationObserver(list => fit(list.flatMap(m => [...m.addedNodes]).filter(t => t.isConnected && t.classList && t.classList.contains('gm')))).observe(box, { childList: true });
  // another width (the window, a phone turned): the tiles have new heights
  if ('ResizeObserver' in window) new ResizeObserver(() => {
    if (box.clientWidth === width) return;
    width = box.clientWidth; cancelAnimationFrame(asked); asked = requestAnimationFrame(all);
  }).observe(box);
  all();
  return box;
}
