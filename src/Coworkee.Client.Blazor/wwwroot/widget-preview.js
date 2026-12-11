// the preview of a web component on the developer portal: the frame (the widgets' frame page, on the API's origin or, "as me", on this one through
// the backend) reports its height and the widget's events; only messages of that frame from those origins count, every other window's are ignored
export function listen(frame, origins, dotnet) {
    const handler = e => {
        if (!origins.includes(e.origin) || e.source !== frame.contentWindow) return;
        const data = e.data;
        if (data?.type === 'cw-frame-height' && typeof data.height === 'number') {
            // room for popovers (selects, menus): they are fixed in the frame and not part of its height
            frame.style.height = `${Math.min(Math.max(data.height, 320), 1600)}px`;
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
    return { dispose: () => window.removeEventListener('message', handler) };
}
