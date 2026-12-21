export function download(fileName, contentType, content) {
    const url = URL.createObjectURL(new Blob([content], { type: contentType }));
    const link = document.createElement('a');
    link.href = url;
    link.download = fileName;
    link.click();
    URL.revokeObjectURL(url);
}

export function downloadUrl(url, fileName) {
    const link = document.createElement('a');
    link.href = url;
    link.download = fileName;
    link.click();
}

// opens a page of this app in a new tab and says whether the browser let it: without a click before (e.g. after an awaited answer) it
// blocks the popup and window.open returns null. Not with 'noopener', which makes it return null always; the opener is cut by hand
// instead. Another site is never opened here (it would get the opener and the referrer): false, the caller offers a link.
export function openTab(url) {
    if (new URL(url, location.href).origin !== location.origin) return false;
    const tab = window.open(url, '_blank');
    if (!tab) return false;
    tab.opener = null;
    return true;
}

let pointerX = null;

export function trackPointer() {
    if (!window.__coworkeePointer) {
        window.__coworkeePointer = true;
        document.addEventListener('pointerdown', e => pointerX = e.clientX, true);
    }
}

// MudBlazor.Extensions applies the options of a new dialog to the first .mud-dialog it has not extended yet. A dialog opened with the plain
// MudBlazor ShowAsync is never extended, so a side sheet opened from inside it styled the outer dialog and stayed hidden itself.
// When a dialog is added, the ones already open are marked as extended. ponytail: goes when MudEx targets the dialog by its id.
export function guardNestedDialogs() {
    if (window.__coworkeeNestedDialogs) return;
    window.__coworkeeNestedDialogs = true;
    new MutationObserver(mutations => {
        const added = mutations.flatMap(m => Array.from(m.addedNodes)).filter(n => n.nodeType === 1 && (n.matches('.mud-dialog') || n.querySelector('.mud-dialog')));
        if (added.length === 0) return;
        document.querySelectorAll('.mud-dialog:not([data-mud-extended=true])').forEach(d => {
            if (!added.some(n => n.contains(d))) {
                d.__extended = true;
                d.setAttribute('data-mud-extended', 'true');
            }
        });
    }).observe(document.body, { childList: true, subtree: true });
}

export function pointerOnLeft() {
    const rtl = document.dir === 'rtl' || document.documentElement.dir === 'rtl';
    return !rtl && pointerX !== null && pointerX < window.innerWidth / 2;
}

export function resizeImage(dataUrl, max) {
    return new Promise(resolve => {
        const image = new Image();
        image.onload = () => {
            const scale = Math.min(1, max / Math.max(image.width, image.height));
            const canvas = document.createElement('canvas');
            canvas.width = Math.round(image.width * scale);
            canvas.height = Math.round(image.height * scale);
            canvas.getContext('2d').drawImage(image, 0, 0, canvas.width, canvas.height);
            resolve(canvas.toDataURL('image/webp', 0.9));
        };
        image.onerror = () => resolve(null);
        image.src = dataUrl;
    });
}

// null brings back the icon the page came with
// the head script setting: its script tags run once per page load. The app's Content-Security-Policy allows no inline scripts but eval, so inline
// JavaScript runs through an indirect eval (global scope, as a script tag); scripts with src load as tags and need their host in script-src
export function injectHeadScript(html) {
    if (!html || document.head.querySelector('meta[name="cw-head-script"]')) {
        return;
    }

    document.head.appendChild(Object.assign(document.createElement('meta'), { name: 'cw-head-script' }));
    const template = document.createElement('template');
    template.innerHTML = html;
    for (const old of template.content.querySelectorAll('script')) {
        const javascript = !old.type || /^(text|application)\/javascript$/i.test(old.type);
        if (javascript && !old.src) {
            try {
                (0, eval)(old.textContent);
            } catch (error) {
                console.warn('The head script failed', error);
            }

            continue;
        }

        const script = document.createElement('script');
        for (const attribute of old.attributes) {
            script.setAttribute(attribute.name, attribute.value);
        }

        script.text = old.textContent;
        document.head.appendChild(script);
    }

    for (const element of template.content.querySelectorAll('noscript, iframe')) {
        document.body.appendChild(element.cloneNode(true));
    }
}

