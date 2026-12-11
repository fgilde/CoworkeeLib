// Tells the frame page (NavFrame) when the browser did not show the framed page: the page's content security policy, fixed when the app loaded, blocked
// the frame (a newer origin of the navigation), or the frame did not load in the time given. The token says which watch reports.
export function watch(frame, origin, timeout, token, page) {
    let reported = false;
    const report = reason => {
        if (!reported) {
            reported = true;
            page.invokeMethodAsync('OnBlocked', reason, token);
        }
    };
    const violation = e => {
        const directive = e.effectiveDirective || e.violatedDirective || '';
        if ((directive.startsWith('frame-src') || directive.startsWith('child-src')) && (e.blockedURI || '').toLowerCase().startsWith(origin.toLowerCase())) {
            report('policy');
        }
    };
    const loaded = () => clearTimeout(timer);
    const timer = setTimeout(() => report('timeout'), timeout);
    document.addEventListener('securitypolicyviolation', violation);
    frame.addEventListener('load', loaded);
    return {
        dispose() {
            clearTimeout(timer);
            document.removeEventListener('securitypolicyviolation', violation);
            frame.removeEventListener('load', loaded);
        },
    };
}
