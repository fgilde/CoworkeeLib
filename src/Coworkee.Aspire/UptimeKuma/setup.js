// Runs inside the Uptime Kuma container in place of its own command (node -e, see CoworkeeApp.UptimeKuma.cs): starts Kuma, then sets it up over its
// socket.io API, the one its web UI uses (Kuma has no REST API for this). On every start, so it is idempotent: the administrator, a monitor for every
// service of the app, the status page and the settings. Only monitors it created itself (their description) are changed or removed.
require("./server/server.js");
const { io } = require("socket.io-client");

const env = process.env;
const marker = "Provisioned by Coworkee: changed on every start of the container";
const log = (message) => console.log(`[coworkee] ${message}`);
const user = env.COWORKEE_KUMA_USER;
const password = env.COWORKEE_KUMA_PASSWORD;
const slug = env.COWORKEE_KUMA_STATUS_SLUG;
const group = "Services";

const wanted = [];
for (let i = 0; env[`COWORKEE_KUMA_MONITOR_${i}_NAME`]; i++) {
    wanted.push({
        name: env[`COWORKEE_KUMA_MONITOR_${i}_NAME`],
        url: env[`COWORKEE_KUMA_MONITOR_${i}_URL`],
        accepted: [env[`COWORKEE_KUMA_MONITOR_${i}_ACCEPT`] || "200-299"],
    });
}

const sleep = (ms) => new Promise((resolve) => setTimeout(resolve, ms));

// the server listens once its database is migrated: try until it answers
async function connect() {
    for (let attempt = 0; ; attempt++) {
        try {
            return await new Promise((resolve, reject) => {
                const socket = io(`http://localhost:${env.UPTIME_KUMA_PORT || 3001}`, { transports: ["websocket"], reconnection: false, timeout: 5000 });
                const monitors = { list: {} };
                socket.on("monitorList", (list) => (monitors.list = list));
                socket.once("autoLogin", () => resolve({ socket, monitors, loggedIn: true }));
                socket.once("loginRequired", () => resolve({ socket, monitors, loggedIn: false }));
                socket.once("connect_error", (error) => {
                    socket.close();
                    reject(error);
                });
            });
        } catch (error) {
            if (attempt === 120) {
                throw error;
            }

            await sleep(2000);
        }
    }
}

async function main() {
    const { socket, monitors, loggedIn } = await connect();
    const call = (event, ...args) =>
        new Promise((resolve, reject) => {
            socket.timeout(60000).emit(event, ...args, (error, result) => (error ? reject(error) : resolve(result)));
        });
    const ok = (result, what) => {
        if (!result?.ok) {
            throw new Error(`${what}: ${result?.msg ?? "no answer"}`);
        }

        return result;
    };

    try {
        if (await call("needSetup")) {
            ok(await call("setup", user, password), "Creating the administrator");
            log(`administrator ${user} created`);
        }

        if (loggedIn) {
            // Kuma's own login is off behind the sign-in proxy; it keeps the app's administrator for when it comes back on
            await resetAdministrator();
        } else if (!(await call("login", { username: user, password, token: "" })).ok) {
            // the administrator of the deployment changed (or someone changed the password in Kuma): the app's applies, like Grafana's
            await resetAdministrator();
            ok(await call("login", { username: user, password, token: "" }), "Signing in");
            log(`administrator reset to ${user}`);
        }

        // the list arrives before the answer
        ok(await call("getMonitorList"), "Reading the monitors");
        const existing = Object.values(monitors.list);
        const ids = [];
        for (const monitor of wanted) {
            let current = existing.find((m) => m.name === monitor.name && m.description === marker);
            if (current && (current.url !== monitor.url || JSON.stringify(current.accepted_statuscodes) !== JSON.stringify(monitor.accepted))) {
                // ponytail: an address changed (another port): replaced, its history starts again; editMonitor wants the whole form
                ok(await call("deleteMonitor", current.id, false), `Removing ${monitor.name}`);
                current = undefined;
            }

            if (!current) {
                const result = ok(
                    await call("add", {
                        type: "http",
                        name: monitor.name,
                        description: marker,
                        url: monitor.url,
                        method: "GET",
                        interval: 60,
                        retryInterval: 60,
                        resendInterval: 0,
                        maxretries: 1,
                        timeout: 48,
                        // a sign-in proxy redirects to the auth server's browser address, unreachable from here: the redirect is the answer
                        maxredirects: 0,
                        accepted_statuscodes: monitor.accepted,
                        // the development certificates of a local run
                        ignoreTls: true,
                        active: true,
                        notificationIDList: {},
                        conditions: [],
                        kafkaProducerBrokers: [],
                        kafkaProducerSaslOptions: {},
                        rabbitmqNodes: [],
                    }),
                    `Adding ${monitor.name}`
                );
                ids.push(result.monitorID);
                log(`monitor ${monitor.name} (${monitor.url}) added`);
            } else {
                ids.push(current.id);
            }
        }

        // services that are gone (a tool switched off)
        for (const monitor of existing.filter((m) => m.description === marker && !wanted.some((w) => w.name === m.name))) {
            ok(await call("deleteMonitor", monitor.id, false), `Removing ${monitor.name}`);
            log(`monitor ${monitor.name} removed`);
        }

        await statusPage(call, ok, ids);
        await settings(call, ok);
        log("setup done");
    } finally {
        socket.close();
    }
}

