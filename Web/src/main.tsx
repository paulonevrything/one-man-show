import { uniqueId } from "./id";
import { createRoot } from "react-dom/client";
import { useState, useEffect, useRef } from "react";
import {
  Pencil,
  ChevronDown,
  Settings2,
  MonitorPlay,
  X,
  Plus,
  Check,
  Wifi,
  Grid2X2,
  PanelRight,
  Square,
  Columns2,
  PanelRightOpen,
  Maximize,
  Minimize,
  ArrowUpRight,
  Save,
  Layers,
  RefreshCw,
} from "lucide-react";
import { Card, images, Reconnect } from "./Panel";
import { Motion, VideoSources } from "./Motion";
import { MiniMonitor } from "./MiniMonitor";
import {
  initial,
  names,
  connect,
  take,
  send,
  useBridge,
  notify,
  type Profile,
  type Id,
} from "./store";
import "./style.css";

function App() {
  const [profiles, setProfiles] = useState<Record<string, Profile>>({});
  const [key, select] = useState(localStorage.current || "default");
  const [profile, set] = useState<Profile>(initial);
  const [edit, editing] = useState(false),
    [focus, zoom] = useState<Id>(),
    [modal, open] = useState("");
  const active = useBridge((s) => s.active),
    ready = useBridge((s) => s.ready),
    demo = useBridge((s) => s.demo),
    notice = useBridge((s) => s.notice),
    pair = useBridge((s) => s.pair);
  const [preview, show] = useState(false);
  const panels = profile.panels;
  const loaded = useBridge((s) => s.loaded);
  const availablePanels = panels.filter(
    (p) => !loaded || loaded.includes(p.id),
  );
  useEffect(() => {
    if (ready)
      fetch("/api/v1/profiles")
        .then((r) => r.json())
        .then((p) => {
          setProfiles(p);
          if (p[key]) set(p[key]);
        })
        .catch(() => notify("Cannot load profiles"));
  }, [ready]);
  useEffect(() => {
    if (!active) editing(false);
  }, [active]);
  useEffect(() => {
    const close = (e: KeyboardEvent) => {
      if (e.key === "Escape") {
        open("");
        zoom(undefined);
        show(false);
      }
    };
    window.addEventListener("keydown", close);
    return () => window.removeEventListener("keydown", close);
  }, []);
  if (pair) return <Pair />;
  function load(id: string) {
    select(id);
    localStorage.current = id;
    set(profiles[id] || initial());
    open("");
    zoom(undefined);
    editing(false);
  }
  async function save(copy = false) {
    const name = copy
      ? prompt("Profile name", profile.name + " copy")?.trim()
      : profile.name;
    if (!name) return;
    const id = copy ? uniqueId() : key;
    const value = { ...profile, name };
    try {
      const r = await fetch("/api/v1/profiles/" + id, {
        method: "PUT",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify(value),
      });
      if (!r.ok) throw Error();
      setProfiles({ ...profiles, [id]: value });
      select(id);
      localStorage.current = id;
      set(value);
      editing(false);
      open("");
      notify("Dashboard saved");
    } catch {
      notify("Could not save this profile");
    }
  }
  const visible = edit
    ? panels
    : focus
      ? panels.filter((p) => p.id === focus)
      : availablePanels.slice(0, profile.count);
  return (
    <>
      <header>
        <div className="brand">
          <img src="/brand.svg" alt="" />
          StageBraid
        </div>
        <div className="divider" />
        <button
          className="profile"
          onClick={() => open("Profiles")}
          disabled={edit}
        >
          <Layers />
          {profile.name}
          <ChevronDown />
        </button>
        <span className="spacer" />
        <button className="connected" onClick={() => open("Connections")}>
          <Wifi />
          {!ready ? "Reconnecting" : active ? "Connected" : "Standby"}
        </button>
        {demo && <span className="badge">Simulator</span>}
        <button aria-label="Settings" onClick={() => open("Connections")}>
          <Settings2 />
        </button>
      </header>
      <main>
        <nav>
          <h1>
            {edit ? "Edit dashboard" : focus ? names[focus] : "Dashboard"}
          </h1>
          {focus ? (
            <button className="secondary" onClick={() => zoom(undefined)}>
              <Grid2X2 />
              All panels
            </button>
          ) : (
            <div className="layouts">
              {[Square, Columns2, PanelRight, Grid2X2].map((Icon, i) => (
                <button
                  key={i}
                  title={i + 1 + " panels"}
                  aria-label={i + 1 + " panels"}
                  disabled={!edit && i >= availablePanels.length}
                  aria-pressed={
                    Math.min(
                      profile.count,
                      edit ? panels.length : availablePanels.length,
                    ) ===
                    i + 1
                  }
                  onClick={() => set({ ...profile, count: i + 1 })}
                >
                  {i === 2 ? (
                    <svg
                      viewBox="0 0 24 24"
                      stroke="currentColor"
                      strokeWidth="2"
                      fill="none"
                    >
                      <rect x="3" y="3" width="18" height="18" rx="3" />
                      <path d="M12 3v18m0-9h9" />
                    </svg>
                  ) : (
                    <Icon />
                  )}
                </button>
              ))}
            </div>
          )}
          <span className="spacer" />
          {edit ? (
            <>
              <button className="secondary" onClick={() => load(key)}>
                Cancel
              </button>
              <button className="secondary" onClick={() => save(true)}>
                Save as
              </button>
              <button className="primary" onClick={() => save()}>
                <Check />
                Save
              </button>
            </>
          ) : (
            <>
              {!demo && (
                <button
                  className="secondary miniOpen"
                  onClick={() => {
                    show(false);
                    open("ATEM Mini");
                  }}
                >
                  <MonitorPlay /> ATEM<span className="optional"> Mini</span>
                </button>
              )}
              <button className="secondary" onClick={() => show(!preview)}>
                <MonitorPlay />
                Preview
              </button>
              {active ? (
                <button
                  className="secondary"
                  onClick={() => {
                    editing(true);
                    zoom(undefined);
                    show(false);
                  }}
                >
                  <Pencil />
                  Edit<span className="optional"> dashboard</span>
                </button>
              ) : (
                <button className="primary" disabled={!ready} onClick={take}>
                  Take control
                </button>
              )}
            </>
          )}
        </nav>
        <div
          className={"grid count" + visible.length + (edit ? " editing" : "")}
        >
          {!visible.length && (
            <div className="emptyApps">
              <h2>No apps loaded</h2>
              <p>Connect an app or choose which apps to load at startup.</p>
              <button className="primary" onClick={() => open("Connections")}>
                Open Connections
              </button>
            </div>
          )}
          {visible.map((p, i) => (
            <Card
              key={p.id}
              p={p}
              index={i}
              edit={edit}
              disabled={!ready || !active}
              focus={!!focus}
              zoom={() => zoom(focus ? undefined : p.id)}
              change={(value) =>
                set({
                  ...profile,
                  panels: panels.map((q) => (q.id === p.id ? value : q)),
                })
              }
              move={(dir) => {
                const next = panels.slice();
                next.splice(i, 1);
                next.splice(i + dir, 0, p);
                set({ ...profile, panels: next });
              }}
            />
          ))}
        </div>
      </main>
      {modal && (
        <div className="shade" onClick={() => open("")}>
          <aside
            role="dialog"
            className={modal === "ATEM Mini" ? "miniDialog" : ""}
            onClick={(e) => e.stopPropagation()}
          >
            <div className="row">
              <h2>{modal}</h2>
              <span className="spacer" />
              <button aria-label="Close" onClick={() => open("")}>
                <X />
              </button>
            </div>
            {modal === "ATEM Mini" ? (
              <MiniMonitor />
            ) : modal === "Profiles" ? (
              <>
                {Object.entries({ default: initial(), ...profiles }).map(
                  ([id, p]) => (
                    <button className="row" key={id} onClick={() => load(id)}>
                      <Layers />
                      {p.name}
                      <span className="spacer" />
                      {id === key && <Check />}
                    </button>
                  ),
                )}
                {active && (
                  <button className="row" onClick={() => save(true)}>
                    <Plus />
                    Save as new profile
                  </button>
                )}
              </>
            ) : (
              <Connections mini={() => open("ATEM Mini")} />
            )}
          </aside>
        </div>
      )}
      {preview && <Monitor close={() => show(false)} />}
      {notice && <div role="status">{notice}</div>}
    </>
  );
}
function Pair() {
  return (
    <div className="shade">
      <aside>
        <h2>Pair with StageBraid</h2>
        <form
          onSubmit={async (e) => {
            e.preventDefault();
            const r = await fetch("/api/v1/pair", {
              method: "POST",
              headers: { "Content-Type": "application/json" },
              body: JSON.stringify(
                Object.fromEntries(new FormData(e.currentTarget)),
              ),
            });
            if (r.ok) connect();
            else
              alert("Invalid or expired code. Get a new code from the bridge.");
          }}
        >
          <input required name="name" placeholder="Tablet name" />
          <input
            required
            name="code"
            placeholder="Six-digit bridge code"
            inputMode="numeric"
          />
          <button className="primary">Pair tablet</button>
        </form>
      </aside>
    </div>
  );
}
function Connections({ mini }: { mini: () => void }) {
  const { devices, demo, active, ready, loaded, startup, pending, destinations } =
    useBridge();
  return (
    <>
      <p>
        {demo
          ? "Simulator · Sample images and controls. No production devices are connected."
          : "Startup choices are saved automatically and apply the next time the bridge starts. Connecting now won’t change them."}
      </p>
      {!demo && <p>Set each app’s computer and port in the Windows bridge under Edit app addresses and ports.</p>}
      {Object.values(devices).map((d) => (
        <div className="connectionApp" key={d.id}>
          <div className="row">
            <i className={"dot " + (d.status === "Connected" ? "green" : "")} />
            <div className="connectionName">
              {names[d.id]}
              {destinations[d.id] && (
                <small>
                  {destinations[d.id]?.local && "Bridge PC · "}
                  {destinations[d.id]?.host || "Automatic discovery"}
                  {destinations[d.id]?.port
                    ? " · Port " + destinations[d.id]?.port
                    : " · Auto port"}
                </small>
              )}
              <small>
                {!ready
                  ? "Bridge offline"
                  : demo
                    ? d.status
                    : startup[d.id] === undefined
                      ? "Not configured"
                      : !loaded?.includes(d.id)
                        ? "Not loaded"
                        : d.status}
              </small>
            </div>
            <span className="spacer" />
            {!demo && <Reconnect id={d.id} />}
          </div>
          {!demo && startup[d.id] !== undefined && (
            <label>
              <input
                type="checkbox"
                aria-label={"Load " + names[d.id] + " on startup"}
                disabled={
                  !ready ||
                  !active ||
                  Object.values(pending).includes(d.id + "startup")
                }
                checked={!!startup[d.id]}
                onChange={(e) =>
                  send(d.id, "startup", e.target.checked ? "on" : "off")
                }
              />
              Load on startup
            </label>
          )}
          {d.id === "easy" && d.status === "Pairing" && (
            <p>Approve StageBraid in EasyWorship’s Remote menu.</p>
          )}
          {!demo && d.status === "Connected" && <VideoSources device={d} />}
          {!demo && d.id === "atem" && (
            <button className="secondary" onClick={mini}>
              <MonitorPlay />
              ATEM Mini controls & video
            </button>
          )}
        </div>
      ))}
      <p>
        {active ? "Active controller" : "Read-only backup"} · {location.host}
      </p>
      <button className="secondary" onClick={() => location.reload()}>
        <RefreshCw />
        Reload dashboard
      </button>
    </>
  );
}
function Monitor({ close }: { close: () => void }) {
  const { devices, demo, active } = useBridge();
  const [assigned, setAssigned] = useState<string[]>([]);
  const panels: { app: Id | "mini"; id: string; label: string }[] = [];
  if (!demo) {
    for (const id of assigned) {
      panels.push({
        app: "mini",
        id,
        label:
          "ATEM Mini · " +
          (id === "program"
            ? "Program"
            : id === "monitor"
              ? "Monitor"
              : "HDMI " + id),
      });
    }
    for (const app of ["atem", "vmix", "easy", "free"] as Id[]) {
      const device = devices[app];
      if (device?.status !== "Connected") continue;
      if (device.inputs)
        for (const input of device.inputs)
          panels.push({
            app,
            id: input.id,
            label: names[app] + " · " + input.name,
          });
      else panels.push({ app, id: app, label: names[app] });
    }
  }
  const [selection, selectPanel] = useState("");
  const selected =
    panels.find((p) => p.app + ":" + p.id === selection) ??
    (selection === "worker" ? undefined : panels[0]);
  const [big, expand] = useState(false);
  const [sources, list] = useState<string[]>(
    demo ? ["ATEM Program", "vMix Program", "EasyWorship", "FreeShow"] : [],
  );
  const [source, choose] = useState(sources[0] || "");
  const [error, report] = useState("");
  const ref = useRef<HTMLVideoElement>(null);
  useEffect(() => {
    if (!demo)
      fetch("/api/v1/video")
        .then((r) => r.json())
        .then(({ routes }) => {
          setAssigned(
            ["program", "monitor", "1", "2", "3", "4"].filter(
              (id) => routes["mini:" + id],
            ),
          );
        })
        .catch(() => {});
    if (!demo)
      fetch("/api/v1/ndi/sources")
        .then(async (r) => {
          if (!r.ok) throw Error();
          const data = await r.json();
          list(data);
          choose(data[0] || "");
          if (!data.length) report("No NDI sources detected");
        })
        .catch(() => report("NDI worker unavailable"));
  }, []);
  useEffect(() => {
    if (demo || selected || !source || !active) return;
    const pc = new RTCPeerConnection({ iceServers: [] });
    pc.addTransceiver("video", { direction: "recvonly" });
    pc.ontrack = (e) => {
      if (ref.current) ref.current.srcObject = new MediaStream([e.track]);
    };
    pc.onconnectionstatechange = () => {
      if (["failed", "disconnected"].includes(pc.connectionState))
        report("Preview disconnected");
    };
    async function start() {
      report("");
      await pc.setLocalDescription(await pc.createOffer());
      if (pc.iceGatheringState !== "complete")
        await new Promise<void>((done) => {
          pc.onicegatheringstatechange = () => {
            if (pc.iceGatheringState === "complete") done();
          };
          setTimeout(done, 1500);
        });
      if (pc.signalingState === "closed") return;
      const response = await fetch("/api/v1/ndi/offer", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ source, sdp: pc.localDescription?.sdp }),
      });
      await pc.setRemoteDescription({
        type: "answer",
        sdp: (await response.json()).sdp,
      });
    }
    start().catch(() => report("Preview unavailable"));
    return () => pc.close();
  }, [source, active, !!selected]);
  const id = source.startsWith("ATEM") ? "atem" : "vmix";
  return (
    <aside className={"monitor " + (big ? "big" : "")}>
      <div className="row">
        <MonitorPlay />
        <select
          aria-label="Preview source"
          value={
            selected ? selected.app + ":" + selected.id : "worker:" + source
          }
          onChange={(e) => {
            const key = e.target.value;
            if (key.startsWith("worker:")) {
              selectPanel("worker");
              choose(key.slice(7));
            } else selectPanel(key);
          }}
        >
          {panels.map((p) => (
            <option key={p.app + ":" + p.id} value={p.app + ":" + p.id}>
              {p.label}
            </option>
          ))}
          {sources.map((s) => (
            <option key={s} value={"worker:" + s}>
              {s}
            </option>
          ))}
        </select>
        <button onClick={() => expand(!big)}>
          {big ? <Minimize /> : <Maximize />}
        </button>
        <button aria-label="Close preview" onClick={close}>
          <X />
        </button>
      </div>
      {demo ? (
        <img
          src={
            "/" +
            (source === "EasyWorship"
              ? 4
              : source === "FreeShow"
                ? 1
                : images[id][Number(devices[id]?.program || 1) - 1]) +
            ".jpg"
          }
        />
      ) : selected ? (
        <Motion
          key={selected.app + ":" + selected.id}
          app={selected.app}
          id={selected.id}
          output
        >
          <small>Waiting for video. Check the source in Connections.</small>
        </Motion>
      ) : error || !active ? (
        <p>{error || "Only the active controller can start video."}</p>
      ) : (
        <video ref={ref} playsInline autoPlay muted />
      )}
    </aside>
  );
}
createRoot(document.getElementById("root")!).render(<App />);
connect();
