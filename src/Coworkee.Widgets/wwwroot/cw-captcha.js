// cw-captcha.js: the widget captcha (CoworkeeWidget.CaptchaTokenAsync, WidgetCaptchaDto) of both ways a widget runs. Widgets the app renders itself
// get it from cw-bus.js, which imports this module on the first captcha; on other sites the API serves cw.js with this file inlined in its scope
// (WidgetAssetEndpoints: every line's leading `export ` dropped). So: plain declarations only, no imports, no top-level code with effects.

// the provider's widget in a dialog over the page, rendered explicitly (the providers only scan the page once). Resolves with the token; null when the
// visitor closes it or the provider fails. reCAPTCHA v3 has no widget. The self-hosted proof of work loads nothing: the dialog shows its progress while
// a worker solves c.proofOfWork. dark and language (two letters) come from the caller: the loader's config, or the app.
export const captcha = (c, dark, language, closeText, label, verifyingText, verifiedText) => {
  const pow = c.type === 'ProofOfWork';
  return (pow ? Promise.resolve() : captchaScript(c.scriptUrl, c.type === 'FriendlyCaptcha')).then(() => new Promise(resolve => {
    if (c.type === 'ReCaptchaV3') return grecaptcha.ready(() => grecaptcha.execute(c.siteKey, { action: c.action }).then(resolve, () => resolve(null)));
    const backdrop = Object.assign(document.createElement('div'), { role: 'dialog', ariaModal: 'true', ariaLabel: label || 'Security check' });
    backdrop.style.cssText = 'position:fixed;inset:0;z-index:2147483647;display:flex;align-items:center;justify-content:center;background:rgba(0,0,0,.4)';
    const box = document.createElement('div');
    box.style.cssText = `display:flex;flex-direction:column;align-items:flex-end;gap:8px;padding:16px;border-radius:8px;background:${dark ? '#1e1e1e' : '#fff'}`;
    const mount = document.createElement('div');
    const close = Object.assign(document.createElement('button'), { type: 'button', textContent: closeText || '×' });
    let done = false, stop = null;
    const finish = token => { if (done) return; done = true; stop?.(); backdrop.remove(); resolve(token || null); };
    close.onclick = () => finish(null);
    backdrop.addEventListener('keydown', e => e.key === 'Escape' && finish(null));
    box.append(mount, close); backdrop.append(box);
    (document.querySelector('.cw-overlay') || document.body).append(backdrop);
    close.focus();
    // a failed or expired challenge ends the dialog without a token: the write goes without one and the server says what it needs
    const failed = e => { console.error('cw: the captcha failed.', e ?? ''); finish(null); };
    if (pow) {
      // inline styles only: nothing of it reaches the page's own CSS
      mount.style.cssText = `display:flex;align-items:center;gap:12px;min-width:240px;font:14px/1.4 system-ui,sans-serif;color:${dark ? '#eee' : '#222'}`;
      const icon = svg('svg', { width: 20, height: 20, viewBox: '0 0 20 20', 'aria-hidden': 'true' }, mount);
      svg('circle', { cx: 10, cy: 10, r: 8, fill: 'none', stroke: '#8886', 'stroke-width': 2.5 }, icon);
      const arc = svg('path', { d: 'M10 2a8 8 0 0 1 8 8', fill: 'none', stroke: 'currentColor', 'stroke-width': 2.5, 'stroke-linecap': 'round' }, icon);
      if (!matchMedia('(prefers-reduced-motion: reduce)').matches)
        svg('animateTransform', { attributeName: 'transform', type: 'rotate', from: '0 10 10', to: '360 10 10', dur: '.8s', repeatCount: 'indefinite' }, arc);
      const status = Object.assign(document.createElement('span'), { role: 'status', textContent: verifyingText || 'Verifying…' });
      mount.append(status);
      const p = c.proofOfWork;
      solvePuzzle(p, s => stop = s).then(number => {
        if (number === null) throw new Error('the puzzle has no solution');
        icon.replaceChildren();
        svg('circle', { cx: 10, cy: 10, r: 10, fill: '#2e7d32' }, icon);
        svg('path', { d: 'M5.5 10.5l3 3 6-6.5', fill: 'none', stroke: '#fff', 'stroke-width': 2.2, 'stroke-linecap': 'round', 'stroke-linejoin': 'round' }, icon);
        status.textContent = verifiedText || 'Verified';
        const token = btoa(JSON.stringify({ algorithm: p.algorithm, challenge: p.challenge, number, salt: p.salt, signature: p.signature }));
        setTimeout(() => finish(token), 600); // long enough to see the check
      }).catch(failed);
      return;
    }
    const options = { sitekey: c.siteKey, theme: dark ? 'dark' : 'light', callback: finish, 'error-callback': failed, 'expired-callback': failed };
    try {
      switch (c.type) {
        case 'Turnstile': turnstile.render(mount, { ...options, action: c.action, language }); break;
        case 'HCaptcha': hcaptcha.render(mount, options); break;
        case 'FriendlyCaptcha':
          mount.addEventListener('frc:widget.complete', e => finish(e.detail.response));
          mount.addEventListener('frc:widget.error', e => failed(e.detail?.error));
          mount.addEventListener('frc:widget.expire', () => failed());
          frcaptcha.createWidget({ element: mount, sitekey: c.siteKey, language });
          break;
        default: grecaptcha.ready(() => grecaptcha.render(mount, options));
      }
    } catch (e) { console.error(e); finish(null); }
  })).catch(e => { console.error('cw: the captcha could not be loaded.', e); return null; });
};

