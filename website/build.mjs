import { copyFileSync, readFileSync, mkdirSync, statSync, rmSync, writeFileSync } from "node:fs";
import { fileURLToPath } from "node:url";
import { generate } from "./pages.mjs";

process.chdir(fileURLToPath(new URL("../", import.meta.url)));
const zip = "StageBraid-win-x64.zip";
const pages = process.argv.includes("--pages");
const output = pages ? "out/pages" : "out/site";
const release = pages ? "https://github.com/paulonevrything/stagebraid/releases/latest/download/" : "";
const installer = pages || process.argv.includes("--installer");
const portable = process.argv.includes("--requires-runtime");
const archive =
  process.argv[2] && !process.argv[2].startsWith("--")
    ? process.argv[2]
    : "out/" + zip;
const size = (statSync(archive).size / 1e6).toFixed(1);
const version = readFileSync("setup.iss", "utf8").match(/^AppVersion=([\d.]+)$/m)?.[1];
if (!version) throw new Error("Missing installer version in setup.iss");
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
  .replace("{{version}}", version)
  .replace("{{size}}", size)
  .replace("{{requirements}}", requirements)
  .replace('href="' + zip + '"', 'href="' + release + zip + '"')
  .replace("{{installer}}", installer ? '<a class="btn" download href="' + release + 'StageBraid-Setup.exe">Download Windows installer ↓</a>' : "")
  .replace("{{integrations}}", () =>
    rows.length
      ? "<details><summary>Integration requirements</summary>" +
        rows.join("") +
        "</details>"
      : "",
  );
mkdirSync(output, { recursive: true });
if (pages) writeFileSync(output + "/.nojekyll", "");
else if (installer) copyFileSync("out/StageBraid-Setup.exe", "out/site/StageBraid-Setup.exe");
else rmSync("out/site/StageBraid-Setup.exe", {force:true});
for (const [dest, source] of Object.entries({
  ...(pages ? {} : { [zip]: archive }),
  "StageBraid.html": "docs/StageBraid.html",
  "dashboard.png": "docs/dashboard.png",
  "brand.svg": "Web/public/brand.svg",
  "stagebraid-180.png": "Web/public/stagebraid-180.png",
  "stage.jpg": "Web/public/10.jpg",
  "README.md": "README.md",
  "site.css": "website/site.css",
  "updates.js": "website/updates.js",
}))
  copyFileSync(source, output + "/" + dest);
generate(page, output, pages ? "https://paulonevrything.github.io/stagebraid/" : process.env.SITE_URL,
  pages ? release + "StageBraid-Setup.exe" : undefined);
