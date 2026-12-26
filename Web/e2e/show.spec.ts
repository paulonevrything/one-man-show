import { test, expect } from "@playwright/test";
test("One operator, backup takeover, controls and profiles", async ({
  page,
  context,
}) => {
  await page.goto("/");
  const button = (name: string) =>
    page.getByRole("button", { name, exact: true });
  await expect(button("Connected")).toBeVisible();
  await expect(page.locator(".panel")).toHaveCount(4);
  const atem = page.locator(".atem");
  await atem.getByText("Guitar").click();
  await expect(atem.locator(".live")).toContainText("Guitar");
  await atem.getByText("Direct").click();
  await atem.getByText("Keys").click();
  await expect(atem.locator(".cue")).toContainText("Keys");
  await atem.getByText("Cut").click();
  await expect(atem.locator(".live")).toContainText("Keys");
  await page.locator(".easy .next").click();
  await expect(page.locator(".easy")).toContainText("Slide 2");
  await page.locator(".easy .nextItem").click();
  await expect(page.locator(".easy")).toContainText("Welcome");
  await button("Auto Bible").click();
  await expect(page.locator(".listen")).toHaveClass(/on\b/);
  await button("Record").click();
  await expect(page.locator(".record")).toHaveText("Stop REC");
  page.once("dialog", (dialog) => dialog.dismiss());
  await button("Record").click();
  await expect(page.locator(".record")).toHaveText("Stop REC");
  await button("Preview").click();
  await expect(page.locator(".monitor img")).toBeVisible();
  await button("Close preview").click();
  for (const count of [1, 2, 3, 4]) {
    await button(count + " panels").click();
    await expect(page.locator(".panel")).toHaveCount(count);
  }
  await button("Expand ATEM").click();
  await expect(page.locator(".panel")).toHaveCount(1);
  await button("Collapse ATEM").click();
  await page.getByText("Edit", { exact: false }).first().click();
  await page.locator(".easy").getByText("Black", { exact: true }).click();
  await button("Save").click();
  await expect(page.getByRole("status")).toHaveText("Dashboard saved");
  await page.reload();
  await expect(button("Black")).toBeEnabled();
  const backup = await context.newPage();
  await backup.goto("/");
  await expect(backup.locator(".easy .next")).toBeDisabled();
  backup.on("dialog", (dialog) => dialog.accept());
  await backup.getByText("Take control").click();
  await expect(backup.locator(".easy .next")).toBeEnabled();
  await expect(page.locator(".easy .next")).toBeDisabled();
});
