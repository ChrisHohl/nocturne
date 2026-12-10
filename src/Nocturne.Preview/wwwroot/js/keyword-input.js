// Keep the highlight layer aligned with the native input's horizontal scroll and caret.
const listeners = new WeakMap();
export function sync(input, mirror) { mirror.scrollLeft = input.scrollLeft; }
export function attach(input, mirror) {
  detach(input);
  const controller = new AbortController();
  const align = () => sync(input, mirror);
  for (const event of ['scroll', 'input', 'keyup', 'click', 'focus'])
    input.addEventListener(event, align, {signal: controller.signal});
  listeners.set(input, controller);
  align();
}
export function detach(input) { listeners.get(input)?.abort(); listeners.delete(input); }
