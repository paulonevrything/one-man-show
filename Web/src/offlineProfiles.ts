import { notify, type Profile } from "./store";

const storageKey = "stageBraidOffline";
type Preferences = { current?: string; profiles?: Record<string, Profile> };

function read(): Preferences {
  try {
    return JSON.parse(localStorage.getItem(storageKey) || "{}") ?? {};
  } catch {
    // The standalone dashboard can still run when browser storage is blocked.
    return {};
  }
}

function write(data: Preferences) {
  localStorage.setItem(storageKey, JSON.stringify(data));
}

export const prefs = {
  get current() {
    return read().current ?? "default";
  },
  set current(id: string) {
    const data = read();
    if (data.current === id) return;
    try {
      write({ ...data, current: id });
    } catch {
      notify("Could not remember the selected profile");
    }
  },
};

export async function profileRequest(url: string, options?: { body: string }) {
  const data = read();
  if (options) {
    const id = url.split("/").pop()!;
    // Persist the layout and its selection together. Let save() handle failures.
    data.current = id;
    data.profiles = { ...data.profiles, [id]: JSON.parse(options.body) };
    write(data);
  }
  return { ok: true, json: async () => data.profiles ?? {} };
}
