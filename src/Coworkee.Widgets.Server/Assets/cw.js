// cw.js: one script tag boots the widgets app once for every widget on the page; the widgets are served next to this script.
// <script src="https://api.example/widgets/cw.js" data-key="pk_..." data-culture="de" data-theme="light|dark|auto|<theme name>"
//         data-api="https://api.example/"></script>
(() => {
  const script = document.currentScript;
  if (!script) throw new Error('cw.js: load it with a classic <script src> tag.');
  const base = new URL('./', script.src).href;
  if (window.cw) {
    if (window.cw.base !== base) console.error(`cw.js: widgets from ${window.cw.base || 'this page'} are loaded already, ${base} is not loaded.`);
    return;
  }

  const ds = script.dataset;
  const subs = new Map(), byId = new Map(); let nextId = 1;
  const key = (group, name) => (group || 'default') + '|' + name;
  let overlayReady; const overlay = new Promise(r => overlayReady = r);
  let manifest = { css: [], js: [], widgets: [] };

  const cw = window.cw = {
    base,
    config: {
      apiBase: new URL(ds.api || '/', script.src).href.replace(/\/?$/, '/'),
      key: ds.key || null,
      culture: ds.culture || navigator.language || 'en',
      theme: ds.theme || 'light',
    },
    /** host page: listen to widget events of a group; returns an unsubscribe function */
    on(name, fn, group) {
      const k = key(group, name); if (!subs.has(k)) subs.set(k, new Set());
      subs.get(k).add(fn); return () => subs.get(k).delete(fn);
    },
    /** host page: drive the widgets of a group (the same path the widgets use among themselves) */
    emit(name, detail, group) { subs.get(key(group, name))?.forEach(fn => { try { fn(detail); } catch (e) { console.error(e); } }); },

    // --- called from .NET (CoworkeeWidget, CwOverlay) ---
    _config: () => cw.config,
    _emit(el, name, group, detail) {
      el?.dispatchEvent(new CustomEvent(name, { detail, bubbles: true, composed: true }));
      cw.emit(name, detail, group);
    },
    _on(ref, name, group) { const id = nextId++; byId.set(id, cw.on(name, d => ref.invokeMethodAsync('OnBusEvent', name, d), group)); return id; },
    _off(id) { byId.get(id)?.(); byId.delete(id); },
    _overlayReady: () => overlayReady(),
    _rendered(el) {
      const host = el?.closest('[data-cw]');
      host?.querySelector(':scope > .cw-skeleton')?.remove();
      host?.dispatchEvent(new CustomEvent('cw-rendered', { bubbles: true, composed: true }));
    },
  };

  const skeleton = el => { if (!el.firstElementChild) el.appendChild(Object.assign(document.createElement('span'), { className: 'cw-skeleton' })); };

  // ---- attributes: the rules of WidgetAttributeMapper (.NET). An absent attribute keeps the component's default; undefined = leave out
  const kebab = n => n.replace(/([a-z0-9])([A-Z])/g, '$1-$2').toLowerCase();
  const camel = n => n[0].toLowerCase() + n.slice(1);
  const parse = (v, p) => {
    switch (p.type) {
      case 'boolean': return v !== 'false';                                                         // <x dense> works
      case 'number': { const n = v.trim() === '' ? NaN : Number(v); return Number.isFinite(n) ? n : (p.nullable ? null : undefined); }
      case 'enum': return p.choices?.find(c => c.toLowerCase() === v.toLowerCase()) ?? (p.nullable ? null : undefined);
      case 'json': return v.trim() === '' ? null : JSON.parse(v);                                   // throws on malformed JSON
      default: return v;
    }
  };
  // Blazor's parameter types where the manifest has no entry (the overlay)
  const typeOf = t => t.startsWith('boolean') ? 'boolean' : t.startsWith('number') ? 'number' : t.startsWith('object') ? 'json' : 'string';

  // Blazor calls window.cwRegister(tag, [{name, type}]) for every RegisterForJavaScript<T>(tag, "cwRegister")
  window.cwRegister = (tag, blazorParams) => {
    const described = manifest.widgets.find(w => w.tag === tag)?.parameters || [];
    const params = blazorParams.map(b => {
      const m = described.find(d => d.name === b.name);
      return { name: b.name, attr: kebab(b.name), type: m?.type || typeOf(b.type), nullable: m ? m.nullable : b.type.endsWith('?'), choices: m?.choices, default: m?.default ?? null };
    });
    const byAttr = Object.fromEntries(params.map(p => [p.attr, p]));
    customElements.define(tag, class extends HTMLElement {
      static observedAttributes = Object.keys(byAttr);
      #values = {}; #dirty = {}; #component; #disposeTimer; #queued = false;
      constructor() {
        super();
        for (const p of params) {
          const prop = camel(p.name);
          const early = Object.prototype.hasOwnProperty.call(this, prop) ? this[prop] : undefined; // set before upgrade (React etc.)
          delete this[prop];
          Object.defineProperty(this, prop, { get: () => this.#values[p.name], set: v => { this.#values[p.name] = v; this.#push(p.name); } });
          if (early !== undefined) this.#values[p.name] = early;
        }
      }
      connectedCallback() {
        clearTimeout(this.#disposeTimer);
        this.dataset.cw = '';
        if (this.#component) return;
        if (tag !== manifest.overlay) skeleton(this);
        const wait = tag === manifest.overlay ? Promise.resolve() : overlay;
        this.#component = wait.then(() => Blazor.rootComponents.add(this, tag, this.#values));
      }
      disconnectedCallback() {
        this.#disposeTimer = setTimeout(async () => { const c = await this.#component; this.#component = null; c.dispose(); }, 1000);
      }
      attributeChangedCallback(name, _, v) {
        const p = byAttr[name];
        let value;
        if (v === null) value = p.default;                                      // removed: back to the component's default
        else {
          try {
            value = parse(v, p);
            if (this.getAttribute('cw-error') === name) this.removeAttribute('cw-error');
          } catch { value = null; this.setAttribute('cw-error', name); }                  // malformed JSON: the widget shows its error state
          if (value === undefined) return;
        }
        this.#values[p.name] = value;
        this.#push(p.name);
      }
      // only the changed parameters: the others keep their current value in .NET (e.g. a category the bus set)
      async #push(name) {
        if (!this.#component) return;                    // before add(): values go in with add()
        this.#dirty[name] = this.#values[name];
        if (this.#queued) return;
        this.#queued = true;
        const c = await this.#component; this.#queued = false;
        const changed = this.#dirty; this.#dirty = {};
        c.setParameters(changed);
      }
    });
  };

  // ---- boot
  const head = el => document.head.appendChild(el);
  const link = href => head(Object.assign(document.createElement('link'), { rel: 'stylesheet', href: new URL(href, base).href }));
  const js = src => new Promise((res, rej) => head(Object.assign(document.createElement('script'), { src: new URL(src, base).href, onload: res, onerror: rej })));
  // the guard against host CSS is the start of widgets.css; the skeleton shows before any of it has loaded
  head(document.createElement('style')).textContent = '.cw-skeleton{display:block;min-height:3em;border-radius:4px;background:linear-gradient(90deg,#eee 25%,#f6f6f6 50%,#eee 75%) 0 0/200% 100%;animation:cw-skeleton 1.2s linear infinite}'
    + '@keyframes cw-skeleton{to{background-position:-200% 0}}@media (prefers-reduced-motion:reduce){.cw-skeleton{animation:none}}';

  const domReady = new Promise(r => document.readyState === 'loading' ? document.addEventListener('DOMContentLoaded', r) : r());
  const loaded = fetch(base + 'manifest.json').then(r => r.json()).then(m => { manifest = m; m.css.forEach(link); return m; });
  Promise.all([loaded, domReady]).then(([m]) => m.widgets.forEach(w => document.querySelectorAll(w.tag).forEach(skeleton)));

  const blazor = new Promise((res, rej) => {
    const s = document.createElement('script');
    s.src = base + '_framework/blazor.webassembly.js';
    s.setAttribute('autostart', 'false');
    s.crossOrigin = 'anonymous'; // else import('./dotnet.js') inside it has no base URL
    s.onload = res; s.onerror = rej;
    head(s);
  });

  cw.ready = Promise.all([blazor, loaded.then(m => Promise.all(m.js.map(js))), domReady]).then(() => {
    if (manifest.overlay) document.body.prepend(document.createElement(manifest.overlay)); else overlayReady();
    // Blazor resolves _framework/ and JS initializers (lib.module.js) against document.baseURI, which is the host page here. Point it at
    // the widgets' origin while Blazor boots, then restore it.
    Object.defineProperty(document, 'baseURI', { configurable: true, get: () => base });
    return Blazor.start({ applicationCulture: cw.config.culture }).finally(() => delete document.baseURI);
  });
})();