export function setFavicon(href) {
    let links = [...document.querySelectorAll('link[rel~="icon"]')];
    if (!links.length) {
        if (!href) {
            return;
        }
        links = [document.head.appendChild(Object.assign(document.createElement('link'), { rel: 'icon' }))];
    }
    for (const link of links) {
        link.dataset.cwHref ??= link.getAttribute('href') ?? '';
        link.dataset.cwType ??= link.getAttribute('type') ?? '';
        link.setAttribute('href', href ?? link.dataset.cwHref);
        link.setAttribute('type', href ? '' : link.dataset.cwType);
    }
}

// the server-rendered loading screen of Coworkee.Bff (absent in apps without it); the cookie lets the next one use the user's mode, theme and language
export function hideLoadingScreen(mode, theme, culture) {
    const values = Object.entries({ mode, theme, culture }).filter(([, value]) => value).map(([key, value]) => `${key}=${encodeURIComponent(value)}`);
    document.cookie = `coworkee-loading=${values.join('&')}; path=/; max-age=31536000; samesite=lax`;
    window.coworkeeLoadingScreen?.hide();
}

// the setup page of a second tab leaves once the system is set up: it looks again on focus and when another tab finishes (storage event)
export function watchSetup(dotnet) {
    const recheck = () => dotnet.invokeMethodAsync('RecheckAsync');
    const heard = e => e.key === 'coworkee-setup-done' && recheck();
    window.addEventListener('focus', recheck);
    window.addEventListener('storage', heard);
    return { dispose: () => { window.removeEventListener('focus', recheck); window.removeEventListener('storage', heard); } };
}

export function setupDone() {
    try {
        localStorage.setItem('coworkee-setup-done', String(Date.now()));
    } catch {
        // storage blocked: the other tabs look again when they get the focus
    }
}

export function onHotkey(dotnet, key) {
    const handler = e => {
        if ((e.ctrlKey || e.metaKey) && !e.altKey && !e.shiftKey && e.key.toLowerCase() === key) {
            e.preventDefault();
            dotnet.invokeMethodAsync('ToggleFromHotkey');
        }
    };
    document.addEventListener('keydown', handler);
    return { dispose: () => document.removeEventListener('keydown', handler) };
}

// the tab bar of StickyMergeTabs sticks at its computed top (--cw-sticky-top: below the top app bar, 0 without one), so the state follows the layout:
// "stuck" once the sentinel above it passed that line, "merged" once a sticky MudEx toolbar of the open panel reached it as well
export function observeStuck(sentinel, root) {
    let frame = 0;
    const bar = () => root.querySelector(':scope > .mud-tabs > .mud-tabs-tabbar') ?? root;
    const update = () => {
        frame = 0;
        const tabs = bar();
        const toolbar = root.querySelector('.mud-ex-toolbar-sticky');
        const top = parseFloat(getComputedStyle(tabs).top);
        const sticky = getComputedStyle(tabs).position === 'sticky' && !Number.isNaN(top);
        root.toggleAttribute('has-toolbar', !!toolbar);
        root.toggleAttribute('stuck', sticky && sentinel.getBoundingClientRect().top < top);
        root.toggleAttribute('merged', sticky && !!toolbar && toolbar.getBoundingClientRect().top <= top + 1);
        root.style.setProperty('--cw-stuck-height', `${toolbar?.offsetHeight ?? 0}px`);
        root.style.setProperty('--cw-stuck-tabs-width', `${root.hasAttribute('merged') ? tabs.offsetWidth : 0}px`);
    };
    const schedule = () => frame ||= requestAnimationFrame(update);
    document.addEventListener('scroll', schedule, { capture: true, passive: true });
    window.addEventListener('resize', schedule);
    const resize = new ResizeObserver(schedule);
    resize.observe(root);
    resize.observe(bar());
    update();
    return {
        dispose: () => {
            cancelAnimationFrame(frame);
            document.removeEventListener('scroll', schedule, { capture: true });
            window.removeEventListener('resize', schedule);
            resize.disconnect();
        },
    };
}

// the end of a list scrolled into view: asks .NET for more (true while more may come) and asks again while the end stays in view
export function observeEnd(element, dotnet, method) {
    let busy = false;
    const observer = new IntersectionObserver(async entries => {
        if (busy || !entries.some(e => e.isIntersecting)) {
            return;
        }
        busy = true;
        try {
            if (await dotnet.invokeMethodAsync(method)) {
                // a fresh observation reports whether the end is still in view
                observer.unobserve(element);
                observer.observe(element);
            }
        } finally {
            busy = false;
        }
    });
    observer.observe(element);
    return { dispose: () => observer.disconnect() };
}

