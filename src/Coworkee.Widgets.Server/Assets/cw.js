// cw.js: one script tag boots the widgets app once for every widget on the page; the widgets are served next to this script.
// <script src="https://api.example/widgets/cw.js" data-key="pk_..." data-culture="de" data-theme="light|dark|auto|<theme name>"
//         data-api="https://api.example/"></script>
// The page: cw.on/cw.emit talk to the widgets, cw.login() signs in through a popup (from a click), cw.logout() signs out, cw.setCulture('de') switches
// the language of every widget (kept in localStorage while the app offers it, it wins over data-culture on the next load) and raises cw-culture-changed.
// data-bff="1" (the developer portal's "as me" frame, on the app's origin): the widgets call data-api, the app's backend, with its session cookie and
// its CSRF header; no token, no key, no popup; the user is the backend's (/bff/user).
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
  // a bad data-api must not stop the widgets: they call the script's own origin then
  const apiBase = (() => {
    try {
      const url = new URL(ds.api || '/', script.src);
      if (url.protocol === 'https:' || url.protocol === 'http:') return url.href.replace(/\/?$/, '/');
    } catch { }
    console.error(`cw.js: data-api "${ds.api}" is no http(s) address; the widgets call ${new URL('/', script.src).href} instead.`);
    return new URL('/', script.src).href;
  })();
  // ---- sign-in: the token lives in this closure only (memory, never storage); the login page next to this script posts it from its origin
  const loginOrigin = new URL(base).origin;
  let token = null, expires = 0, userName = null, expiry, pending = null, session = null;
  const signedIn = () => token !== null && expires - Date.now() > 30000;
  const changed = () => session?.invokeMethodAsync('OnSignInChanged', signedIn() ? userName : null).catch(e => console.error(e));
  const signOut = () => { clearTimeout(expiry); token = userName = null; expires = 0; changed(); };
  // ---- language: the visitor's choice (cw-language-switch, cw.setCulture) is kept for the site while the app offers it; storage may be refused
  // (sandboxed frames, privacy modes)
  const cultureKey = 'cw.culture';
  const storedCulture = () => { try { return localStorage.getItem(cultureKey); } catch { return null; } };
  const storeCulture = culture => { try { culture ? localStorage.setItem(cultureKey, culture) : localStorage.removeItem(cultureKey); } catch { } };
  // a culture the browser knows: the runtime starts in it, and .NET must not change it during the start (Blazor refuses) for one it does not know
  const known = culture => { try { return !!culture && Intl.DateTimeFormat.supportedLocalesOf([culture]).length > 0; } catch { return false; } };
  const pageCulture = [ds.culture, navigator.language].find(known) || 'en';
  // languages: the .NET side once the widgets run; enabled: the cultures switched on in the app (from the boot); unchecked: the visitor's choice
  // (stored or made before the boot) while enabled is not known yet
  let languages = null, enabled = null, unchecked = storedCulture();
  // as switched on, else the same language in another form ('de' finds 'de-DE', 'de-AT' finds 'de'); null when the app does not offer it
  const switchedOn = culture => {
    const lower = culture.toLowerCase(), neutral = lower.split('-')[0];
    return enabled.find(c => c.toLowerCase() === lower) || enabled.find(c => c.toLowerCase().split('-')[0] === neutral) || null;
  };
  const forwardCulture = culture => languages.invokeMethodAsync('OnCultureChanged', culture).catch(e => console.error(e));

  const cw = window.cw = {
    base,
    /** performance.now() marks of the boot: started = Blazor is running */
    timings: {},
    config: {
      apiBase,
      key: ds.key || null,
      culture: [storedCulture()].find(known) || pageCulture,
      theme: ds.theme || 'light',
      bff: ds.bff === '1',
    },
    /** host page: listen to widget events of a group; returns an unsubscribe function */
    on(name, fn, group) {
      const k = key(group, name); if (!subs.has(k)) subs.set(k, new Set());
      subs.get(k).add(fn); return () => subs.get(k).delete(fn);
    },
    /** host page: drive the widgets of a group (the same path the widgets use among themselves) */
    emit(name, detail, group) { subs.get(key(group, name))?.forEach(fn => { try { fn(detail); } catch (e) { console.error(e); } }); },
    /**
     * host page: signs in through a popup (call it from a click: a popup needs the user's gesture); resolves with {name}, rejects when the user
     * closes it, denies, or the site may not sign in. silent: renews without asking, fails where the user would have to act.
     */
    login({ silent = false } = {}) {
      if (cw.config.bff) return Promise.reject(new Error('cw.js: these widgets use the sign-in of the app.')); // no token here, ever
      if (pending) return pending;
      const url = new URL('login', base);
      url.search = new URLSearchParams({ origin: location.origin, key: cw.config.key || '', culture: cw.config.culture, silent: silent ? '1' : '0' });
      const popup = window.open(url.href, 'cw-login', 'popup=yes,width=480,height=640');
      if (!popup) return Promise.reject(new Error('cw.js: the browser blocked the sign-in window; call cw.login() from a click.'));
      return pending = new Promise((resolve, reject) => {
        let done = false;
        const finish = () => { done = true; removeEventListener('message', receive); clearInterval(closed); pending = null; };
        const receive = e => {
          if (e.origin !== loginOrigin || e.source !== popup || e.data?.type !== 'cw-login') return;
          finish();
          if (e.data.error || !e.data.access_token) return reject(new Error(e.data.error || 'sign-in failed'));
          token = e.data.access_token; userName = e.data.name || null;
          expires = Date.now() + (Number(e.data.expires_in) || 300) * 1000;
          clearTimeout(expiry); expiry = setTimeout(changed, Math.max(0, expires - Date.now() - 30000)); // the widgets show signed out in time
          changed();
          resolve({ name: userName });
        };
        addEventListener('message', receive);
        // the login page posts, then closes itself: its message can still wait in the queue when the poll sees it closed, so look once more later
        const closed = setInterval(() => {
          if (!popup.closed) return;
          clearInterval(closed);
          setTimeout(() => { if (!done) { finish(); reject(new Error('cw.js: the sign-in window was closed.')); } }, 500);
        }, 500);
      });
    },
    /** host page: signs out of the widgets (drops the token); the widgets render signed out */
    logout() { signOut(); return Promise.resolve(); },
    /**
     * host page: switches every widget to the language `culture` (e.g. 'de'; 'de-AT' finds 'de') without a reload and keeps the choice in this browser for
     * the site (it wins over data-culture while the app offers the language); raises cw-culture-changed ({ culture }) on the document. Resolves when the
     * widgets show the new texts; rejects for a language the app has not switched on.
     */
    setCulture(culture) {
      culture = String(culture || '').trim();
      if (!culture) return Promise.resolve();
      if (enabled) {
        const on = switchedOn(culture);
        if (!on) return Promise.reject(new Error(`cw: the language '${culture}' is not switched on in the app`));
        culture = on;
        storeCulture(culture);
      } else if (known(culture)) {
        unchecked = culture; // kept once the app's languages are known
      } else {
        return Promise.reject(new Error(`cw: the language '${culture}' is not known`));
      }
      if (culture !== cw.config.culture) {
        cw.config.culture = culture;
        document.dispatchEvent(new CustomEvent('cw-culture-changed', { detail: { culture } }));
      }
      // forwarded also when the page's state did not change: .NET may still show another language; before the boot the widgets start in this one
      return languages ? forwardCulture(culture) : Promise.resolve();
    },

    // --- called from .NET (CoworkeeWidget, CwOverlay) ---
    _config: () => cw.config,
    _token: () => signedIn() ? token : null,
    _login: silent => cw.login({ silent }).then(() => true, () => false),
    _logout: () => cw.logout(),
    _session(ref) { session = ref; return signedIn() ? userName : null; },
    // the .NET side with the culture it shows and the cultures switched on (null before the boot): a choice the app no longer offers is dropped, and
    // a switch made before the widgets ran reaches them
    _languages(ref, current, cultures) {
      languages = ref;
      if (cultures?.length) enabled = cultures;
      if (enabled && unchecked !== null) {
        const on = known(unchecked) ? switchedOn(unchecked) : null, before = cw.config.culture;
        unchecked = null;
        storeCulture(on);
        cw.config.culture = on || pageCulture;
        if (cw.config.culture !== before) document.dispatchEvent(new CustomEvent('cw-culture-changed', { detail: { culture: cw.config.culture } }));
        // always: a switch forwarded before (to a language the app turned out not to offer) may still be loading, and the later one wins
        forwardCulture(cw.config.culture);
      } else if (current !== cw.config.culture) {
        forwardCulture(cw.config.culture);
      }
    },
    // bff: the backend's user ({name, id}), null when signed out
    _bffUser: () => bffUser,
    _emit(el, name, group, detail) {
      el?.dispatchEvent(new CustomEvent(name, { detail, bubbles: true, composed: true }));
      cw.emit(name, detail, group);
    },
    _on(ref, name, group) { const id = nextId++; byId.set(id, cw.on(name, d => ref.invokeMethodAsync('OnBusEvent', name, d), group)); return id; },
    _off(id) { byId.get(id)?.(); byId.delete(id); },
    _overlayReady: () => overlayReady(),
    // the proof of work's solver as the overlay runs it (blob worker, else the page's own thread): the E2E tests compare it with the C# solver
    _solve: c => solvePuzzle(c, () => {}),
    _rendered(el) {
      const host = el?.closest('[data-cw]');
      host?.querySelector(':scope > .cw-skeleton')?.remove();
      host?.dispatchEvent(new CustomEvent('cw-rendered', { bubbles: true, composed: true }));
    },
    // the widget captcha (cw-captcha.js, inlined below): dark and the language from the script tag's config unless the widget names its language
    _captcha(c, closeText, label, verifyingText, verifiedText, language) {
      const dark = cw.config.theme === 'dark' || (cw.config.theme === 'auto' && matchMedia('(prefers-color-scheme: dark)').matches);
      return captcha(c, dark, language || cw.config.culture.split('-')[0], closeText, label, verifyingText, verifiedText);
    },
  };

  // the widget captcha and the proof of work's solver: Coworkee.Widgets/wwwroot/cw-captcha.js, put here by the API when it serves this file
  /*cw-captcha.js*/

  const skeleton = el => { if (!el.firstElementChild) el.appendChild(Object.assign(document.createElement('span'), { className: 'cw-skeleton' })); };

  // ---- attributes: the rules of WidgetAttributeMapper (.NET). An absent attribute keeps the component's default; undefined = leave out
  const kebab = n => n.replace(/([a-z0-9])([A-Z])/g, '$1-$2').toLowerCase();
  const camel = n => n[0].toLowerCase() + n.slice(1);
  // an enum goes to .NET as its number (choiceValues): Blazor reads no enum names from JavaScript; undefined when the name is not a choice
  const enumValue = (p, v) => {
    if (typeof v !== 'string') return v;
    const i = p.choices?.findIndex(c => c.toLowerCase() === v.toLowerCase()) ?? -1;
    return i < 0 ? undefined : p.values ? p.values[i] : p.choices[i];
  };
  const parse = (v, p) => {
    switch (p.type) {
      case 'boolean': return v !== 'false';                                                         // <x dense> works
      case 'number': { const n = v.trim() === '' ? NaN : Number(v); return Number.isFinite(n) ? n : (p.nullable ? null : undefined); }
      case 'enum': return enumValue(p, v) ?? (p.nullable ? null : undefined);
      case 'json': return v.trim() === '' ? null : JSON.parse(v);                                   // throws on malformed JSON
      default: return p.format === 'guid' ? guid(v) ?? (p.nullable ? null : undefined) : v;
    }
  };
  // a key as .NET reads it ({…}, (…), with or without hyphens), handed on in the form Blazor's JSON reads; null when it does not read
  const guid = v => { const h = /^\s*[{(]?([0-9a-f]{8})-?([0-9a-f]{4})-?([0-9a-f]{4})-?([0-9a-f]{4})-?([0-9a-f]{12})[)}]?\s*$/i.exec(v); return h ? h.slice(1).join('-') : null; };
  // Blazor's parameter types where the manifest has no entry (the overlay)
  const typeOf = t => t.startsWith('boolean') ? 'boolean' : t.startsWith('number') ? 'number' : t.startsWith('object') ? 'json' : 'string';

  // Blazor calls window.cwRegister(tag, [{name, type}]) for every RegisterForJavaScript<T>(tag, "cwRegister")
  window.cwRegister = (tag, blazorParams) => {
    const described = manifest.widgets.find(w => w.tag === tag)?.parameters || [];
    const params = blazorParams.map(b => {
      const m = described.find(d => d.name === b.name);
      const p = { name: b.name, attr: m?.attribute || kebab(b.name), type: m?.type || typeOf(b.type), nullable: m ? m.nullable : b.type.endsWith('?'), choices: m?.choices, values: m?.choiceValues, format: m?.format };
      p.default = (p.type === 'enum' ? enumValue(p, m?.default) : m?.default) ?? null;
      return p;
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
          // an enum name becomes its number; an unknown name is skipped like the attribute (Blazor would throw on it)
          const value = v => p.type === 'enum' ? enumValue(p, v) : v;
          Object.defineProperty(this, prop, {
            get: () => this.#values[p.name],
            set: v => { const x = value(v); if (x === undefined) return; this.#values[p.name] = x; this.#push(p.name); },
          });
          if (early !== undefined && value(early) !== undefined) this.#values[p.name] = value(early);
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
        if (v === null) {                                                       // removed: back to the component's default
          if (p.default === null && !p.nullable) return;                        // none known: a non-nullable parameter keeps its value
          value = p.default;
        }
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
  // a failed boot rejects cw.ready with what failed (an error event names nothing)
  const notLoaded = url => new Error(`cw.js: ${url} did not load; the widgets do not start.`);
  const js = src => new Promise((res, rej) => { const url = new URL(src, base).href; head(Object.assign(document.createElement('script'), { src: url, onload: res, onerror: () => rej(notLoaded(url)) })); });
  // the guard against host CSS is the start of css/widgets.css; the skeleton shows before any of it has loaded
  head(document.createElement('style')).textContent = '.cw-skeleton{display:block;min-height:3em;border-radius:4px;background:linear-gradient(90deg,#eee 25%,#f6f6f6 50%,#eee 75%) 0 0/200% 100%;animation:cw-skeleton 1.2s linear infinite}'
    + '@keyframes cw-skeleton{to{background-position:-200% 0}}@media (prefers-reduced-motion:reduce){.cw-skeleton{animation:none}}';

  // bff: who is signed in at the app's backend, asked once before the widgets start
  let bffUser = null;
  const bffAsked = !cw.config.bff ? Promise.resolve() : fetch(apiBase + 'bff/user', { credentials: 'include', cache: 'no-store' })
    .then(r => r.ok ? r.json() : null)
    .then(u => { bffUser = u?.isAuthenticated ? { name: u.name || u.email || null, id: u.userId || null } : null; }, () => { });
  const domReady = new Promise(r => document.readyState === 'loading' ? document.addEventListener('DOMContentLoaded', r) : r());
  const loaded = fetch(base + 'manifest.json').then(r => r.ok ? r.json() : Promise.reject(notLoaded(`${r.url} (${r.status})`))).then(m => { manifest = m; m.css.forEach(link); return m; });
  Promise.all([loaded, domReady]).then(([m]) => m.widgets.forEach(w => document.querySelectorAll(w.tag).forEach(skeleton)));

  const blazor = new Promise((res, rej) => {
    const s = document.createElement('script');
    s.src = base + '_framework/blazor.webassembly.js';
    s.setAttribute('autostart', 'false');
    s.crossOrigin = 'anonymous'; // else import('./dotnet.js') inside it has no base URL
    s.onload = res; s.onerror = () => rej(notLoaded(s.src));
    head(s);
  });

  cw.ready = Promise.all([blazor, loaded.then(m => Promise.all(m.js.map(js))), domReady, bffAsked]).then(() => {
    if (manifest.overlay) document.body.prepend(document.createElement(manifest.overlay)); else overlayReady();
    // Blazor resolves _framework/ and JS initializers (lib.module.js) against document.baseURI, which is the host page here. Point it at
    // the widgets' origin while Blazor boots, then restore it.
    Object.defineProperty(document, 'baseURI', { configurable: true, get: () => base });
    // When a file of the runtime does not load, the runtime quits (with code 0 and without the reason, which it logged) and Blazor.start never
    // settles: the quit rejects instead. Before that the runtime downloads the file again (Blazor turns that off): a network change, a VPN or
    // Wi-Fi switch, fails the requests the browser has queued, and a boot fetches about 200 files
    let quit;
    const exited = new Promise((_, rej) => { quit = () => rej(new Error('cw.js: the .NET runtime stopped while it started; the console names the file that did not load.')); });
    return Promise.race([exited, Blazor.start({
      applicationCulture: cw.config.culture,
      configureRuntime: runtime => runtime.withConfig({ enableDownloadRetry: true }).withModuleConfig({ quit }),
      // "as me" (bff): the frame is on the app's origin, often the same site as the API's. The browser hands it the copies the API's own pages
      // cached (a year, fingerprinted), and up to Coworkee 0.1.54 those lack Access-Control-Allow-Origin: refused, the runtime never started.
      // Another address is another cache entry. Foreign sites have caches of their own and keep the shared one.
      loadBootResource: cw.config.bff ? (type, name, uri) => uri + (uri.includes('?') ? '&' : '?') + 'cw-cors=1' : undefined,
    })]).finally(() => delete document.baseURI);
  }).then(() => { cw.timings.started = performance.now(); });
})();
