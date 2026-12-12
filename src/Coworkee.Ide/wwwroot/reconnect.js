// Blazor's reconnect states in the IDE pane: a host that is gone must never leave a blank page.
const modal = document.getElementById("components-reconnect-modal");

modal.addEventListener("components-reconnect-state-changed", event => {
    const state = event.detail.state;
    modal.dataset.state = state;
    if (state === "show" || state === "retrying" || state === "failed" || state === "paused" || state === "resume-failed") {
        if (!modal.open) {
            modal.showModal();
        }
    } else if (state === "hide") {
        modal.close();
    } else if (state === "rejected") {
        // the host runs, the circuit is gone: a fresh page
        location.reload();
    }
});

// Escape must not hide the dialog over a dead page
modal.addEventListener("cancel", event => event.preventDefault());

document.getElementById("ide-reconnect-retry").addEventListener("click", async () => {
    modal.dataset.state = "show";
    try {
        if (await Blazor.reconnect()) {
            return;
        }

        if (Blazor.resumeCircuit && await Blazor.resumeCircuit()) {
            modal.close();
            return;
        }

        location.reload();
    } catch {
        modal.dataset.state = "failed";
    }
});

// the shells catch this address and start a new host
document.getElementById("ide-reconnect-restart").addEventListener("click", () => {
    location.href = "coworkee-ide://restart";
});
