// Run from the repository root with Node 24 after dotnet build Bridge.
import assert from "node:assert/strict";
import { spawn } from "node:child_process";
import { once } from "node:events";
import { mkdtemp, writeFile, rm } from "node:fs/promises";
import { createServer } from "node:net";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { setTimeout as sleep } from "node:timers/promises";

const dir = await mkdtemp(join(tmpdir(), "stagebraid-connections-"));
const host = "127.0.0.1";
const counts = { easy: 0, vmix: 0 };
const servers = [];
const functions = [], takes = [], devices = {};
async function listen(id) {
  const host = id === "easy" ? "127.0.0.2" : "127.0.0.3";
  const server = createServer(socket => {
    counts[id]++;
    socket.on("error", () => {});
    let buffer = "";
    socket.setEncoding("utf8");
    socket.on("data", data => {
      buffer += data;
      const lines = buffer.split("\r\n");
      buffer = lines.pop();
      for (const line of lines) receive(line);
    });
    function receive(line) {
      if (id === "vmix" && line === "XML") {
        const xml = '<vmix><inputs><input number="1" key="camera" title="Test feed"/></inputs><overlays><overlay number="5">1</overlay></overlays></vmix>\r\n';
        socket.write("XML " + Buffer.byteLength(xml) + "\r\n" + xml);
      }
      if (line.startsWith("FUNCTION ")) functions.push(line);
      if (id !== "easy") return;
      const msg = JSON.parse(line);
      const reply = obj => socket.write(JSON.stringify(obj)+"\r\n");
      if (msg.action === "connect") {
        reply({action:"paired"});
        reply({action:"status",schedulerev:"42",liverev:"0",rectype:0,pres_rowid:"7",slide_rowid:"10",permissions:1,requestrev:"93"});
      }
      if (msg.action === "GetScheduleData") {
        const list = Buffer.alloc(116);
        list[0]=2; list[4]=42; list[12]=7; list[28]=2;
        list[40]=10; list[48]=1; list[56]=11; list[64]=1;
        list[72]=16; list[88]=1; list[100]=25; list[108]=1;
        reply({action:"ScheduleData", size:list.length});
        socket.write(list);
      }
      if (msg.action === "getSlideInfo")
        reply({...msg,action:"slideInfo",title:"Test",content:"Slide "+msg.slide_rowid});
      if (msg.action === "status") {
        takes.push(msg);
        reply({...msg,liverev:String(takes.length)});
      }
    }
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
  bridge = spawn("dotnet", ["Bridge/bin/Debug/net10.0/StageBraid.Bridge.dll",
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
    if (msg.type === "snapshot") for (const d of msg.devices) devices[d.id] = d;
    if (msg.type === "delta") devices[msg.device.id] = msg.device;
    if (msg.type === "connections") settings = msg;
    if (msg.type === "role") active = msg.active;
    if (msg.type === "error") assert.fail(msg.error);
  };
  await until(() => settings && active);
  pulse = setInterval(() => ws.send('{"type":"ping"}'), 700);
}
function command(device, action, value, bus="program") {
  ws.send(JSON.stringify({ type: "command", id: String(++serial), device, action, value, bus }));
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
  const easy = await listen("easy"), vmix = await listen("vmix");
  await writeFile(join(dir, "devices.json"), JSON.stringify({ easy, vmix }));
  await start();
  await until(() => counts.easy === 1 && counts.vmix === 1);
  assert.deepEqual(settings.startup, { easy: true, vmix: true });
  assert.deepEqual(settings.destinations.easy, { ...easy, local: true });
  assert.deepEqual(settings.destinations.vmix, { ...vmix, local: true });
  await until(() => devices.easy?.schedule?.[0]?.title && devices.vmix?.overlays?.length);
  command("easy","browseSlides","7");
  await until(() => devices.easy.browsing?.slides[1].ready);
  assert.equal(devices.easy.browsing.slides[1].text,"Slide 11");
  assert.equal(takes.length,0);
  command("easy","takeSlide","42:7:11");
  await until(() => takes.length === 1);
  assert.deepEqual([takes[0].pres_rowid,takes[0].slide_rowid,takes[0].requestrev],[7,11,"93"]);
  await until(() => devices.easy.slide === 2);
  command("easy","nextItem");
  await until(() => devices.easy.total === 1 && devices.easy.slide === 1);
  assert.deepEqual([takes[1].rectype,takes[1].pres_rowid,takes[1].slide_rowid],[0,16,25]);
  command("easy","previousItem");
  await until(() => devices.easy.total === 2 && devices.easy.slide === 1);
  assert.deepEqual([takes[2].pres_rowid,takes[2].slide_rowid],[7,10]);
  command("vmix","inputs","camera","preview");
  for (const action of ["overlayPreview","overlayIn","overlayOut"]) command("vmix",action,"5:camera");
  await until(() => functions.length === 4);
  assert.deepEqual(functions,["FUNCTION PreviewInput Input=camera","FUNCTION PreviewOverlayInput5 Input=camera",
    "FUNCTION OverlayInput5In Input=camera","FUNCTION OverlayInput5Out"]);
  console.log("Passed schedule browse, direct slide selection, preview and overlay routing");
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
  await stop();
  await writeFile(join(dir, "devices.json"), JSON.stringify({ atem: { host: "127.0.0.4", port: 49910 } }));
  await start();
  assert.equal(settings.atemHost, "127.0.0.4");
  assert.equal(settings.destinations.atem.port, 49910);
  console.log("Passed independent reconnect, persisted startup and manual load");
} finally {
  await stop();
  servers.forEach(s => s.close());
  await rm(dir, { recursive: true, force: true });
}
