import { useState } from "react";
import { send, useBridge, type Device, type Panel } from "./store";
import { mixerInputs } from "./mixer";

const channels = [1, 2, 3, 4, 5];
export function OverlayRack({ d, panel }: { d: Device; panel: Panel }) {
  const key = "vmix.slots." + (localStorage.current || "default");
  const [saved, setSaved] = useState<Record<number, string>>(() => {
    const initial = Object.fromEntries(
      channels.map((n) => [n, d.inputs?.[n - 1]?.id ?? ""]),
    );
    try {
      return { ...initial, ...JSON.parse(localStorage.getItem(key) || "{}") };
    } catch {
      return initial;
    }
  });
  const pending = useBridge((s) =>
    Object.values(s.pending).some((k) => k.startsWith("vmixoverlay")),
  );
  const inputs = mixerInputs(d.inputs) ?? [];
  const title = (input: (typeof inputs)[number]) =>
    panel.labels["#" + input.id] || input.name;
  function assign(channel: number, id: string) {
    const next = { ...saved, [channel]: id };
    setSaved(next);
    localStorage.setItem(key, JSON.stringify(next));
  }
  return (
    <details className="overlayRack" open>
      <summary>Quick inputs · Overlays 1–5</summary>
      <div className="overlayRows">
        {channels.map((n) => {
          const channel = d.overlays?.find((o) => o.number === n);
          const on = inputs.find((i) => i.id === channel?.input);
          const id = saved[n] ?? "";
          const source = inputs.find((i) => i.id === id);
          const waiting = pending || !channel;
          const route = (action: string, input: string) =>
            send("vmix", action, n + ":" + input);
          return (
            <div className="overlayRow" key={n}>
              <strong title={"Overlay " + n}>O{n}</strong>
              <select
                aria-label={"Overlay " + n + " source"}
                value={id}
                onChange={(e) => assign(n, e.target.value)}
              >
                <option value="">Choose input</option>
                {id && !source && <option value={id}>Input offline</option>}
                {inputs.map((i) => (
                  <option key={i.id} value={i.id}>
                    {i.number} · {title(i)}
                  </option>
                ))}
              </select>
              <button
                disabled={!source}
                aria-label={"Load slot " + n + " into vMix preview"}
                className={source && d.preview === id ? "previewActive" : ""}
                onClick={() => send("vmix", "inputs", id, true)}
              >
                Preview
              </button>
              <button
                disabled={waiting || !source}
                aria-label={"Preview overlay " + n}
                onClick={() => route("overlayPreview", id)}
              >
                Cue O{n}
              </button>
              <button
                className="overlayIn"
                disabled={waiting || !source}
                aria-label={"Take overlay " + n + " live"}
                onClick={() => route("overlayIn", id)}
              >
                In
              </button>
              <button
                disabled={waiting || !on}
                aria-label={"Remove overlay " + n}
                onClick={() => on && route("overlayOut", on.id)}
              >
                Out
              </button>
              {on && (
                <small className={channel?.preview ? "queued" : "on"}>
                  {channel?.preview ? "PREVIEW" : "LIVE"} · {title(on)}
                </small>
              )}
              {!channel && <small>Channel unavailable</small>}
            </div>
          );
        })}
      </div>
    </details>
  );
}
