// Calls of the chat over LiveKit: the official livekit-client (lib/livekit-client, shipped with the library, no CDN) joins the room with the token
// of the server. Blazor renders the tiles; this module attaches the video of each participant into its tile ([data-call-video], [data-call-screen])
// and plays the others' audio, and reports who is there, who speaks and what is on to .NET (CallChanged, CallEnded, CallProblem).
const base = new URL('.', import.meta.url).href;
let loading;

function livekit() {
    return loading ??= new Promise((resolve, reject) => {
        if (window.LivekitClient) {
            resolve(window.LivekitClient);
            return;
        }
        const tag = document.createElement('script');
        tag.src = base + 'lib/livekit-client/livekit-client.umd.js';
        tag.onload = () => resolve(window.LivekitClient);
        tag.onerror = () => {
            loading = undefined;
            reject(new Error('livekit-client could not be loaded'));
        };
        document.head.appendChild(tag);
    });
}

class Call {
    constructor(lk, room, host, dotnet) {
        this.lk = lk;
        this.room = room;
        // the tiles of the stage: one stage per window, so the document by default
        this.host = host ?? document;
        this.dotnet = dotnet;
        this.speaking = new Set();
        this.pending = 0;
        this.ended = false;
        this.audio = document.createElement('div');
        this.audio.hidden = true;
        document.body.appendChild(this.audio);
    }

    // one report per animation frame at most: speakers change many times a second
    report() {
        if (this.pending || this.ended) {
            return;
        }
        this.pending = requestAnimationFrame(() => {
            this.pending = 0;
            if (!this.ended) {
                this.dotnet.invokeMethodAsync('CallChanged', this.state()).catch(() => { });
                this.sync();
            }
        });
    }

    state() {
        const { Track } = this.lk;
        const local = this.room.localParticipant;
        const people = [local, ...this.room.remoteParticipants.values()];
        return {
            connection: this.room.state,
            canPlayAudio: this.room.canPlaybackAudio,
            microphone: local.isMicrophoneEnabled,
            camera: local.isCameraEnabled,
            screen: local.isScreenShareEnabled,
            participants: people.map(p => ({
                identity: p.identity,
                name: p.name || p.identity,
                local: p === local,
                microphone: p.isMicrophoneEnabled,
                camera: !!p.getTrackPublication(Track.Source.Camera)?.track && !p.getTrackPublication(Track.Source.Camera).isMuted,
                screen: !!p.getTrackPublication(Track.Source.ScreenShare)?.track,
                speaking: p.isSpeaking,
                quality: p.connectionQuality,
            })),
        };
    }

    // every video into the tile Blazor rendered for it; tiles come and go with renders, so this runs after each one
    sync() {
        const { Track } = this.lk;
        const people = [this.room.localParticipant, ...this.room.remoteParticipants.values()];
        for (const p of people) {
            this.place(p, Track.Source.Camera, `[data-call-video="${p.identity}"]`);
            this.place(p, Track.Source.ScreenShare, `[data-call-screen="${p.identity}"]`);
        }
    }

    place(participant, source, selector) {
        const publication = participant.getTrackPublication(source);
        const track = publication?.track;
        const target = this.host.querySelector(selector);
        if (!target) {
            return;
        }
        const shown = target.querySelector('video');
        if (!track || publication.isMuted) {
            this.drop(shown);
            return;
        }
        if (shown && shown.dataset.track === track.sid) {
            return;
        }
        this.drop(shown);
        const video = track.attach();
        video.dataset.track = track.sid ?? '';
        video.trackRef = track;
        video.muted = true;
        video.playsInline = true;
        target.appendChild(video);
    }

    // a video element out of its tile: detached from its track first, else the track keeps it (and its stream) alive
    drop(video) {
        if (!video) {
            return;
        }
        video.trackRef?.detach(video);
        video.remove();
    }

    async set(source, on) {
        const local = this.room.localParticipant;
        try {
            if (source === 'microphone') {
                await local.setMicrophoneEnabled(on);
            } else if (source === 'camera') {
                await local.setCameraEnabled(on);
            } else {
                await local.setScreenShareEnabled(on, { audio: true });
            }
        } catch (error) {
            // the browser or the user refused the device (NotAllowedError), or there is none (NotFoundError); a cancelled screen picker is no problem
            if (error?.name !== 'NotAllowedError' || source !== 'screen') {
                this.dotnet.invokeMethodAsync('CallProblem', source, error?.name ?? 'Error').catch(() => { });
            }
        }
        this.report();
    }

    async devices() {
        const list = [];
        for (const kind of ['audioinput', 'videoinput', 'audiooutput']) {
            try {
                const active = this.room.getActiveDevice(kind);
                for (const device of await this.lk.Room.getLocalDevices(kind, false)) {
                    list.push({ kind, id: device.deviceId, label: device.label, active: device.deviceId === active });
                }
            } catch {
                // a browser without output selection (Firefox, Safari) lists no speakers
            }
        }
        return list;
    }

    async switchDevice(kind, id) {
        try {
            await this.room.switchActiveDevice(kind, id);
        } catch (error) {
            this.dotnet.invokeMethodAsync('CallProblem', kind, error?.name ?? 'Error').catch(() => { });
        }
    }

