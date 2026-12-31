import { uniqueId } from "./id";
import { create } from "zustand";
export type Id = "atem" | "vmix" | "easy" | "free";
export const names = {
  atem: "ATEM",
  vmix: "vMix",
  easy: "EasyWorship",
  free: "FreeShow",
};
export type Device = {
  id: Id;
  status: string;
  controls: string[];
  inputs?: { id: string; name: string; kind?: string }[];
  overlays?: { number: number; input?: string; preview: boolean }[];
  schedule?: { id: number; slides: number; title?: string }[] | null;
  scheduleRevision?: string;
  browsing?: {
    item: string;
    slides: { id: string; title?: string; text?: string; ready: boolean }[];
  } | null;
  program?: string;
  preview?: string;
  recording?: boolean;
  streaming?: boolean;
  listening?: boolean;
  title?: string;
  section?: string;
  nextSection?: string;
  nextText?: string;
  logo?: boolean;
  slide?: number;
  total?: number;
  text?: string;
  black?: boolean;
  clear?: boolean;
};
export type Panel = {
  hiddenInputs?: string[];
  id: Id;
  controls: string[];
  preview: boolean;
  labels: Record<string, string>;
  wide: string[];
};
export type Profile = { name: string; panels: Panel[]; count: number };
export const labels: Record<string, string> = {
  inputs: "Inputs",
  cut: "Cut",
  auto: "Auto",
  record: "Record",
  stream: "Stream",
  next: "Next slide",
  previous: "Previous slide",
  nextItem: "Next item",
  previousItem: "Previous item",
  listen: "Auto Bible",
  black: "Black",
  clear: "Clear",
  play: "Play",
  pause: "Pause",
  fadeBlack: "Fade to black",
  verseNext: "Next verse",
  versePrevious: "Previous verse",
  scripture: "Scripture",
};
export function initial(): Profile {
  return {
    name: "Sunday Service",
    count: 4,
    panels: (Object.keys(names) as Id[]).map((id) => ({
      id,
      preview: false,
      wide: [],
      labels: {},
      controls: {
        atem: ["inputs", "cut", "auto"],
        vmix: ["inputs", "record", "stream"],
        easy: ["previous", "next", "nextItem"],
        free: ["previous", "next", "nextItem", "listen"],
      }[id],
    })),
  };
}
type Connection = {
  destinations: Partial<Record<Id, { host: string; port: number; local: boolean }>>;
  atemHost?: string | null;
  startup: Partial<Record<Id, boolean>>;
  loaded?: Id[];
  devices: Partial<Record<Id, Device>>;
  ready: boolean;
  active: boolean;
  demo: boolean;
  available: boolean;
  pair: boolean;
  notice: string;
  pending: Record<string, string>;
};
export const useBridge = create<Connection>(() => ({
  destinations: {},
  startup: {},
  devices: {},
  ready: false,
  active: false,
  demo: true,
  pair: false,
  notice: "",
  available: false,
  pending: {},
}));
let socket: WebSocket,
  toast: number,
  last = 0;
const set = useBridge.setState;
export function notify(notice: string) {
  clearTimeout(toast);
  set({ notice });
  toast = window.setTimeout(() => set({ notice: "" }), 2700);
}
export async function connect() {
  try {
    const res = await fetch("/api/v1/health");
    if (res.status === 401) {
      set({ pair: true });
      return;
    }
    if (!res.ok) throw Error();
  } catch {
    setTimeout(connect, 1800);
    return;
  }
  set({ pair: false });
  const ws = (socket = new WebSocket(
    (location.protocol === "https:" ? "wss://" : "ws://") +
      location.host +
      "/ws/v1",
  ));
  last = Date.now();
  const pulse = setInterval(() => {
    if (Date.now() - last > 3500) {
      set({ ready: false, active: false });
      ws.close();
      return;
    }
    if (ws.readyState === 1) ws.send('{"type":"ping"}');
  }, 750);
  ws.onclose = () => {
    clearInterval(pulse);
    set({ ready: false, active: false, pending: {} });
    setTimeout(connect, 1000);
  };
  ws.onmessage = (e) => {
    last = Date.now();
    const m = JSON.parse(e.data);
    if (m.type === "snapshot")
      set({
        startup: {},
        loaded: undefined,
        atemHost: undefined,
        destinations: {},
        ready: true,
        demo: m.demo,
        devices: Object.fromEntries(m.devices.map((d: Device) => [d.id, d])),
      });
    if (m.type === "connections")
      set({ startup: m.startup, loaded: m.loaded, atemHost: m.atemHost, destinations: m.destinations ?? {} });
    if (m.type === "role") set({ active: m.active, available: m.available });
    if (m.type === "delta")
      set((s) => ({ devices: { ...s.devices, [m.device.id]: m.device } }));
    if (m.type === "error") notify(m.error);
    if (m.id)
      set((s) => {
        const pending = { ...s.pending };
        delete pending[m.id];
        return { pending };
      });
  };
}
export function take() {
  if (confirm("Take live control? The other tablet will become read-only."))
    socket.send('{"type":"take"}');
}
export function send(
  device: Id,
  action: string,
  value?: string,
  preview = false,
) {
  const s = useBridge.getState();
  if (
    !s.ready ||
    !s.active ||
    socket.readyState !== 1 ||
    Date.now() - last > 3000
  )
    return notify("Connection unavailable");
  const id = uniqueId();
  set({ pending: { ...s.pending, [id]: device + action } });
  socket.send(
    JSON.stringify({
      type: "command",
      id,
      device,
      action,
      value,
      bus: preview ? "preview" : "program",
    }),
  );
}
