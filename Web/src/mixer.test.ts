import { expect, it } from "vitest";
import { mixerInputs } from "./mixer";

const inputs = Array.from({ length: 8 }, (_, i) => ({
  id: "key" + i,
  name: "Camera " + (i + 1),
}));

it("keeps five or more sources in vMix order with their original numbers", () => {
  expect(mixerInputs(inputs)).toHaveLength(8);
  expect(
    mixerInputs(inputs, ["key0", "key2", "key6"])?.map((i) => i.number),
  ).toEqual([2, 4, 5, 6, 8]);
});
it("tracks hidden inputs by key after reordering and includes new inputs", () => {
  const reordered = [inputs[4], inputs[1], { id: "new", name: "Slides" }];
  expect(mixerInputs(reordered, ["key1"])?.map((i) => i.id)).toEqual([
    "key4",
    "new",
  ]);
});