// a row of a virtualized list (its top and height in pixels) scrolled into the middle of the list, unless it is in view already
export function scrollIntoRange(element, top, height) {
    if (element && (top < element.scrollTop || top + height > element.scrollTop + element.clientHeight)) {
        element.scrollTop = Math.max(0, top - (element.clientHeight - height) / 2);
    }
}

export function submitOnEnter(element, dotnet) {
    if (!element) {
        return;
    }

    element.addEventListener('keydown', e => {
        if (e.key === 'Enter' && !e.shiftKey && !e.isComposing) {
            e.preventDefault();
            dotnet.invokeMethodAsync('SubmitFromEnter');
        }
    });
}

export function scrollToEnd(element) {
    if (element) {
        element.scrollTop = element.scrollHeight;
    }
}

// the rows of a table that scroll inside it (FillHeight): another page starts at its first row
export function scrollRowsToTop(table) {
    table?.querySelector('.mud-table-container')?.scrollTo({ top: 0 });
}

// back to the page the user came from (a link that only opens something, e.g. /assistant); a link opened on its own goes home
export function backOrHome() {
    if (history.length > 1) {
        history.back();
    } else {
        location.replace(document.baseURI);
    }
}

export function focus(element) {
    element?.focus();
}

let monacoLoading = null;

const loadedScripts = new Set();

// a failed tag is removed and a loaded one is remembered, so a retry never adds a script twice
async function loadScript(src) {
    if (loadedScripts.has(src)) {
        return;
    }

    await new Promise((resolve, reject) => {
        const script = Object.assign(document.createElement('script'), { src, onload: resolve, onerror: () => (script.remove(), reject(new Error(`Cannot load ${src}`))) });
        document.head.appendChild(script);
    });
    loadedScripts.add(src);
}

// BlazorMonaco's own scripts, loaded once and in this order, so host apps need no script tags
export function loadMonaco() {
    monacoLoading ??= (async () => {
        if (!window.monaco) {
            const base = '_content/BlazorMonaco';
            await loadScript(`${base}/jsInterop.js`);
            await loadScript(`${base}/lib/monaco-editor/min/vs/loader.js`);
            await loadScript(`${base}/lib/monaco-editor/min/vs/editor/editor.main.js`);
        }
        // editor.main.js defines window.monaco asynchronously after its script has loaded
        for (let i = 0; !window.monaco && i < 200; i++) {
            await new Promise(r => setTimeout(r, 50));
        }
        if (!window.monaco) {
            monacoLoading = null;
        }
        return !!window.monaco;
    })().catch(() => (monacoLoading = null, false));
    return monacoLoading;
}

export function prefersDark() {
    return window.matchMedia('(prefers-color-scheme: dark)').matches;
}

export function utcOffsetMinutes(year, month, day, hour, minute) {
    return -new Date(year, month - 1, day, hour, minute).getTimezoneOffset();
}

// the Quill mention module only accepts letters while typing, placeholders also contain dots, digits and underscores
export async function widenMentionChars(root) {
    for (let attempt = 0; attempt < 50; attempt++) {
        const container = root?.querySelector('.ql-container');
        const mention = container && window.Quill?.find(container)?.getModule('mention');
        if (mention?.options) {
            mention.options.allowedChars = /^[\p{L}\p{N}._\s]*$/u;
            return true;
        }

        await new Promise(resolve => setTimeout(resolve, 100));
    }

    return false;
}

// opens the placeholder (mention) list at the cursor of the visual mail editor, Quill or TipTap
export function openPlaceholders(root) {
    const container = root?.querySelector('.ql-container');
    const quill = container && window.Quill?.find(container);
    // a placeholder right after a word gets a space before it
    if (quill?.getModule) {
        const index = quill.getSelection(true)?.index ?? 0;
        if (index > 0 && /\S/.test(quill.getText(index - 1, 1))) {
            quill.insertText(index, ' ', 'user');
            quill.setSelection(index + 1, 0, 'silent');
        }
        quill.getModule('mention')?.openMenu('{');
        return;
    }

    const editor = root?.querySelector('.tt-container')?.mudTiptapEdit?.editor;
    if (editor) {
        // TipTap opens the list only after a space, a line start or a chip
        const { from } = editor.state.selection;
        const before = editor.state.doc.textBetween(Math.max(0, from - 1), from, '\n', '\n');
        editor.chain().focus().insertContent(before && !/\s/.test(before) ? ' {' : '{').run();
    }
}