const captchaScripts = new Map();
const captchaScript = (src, module) => {
  if (!captchaScripts.has(src)) captchaScripts.set(src, new Promise((res, rej) => document.head.appendChild(Object.assign(document.createElement('script'),
    { src, type: module ? 'module' : 'text/javascript', onload: res, onerror: () => { captchaScripts.delete(src); rej(new Error(src)); } }))));
  return captchaScripts.get(src);
};

const svg = (tag, attributes, parent) => {
  const element = document.createElementNS('http://www.w3.org/2000/svg', tag);
  for (const name in attributes) element.setAttribute(name, attributes[name]);
  parent?.append(element);
  return element;
};

// the proof of work (ALTCHA scheme): the number n from `from` to `to` with SHA-256(salt + n) = challenge, or null. Plain JavaScript SHA-256 instead
// of crypto.subtle, which a page without HTTPS lacks. The same solver is the auth server's pow-worker.js; keep the two alike. Self-contained: it also
// runs as a worker from its own source.
const powSolve = (c, from = 0, to = c.maxnumber) => {
  const k = [], h0 = [];
  for (let n = 2, found = 0; found < 64; n++) {
    let prime = true;
    for (let d = 2; d * d <= n; d++) if (n % d === 0) { prime = false; break; }
    if (!prime) continue;
    if (found < 8) h0[found] = (Math.sqrt(n) % 1) * 2 ** 32 | 0;
    k[found++] = (Math.cbrt(n) % 1) * 2 ** 32 | 0;
  }
  const want = c.challenge.match(/.{8}/g).map(x => parseInt(x, 16) | 0);
  const w = new Int32Array(64);
  const hash = text => {
    const length = text.length, m = new Int32Array((((length + 8) >> 6) + 1) * 16);
    for (let i = 0; i < length; i++) m[i >> 2] |= text.charCodeAt(i) << (24 - (i & 3) * 8);
    m[length >> 2] |= 0x80 << (24 - (length & 3) * 8);
    m[m.length - 1] = length * 8;
    const h = h0.slice();
    for (let j = 0; j < m.length; j += 16) {
      for (let i = 0; i < 64; i++) {
        if (i < 16) { w[i] = m[j + i]; continue; }
        const x = w[i - 15], y = w[i - 2];
        w[i] = (((x >>> 7) | (x << 25)) ^ ((x >>> 18) | (x << 14)) ^ (x >>> 3)) + w[i - 16]
          + (((y >>> 17) | (y << 15)) ^ ((y >>> 19) | (y << 13)) ^ (y >>> 10)) + w[i - 7] | 0;
      }
      let [a, b, cc, d, e, f, g, hh] = h;
      for (let i = 0; i < 64; i++) {
        const t1 = hh + (((e >>> 6) | (e << 26)) ^ ((e >>> 11) | (e << 21)) ^ ((e >>> 25) | (e << 7))) + ((e & f) ^ (~e & g)) + k[i] + w[i] | 0;
        const t2 = (((a >>> 2) | (a << 30)) ^ ((a >>> 13) | (a << 19)) ^ ((a >>> 22) | (a << 10))) + ((a & b) ^ (a & cc) ^ (b & cc)) | 0;
        hh = g; g = f; f = e; e = d + t1 | 0; d = cc; cc = b; b = a; a = t1 + t2 | 0;
      }
      h[0] = h[0] + a | 0; h[1] = h[1] + b | 0; h[2] = h[2] + cc | 0; h[3] = h[3] + d | 0;
      h[4] = h[4] + e | 0; h[5] = h[5] + f | 0; h[6] = h[6] + g | 0; h[7] = h[7] + hh | 0;
    }
    return h;
  };
  for (let n = from; n <= to; n++) {
    const h = hash(c.salt + n);
    if (h[0] === want[0] && h.every((v, i) => v === want[i])) return n;
  }
  return null;
};

// a worker from powSolve's own source (a blob: the loader is on another origin than the page). A page whose policy refuses blob workers
// (worker-src, Trusted Types) or a failing worker: the page's own thread solves it in slices of about 10 ms (1000 numbers at a time until the
// budget is spent) so the page stays usable. setStop gets the function that ends the solving (the visitor closed the dialog)
export const solvePuzzle = (c, setStop) => new Promise(resolve => {
  const onThread = () => {
    let stopped = false;
    setStop(() => stopped = true);
    const step = from => {
      if (stopped) return;
      const end = performance.now() + 10;
      do {
        const found = powSolve(c, from, Math.min(from + 999, c.maxnumber));
        if (found !== null) return resolve(found);
        from += 1000;
        if (from > c.maxnumber) return resolve(null);
      } while (performance.now() < end);
      setTimeout(() => step(from));
    };
    step(0);
  };
  let url;
  try {
    url = URL.createObjectURL(new Blob([`onmessage = e => postMessage((${powSolve})(e.data))`], { type: 'text/javascript' }));
    const worker = new Worker(url);
    setStop(() => { worker.terminate(); URL.revokeObjectURL(url); });
    worker.onmessage = e => { worker.terminate(); URL.revokeObjectURL(url); resolve(e.data); };
    worker.onerror = e => { e.preventDefault?.(); worker.terminate(); URL.revokeObjectURL(url); onThread(); };
    worker.postMessage(c);
  } catch {
    if (url) URL.revokeObjectURL(url);
    onThread();
  }
});
