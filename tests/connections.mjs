// Run from the repository root with Node 24 after dotnet build Bridge.
import assert from "node:assert/strict";
import { spawn } from "node:child_process";
import { once } from "node:events";
import { mkdtemp, writeFile, rm } from "node:fs/promises";
import { createServer } from "node:net";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { setTimeout as sleep } from "node:timers/promises";

const dir = await mkdtemp(join(tmpdir(), "oms-connections-"));
const host = "127.0.0.1";
const counts = { easy: 0, vmix: 0 };
const servers = [];
async function listen(id) {
  const server = createServer(socket => {
    counts[id]++;
    socket.on("error", () => {});
    socket.on("data", data => {
      if (id === "vmix" && data.toString().includes("XML")) {
        const xml = '<vmix><inputs><input number="1" key="camera" title="Test feed"/></inputs></vmix>\r\n';
        socket.write("XML " + Buffer.byteLength(xml) + "\r\n" + xml);
      }
      if (id === "easy" && data.toString().includes('"connect"'))
        socket.write('{"action":"paired"}\r\n');
    });
  });
  servers.push(server);
  server.listen(0, host);
  await once(server, "listening");
  return { host, port: server.address().port };
}
let bridge, ws, pulse, settings, base, serial = 0;
async function until(test) {
  for (let i = 0; i < 200; i++) {
    if (test()) return;
    await sleep(50);
  }
  assert.fail("Timeout: " + test);
}
async function start() {
  settings = undefined;
  const probe = createServer().listen(0, host);
  await once(probe, "listening");
  const port = probe.address().port;
  base = `http://${host}:${port}`;
  probe.close();
  await once(probe, "close");
  bridge = spawn("dotnet", ["Bridge/bin/Debug/net10.0/OneManShow.Bridge.dll",
    "--data", dir, "--port", String(port)], { stdio: ["ignore", "pipe", "inherit"] });
  bridge.stdout.resume();
  for (let i = 0; i < 150; i++) {
    if (bridge.exitCode !== null) assert.fail("Bridge exited");
    if (await fetch(`http://${host}:${port}/api/v1/health`).catch(() => false)) break;
    await sleep(100);
  }
  ws = new WebSocket(`ws://${host}:${port}/ws/v1`);
  let active = false;
  ws.onmessage = ({data}) => {
    const msg = JSON.parse(data);
    if (msg.type === "connections") settings = msg;
    if (msg.type === "role") active = msg.active;
    if (msg.type === "error") assert.fail(msg.error);
  };
  await until(() => settings && active);
  pulse = setInterval(() => ws.send('{"type":"ping"}'), 700);
}
function command(device, action, value) {
  ws.send(JSON.stringify({ type: "command", id: String(++serial), device, action, value }));
}
async function stop() {
  clearInterval(pulse);
  ws?.close();
  if (bridge && bridge.exitCode === null && !bridge.killed) {
    const done = once(bridge, "exit");
    bridge.kill();
    await done;
  }
}
try {
  await writeFile(join(dir, "devices.json"), JSON.stringify({
    easy: await listen("easy"), vmix: await listen("vmix")
  }));
  await start();
  await until(() => counts.easy === 1 && counts.vmix === 1);
  assert.deepEqual(settings.startup, { easy: true, vmix: true });
  if (process.platform === "win32") {
    const assign = async (slot, source) => (await fetch(base + "/api/v1/video/mini/" + slot, {
      method:"PUT", headers:{"Content-Type":"application/json"}, body:JSON.stringify({source})
    })).status;
    await sleep(800);
    assert.equal(await assign("program","vmix:camera"),200);
    assert.equal(await assign("4","vmix:camera"),200);
    assert.equal(await assign("5","vmix:camera"),400);
    assert.equal(await assign("monitor","vmix:missing"),400);
  }
  command("easy", "reconnect");
  await until(() => counts.easy === 2);
  assert.equal(counts.vmix, 1);
  command("vmix", "reconnect");
  await until(() => counts.vmix === 2);
  command("easy", "startup", "off");
  await until(() => !settings.startup.easy);
  assert.ok(settings.loaded.includes("easy"));
  await stop();
  await start();
  await until(() => counts.vmix === 3);
  assert.deepEqual(settings.loaded, ["vmix"]);
  if (process.platform === "win32") {
    const settings = await (await fetch(base + "/api/v1/video")).json();
    assert.equal(settings.routes["mini:program"],"vmix:camera");
    assert.equal(settings.routes["mini:4"],"vmix:camera");
  }
  assert.equal(counts.easy, 2);
  command("easy", "reconnect");
  await until(() => counts.easy === 3 && settings.loaded.includes("easy"));
  assert.equal(settings.startup.easy, false);
  assert.equal(counts.vmix, 3);
  assert.equal(settings.atemHost, "");
  await stop();
  await writeFile(join(dir, "devices.json"), JSON.stringify({ atem: { host, port: 49910 } }));
  await start();
  assert.equal(settings.atemHost, host);
  assert.ok(settings.loaded.includes("atem"));
  command("atem", "address", "");
  await until(() => settings.atemHost === "" && !settings.loaded.includes("atem"));
  await stop();
  await start();
  assert.equal(settings.atemHost, "");
  assert.deepEqual(settings.startup, {});
  console.log("Passed independent reconnect, persisted startup and manual load");
} finally {
  await stop();
  servers.forEach(s => s.close());
  await rm(dir, { recursive: true, force: true });
}
