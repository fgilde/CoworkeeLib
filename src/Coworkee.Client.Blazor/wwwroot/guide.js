// The assistant's coach mark: finds the place of an anchor key (data-guide and friends, see GuideKeys), dims the page around it
// and explains it in a small card with a "Got it" button. One at a time; any click, Esc or navigation dismisses it.

const classPart = id => String(id).replace(/[^A-Za-z0-9_-]/g, '-');
const attr = (name, value) => `[${name}="${CSS.escape(value)}"]`;

function selectorOf(key) {
    const [kind, ...rest] = key.split(':');
    const value = rest.join(':');
    switch (kind) {
        case 'nav': return attr('data-nav', value);
        case 'navgroup': return `${attr('data-nav-group', value)}, ${attr('data-nav-group-button', value)}`;
        case 'tab': {
            const [host, ...tab] = rest;
            return `${attr('data-guide-tabs', host)} .cw-guide-tab-${classPart(tab.join(':'))}`;
        }
        case 'row': {
            const [table, ...id] = rest;
            return `${attr('data-guide-table', table)} .cw-guide-row-${classPart(id.join(':'))}`;
        }
        default: return attr('data-guide', key);
    }
}

// a display:contents wrapper has no box of its own: the union of its children's boxes
function rectOf(element) {
    if (getComputedStyle(element).display !== 'contents') {
        return element.getBoundingClientRect();
    }
    const rects = [...element.children].map(rectOf).filter(r => r.width > 0 || r.height > 0);
    if (rects.length === 0) {
        return new DOMRect();
    }
    const left = Math.min(...rects.map(r => r.left)), top = Math.min(...rects.map(r => r.top));
    return new DOMRect(left, top, Math.max(...rects.map(r => r.right)) - left, Math.max(...rects.map(r => r.bottom)) - top);
}

const visible = element => { const r = rectOf(element); return r.width > 0 && r.height > 0; };

function find(key) {
    let elements;
    try {
        elements = [...document.querySelectorAll(selectorOf(key))];
    } catch {
        return null;
    }
    return elements.find(visible) ?? elements[0] ?? null;
}

// a field in a closed group of a settings form: open the group first
function openPanels(element) {
    for (let panel = element.closest('.mud-expand-panel'); panel; panel = panel.parentElement?.closest('.mud-expand-panel')) {
        if (!panel.classList.contains('mud-panel-expanded')) {
            panel.querySelector('.mud-expand-panel-header')?.click();
        }
    }
}

const wait = ms => new Promise(resolve => setTimeout(resolve, ms));

let current = null;

const styles = `
.cw-guide-ring { position: fixed; z-index: 2400; pointer-events: none; border-radius: var(--mud-default-borderradius, 4px);
  box-shadow: 0 0 0 3px var(--mud-palette-primary), 0 0 0 9999px rgba(0, 0, 0, .45); }
.cw-guide-card { position: fixed; z-index: 2401; max-width: min(320px, calc(100vw - 16px)); padding: 12px 14px; display: flex; flex-direction: column; gap: 10px;
  background: var(--mud-palette-surface); color: var(--mud-palette-text-primary); border-radius: var(--mud-default-borderradius, 4px);
  box-shadow: var(--mud-elevation-8, 0 4px 16px rgba(0, 0, 0, .3)); font-family: var(--mud-typography-body2-family, inherit); font-size: .875rem; line-height: 1.4; }
.cw-guide-button { align-self: flex-end; border: 0; border-radius: var(--mud-default-borderradius, 4px); padding: 4px 12px; cursor: pointer;
  background: var(--mud-palette-primary); color: var(--mud-palette-primary-text); font: inherit; font-weight: 500; }
.cw-guide-button:focus-visible { outline: 2px solid var(--mud-palette-primary); outline-offset: 2px; }
@media (prefers-reduced-motion: no-preference) {
  .cw-guide-ring, .cw-guide-card { animation: cw-guide-in .18s ease-out; }
  @keyframes cw-guide-in { from { opacity: 0; } to { opacity: 1; } }
}`;

