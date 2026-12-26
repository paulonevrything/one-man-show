import { defineConfig } from "@playwright/test";
export default defineConfig({
  testDir: "./e2e",
  workers: 1,
  use: {
    baseURL: process.env.SHOW_URL || "http://127.0.0.1:5080",
    launchOptions: { executablePath: process.env.CHROMIUM },
  },
});
