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
import { Card, images } from "./Panel";
import {
  initial,
  names,
  connect,
  take,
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
      : panels.slice(0, profile.count);
  return (
    <>
      <header>
        <div className="brand">
          <img src="/brand.svg" />
          One Man Show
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
                  aria-pressed={profile.count === i + 1}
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
          <aside role="dialog" onClick={(e) => e.stopPropagation()}>
            <div className="row">
              <h2>{modal}</h2>
              <span className="spacer" />
              <button aria-label="Close" onClick={() => open("")}>
                <X />
              </button>
            </div>
            {modal === "Profiles" ? (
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
              <Connections />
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
        <h2>Pair with One Man Show</h2>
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
function Connections() {
  const { devices, demo, active } = useBridge();
  return (
    <>
      <p>
        {demo
          ? "Simulator · Sample images and controls. No production devices are connected."
          : "Production · Configure hosts in the Windows bridge."}
      </p>
      {Object.values(devices).map((d) => (
        <div className="row" key={d.id}>
          <i className={"dot " + (d.status === "Connected" ? "green" : "")} />
          {names[d.id]}
          <span className="spacer" />
          <small>{d.status}</small>
        </div>
      ))}
      <p>
        {active ? "Active controller" : "Read-only backup"} · {location.host}
      </p>
      <button className="secondary" onClick={() => location.reload()}>
        <RefreshCw />
        Reconnect
      </button>
    </>
  );
}
function Monitor({ close }: { close: () => void }) {
  const { devices, demo, active } = useBridge();
  const [big, expand] = useState(false);
  const [sources, list] = useState<string[]>(
    demo ? ["ATEM Program", "vMix Program", "EasyWorship", "FreeShow"] : [],
  );
  const [source, choose] = useState(sources[0] || "");
  const [error, report] = useState("");
  const ref = useRef<HTMLVideoElement>(null);
  useEffect(() => {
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
    if (demo || !source || !active) return;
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
  }, [source, active]);
  const id = source.startsWith("ATEM") ? "atem" : "vmix";
  return (
    <aside className={"monitor " + (big ? "big" : "")}>
      <div className="row">
        <MonitorPlay />
        <select
          aria-label="Preview source"
          value={source}
          onChange={(e) => choose(e.target.value)}
        >
          {sources.map((s) => (
            <option key={s}>{s}</option>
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
