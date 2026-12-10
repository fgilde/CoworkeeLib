// cw-bus.js: the event bus of the loader for widgets the app renders itself (no loader). Widgets of a group talk to each other and the
// page listens with cw.on(name, fn, group). Does nothing when the loader already defined window.cw.
(() => {
  if (window.cw) return;
  const subs = new Map(), byId = new Map(); let nextId = 1;
  const key = (group, name) => (group || 'default') + '|' + name;
  const cw = window.cw = {
    /** listen to widget events of a group; returns an unsubscribe function */
    on(name, fn, group) {
      const k = key(group, name); if (!subs.has(k)) subs.set(k, new Set());
      subs.get(k).add(fn); return () => subs.get(k).delete(fn);
    },
    /** drive the widgets of a group (the same path the widgets use among themselves) */
    emit(name, detail, group) { subs.get(key(group, name))?.forEach(fn => { try { fn(detail); } catch (e) { console.error(e); } }); },

    // --- called from .NET (CoworkeeWidget) ---
    _emit(el, name, group, detail) {
      el?.dispatchEvent(new CustomEvent(name, { detail, bubbles: true, composed: true }));
      cw.emit(name, detail, group);
    },
    _on(ref, name, group) { const id = nextId++; byId.set(id, cw.on(name, d => ref.invokeMethodAsync('OnBusEvent', name, d), group)); return id; },
    _off(id) { byId.get(id)?.(); byId.delete(id); },
    _rendered() { },
  };
})();