// in Kuma's own process: the server's database connection (Kuma has one user)
async function resetAdministrator() {
    const { R } = require("redbean-node");
    const User = require("./server/model/user");
    const admin = await R.findOne("user");
    await R.exec("UPDATE `user` SET username = ? WHERE id = ?", [user, admin.id]);
    await User.resetPassword(admin.id, password);
}

// the public status page: created once, its group "Services" follows the monitors on every start; other groups and the page's texts stay as edited
async function statusPage(call, ok, ids) {
    let page = await call("getStatusPage", slug);
    if (!page.ok) {
        ok(await call("addStatusPage", env.COWORKEE_KUMA_STATUS_TITLE, slug), "Adding the status page");
        page = ok(await call("getStatusPage", slug), "Reading the status page");
        page.config.description = env.COWORKEE_KUMA_STATUS_DESCRIPTION ?? null;
        log(`status page /status/${slug} added`);
    }

    const response = await fetch(`http://localhost:${env.UPTIME_KUMA_PORT || 3001}/api/status-page/${slug}`);
    const groups = response.ok ? (await response.json()).publicGroupList ?? [] : [];
    const list = groups.map((g) => ({ id: g.id, name: g.name, monitorList: g.monitorList.map((m) => ({ id: m.id })) }));
    const services = list.find((g) => g.name === group) ?? list[list.push({ name: group, monitorList: [] }) - 1];
    services.monitorList = ids.map((id) => ({ id }));
    const config = { ...page.config, logo: page.config.icon, analyticsType: page.config.analyticsType ?? null };
    ok(await call("saveStatusPage", slug, config, page.config.icon ?? "", list), "Saving the status page");
}

// behind the sign-in proxy the auth server decides who gets in: Kuma's own login is switched off (disableAuth), the address links point to is the public one
async function settings(call, ok) {
    const current = ok(await call("getSettings"), "Reading the settings").data;
    const changes = { disableAuth: env.COWORKEE_KUMA_DISABLE_AUTH === "true" };
    if (env.COWORKEE_KUMA_PRIMARY_URL) {
        changes.primaryBaseURL = env.COWORKEE_KUMA_PRIMARY_URL;
    }

    if (Object.entries(changes).some(([key, value]) => (current[key] ?? false) !== value)) {
        ok(await call("setSettings", { ...current, ...changes }, password), "Saving the settings");
        log(`settings ${JSON.stringify(changes)} saved`);
    }
}

main().catch((error) => console.error(`[coworkee] setup of Uptime Kuma failed: ${error.message}`));
