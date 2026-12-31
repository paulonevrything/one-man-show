import type { Device } from "./store";

export function mixerInputs(inputs: Device["inputs"], hidden: string[] = []) {
  const excluded = new Set(hidden);
  return inputs
    ?.map((input, index) => ({ ...input, number: index + 1 }))
    .filter((input) => !excluded.has(input.id));
}
