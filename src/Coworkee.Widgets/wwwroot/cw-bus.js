// cw-bus.js: what the loader (cw.js) gives widgets, for widgets the app renders itself (no loader): the event bus (widgets of a group talk to each
// other, the page listens with cw.on(name, fn, group)) and the captcha. Sign-in, languages and realtime are the app's own (App* services), so every
// other cw._ call of the loader has no place here. A module (CmsHtml imports it). Does nothing when the loader already defined window.cw.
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
    // the loader's captcha dialog and solver (cw-captcha.js, loaded on the first captcha) in the app's colors: dark when the app's background is
    // (MudBlazor paints the body), the language the widget shows; null when it cannot load, as the loader answers then
    _captcha(c, closeText, label, verifyingText, verifiedText, language) {
      return import('./cw-captcha.js')
        .then(m => m.captcha(c, appDark(), language || 'en', closeText, label, verifyingText, verifiedText))
        .catch(e => { console.error('cw: the captcha could not be loaded.', e); return null; });
    },
  };
  const appDark = () => {
    const [r, g, b, a = 1] = (getComputedStyle(document.body).backgroundColor.match(/[\d.]+/g) || []).map(Number);
    return b === undefined || a === 0 ? matchMedia('(prefers-color-scheme: dark)').matches : 0.299 * r + 0.587 * g + 0.114 * b < 128;
  };
})();
