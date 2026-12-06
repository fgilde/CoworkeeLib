// The composer of a chat: files from the upload field, drag and drop and pasted images upload with progress; Enter sends unless a mention list is open.
const mentionLists = '.tt-mention-list, .ql-mention-list-container';

function mentionListOpen() {
    return [...document.querySelectorAll(mentionLists)].some(list => list.offsetParent !== null);
}

export function attach(host, dotnet, options) {
    let url = options.url;
    let maxBytes = options.maxBytes;

    const upload = file => {
        const id = crypto.randomUUID();
        dotnet.invokeMethodAsync('UploadStarted', id, file.name || 'pasted.png', file.size);
        if (file.size > maxBytes) {
            dotnet.invokeMethodAsync('UploadFailed', id, 413);
            return;
        }

        const request = new XMLHttpRequest();
        let reported = 0;
        request.open('POST', `${url}?name=${encodeURIComponent(file.name || 'pasted.png')}`);
        request.setRequestHeader('X-CSRF', '1');
        request.setRequestHeader('Content-Type', file.type || 'application/octet-stream');
        request.upload.onprogress = e => {
            const now = Date.now();
            if (e.lengthComputable && now - reported > 150) {
                reported = now;
                dotnet.invokeMethodAsync('UploadProgress', id, e.loaded, e.total);
            }
        };
        request.onload = () => request.status >= 200 && request.status < 300
            ? dotnet.invokeMethodAsync('UploadDone', id, request.responseText)
            : dotnet.invokeMethodAsync('UploadFailed', id, request.status);
        request.onerror = () => dotnet.invokeMethodAsync('UploadFailed', id, 0);
        request.send(file);
    };

    const files = list => [...(list || [])].filter(f => f.kind === undefined || f.kind === 'file').map(f => f.getAsFile ? f.getAsFile() : f).filter(Boolean);

    const onDrop = e => {
        const dropped = files(e.dataTransfer?.files);
        if (dropped.length) {
            e.preventDefault();
            e.stopPropagation();
            host.classList.remove('cw-chat-drop');
            dropped.forEach(upload);
        }
    };
    const onDragOver = e => {
        if ([...(e.dataTransfer?.types || [])].includes('Files')) {
            e.preventDefault();
            host.classList.add('cw-chat-drop');
        }
    };
    const onDragLeave = () => host.classList.remove('cw-chat-drop');
    const onPaste = e => {
        const pasted = files(e.clipboardData?.items);
        if (pasted.length) {
            e.preventDefault();
            e.stopPropagation();
            pasted.forEach(upload);
        }
    };
    const onKeyDown = e => {
        if (e.key === 'Enter' && !e.shiftKey && !e.isComposing && !mentionListOpen()) {
            e.preventDefault();
            e.stopPropagation();
            dotnet.invokeMethodAsync('SendFromEnter');
        }
    };

    host.addEventListener('drop', onDrop, true);
    host.addEventListener('dragover', onDragOver, true);
    host.addEventListener('dragleave', onDragLeave, true);
    host.addEventListener('paste', onPaste, true);
    host.addEventListener('keydown', onKeyDown, true);

    return {
        send: async (name, type, stream) => upload(new File([await stream.arrayBuffer()], name, { type: type || '' })),
        configure: (newUrl, newMax) => { url = newUrl; maxBytes = newMax; },
        dispose: () => {
            host.removeEventListener('drop', onDrop, true);
            host.removeEventListener('dragover', onDragOver, true);
            host.removeEventListener('dragleave', onDragLeave, true);
            host.removeEventListener('paste', onPaste, true);
            host.removeEventListener('keydown', onKeyDown, true);
        },
    };
}

export function scrollToEnd(element) {
    if (element) {
        element.scrollTop = element.scrollHeight;
    }
}

// A chat in a window of its own: a window of that name comes to the front instead of loading again.
export function popOut(url, name, width, height) {
    const features = `popup=yes,width=${width},height=${height}`;
    let target = null;
    try {
        target = window.open('', name, features);
    } catch {
        target = null;
    }
    if (!target) {
        return false;
    }
    let blank = true;
    try {
        blank = target.location.href === 'about:blank';
    } catch {
        blank = true;
    }
    if (blank) {
        target.location.href = url;
    }
    target.focus();
    return true;
}