// Ctrl+Space opens the placeholder list; the second brace of {{ is not typed, so {{ works like {
export function placeholderKeys(root) {
    if (!root || root.__cwPlaceholderKeys) {
        return;
    }

    root.__cwPlaceholderKeys = true;
    root.addEventListener('keydown', e => {
        if (e.key === ' ' && e.ctrlKey && !e.altKey && !e.shiftKey) {
            e.preventDefault();
            openPlaceholders(root);
        } else if (e.key === '{') {
            const selection = window.getSelection();
            const node = selection?.anchorNode;
            if (selection?.isCollapsed && node?.nodeType === Node.TEXT_NODE && node.data[selection.anchorOffset - 1] === '{') {
                e.preventDefault();
            }
        }
    }, true);
}

// the protected chips of the visual editor (MailBodyEditor.EditChip): a click on one hands its place among the chips and its source to .NET,
// which may replace it
export function chipClicks(root, dotnet) {
    if (!root || root.__cwChipClicks) {
        return;
    }

    root.__cwChipClicks = true;
    const raw = chip => {
        try {
            const data = JSON.parse(chip.getAttribute('data-__data-json') || 'null');
            return typeof data?.raw === 'string' ? data.raw : null;
        } catch {
            return null;
        }
    };
    root.addEventListener('click', e => {
        const chip = e.target instanceof Element ? e.target.closest('span.mention') : null;
        const source = chip && root.contains(chip) ? raw(chip) : null;
        if (source === null) {
            return;
        }

        const chips = [...root.querySelectorAll('span.mention')].filter(c => raw(c) !== null);
        dotnet.invokeMethodAsync('OnChipClicked', chips.indexOf(chip), source);
    });
}

// the stop track of GradientEditor: a press on the track adds a stop there, a stop follows the pointer while dragged (one call per frame);
// positions in whole percent of the track's width
export function gradientTrack(track, dotnet) {
    let frame = 0;
    let pending = null;
    const position = e => {
        const box = track.getBoundingClientRect();
        return Math.round(Math.min(Math.max((e.clientX - box.left) / box.width, 0), 1) * 100);
    };
    const down = e => {
        if (e.button !== 0) return;
        const stop = e.target.closest('[data-stop]');
        if (!stop) {
            dotnet.invokeMethodAsync('AddStop', position(e));
            return;
        }

        e.preventDefault();
        stop.focus();
        stop.setPointerCapture(e.pointerId);
        const index = Number(stop.dataset.stop);
        dotnet.invokeMethodAsync('SelectStop', index);
        const move = m => {
            pending = position(m);
            frame ||= requestAnimationFrame(() => {
                frame = 0;
                dotnet.invokeMethodAsync('DragStop', pending);
            });
        };
        const up = () => {
            stop.removeEventListener('pointermove', move);
            stop.removeEventListener('pointerup', up);
            stop.removeEventListener('pointercancel', up);
        };
        stop.addEventListener('pointermove', move);
        stop.addEventListener('pointerup', up);
        stop.addEventListener('pointercancel', up);
    };
    track.addEventListener('pointerdown', down);
    return { dispose: () => { cancelAnimationFrame(frame); track.removeEventListener('pointerdown', down); } };
}

// the captcha test of the sign-in page: the auth server's widget page in the frame posts every solved token (or that reCAPTCHA v3 failed); only that frame counts.
// The frame reaches the auth server through a redirect, so its origin is not known up front: the first message pins it (the page posts its height at once),
// and a frame navigated elsewhere afterwards, or an opaque origin, is not heard
export function onCaptchaToken(frame, dotnet) {
    let origin = null;
    const handler = e => {
        if (e.source !== frame.contentWindow || e.data?.type !== 'coworkee-captcha' || e.origin === 'null' || (origin ??= e.origin) !== e.origin) return;
        if (typeof e.data.height === 'number') {
            // a challenge below the widget: the frame grows with it (up to the dialog's room)
            frame.style.height = `${Math.min(Math.max(e.data.height, 90), 640)}px`;
            return;
        }

        dotnet.invokeMethodAsync('CaptchaAnswered', typeof e.data.token === 'string' ? e.data.token : null);
    };
    window.addEventListener('message', handler);
    return { dispose: () => window.removeEventListener('message', handler) };
}

