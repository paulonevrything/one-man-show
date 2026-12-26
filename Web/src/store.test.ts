import { describe, it, expect } from "vitest";
import { initial, labels } from "./store";
describe("Dashboard defaults", () => {
  it("includes all four apps and critical controls", () => {
    const p = initial();
    expect(p.count).toBe(4);
    expect(p.panels[1].controls).toContain("stream");
    expect(p.panels[3].controls).toContain("listen");
    for (const panel of p.panels)
      for (const action of panel.controls) expect(labels[action]).toBeTruthy();
  });
  it("keeps panel configurations independent", () => {
    const a = initial();
    a.panels[0].controls.pop();
    expect(initial().panels[0].controls).toContain("auto");
  });
});
