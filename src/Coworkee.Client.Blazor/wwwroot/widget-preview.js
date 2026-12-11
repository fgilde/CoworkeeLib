// the preview of a web component on the developer portal: the frame (on the API's origin, the widgets' frame page) reports its height and the
// widget's events; only messages of that frame from that origin count, every other window's are ignored.
// "As me" (session(tokenUrl)): the signed-in user's access token from the BFF (tokenUrl, same origin with the X-CSRF header) goes to that frame by
// message, only to the widgets' origin and never in an address; again before it runs out, and whenever the frame (re)loads and says it is ready.
export function listen(frame, origin, dotnet) {
    let tokenUrl = null, cached = null, timer = null;

    const token = async () => {
        if (cached && cached.until - Date.now() > 60000) return cached;
        const response = await fetch(tokenUrl, { headers: { 'X-CSRF': '1' }, credentials: 'same-origin', cache: 'no-store' });
        if (!response.ok) return null;
        const data = await response.json();
        return cached = { data, until: Date.now() + (Number(data.expires_in) || 0) * 1000 };
    };

    const handOver = async () => {
        clearTimeout(timer);
        const url = tokenUrl;
        if (!url) return;
        let current = null;
        try {
            current = await token();
        } catch {
        }

        if (!current || url !== tokenUrl) return;
        const left = Math.max(0, Math.floor((current.until - Date.now()) / 1000));
        frame.contentWindow?.postMessage({ type: 'cw-frame-token', access_token: current.data.access_token, expires_in: left, name: current.data.name }, origin);
        // a fresh one before the frame shows signed out (30 s before the end); the BFF renews the session's token in its last minute
        timer = setTimeout(() => { cached = null; handOver(); }, Math.max(5, left - 45) * 1000);
    };

    const handler = e => {
        if (e.origin !== origin || e.source !== frame.contentWindow) return;
        const data = e.data;
        if (data?.type === 'cw-frame-height' && typeof data.height === 'number') {
            // room for popovers (selects, menus): they are fixed in the frame and not part of its height
            frame.style.height = `${Math.min(Math.max(data.height, 320), 1600)}px`;
        } else if (data?.type === 'cw-frame-ready') {
            handOver();
        } else if (data?.type === 'cw-frame-event' && typeof data.name === 'string') {
            let detail;
            try {
                detail = JSON.stringify(data.detail ?? null);
            } catch {
                detail = 'null';
            }
            dotnet.invokeMethodAsync('OnFrameEvent', data.name, detail);
        }
    };
    window.addEventListener('message', handler);
    return {
        // the token's address for "As me", null for "External"
        session: url => {
            tokenUrl = url || null;
            cached = null;
            handOver();
        },
        dispose: () => {
            tokenUrl = null;
            clearTimeout(timer);
            window.removeEventListener('message', handler);
        },
    };
}
