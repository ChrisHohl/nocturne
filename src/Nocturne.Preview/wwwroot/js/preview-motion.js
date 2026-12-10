// Visual effects only. Task state and undo remain in C#.
const states = new WeakMap();
const reduced = () => matchMedia('(prefers-reduced-motion: reduce)').matches;
const ease = 'cubic-bezier(.2,.8,.2,1)';
function animate(node, frames, duration = 240) {
  if (reduced()) return null;
  return node.animate(frames, {duration, easing: ease});
}
function measure(root) {
  return new Map([...root.querySelectorAll('#list > [data-task-id]')].map(node => [node.dataset.taskId,
    {node, top: node.offsetTop, left: node.offsetLeft, height: node.offsetHeight}]));
}
function cloneList(list) {
  if (!list) return null;
  const clone = list.cloneNode(true);
  clone.removeAttribute('id');
  clone.setAttribute('aria-hidden', 'true'); clone.inert = true;
  for (const node of clone.querySelectorAll('[id], [data-task-id]')) { node.removeAttribute('id'); node.removeAttribute('data-task-id'); }
  return clone;
}
function refreshState(state) {
  if (!state.root.isConnected) return;
  const {root} = state, list = root.querySelector('#list');
  const next = measure(root), view = list?.dataset.view;
  for (const [id, old] of state.rows) if (!next.has(id)) {
    state.moves.get(old.node)?.cancel(); state.moves.delete(old.node);
    state.heights.get(old.node)?.cancel(); state.heights.delete(old.node);
  }
  const changingView = state.view !== undefined && view !== state.view;
  // A snapshot overlay crossfades the old and new view without blocking input.
  if (changingView && list && state.clone && !reduced()) {
    state.layer.replaceChildren();
    const bounds = list.getBoundingClientRect(), old = state.clone;
    old.classList.add('outgoing-view');
    Object.assign(old.style, {top: `${bounds.top}px`, left: `${bounds.left}px`, width: `${bounds.width}px`});
    state.layer.append(old);
    const fade = animate(old, [{opacity: 1}, {opacity: 0}], 180);
    fade?.finished.then(() => old.remove()).catch(() => old.remove());
    animate(list, [{opacity: 0}, {opacity: 1}], 220);
  } else if (!changingView && !reduced()) {
    const resizing = [...next].some(([id, item]) => state.rows.has(id) && Math.abs(item.height - state.rows.get(id).height) > 2 && state.dirty.has(id));
    for (const [id, item] of next) {
      const old = state.rows.get(id), node = item.node;
      if (!old) {
        if (state.view !== undefined && !node.classList.contains('is-leaving')) {
          animate(node, [{opacity: 0, transform: 'translateY(9px) scale(.992)'}, {opacity: 1, transform: 'none'}]);
          const shadow = getComputedStyle(node).boxShadow;
          animate(node, [{boxShadow: shadow}, {boxShadow: `${shadow}, 0 0 22px #ee93d74d`}, {boxShadow: shadow}], 650);
        }
        continue;
      }
      if (state.dirty.has(id) && Math.abs(old.height - item.height) > 2) {
        const previousAnimation = state.heights.get(node);
        const fromHeight = previousAnimation ? node.getBoundingClientRect().height : old.height;
        previousAnimation?.cancel();
        const height = node.offsetHeight;
        const a = animate(node, [{height: `${fromHeight}px`, overflow: 'hidden'}, {height: `${height}px`, overflow: 'hidden'}], 260);
        if (a) { state.heights.set(node, a); a.finished.then(() => { state.heights.delete(node); state.rows = measure(root); }).catch(() => {}); }
        item.height = height;
      }
      if (!resizing && !state.heights.size && Math.abs(old.top - item.top) > 1) {
        const current = new DOMMatrix(getComputedStyle(node).transform).m42;
        state.moves.get(node)?.cancel();
        const a = animate(node, [{transform: `translateY(${old.top - item.top + current}px)`}, {transform: 'translateY(0)'}], 260);
        if (a) { state.moves.set(node, a); a.finished.then(() => { if (state.moves.get(node) === a) state.moves.delete(node); }).catch(() => {}); }
      }
    }
  }
  const tabs = root.querySelector('.tabs'), active = tabs?.querySelector('button.active'), indicator = tabs?.querySelector('.tab-indicator');
  if (active && indicator) {
    const x = active.offsetLeft, width = active.offsetWidth;
    indicator.style.width = `${width}px`; indicator.style.transform = `translateX(${x}px)`;
    if (state.tab && state.tab.x !== x) animate(indicator, [{transform: `translateX(${state.tab.x}px)`, width: `${state.tab.width}px`}, {transform: `translateX(${x}px)`, width: `${width}px`}], 220);
    state.tab = {x, width};
  }
  // Return keyboard focus after a task leaves, without moving a pointer user's focus.
  if (state.focus?.keyboard && !root.querySelector(`[data-task-id="${CSS.escape(state.focus.id)}"]`) && document.activeElement === document.body) {
    const rows = [...next.values()];
    (rows[Math.min(state.focus.index, rows.length - 1)]?.node.querySelector('.check') ?? root.querySelector('.keyword-input input'))?.focus({preventScroll: true});
  }
  state.rows = next; state.view = view; state.clone = cloneList(list); state.dirty.clear();
}
export function attach(root, layer) {
  detach(root);
  let enabled = false;
  try { enabled = localStorage.getItem('psycho-core-preview-sound') === 'on'; } catch { /* Preferences are optional. */ }
  const state = {root, layer, enabled, rows: measure(root), view: root.querySelector('#list')?.dataset.view,
    clone: cloneList(root.querySelector('#list')), moves: new Map(), heights: new Map(), dirty: new Set(), frame: 0, controller: new AbortController()};
  const schedule = () => { if (!state.frame) state.frame = requestAnimationFrame(() => { state.frame = 0; refreshState(state); }); };
  state.observer = new MutationObserver(records => {
    let relevant = false;
    for (const record of records) {
      const node = record.target.nodeType === Node.ELEMENT_NODE ? record.target : record.target.parentElement;
      if (node?.closest('.motion-layer')) continue;
      const card = node?.closest('[data-task-id]');
      if (card) state.dirty.add(card.dataset.taskId);
      relevant = true;
    }
    if (relevant) schedule();
  });
  state.observer.observe(root, {subtree: true, childList: true, characterData: true, attributes: true, attributeFilter: ['class', 'data-view', 'aria-pressed']});
  root.addEventListener('focusin', event => {
    const card = event.target.closest('[data-task-id]');
    state.focus = card ? {id: card.dataset.taskId, keyboard: event.target.matches(':focus-visible'), index: [...root.querySelectorAll('#list > .task')].indexOf(card)} : null;
  }, {signal: state.controller.signal});
  window.addEventListener('resize', () => { state.rows = measure(root); schedule(); }, {signal: state.controller.signal});
  states.set(root, state); refreshState(state);
  return enabled;
}
export function focusTask(root, id) { root.querySelector(`[data-task-id="${CSS.escape(id)}"] .edit-button`)?.focus({preventScroll: true}); }
export function focusComposer(root) { root.querySelector('.keyword-input input')?.focus(); }
export async function setSound(root, enabled) {
  const state = states.get(root); if (!state) return;
  state.enabled = enabled;
  try { localStorage.setItem('psycho-core-preview-sound', enabled ? 'on' : 'off'); } catch { }
  if (enabled) await play(root, 'complete');
}
export async function play(root, kind) {
  const state = states.get(root); if (!state?.enabled) return;
  try {
    const Audio = window.AudioContext || window.webkitAudioContext;
    if (!Audio) return;
    state.audio ??= new Audio();
    if (state.audio.state === 'suspended') await state.audio.resume();
    if (!state.enabled || !root.isConnected) return;
    const time = state.audio.currentTime;
    const notes = kind === 'celebrate' ? [660, 880] : [660];
    notes.forEach((frequency, index) => {
      const oscillator = state.audio.createOscillator(), gain = state.audio.createGain(), start = time + index * .09;
      oscillator.type = 'sine'; oscillator.frequency.setValueAtTime(frequency, start);
      gain.gain.setValueAtTime(0, start); gain.gain.linearRampToValueAtTime(.025, start + .008); gain.gain.exponentialRampToValueAtTime(.0001, start + .14);
      oscillator.connect(gain); gain.connect(state.audio.destination); oscillator.start(start); oscillator.stop(start + .16);
      oscillator.onended = () => { oscillator.disconnect(); gain.disconnect(); };
    });
  } catch { /* Audio availability must never affect completing a task. */ }
}
export function detach(root) {
  const state = states.get(root); if (!state) return;
  state.observer.disconnect(); state.controller.abort(); cancelAnimationFrame(state.frame);
  for (const animation of [...state.moves.values(), ...state.heights.values()]) animation.cancel();
  state.layer.replaceChildren(); state.audio?.close().catch(() => {}); states.delete(root);
}
