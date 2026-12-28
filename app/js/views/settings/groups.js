/* Velora - views/settings/groups.js (7.0.0): how the PC's Settings topics are grouped. The list of topics had grown to twelve - taller than the window, so the last
   ones could not be reached without scrolling the list - so the PC shows SIX groups (Appearance, Gallery, Music, Phone & network, Security, About) and a group with
   several topics shows them as tabs above its page. A topic keeps its own id and address (#/settings/people, #/settings/network ...), so every older link, the
   settings search and the "unsaved changes" guard work as before; a group's own id opens its first tab. The phone is unchanged: a short list, one topic per page. */
const GROUPS = [
  { id: 'appearance', title: 'Appearance', icon: 'sun', what: 'Theme, colours, text size and how this window behaves', tabs: [['look', 'Look'], ['device', 'This window']] },
  { id: 'gallery', title: 'Gallery', icon: 'gallery', what: 'Ways to look, which folders show, and the people table', tabs: [['gallery', 'Ways to look'], ['folders', 'Folders'], ['people', 'People info']] },
  { id: 'atelier', title: 'Atelier', icon: 'atelier', what: 'Paint, drawing time, music and its three agents', tabs: [['atelier', 'Atelier']] },
  { id: 'music', title: 'Music', icon: 'music', what: 'Velora’s own music and your songs', tabs: [['music', 'Velora’s music'], ['songs', 'My songs']] },
  { id: 'connect', title: 'Phone & network', icon: 'wifi', what: 'Ways to connect, blocked networks, the home Wi-Fi, Beam', tabs: [['network', 'Network'], ['beam', 'Beam']] },
  { id: 'agents', title: 'Agents', icon: 'activity', what: 'Small helpers with one job each: switch them on or off', tabs: [['agents', 'Agents']] },
  { id: 'security', title: 'Security', icon: 'shield', what: 'Panic key, master password, protection and the backup kit', tabs: [['security', 'Security & backup']] },
  { id: 'about', title: 'About', icon: 'check', what: 'Version, updates, help and the policy', tabs: [['about', 'About & updates'], ['policy', 'Policy']] }
];

/** 7.1.1: an add-on puts its topic on a group's tabs. */
export function addTab(groupId, id, label) { const g = GROUPS.find(x => x.id === groupId); if (g && !g.tabs.some(t => t[0] === id)) g.tabs.push([id, label]); }

/** The groups for the topics this device has (list = topics(false)); a topic that is not in the list is simply left out, an empty group disappears. Any topic not named above is kept in a last group. */
export function groupsFor(list) {
  const by = new Map(list.map(t => [t.id, t])), used = new Set();
  const out = GROUPS.map(g => ({ ...g, tabs: g.tabs.filter(([id]) => by.has(id)).map(([id, label]) => { used.add(id); return { id, label, topic: by.get(id) }; }) })).filter(g => g.tabs.length);
  const rest = list.filter(t => !used.has(t.id));
  if (rest.length) out.push({ id: 'more', title: 'More', icon: 'settings', what: 'Other settings', tabs: rest.map(t => ({ id: t.id, label: t.title, topic: t })) });
  return out;
}

/** Which group and tab does an address (a topic id or a group id) mean? null when it is neither. */
export function resolveTopic(groups, id) {
  if (!id) return null;
  for (const g of groups) { const tab = g.tabs.find(t => t.id === id); if (tab) return { group: g, tab }; }
  const g = groups.find(x => x.id === id);
  return g ? { group: g, tab: g.tabs[0] } : null;
}