    async startAudio() {
        await this.room.startAudio();
        this.report();
    }

    async leave() {
        this.ended = true;
        await this.room.disconnect(true);
        this.cleanup();
    }

    cleanup() {
        this.ended = true;
        if (this.pending) {
            cancelAnimationFrame(this.pending);
        }
        this.audio.querySelectorAll('audio').forEach(a => this.drop(a));
        this.audio.remove();
        this.host.querySelectorAll('[data-call-video] video, [data-call-screen] video').forEach(v => this.drop(v));
    }
}

/** Connects to the room with the server's token, the microphone (and camera) on; resolves with the call once connected. */
export async function join(host, dotnet, url, token, video) {
    const lk = await livekit();
    const { Room, RoomEvent, Track, DisconnectReason } = lk;
    const room = new Room({ adaptiveStream: true, dynacast: true, audioCaptureDefaults: { echoCancellation: true, noiseSuppression: true } });
    const call = new Call(lk, room, host, dotnet);
    const report = () => call.report();
    room
        .on(RoomEvent.ParticipantConnected, report)
        .on(RoomEvent.ParticipantDisconnected, report)
        .on(RoomEvent.TrackSubscribed, (track) => {
            if (track.kind === Track.Kind.Audio) {
                const audio = track.attach();
                audio.trackRef = track;
                call.audio.appendChild(audio);
            }
            report();
        })
        .on(RoomEvent.TrackUnsubscribed, (track) => {
            track.detach().forEach(element => element.remove());
            report();
        })
        .on(RoomEvent.TrackMuted, report)
        .on(RoomEvent.TrackUnmuted, report)
        .on(RoomEvent.LocalTrackPublished, report)
        .on(RoomEvent.LocalTrackUnpublished, report)
        .on(RoomEvent.ActiveSpeakersChanged, report)
        .on(RoomEvent.ConnectionQualityChanged, report)
        .on(RoomEvent.ConnectionStateChanged, report)
        .on(RoomEvent.AudioPlaybackStatusChanged, report)
        .on(RoomEvent.MediaDevicesChanged, report)
        .on(RoomEvent.Disconnected, reason => {
            if (call.ended) {
                return;
            }
            call.cleanup();
            // the same user joined the room in another window: LiveKit lets one connection per identity stay. The server removes who is out of the
            // call (left elsewhere, no member any more) and closes the room when the call ends
            const why = reason === DisconnectReason.DUPLICATE_IDENTITY ? 'elsewhere'
                : reason === DisconnectReason.PARTICIPANT_REMOVED ? 'removed'
                : reason === DisconnectReason.CLIENT_INITIATED || reason === DisconnectReason.ROOM_DELETED ? 'left' : 'lost';
            dotnet.invokeMethodAsync('CallEnded', why).catch(() => { });
        });
    await room.connect(url, token);
    await call.set('microphone', true);
    if (video) {
        await call.set('camera', true);
    }
    call.report();
    return call;
}

let ringing;

/** A soft two-tone ring every three seconds while a call rings, silent where the browser allows no sound yet (no click on the page so far). */
export function ring(on) {
    if (!on) {
        ringing?.stop();
        ringing = undefined;
        return;
    }
    if (ringing) {
        return;
    }
    const context = new (window.AudioContext || window.webkitAudioContext)();
    const tone = (at, frequency) => {
        const oscillator = context.createOscillator();
        const gain = context.createGain();
        oscillator.frequency.value = frequency;
        gain.gain.setValueAtTime(0, at);
        gain.gain.linearRampToValueAtTime(0.12, at + 0.02);
        gain.gain.linearRampToValueAtTime(0, at + 0.35);
        oscillator.connect(gain).connect(context.destination);
        oscillator.start(at);
        oscillator.stop(at + 0.4);
    };
    const play = () => {
        const now = context.currentTime;
        tone(now, 880);
        tone(now + 0.45, 660);
    };
    play();
    const timer = setInterval(play, 3000);
    ringing = { stop: () => { clearInterval(timer); context.close().catch(() => { }); } };
}

/** Three short falling tones: a call ended unanswered (nobody answered, declined, busy); silent where the browser allows no sound yet. */
export function endTone() {
    try {
        const context = new (window.AudioContext || window.webkitAudioContext)();
        [620, 520, 420].forEach((frequency, i) => {
            const at = context.currentTime + i * 0.22;
            const oscillator = context.createOscillator();
            const gain = context.createGain();
            oscillator.frequency.value = frequency;
            gain.gain.setValueAtTime(0, at);
            gain.gain.linearRampToValueAtTime(0.1, at + 0.02);
            gain.gain.linearRampToValueAtTime(0, at + 0.18);
            oscillator.connect(gain).connect(context.destination);
            oscillator.start(at);
            oscillator.stop(at + 0.2);
        });
        setTimeout(() => context.close().catch(() => { }), 1000);
    } catch {
        // no audio in this browser
    }
}

/** The stage in full screen (the browser's), or back. */
export async function fullscreen(element, on) {
    try {
        if (on && !document.fullscreenElement) {
            await element.requestFullscreen();
        } else if (!on && document.fullscreenElement) {
            await document.exitFullscreen();
        }
    } catch {
        // no full screen in this browser or frame
    }
}
