import { useEffect, useState } from "react";
import {
  Maximize2,
  Minimize2,
  MonitorPlay,
  RefreshCw,
  Usb,
  Video,
} from "lucide-react";
import { Motion } from "./Motion";
import { useBridge } from "./store";

type Config = {
  routes: Record<string, string>;
  cameras: Record<string, string>;
  desktop: boolean;
  sources: string[];
  vmix: { id: string; name: string }[];
};
const ports = ["program", "monitor", "1", "2", "3", "4"];
function name(id: string) {
  return id === "program"
    ? "Program"
    : id === "monitor"
      ? "HDMI monitor"
      : "HDMI " + id;
}
export function MiniMonitor() {
  const [data, setData] = useState<Config>();
  const [focus, zoom] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, report] = useState("");
  const active = useBridge((s) => s.active);
  const atem = useBridge((s) => s.devices.atem);
  async function scan() {
    setBusy(true);
    try {
      const r = await fetch("/api/v1/mini");
      if (!r.ok) throw Error();
      setData(await r.json());
      report("");
    } catch {
      report("Could not read capture sources. Check the Windows bridge.");
    } finally {
      setBusy(false);
    }
  }
  useEffect(() => {
    void scan();
  }, []);
  async function assign(id: string, source: string) {
    if (!data) return;
    setBusy(true);
    try {
      const r = await fetch("/api/v1/video/mini/" + id, {
        method: "PUT",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ source }),
      });
      if (!r.ok) throw Error();
      setData({ ...data, routes: { ...data.routes, ["mini:" + id]: source } });
      report("");
    } catch {
      report(
        "Could not assign " + name(id) + ". Refresh sources and try again.",
      );
    } finally {
      setBusy(false);
    }
  }
  const cameras = Object.entries(data?.cameras ?? {});
  const sources = [
    ...cameras.map(([id, name]) => [id, "USB · " + name]),
    ...(data?.vmix ?? []).map((i) => ["vmix:" + i.id, "vMix · " + i.name]),
    ...(data?.sources ?? []).map((n) => [n, "NDI · " + n]),
  ];
  function port(id: string) {
    const selected = data?.routes["mini:" + id] ?? "";
    const external = id === "program" || id === "monitor";
    const Icon =
      id === "program" ? Usb : id === "monitor" ? MonitorPlay : Video;
    const live = atem?.status === "Connected" && atem.program === id;
    const cue = atem?.status === "Connected" && atem.preview === id;
    return (
      <section
        key={id}
        className={"miniPort" + (live ? " onAir" : cue ? " inCue" : "")}
      >
        <div className="row">
          <Icon />
          <strong>{name(id)}</strong>
          <span className="spacer" />
          {live ? <small>LIVE</small> : cue ? <small>PVW</small> : null}
          {(selected || focus) && (
            <button
              aria-label={focus ? "Show all feeds" : "Enlarge " + name(id)}
              onClick={() => zoom(focus ? "" : id)}
            >
              {focus ? <Minimize2 /> : <Maximize2 />}
            </button>
          )}
        </div>
        <div className="miniScreen">
          {selected ? (
            <Motion key={selected} app="mini" id={id} output>
              <small>Waiting for video…</small>
            </Motion>
          ) : (
            <small>
              {external
                ? id === "program"
                  ? "Select the Blackmagic USB feed"
                  : "Select an HDMI capture device"
                : "No separate feed"}
            </small>
          )}
        </div>
        <select
          aria-label={name(id) + " video source"}
          disabled={busy || !active || !data}
          value={selected}
          onChange={(e) => void assign(id, e.target.value)}
        >
          <option value="">Select source</option>
          {selected && !sources.some(([key]) => key === selected) && (
            <option value={selected}>
              {!data?.desktop && selected.startsWith("usb:")
                ? "USB · Bridge device"
                : "Assigned feed unavailable"}
            </option>
          )}
          {sources.map(([key, label]) => (
            <option value={key} key={key}>
              {label}
            </option>
          ))}
        </select>
      </section>
    );
  }
  return (
    <>
      <div className="miniTools">
        <small>
          {data?.desktop
            ? cameras.length
              ? cameras.length + " capture device(s)"
              : "No USB video devices detected"
            : data
              ? "Choose USB devices on the bridge PC."
              : "Checking video devices…"}
        </small>
        <button className="secondary" disabled={busy} onClick={scan}>
          <RefreshCw className={busy ? "spinning" : ""} /> Refresh sources
        </button>
      </div>
      {error && <p role="alert">{error}</p>}
      {focus ? (
        <div className="miniFocus">{port(focus)}</div>
      ) : (
        <>
          <div className="miniOutputs">{ports.slice(0, 2).map(port)}</div>
          <p className="miniNote">
            USB carries the switched program. To see the HDMI monitor here,
            connect its output to a capture card. Each camera below needs its
            own video feed.
          </p>
          <div className="miniInputs">{ports.slice(2).map(port)}</div>
        </>
      )}
      <p className="miniNote">
        {active
          ? "Source choices save automatically and are visible to paired dashboards."
          : "Read-only preview."}{" "}
        This monitor never switches the ATEM.
      </p>
    </>
  );
}
