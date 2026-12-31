import { useEffect, useRef, useState, type ReactNode } from "react";
import { names, notify, useBridge, type Device, type Id } from "./store";

type Settings = {
  local: Id[];
  ndi: boolean;
  sources: string[];
  routes: Record<string, string>;
};

export function VideoSources({ device }: { device: Device }) {
  const remote = useBridge((s) => s.destinations[device.id]?.local === false);
  const active = useBridge((s) => s.active);
  const [options, set] = useState<Settings>();
  const [saving, busy] = useState(false);
  const [error, report] = useState("");
  async function scan() {
    busy(true);
    try {
      const response = await fetch("/api/v1/video");
      if (!response.ok) throw Error();
      set(await response.json());
      report("");
    } catch {
      report("Video service unavailable. Check the Windows bridge.");
    } finally {
      busy(false);
    }
  }
  const app = device.id;
  async function save(id: string, source: string) {
    if (!options) return;
    busy(true);
    try {
      const result = await fetch(
        "/api/v1/video/" + app + "/" + encodeURIComponent(id),
        {
          method: "PUT",
          headers: { "Content-Type": "application/json" },
          body: JSON.stringify({ source }),
        },
      );
      if (!result.ok) throw Error();
      const key = app + ":" + id;
      set({ ...options, routes: { ...options.routes, [key]: source } });
      window.dispatchEvent(new CustomEvent("video-route", { detail: key }));
      report("");
      notify("Video source saved");
    } catch {
      report("Could not save this feed. Refresh sources and retry.");
    } finally {
      busy(false);
    }
  }
  return (
    <details
      className="sourceSettings"
      onToggle={(e) => {
        if (e.currentTarget.open) void scan();
      }}
    >
      <summary>Video sources</summary>
      {options && (
        <>
          {(device.inputs ?? [{ id: app, name: names[app] + " output" }]).map(
            (input) => {
              const selected = options.routes[app + ":" + input.id] || "";
              return (
                <label key={input.id}>
                  <span>{input.name}</span>
                  <select
                    aria-label={"Video source for " + input.name}
                    disabled={saving || !active}
                    value={selected}
                    onChange={(e) => void save(input.id, e.target.value)}
                  >
                    <option value="">
                      {options.local.includes(app)
                        ? "Local video · Automatic"
                        : "No feed assigned"}
                    </option>
                    {options.local.includes(app) && (
                      <option value="off">
                        {app === "vmix" ? "Snapshots only" : "Text only"}
                      </option>
                    )}
                    {selected &&
                      selected !== "off" &&
                      !options.sources.includes(selected) && (
                        <option value={selected}>{selected} (offline)</option>
                      )}
                    {options.sources.map((name) => (
                      <option key={name} value={name}>
                        NDI · {name}
                      </option>
                    ))}
                  </select>
                </label>
              );
            },
          )}
          <p>
            {remote && (app === "vmix" || app === "easy")
              ? "Select an NDI feed from the other computer for video. Controls work without a feed."
              : app === "vmix"
              ? "Keep each input visible in vMix or assign a dedicated NDI source."
              : app === "easy"
                ? "Uses the main EasyWorship output. Next slide text stays below it."
                : app === "atem"
                  ? "Assign a separate NDI feed from each camera or encoder."
                  : "Enable NDI on your FreeShow output, then select it here."}
          </p>
          {!options.ndi ? (
            <p>NDI runtime unavailable.</p>
          ) : (
            !options.sources.length && <p>No NDI feeds detected.</p>
          )}
        </>
      )}
      {error && <p role="alert">{error}</p>}
      <button disabled={saving} className="secondary" onClick={scan}>
        {saving ? "Checking…" : "Refresh sources"}
      </button>
    </details>
  );
}

export function Motion({
  app,
  id,
  children,
  output = false,
}: {
  app: Id | "mini";
  id: string;
  children: ReactNode;
  output?: boolean;
}) {
  const ready = useBridge((s) => s.ready);
  const host = useRef<HTMLDivElement>(null);
  const image = useRef<HTMLImageElement>(null);
  const [playing, set] = useState(false);
  useEffect(() => {
    let ws: WebSocket | undefined,
      timer = 0,
      visible = false,
      stopped = false,
      url = "";
    function clear() {
      set(false);
      if (image.current) image.current.removeAttribute("src");
      if (url) URL.revokeObjectURL(url);
      url = "";
    }
    function connect() {
      clearTimeout(timer);
      if (stopped || !visible || document.hidden || !ready || ws) return;
      const socket = (ws = new WebSocket(
        (location.protocol === "https:" ? "wss://" : "ws://") +
          location.host +
          "/ws/video/" +
          app +
          "/" +
          encodeURIComponent(id),
      ));
      socket.binaryType = "blob";
      socket.onmessage = (e) => {
        if (ws !== socket || !image.current) return;
        if (!e.data.size) {
          clear();
          return;
        }
        const last = url;
        url = URL.createObjectURL(new Blob([e.data], { type: "image/jpeg" }));
        image.current.src = url;
        if (last) URL.revokeObjectURL(last);
        set(true);
      };
      socket.onclose = (e) => {
        if (ws !== socket) return;
        ws = undefined;
        clear();
        if (!stopped)
          timer = window.setTimeout(
            connect,
            e.reason === "No source" ? 10000 : 1200,
          );
      };
    }
    function disconnect() {
      clearTimeout(timer);
      ws?.close();
      ws = undefined;
      clear();
    }
    function refresh() {
      if (visible && !document.hidden && ready) connect();
      else disconnect();
    }
    function route(e: Event) {
      if ((e as CustomEvent).detail === app + ":" + id) {
        disconnect();
        refresh();
      }
    }
    const observer = new IntersectionObserver(([entry]) => {
      visible = entry.isIntersecting;
      refresh();
    });
    observer.observe(host.current!);
    document.addEventListener("visibilitychange", refresh);
    window.addEventListener("video-route", route);
    return () => {
      stopped = true;
      observer.disconnect();
      document.removeEventListener("visibilitychange", refresh);
      window.removeEventListener("video-route", route);
      disconnect();
    };
  }, [app, id, ready]);
  return (
    <div
      ref={host}
      className={
        (output ? "outputMotion" : "tileMotion") + (playing ? " receiving" : "")
      }
    >
      <img
        ref={image}
        alt={
          output
            ? (app === "mini" ? "ATEM Mini " + id : names[app]) +
              " rendered output"
            : ""
        }
        draggable={false}
      />
      {!playing && children}
    </div>
  );
}
