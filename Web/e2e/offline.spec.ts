import { expect, test } from "@playwright/test";

const simulator = new URL("../../docs/OneManShow.html", import.meta.url).href;

test("standalone simulator restores saved layouts and the last profile selected", async ({
  page,
}) => {
  await page.goto(simulator);
  const profile = page.locator("header .profile");
  const panels = page.locator(".panel");
  const button = (name: string) =>
    page.getByRole("button", { name, exact: true });

  await button("2 panels").click();
  await button("Edit dashboard").click();
  page.once("dialog", (dialog) => dialog.accept("Rehearsal"));
  await button("Save as").click();
  await expect(profile).toHaveText("Rehearsal");
  await page.reload();
  await expect(profile).toHaveText("Rehearsal");
  await expect(panels).toHaveCount(2);

  await button("3 panels").click();
  await button("Edit dashboard").click();
  await button("Save").click();
  await expect(page.getByRole("status")).toHaveText("Dashboard saved");
  await profile.click();
  await button("Sunday Service").click();
  await page.reload();
  await expect(panels).toHaveCount(4);
  await expect(profile).toHaveText("Sunday Service");

  await profile.click();
  await button("Rehearsal").click();
  await page.reload();
  await expect(profile).toHaveText("Rehearsal");
  await expect(panels).toHaveCount(3);
});

test("standalone simulator reports a failed save when storage is full", async ({
  page,
}) => {
  await page.addInitScript(() => {
    Storage.prototype.setItem = () => {
      throw new DOMException("Storage full", "QuotaExceededError");
    };
  });
  await page.goto(simulator);
  await page.getByRole("button", { name: "Edit dashboard" }).click();
  await page.getByRole("button", { name: "Save", exact: true }).click();
  await expect(page.getByRole("status")).toHaveText(
    "Could not save this profile",
  );
  await expect(page.getByRole("button", { name: "Cancel" })).toBeVisible();
});
