import { useState } from "react";
import {
  ChevronRight,
  ChevronLeft,
  ChevronsRight,
  Radio,
  Mic,
  Video,
  MonitorPlay,
  PanelsTopLeft,
  BookOpen,
  Maximize2,
  Minimize2,
  Scissors,
  Blend,
  ArrowRightLeft,
  SlidersHorizontal,
  ArrowUp,
  ArrowDown,
  CircleDot,
  Check,
  Search,
} from "lucide-react";
import {
  labels,
  names,
  send,
  useBridge,
  type Panel,
  type Device,
} from "./store";
export const images = { atem: [10, 9, 11, 7], vmix: [10, 1, 2, 12] };
export function Card({
  p,
  focus,
  zoom,
  edit,
  disabled,
  change,
  move,
  index,
}: {
  p: Panel;
  focus: boolean;
  zoom: () => void;
  edit: boolean;
  disabled: boolean;
  change: (p: Panel) => void;
  move: (dir: number) => void;
  index: number;
}) {
  const d = useBridge((s) => s.devices[p.id]);
  const demo = useBridge((s) => s.demo);
  const pending = useBridge((s) =>
    Object.values(s.pending)
      .filter((k) => k.startsWith(p.id))
      .join(","),
  );
  const Icon = {
    atem: Video,
    vmix: MonitorPlay,
    easy: PanelsTopLeft,
    free: BookOpen,
  }[p.id];
  const controls = p.preview
    ? [...new Set([...p.controls, "cut", "auto"])]
    : p.controls;
  const switcher = p.id === "atem" || p.id === "vmix";
  const ok = d?.status === "Connected";
  const [filter, search] = useState("");
  const [config, configure] = useState(false);
  const [ref, reference] = useState("");
  const btn = (a: string) => {
    const on =
      a === "record"
        ? d?.recording
        : a === "stream"
          ? d?.streaming
          : a === "listen"
            ? d?.listening
            : a === "clear"
              ? d?.clear
              : d?.black;
    const toggle = ["record", "stream", "listen"].includes(a);
    const available = d?.controls.includes(a);
    const key = p.id + a;
    const waiting = pending.split(",").includes(key);
    const Icon = (
      {
        cut: Scissors,
        auto: Blend,
        record: CircleDot,
        stream: Radio,
        listen: Mic,
        next: ChevronRight,
        previous: ChevronLeft,
        nextItem: ChevronsRight,
      } as Record<string, typeof Mic>
    )[a];
    const label =
      a === "auto" && p.id === "vmix" && !p.labels[a]
        ? "Fade"
        : p.labels[a] || labels[a];
    function run() {
      if (a === "scripture") {
        const result = prompt("Scripture reference to send live", ref);
        if (result?.trim()) {
          reference(result);
          send(p.id, a, result);
        }
        return;
      }
      if (
        toggle &&
        on &&
        a !== "listen" &&
        !confirm("Stop " + (a === "record" ? "recording" : "streaming") + "?")
      )
        return;
      send(p.id, a, toggle ? (on ? "stop" : "start") : undefined);
    }
    if (a === "listen" && on == null && available)
      return (
        <div key={a} className="split">
          <button onClick={() => send(p.id, a, "start")}>Listen</button>
          <button onClick={() => send(p.id, a, "stop")}>Stop mic</button>
        </div>
      );
    return (
      <button
        key={a}
        aria-label={label}
        disabled={!available || waiting || (toggle && on == null)}
        title={!available ? "Unavailable on this device" : label}
        className={[
          "action",
          a,
          on && (toggle || ["black", "clear", "fadeBlack"].includes(a))
            ? "on"
            : "",
          p.wide.includes(a) ? "wide" : "",
        ].join(" ")}
        onClick={run}
      >
        {Icon && a !== "next" && a !== "nextItem" && <Icon />}
        {(a !== "previous" || p.labels[a]) && (
          <span>
            {on && a === "record"
              ? "Stop REC"
              : on && a === "stream"
                ? "End stream"
                : label}
          </span>
        )}
        {Icon && (a === "next" || a === "nextItem") && <Icon />}
      </button>
    );
  };
  function swap(a: string, dir: number) {
    const list = p.controls.slice(),
      i = list.indexOf(a);
    if (i + dir < 0 || i + dir >= list.length) return;
    list.splice(i, 1);
    list.splice(i + dir, 0, a);
    change({ ...p, controls: list });
  }
  return (
    <section className={"panel " + p.id}>
      <div className="panelhead">
        <i className="appicon">
          <Icon />
        </i>
        <h2>{names[p.id]}</h2>
        <i title={d?.status} className={"dot " + (ok ? "green" : "")} />
        {!ok && <small>{d?.status || "Connecting"}</small>}
        <span className="spacer" />
        {edit ? (
          <>
            <button
              aria-label="Move earlier"
              disabled={index === 0}
              onClick={() => move(-1)}
            >
              <ArrowUp />
            </button>
            <button
              aria-label="Move later"
              disabled={index === 3}
              onClick={() => move(1)}
            >
              <ArrowDown />
            </button>
          </>
        ) : (
          <>
            {switcher && (
              <button
                className="mode"
                disabled={disabled}
                onClick={() => change({ ...p, preview: !p.preview })}
              >
                <ArrowRightLeft />
                {p.preview ? "Preview first" : "Direct"}
              </button>
            )}
            {d?.slide != null && (
              <small>
                Slide {d.slide}
                {d.total ? " / " + d.total : ""}
              </small>
            )}
            <button
              className="expand"
              aria-label={(focus ? "Collapse " : "Expand ") + names[p.id]}
              onClick={zoom}
            >
              {focus ? <Minimize2 /> : <Maximize2 />}
            </button>
          </>
        )}
      </div>
      {edit ? (
        <div className="editor">
          <div className="row">
            <Search />
            <input
              placeholder="Find controls"
              value={filter}
              onChange={(e) => search(e.target.value)}
            />
            <button onClick={() => configure(!config)}>
              <SlidersHorizontal />
              {config ? "List" : "Customize"}
            </button>
          </div>
          {[...new Set([...p.controls, ...(d?.controls || [])])]
            .filter((a) =>
              labels[a]?.toLowerCase().includes(filter.toLowerCase()),
            )
            .map((a) => (
              <div key={a} className="row">
                {config && p.controls.includes(a) ? (
                  <>
                    <input
                      value={p.labels[a] ?? labels[a]}
                      onChange={(e) =>
                        change({
                          ...p,
                          labels: { ...p.labels, [a]: e.target.value },
                        })
                      }
                    />
                    {a !== "inputs" && (
                      <button
                        onClick={() =>
                          change({
                            ...p,
                            wide: p.wide.includes(a)
                              ? p.wide.filter((x) => x !== a)
                              : [...p.wide, a],
                          })
                        }
                      >
                        {p.wide.includes(a) ? "Full" : "Auto"}
                      </button>
                    )}
                  </>
                ) : (
                  <button
                    className="pick"
                    onClick={() =>
                      change({
                        ...p,
                        controls: p.controls.includes(a)
                          ? p.controls.filter((x) => x !== a)
                          : [...p.controls, a],
                      })
                    }
                  >
                    <i>{p.controls.includes(a) && <Check />}</i>
                    {labels[a]}
                  </button>
                )}
                {p.controls.includes(a) && a !== "inputs" && (
                  <>
                    <button aria-label="Earlier" onClick={() => swap(a, -1)}>
                      <ArrowUp />
                    </button>
                    <button aria-label="Later" onClick={() => swap(a, 1)}>
                      <ArrowDown />
                    </button>
                  </>
                )}
              </div>
            ))}
          {config &&
            d?.inputs?.map((i) => (
              <label className="row" key={i.id}>
                {i.name}
                <input
                  placeholder="Input alias"
                  value={p.labels["#" + i.id] || ""}
                  onChange={(e) =>
                    change({
                      ...p,
                      labels: { ...p.labels, ["#" + i.id]: e.target.value },
                    })
                  }
                />
              </label>
            ))}
        </div>
      ) : (
        <fieldset disabled={disabled || !ok}>
          {switcher ? (
            p.controls.includes("inputs") && <Inputs p={p} d={d} demo={demo} />
          ) : (
            <div
              className="slide"
              style={
                demo
                  ? {
                      backgroundImage:
                        "linear-gradient(90deg,#05081390,#080e1845),url(/" +
                        (p.id === "easy" ? 4 : 1) +
                        ".jpg)",
                    }
                  : {}
              }
            >
              <strong>
                {ok
                  ? d?.black
                    ? "Black screen"
                    : d?.clear
                      ? "Cleared"
                      : d?.title || "Slide feedback unavailable"
                  : "Waiting for connection"}
              </strong>
              {ok && !d?.clear && !d?.black && <span>{d?.text}</span>}
            </div>
          )}
          <div className="actions">
            {controls.filter((a) => a !== "inputs").map(btn)}
          </div>
        </fieldset>
      )}
    </section>
  );
}
function Inputs({ p, d, demo }: { p: Panel; d?: Device; demo: boolean }) {
  return (
    <div className="inputs">
      {d?.inputs?.map((i, n) => {
        const live = d.program === i.id,
          prev = d.preview === i.id;
        return (
          <button
            key={i.id}
            className={"input " + (live ? "live" : prev ? "cue" : "")}
            onClick={() => send(p.id, "inputs", i.id, p.preview)}
          >
            <div
              style={
                demo
                  ? {
                      backgroundImage:
                        "url(/" + images[p.id as "atem" | "vmix"][n] + ".jpg)",
                    }
                  : {}
              }
            >
              <b>{n + 1}</b>
              {(live || prev) && <em>{live ? "LIVE" : "PVW"}</em>}
            </div>
            <span>{p.labels["#" + i.id] || i.name}</span>
          </button>
        );
      }) ?? <small>Waiting for inputs…</small>}
    </div>
  );
}
