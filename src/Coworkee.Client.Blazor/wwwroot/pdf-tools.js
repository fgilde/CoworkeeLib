// "Open in PDF tools": Stirling-PDF has no address that opens a document. The tab opens at once (still in the click, so no popup blocker stops it),
// then goes to Stirling's page coworkee-open.html, which says when it is ready; the PDF goes only to that page's origin.
export function open(fileUrl, name, waitingText) {
    const target = window.open('', '_blank');
    if (!target) return false;
    target.document.title = name;
    target.document.body.textContent = waitingText;
    const file = fetch(fileUrl, { credentials: 'same-origin' }).then(r => { if (!r.ok) throw new Error(`${r.status}`); return r.blob(); });
    fetch('api/v1/pdf-tools/open', { credentials: 'same-origin', headers: { Accept: 'application/json' } })
        .then(r => { if (!r.ok) throw new Error(`${r.status}`); return r.json(); })
        .then(page => {
            const origin = new URL(page.url).origin;
            const onMessage = async e => {
                if (e.source !== target || e.origin !== origin || !e.data || e.data.type !== 'coworkee-pdf-ready') return;
                window.removeEventListener('message', onMessage);
                try {
                    target.postMessage({ type: 'coworkee-pdf', name, file: await file }, origin);
                } catch {
                    // the file could not be read: Stirling stays open without it
                }
            };
            window.addEventListener('message', onMessage);
            // the sign-in at the auth server may come first; after five minutes the tab gets no document
            setTimeout(() => window.removeEventListener('message', onMessage), 300000);
            target.location.href = page.url;
        })
        .catch(() => target.close());
    return true;
}