// files dropped anywhere on host go to the file input as if picked there (its change event uploads them); host gets cw-drop-over while files hover
export function dropFilesOn(host, input) {
    const hasFiles = e => [...(e.dataTransfer?.types || [])].includes('Files');
    const over = e => {
        if (hasFiles(e) && !input.disabled) {
            e.preventDefault();
            host.classList.add('cw-drop-over');
        }
    };
    const leave = e => {
        if (!host.contains(e.relatedTarget)) {
            host.classList.remove('cw-drop-over');
        }
    };
    const drop = e => {
        host.classList.remove('cw-drop-over');
        const file = e.dataTransfer?.files?.[0];
        if (!file || input.disabled) {
            return;
        }

        e.preventDefault();
        const picked = new DataTransfer();
        picked.items.add(file);
        input.files = picked.files;
        input.dispatchEvent(new Event('change', { bubbles: true }));
    };
    host.addEventListener('dragover', over);
    host.addEventListener('dragleave', leave);
    host.addEventListener('drop', drop);
    return {
        dispose: () => {
            host.removeEventListener('dragover', over);
            host.removeEventListener('dragleave', leave);
            host.removeEventListener('drop', drop);
        },
    };
}

let idle;

/**
 * Tells .NET (IdleChanged) whether nobody used any window of this app in this browser for awayAfter ms: every window writes its last activity to
 * localStorage, every window compares the latest one with the clock. Reports "not away" at the start.
 */
export function watchIdle(dotnet, awayAfter) {
    unwatchIdle();
    const key = 'coworkee.activity';
    let away = false;
    let written = 0;
    const report = value => dotnet.invokeMethodAsync('IdleChanged', value).catch(() => { });
    const check = () => {
        let last = written;
        try { last = Math.max(last, Number(localStorage.getItem(key)) || 0); } catch { }
        const now = Date.now() - last >= awayAfter;
        if (now !== away) {
            away = now;
            report(away);
        }
    };
    const touch = () => {
        const now = Date.now();
        if (now - written > 5000) {
            written = now;
            try { localStorage.setItem(key, String(now)); } catch { }
        }
        if (away) {
            check();
        }
    };
    const shown = () => document.visibilityState === 'visible' && touch();
    const events = ['pointerdown', 'pointermove', 'keydown', 'wheel', 'touchstart', 'focus'];
    events.forEach(name => window.addEventListener(name, touch, { passive: true }));
    document.addEventListener('visibilitychange', shown);
    touch();
    report(false);
    const timer = setInterval(check, Math.min(15000, Math.max(1000, awayAfter / 4)));
    idle = {
        stop: () => {
            clearInterval(timer);
            events.forEach(name => window.removeEventListener(name, touch));
            document.removeEventListener('visibilitychange', shown);
        }
    };
}

export function unwatchIdle() {
    idle?.stop();
    idle = undefined;
}

// a section of a page by its id, at the top of the view (its scroll-margin-top keeps it clear of the app bar); an id that is not there does nothing
export function scrollToSection(id) {
    document.getElementById(id)?.scrollIntoView({ behavior: 'smooth', block: 'start' });
}

// the environment page locks once its tab stayed hidden for more than a minute: it hears when the tab is hidden or shown again
export function watchHidden(dotnet) {
    const changed = () => dotnet.invokeMethodAsync('HiddenChanged', document.visibilityState === 'hidden');
    document.addEventListener('visibilitychange', changed);
    return { stop: () => document.removeEventListener('visibilitychange', changed) };
}

// the formula editor: the input inside its element, the cursor in it, and the keys of its open completion list (data-completing="true")
const formulaInput = element => element?.querySelector('textarea, input');

export function formulaCaret(element) {
    const input = formulaInput(element);
    return input ? input.selectionStart ?? input.value.length : -1;
}

// the text right away (the input keeps what it shows while it has the focus) and the cursor after what was put in
export function formulaSet(element, text, at) {
    const input = formulaInput(element);
    if (!input) {
        return;
    }

    input.value = text;
    input.focus();
    input.setSelectionRange(at, at);
}

export function formulaKeys(element, dotnet) {
    const listed = ['ArrowUp', 'ArrowDown', 'Enter', 'Tab', 'Escape'];
    const down = e => {
        if (e.ctrlKey && e.key === ' ') {
            e.preventDefault();
            dotnet.invokeMethodAsync('Key', 'Open');
        } else if (element.dataset.completing === 'true' && listed.includes(e.key)) {
            e.preventDefault();
            e.stopPropagation();
            dotnet.invokeMethodAsync('Key', e.key);
        }
    };
    const moved = e => {
        if (['ArrowLeft', 'ArrowRight', 'Home', 'End'].includes(e.key)) {
            dotnet.invokeMethodAsync('Key', 'Moved');
        }
    };
    element.addEventListener('keydown', down, true);
    element.addEventListener('keyup', moved);
    return { stop: () => { element.removeEventListener('keydown', down, true); element.removeEventListener('keyup', moved); } };
}
