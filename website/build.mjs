import { copyFileSync, readFileSync, mkdirSync, statSync } from "node:fs";
import { fileURLToPath } from "node:url";
import { generate } from "./pages.mjs";

process.chdir(fileURLToPath(new URL("../", import.meta.url)));
const zip = "OneManShow-win-x64.zip";
const portable = process.argv.includes("--requires-runtime");
const archive =
  process.argv[2] && !process.argv[2].startsWith("--")
    ? process.argv[2]
    : "out/" + zip;
const size = (statSync(archive).size / 1e6).toFixed(1);
const requirements = portable
  ? 'Install both the <a href="https://dotnet.microsoft.com/en-us/download/dotnet/10.0">.NET 10 Desktop and ASP.NET Core runtimes</a> for Windows x64.'
  : "This build includes the .NET runtime.";
const escape = (text) =>
  text.replaceAll("&", "&amp;").replaceAll("<", "&lt;").replaceAll(">", "&gt;");
const rows = readFileSync("README.md", "utf8")
  .split(/\r?\n/)
  .filter((line) =>
    /^\| (vMix|EasyWorship|FreeShow|Blackmagic ATEM|NDI) \|/.test(line),
  )
  .map((line) => {
    const [, name, description] = line.split("|");
    return (
      "<p><b>" +
      escape(name.trim()) +
      "</b> — " +
      escape(description.trim()) +
      "</p>"
    );
  });
const page = readFileSync("website/index.html", "utf8")
  .replace("{{size}}", size)
  .replace("{{requirements}}", requirements)
  .replace("{{integrations}}", () =>
    rows.length
      ? "<details><summary>Integration requirements</summary>" +
        rows.join("") +
        "</details>"
      : "",
  );
mkdirSync("out/site", { recursive: true });
for (const [dest, source] of Object.entries({
  [zip]: archive,
  "OneManShow.html": "docs/OneManShow.html",
  "dashboard.png": "docs/dashboard.png",
  "brand.svg": "Web/public/brand.svg",
  "stagebraid-180.png": "Web/public/stagebraid-180.png",
  "stage.jpg": "Web/public/10.jpg",
  "README.md": "README.md",
  "site.css": "website/site.css",
  "updates.js": "website/updates.js",
}))
  copyFileSync(source, "out/site/" + dest);
generate(page, "out/site", process.env.SITE_URL);
