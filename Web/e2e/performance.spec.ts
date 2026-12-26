import { test, expect } from "@playwright/test";
test("measure 100 simulator commands including feedback", async ({ page }) => {
  await page.goto("/");
  await expect(page.getByText("Simulator")).toBeVisible();
  await expect(page.getByText("Connected")).toBeVisible();
  const stats = await page.evaluate(async () => {
    const samples: number[] = [];
    for (let i = 0; i < 100; i++) {
      const button = document.querySelector<HTMLButtonElement>(
        ".atem .input:not(.live)",
      )!;
      const start = performance.now();
      await new Promise<void>((resolve) => {
        const observer = new MutationObserver(() => {
          if (button.classList.contains("live")) {
            observer.disconnect();
            resolve();
          }
        });
        observer.observe(button, { attributes: true });
        button.click();
      });
      samples.push(performance.now() - start);
    }
    return samples.sort((a, b) => a - b);
  });
  console.log(
    "Loopback DOM click to feedback ms, median / p95",
    stats[49],
    stats[94],
  );
  expect(stats).toHaveLength(100);
});