function ensureStyles() {
    if (!document.getElementById('cw-guide-styles')) {
        const style = document.createElement('style');
        style.id = 'cw-guide-styles';
        style.textContent = styles;
        document.head.append(style);
    }
}

export async function show(key, text, gotIt) {
    dismiss();
    // the drawer, the group or the tab may still be opening: wait up to two seconds for the place
    let element = null;
    for (let tries = 0; tries < 20; tries++) {
        element = find(key);
        if (element && !visible(element)) {
            openPanels(element);
        }
        if (element && visible(element)) {
            break;
        }
        await wait(100);
    }
    if (!element || !visible(element)) {
        return false;
    }

    const target = getComputedStyle(element).display === 'contents' ? (element.firstElementChild ?? element) : element;
    target.scrollIntoView({ block: 'center', inline: 'nearest' });

    ensureStyles();
    const ring = document.createElement('div');
    ring.className = 'cw-guide-ring';
    ring.setAttribute('aria-hidden', 'true');
    const card = document.createElement('div');
    card.className = 'cw-guide-card';
    card.setAttribute('role', 'dialog');
    card.setAttribute('aria-live', 'polite');
    const label = document.createElement('div');
    label.className = 'cw-guide-text';
    label.textContent = text;
    const button = document.createElement('button');
    button.type = 'button';
    button.className = 'cw-guide-button';
    button.textContent = gotIt;
    button.addEventListener('click', dismiss);
    card.append(label, button);
    card.setAttribute('aria-label', text);
    document.body.append(ring, card);

    const place = () => {
        const r = rectOf(element), pad = 6;
        Object.assign(ring.style, { left: `${r.left - pad}px`, top: `${r.top - pad}px`, width: `${r.width + 2 * pad}px`, height: `${r.height + 2 * pad}px` });
        const below = r.bottom + pad + 12 + card.offsetHeight < innerHeight;
        const left = Math.max(8, Math.min(r.left, innerWidth - card.offsetWidth - 8));
        Object.assign(card.style, { left: `${left}px`, top: `${below ? r.bottom + pad + 12 : Math.max(8, r.top - pad - 12 - card.offsetHeight)}px` });
    };
    const onKey = e => { if (e.key === 'Escape') { dismiss(); } };
    const onPointer = e => { if (!card.contains(e.target)) { dismiss(); } };
    const focused = document.activeElement;
    current = {
        remove() {
            removeEventListener('scroll', place, true);
            removeEventListener('resize', place);
            removeEventListener('keydown', onKey, true);
            removeEventListener('pointerdown', onPointer, true);
            removeEventListener('popstate', dismiss);
            ring.remove();
            card.remove();
            if (focused instanceof HTMLElement && document.contains(focused)) {
                focused.focus();
            }
        },
    };
    addEventListener('scroll', place, true);
    addEventListener('resize', place);
    addEventListener('keydown', onKey, true);
    addEventListener('pointerdown', onPointer, true);
    addEventListener('popstate', dismiss);
    place();
    button.focus({ preventScroll: true });
    return true;
}

export function dismiss() {
    current?.remove();
    current = null;
}

// the places on the page with their labels, for find_anchor and read_page
export function anchors() {
    const result = [];
    const add = (key, element, label) => {
        if (visible(element) && !result.some(a => a.key === key)) {
            result.push({ key, label: (label || element.getAttribute('aria-label') || element.textContent || '').trim().replace(/\s+/g, ' ').slice(0, 80) });
        }
    };
    document.querySelectorAll('[data-guide]').forEach(e => add(e.dataset.guide, e, e.dataset.guideLabel));
    document.querySelectorAll('[data-guide-tabs]').forEach(host => host.querySelectorAll('.mud-tab').forEach(tab => {
        const part = [...tab.classList].find(c => c.startsWith('cw-guide-tab-'));
        if (part) {
            add(`tab:${host.dataset.guideTabs}:${part.slice('cw-guide-tab-'.length)}`, tab);
        }
    }));
    return result.slice(0, 200);
}