// The chat page's dock (MudExDockLayout): which chats show (the front tab of every group) and the tab titles. Waits for dockview,
// which the layout loads on its own; false when it never comes (no browser, failed script).
export async function watchDock(layout, dotnet, listId, listWidth, storageKey, restored) {
    for (let i = 0; i < 100 && !layout?.api; i++) {
        await new Promise(resolve => setTimeout(resolve, 50));
    }
    const api = layout?.api;
    if (!api) {
        return false;
    }
    let shown = null;
    const report = () => {
        const ids = api.groups.map(g => g.activePanel?.id).filter(Boolean).sort();
        const key = ids.join('|');
        if (key !== shown) {
            shown = key;
            dotnet.invokeMethodAsync('ShownPanels', ids).catch(() => { });
        }
    };
    // MudEx workaround: a panel dragged into a new group keeps its render overlay where the old group was until the grid is measured
    // again (dockview, renderer 'always'); measure once the move is done. Belongs into MudExDockLayout (onDidMovePanel -> relayout),
    // remove it here once MudBlazor.Extensions does it
    const remeasure = () => setTimeout(() => {
        const box = layout.containerRef?.getBoundingClientRect();
        if (box?.width && box?.height) {
            try { api.layout(Math.round(box.width), Math.round(box.height), true); } catch { }
        }
    });
    // a layout built from the page splits its first two panels evenly, and so does the panel that comes back next to the list once
    // every chat is closed; the list only needs its own width, the chat gets the rest. Once per time the list has a neighbour again,
    // so a width the user drags stays, and only when the grid has a size of its own (a grid without one shares out the width later)
    // a restored arrangement keeps the width the user gave the list
    let fitted = !!restored;
    const fitList = () => {
        if (fitted || !listId || !listWidth || api.groups.length !== 2 || !(api.width > 0)) {
            return;
        }
        fitted = true;
        setTimeout(() => {
            try { api.getPanel(listId)?.group?.api?.setSize({ width: listWidth }); } catch { }
        });
    };
    const lonely = () => {
        if (api.groups.length < 2) {
            fitted = false;
        } else if (listSize > 0) {
            const width = listSize;
            setTimeout(() => {
                try { api.getPanel(listId)?.group?.api?.setSize({ width }); } catch { }
            });
        }
    };
    // the arrangement (open chats, side by side or as tabs, sizes) per user and browser; the page restores it on the next visit.
    // A dock that is going away (another page, a phone-sized window) removes its panels one by one: that is no arrangement to keep
    // the list's width once the layout settled: a chat group that closes hands its room to its neighbours, the list included, which keeps its width
    let saving = 0;
    let listSize = 0;
    const save = () => {
        clearTimeout(saving);
        saving = setTimeout(() => {
            if (!layout.containerRef?.isConnected) {
                return;
            }
            listSize = api.getPanel(listId)?.group?.api?.width ?? listSize;
            if (!storageKey) {
                return;
            }
            try {
                const chats = api.panels.some(p => p.id !== listId && p.id.startsWith('chat-') && p.id !== 'chat-none');
                if (chats) {
                    localStorage.setItem(storageKey, JSON.stringify(api.toJSON()));
                } else {
                    localStorage.removeItem(storageKey);
                }
            } catch { }
        }, 300);
    };
    layout.__cwChatWatch?.forEach(d => d?.dispose?.());
    layout.__cwChatWatch = [
        api.onDidLayoutChange(() => { report(); fitList(); save(); }),
        api.onDidMovePanel?.(remeasure),
        api.onDidAddGroup?.(() => { fitList(); remeasure(); }),
        api.onDidRemoveGroup?.(lonely)
    ];
    fitList();
    report();
    // a restored arrangement raised its changes before this watch: take its list width now (and keep it without the chats left out)
    save();
    return true;
}

// false while dockview does not have the panel yet: the caller tries again with the next render
export function retitle(layout, id, title) {
    const panel = layout?.api?.getPanel(id);
    panel?.api?.setTitle(title);
    return !!panel;
}

// ---- which chats the user sees, across his windows of this browser (ChatPresence) ----
// every window says on a channel per user which chats it shows; a hidden window (minimised, tab in the background) shows none,
// a window that goes away (closed, navigated, put into the back-forward cache) says so and comes back on pageshow.
// ponytail: no heartbeat; a window killed without pagehide (a crash) keeps its last chats until the other windows reload,
// add a heartbeat with expiry if that shows up in practice
let presence = null;

export function presenceStart(channelName) {
    if (presence?.name === channelName) {
        return true;
    }
    presenceStop();
    if (typeof BroadcastChannel === 'undefined') {
        return false;
    }
    const p = presence = {
        name: channelName,
        channel: new BroadcastChannel(channelName),
        id: globalThis.crypto?.randomUUID?.() ?? String(Math.random()),
        mine: [],
        others: new Map()
    };
    const post = message => {
        try { p.channel.postMessage({ ...message, from: p.id }); } catch { }
    };
    p.publish = () => post({ type: 'show', ids: document.visibilityState === 'visible' ? p.mine : [] });
    p.bye = () => post({ type: 'bye' });
    p.channel.onmessage = ({ data }) => {
        if (!data || data.from === p.id) {
            return;
        }
        if (data.type === 'show') {
            p.others.set(data.from, Array.isArray(data.ids) ? data.ids : []);
        } else if (data.type === 'bye') {
            p.others.delete(data.from);
        } else if (data.type === 'hello') {
            p.publish();
        }
    };
    document.addEventListener('visibilitychange', p.publish);
    window.addEventListener('focus', p.publish);
    window.addEventListener('pageshow', p.publish);
    window.addEventListener('pagehide', p.bye);
    post({ type: 'hello' });
    p.publish();
    return true;
}

export function presenceShow(ids) {
    if (presence) {
        presence.mine = Array.isArray(ids) ? ids : [];
        presence.publish();
    }
}

export function presenceElsewhere(id) {
    for (const ids of presence?.others.values() ?? []) {
        if (ids.includes(id)) {
            return true;
        }
    }
    return false;
}

export function presenceStop() {
    const p = presence;
    if (!p) {
        return;
    }
    presence = null;
    p.bye();
    document.removeEventListener('visibilitychange', p.publish);
    window.removeEventListener('focus', p.publish);
    window.removeEventListener('pageshow', p.publish);
    window.removeEventListener('pagehide', p.bye);
    try { p.channel.close(); } catch { }
}
