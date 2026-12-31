import { useEffect, useRef, useState } from "react";
import { Motion } from "./Motion";
import { mixerInputs } from "./mixer";
import { OverlayRack } from "./OverlayRack";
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
  RefreshCw,
  ListOrdered,
} from "lucide-react";
import {
  labels,
  names,
  send,
  useBridge,
  type Panel,
  type Device,
  type Id,
} from "./store";
export function Reconnect({
  id,
  compact = false,
}: {
  id: Id;
  compact?: boolean;
}) {
  const { active, ready, loaded, startup, pending } = useBridge();
  const [busy, setBusy] = useState(false);
  if (startup[id] === undefined) return null;
  const action = loaded?.includes(id) ? "Reconnect" : "Connect";
  const label = action + " " + names[id];
  return (
    <button
      className={"retry" + (compact ? " compact" : "")}
      title={label}
      aria-label={label}
      disabled={
        !active ||
        !ready ||
        busy ||
        Object.values(pending).includes(id + "reconnect")
      }
      onClick={() => {
        send(id, "reconnect");
        setBusy(true);
        window.setTimeout(() => setBusy(false), 1200);
      }}
    >
      <RefreshCw className={busy ? "spinning" : ""} />
      <span>{busy ? "Connecting…" : action}</span>
    </button>
  );
}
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
  const [scheduleOpen, showSchedule] = useState(false);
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
        {!edit && !demo && <Reconnect id={p.id} compact />}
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
            {!demo && p.id === "easy" && (
              <button
                className="mode scheduleToggle"
                aria-label="EasyWorship schedule"
                aria-pressed={scheduleOpen}
                onClick={() => showSchedule(!scheduleOpen)}
              >
                <ListOrdered />
                <span>Schedule</span>
                {d?.schedule?.length ?? ""}
              </button>
            )}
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
            {d?.slide != null && demo && (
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
          {!demo && p.id === "vmix" && d?.inputs && (
            <details className="inputPicker" open>
              <summary>
                vMix inputs · {mixerInputs(d.inputs, p.hiddenInputs)?.length} of{" "}
                {d.inputs.length} shown
              </summary>
              <div className="row">
                <small>New inputs appear automatically.</small>
                <button
                  className="mode"
                  onClick={() =>
                    change({
                      ...p,
                      hiddenInputs: [],
                      controls: [...new Set(["inputs", ...p.controls])],
                    })
                  }
                >
                  Show all
                </button>
              </div>
              {d.inputs.map((input, index) => (
                <label key={input.id}>
                  <input
                    type="checkbox"
                    checked={!p.hiddenInputs?.includes(input.id)}
                    onChange={(e) =>
                      change({
                        ...p,
                        controls: e.target.checked
                          ? [...new Set(["inputs", ...p.controls])]
                          : p.controls,
                        hiddenInputs: e.target.checked
                          ? p.hiddenInputs?.filter((id) => id !== input.id)
                          : [...(p.hiddenInputs ?? []), input.id],
                      })
                    }
                  />
                  <small>{index + 1}</small>
                  <span>{p.labels["#" + input.id] || input.name}</span>
                </label>
              ))}
            </details>
          )}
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
            p.controls.includes("inputs") && (
              <>
                <Inputs p={p} d={d} demo={demo} />
                {!demo && p.id === "vmix" && d && ok && (
                  <OverlayRack
                    key={localStorage.current || "default"}
                    d={d}
                    panel={p}
                  />
                )}
              </>
            )
          ) : !demo && (p.id === "easy" || p.id === "free") && ok && d ? (
            p.id === "easy" && scheduleOpen ? (
              <div className="scheduleView">
                <SlidePreview d={d} />
                <Schedule key={d.scheduleRevision} d={d} />
              </div>
            ) : (
              <SlidePreview d={d} />
            )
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
                      : d?.title || names[p.id] + " connected"
                  : d?.status === "Pairing"
                    ? "Waiting for approval"
                    : "Waiting for connection"}
              </strong>
              {ok && !d?.clear && !d?.black && (
                <span>
                  {d?.text || (!d?.title && "Slide preview unavailable")}
                </span>
              )}
              {d?.status === "Pairing" && p.id === "easy" && (
                <span>Approve StageBraid in EasyWorship’s Remote menu.</span>
              )}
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
function Schedule({ d }: { d: Device }) {
  const items = d.schedule;
  const [item, openItem] = useState("");
  const [selected, select] = useState("");
  const busy = useBridge((s) =>
    Object.values(s.pending).some(
      (k) => k === "easybrowseSlides" || k === "easytakeSlide",
    ),
  );
  const current = items?.find((entry) => String(entry.id) === item);
  const slides = d.browsing?.item === item ? d.browsing.slides : undefined;
  const index =
    slides?.findIndex((slide) => slide.id === selected && slide.ready) ?? -1;
  if (current)
    return (
      <section className="scheduleList" aria-label="Scheduled slides">
        <div className="row">
          <button className="mode" onClick={() => openItem("")}>
            <ChevronLeft />
            Schedule
          </button>
          <strong>{current.title || "Slides"}</strong>
          <button
            aria-label="Refresh slides"
            disabled={busy}
            onClick={() => {
              select("");
              send("easy", "browseSlides", item);
            }}
          >
            <RefreshCw />
          </button>
        </div>
        {!slides ? (
          <small>Loading slides…</small>
        ) : !slides.length ? (
          <small>No slides in this item</small>
        ) : (
          <ol className="slideChoices">
            {slides.map((slide, n) => (
              <li key={slide.id}>
                <button
                  aria-pressed={selected === slide.id}
                  disabled={!slide.ready}
                  onClick={() => select(slide.id)}
                >
                  <strong>
                    {n + 1} · {slide.title || "Slide " + (n + 1)}
                  </strong>
                  <span>
                    {slide.ready
                      ? slide.text || "No text supplied"
                      : "Loading…"}
                  </span>
                </button>
              </li>
            ))}
          </ol>
        )}
        <button
          className="sendSlide"
          disabled={index < 0 || busy}
          onClick={() => {
            send(
              "easy",
              "takeSlide",
              [d.scheduleRevision, item, selected].join(":"),
            );
            select("");
          }}
        >
          {index < 0 ? "Select a slide" : "Send slide " + (index + 1) + " live"}
        </button>
        {(d.black || d.clear || d.logo) && (
          <small>Sending live also clears Black, Clear and Logo.</small>
        )}
      </section>
    );
  const match =
    d.title && items?.filter((item) => item.title === d.title).length === 1
      ? d.title
      : null;
  return (
    <section className="scheduleList" aria-label="Schedule">
      <strong>Schedule</strong>
      {!items ? (
        <small>Waiting for EasyWorship’s schedule…</small>
      ) : !items.length ? (
        <small>No scheduled items</small>
      ) : (
        <ol>
          {items.map((item, index) => (
            <li
              key={item.id}
              className={match && item.title === match ? "matchingTitle" : ""}
            >
              <button
                className="openItem"
                disabled={busy}
                onClick={() => {
                  const id = String(item.id);
                  select("");
                  openItem(id);
                  send("easy", "browseSlides", id);
                }}
              >
                <small>{index + 1}</small>
                <div>
                  {item.title || "Item " + (index + 1)}
                  {match && item.title === match && (
                    <small>Matches live title</small>
                  )}
                </div>
                <small>
                  {item.slides} {item.slides === 1 ? "slide" : "slides"}
                </small>
                <ChevronRight />
              </button>
            </li>
          ))}
        </ol>
      )}
    </section>
  );
}
function SlidePreview({ d }: { d: Device }) {
  const overlay = d.black
    ? "Black screen"
    : d.logo
      ? "Logo"
      : d.clear
        ? "Cleared"
        : "";
  return (
    <div className="worshipPreview">
      <div className="presentationName">
        <strong>{d.title || names[d.id]}</strong>
        {d.slide && (
          <small>
            Slide {d.slide}
            {d.total ? " of " + d.total : ""}
          </small>
        )}
      </div>
      <Motion app={d.id} id={d.id} output>
        <div className="currentSlide">
          <div className="slideLabel">
            {overlay || "Live"}
            {d.section && !overlay && <span>{d.section}</span>}
          </div>
          <div className="slideCopy" aria-live="polite">
            {overlay ||
              d.text ||
              d.section ||
              (d.slide ? "No slide text" : "Waiting for a live slide")}
          </div>
        </div>
      </Motion>
      {(d.nextText || d.nextSection) && (
        <div className="nextSlide">
          <div className="slideLabel">
            Next <span>{d.nextSection}</span>
          </div>
          {d.nextText && <div className="slideCopy">{d.nextText}</div>}
        </div>
      )}
    </div>
  );
}

function InputPreview({ id, kind }: { id: string; kind?: string }) {
  const ref = useRef<HTMLDivElement>(null);
  const [frame, show] = useState("");
  const [failed, fail] = useState(false);
  const ready = useBridge((s) => s.ready);
  useEffect(() => {
    if (!ready) {
      show("");
      return;
    }
    let timer = 0,
      visible = false,
      stopped = false,
      url = "",
      tag = "";
    let request: AbortController | undefined;
    async function update() {
      if (stopped || !visible || document.hidden || request) return;
      request = new AbortController();
      let delay = kind === "Image" ? 4000 : 500;
      try {
        const res = await fetch(
          "/api/v1/vmix/preview/" + encodeURIComponent(id),
          {
            signal: request.signal,
            cache: "no-store",
            headers: tag ? { "If-None-Match": tag } : {},
          },
        );
        if (res.status === 304) return;
        if (!res.ok || res.headers.get("content-type") !== "image/jpeg")
          throw Error();
        const blob = await res.blob();
        if (stopped) return;
        tag = res.headers.get("etag") || "";
        if (url) URL.revokeObjectURL(url);
        url = URL.createObjectURL(blob);
        show(url);
        fail(false);
      } catch {
        if (!stopped) {
          show("");
          fail(true);
          tag = "";
          delay = 4000;
        }
      } finally {
        request = undefined;
        if (!stopped && visible && !document.hidden)
          timer = window.setTimeout(update, delay);
      }
    }
    function refresh() {
      clearTimeout(timer);
      void update();
    }
    const observer = new IntersectionObserver(([entry]) => {
      visible = entry.isIntersecting;
      refresh();
    });
    observer.observe(ref.current!);
    document.addEventListener("visibilitychange", refresh);
    return () => {
      stopped = true;
      clearTimeout(timer);
      request?.abort();
      observer.disconnect();
      document.removeEventListener("visibilitychange", refresh);
      if (url) URL.revokeObjectURL(url);
    };
  }, [id, kind, ready]);
  return (
    <div ref={ref} className="inputFrame">
      {frame ? (
        <img src={frame} alt="" draggable={false} />
      ) : (
        <small>{failed ? "Preview unavailable" : "Loading preview…"}</small>
      )}
    </div>
  );
}
function Inputs({ p, d, demo }: { p: Panel; d?: Device; demo: boolean }) {
  const localMixer = useBridge((s) => s.destinations.vmix?.local);
  const realMixer = !demo && (p.id === "vmix" || p.id === "atem");
  const vmix = realMixer && p.id === "vmix";
  const inputs = mixerInputs(d?.inputs, vmix ? p.hiddenInputs : undefined);
  const hidden =
    vmix &&
    d?.inputs?.filter(
      (i) =>
        p.hiddenInputs?.includes(i.id) &&
        (d.program === i.id || d.preview === i.id),
    );
  return (
    <>
      {hidden && hidden.length > 0 && (
        <small className="hiddenTally">
          {hidden
            .map(
              (i) =>
                (d?.program === i.id ? "LIVE" : "PVW") +
                " · " +
                (p.labels["#" + i.id] || i.name),
            )
            .join("  /  ")}
        </small>
      )}
      <div
        className={
          "inputs" +
          (realMixer ? " mixerGrid" : "") +
          (vmix && (inputs?.length ?? 0) >= 5 ? " manyInputs" : "")
        }
        data-count={inputs?.length}
      >
        {inputs?.length === 0 && (
          <small>
            {d?.inputs?.length
              ? "Choose vMix inputs in Edit dashboard."
              : "Waiting for inputs…"}
          </small>
        )}
        {inputs?.map((i, n) => {
          const live = d?.program === i.id,
            prev = d?.preview === i.id;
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
                          "url(/" +
                          images[p.id as "atem" | "vmix"][n] +
                          ".jpg)",
                      }
                    : {}
                }
              >
                {realMixer && (
                  <Motion app={p.id} id={i.id}>
                    {p.id === "vmix" && localMixer ? (
                      <InputPreview id={i.id} kind={i.kind} />
                    ) : (
                      <small>Assign NDI in Connections</small>
                    )}
                  </Motion>
                )}
                <b>{i.number}</b>
                {(live || prev) && <em>{live ? "LIVE" : "PVW"}</em>}
              </div>
              <span>{p.labels["#" + i.id] || i.name}</span>
            </button>
          );
        }) ?? <small>Waiting for inputs…</small>}
      </div>
    </>
  );
}
