import { build } from "vite";
import fs from "node:fs";
const image = (name, type = "jpeg") =>
  "data:image/" +
  type +
  ";base64," +
  fs.readFileSync("public/" + name).toString("base64");
const images = Object.fromEntries(
  fs
    .readdirSync("public")
    .filter((x) => x.endsWith(".jpg"))
    .map((n) => [parseInt(n), image(n)]),
);
const sim = fs.readFileSync("offline-simulator.txt", "utf8");
const result = await build({
  configFile: false,
  publicDir: false,
  build: {
    write: false,
    modulePreload: false,
    rollupOptions: { input: "src/main.tsx", output: { format: "iife" } },
  },
  plugins: [
    {
      name: "offline",
      enforce: "pre",
      transform(code, id) {
        if (id.endsWith("/src/store.ts"))
          return code.split("export async function connect")[0] + sim;
        if (id.endsWith("/src/Panel.tsx"))
          return code
            .replaceAll('url(/" +', 'url(" + pictures[')
            .replaceAll('+ ".jpg)"', '] + ")"')
            .replace(/\+\s*"\.jpg\)"/g, '] + ")"');
        if (id.endsWith("/src/main.tsx"))
          return (
            'import { prefs, profileRequest } from "./offlineProfiles";\n' +
            code
              .replaceAll("localStorage.current", "prefs.current")
              .replaceAll(
                'fetch("/api/v1/profiles',
                'profileRequest("/api/v1/profiles',
              )
              .replace('"/" +\n            (source', "pictures[(source")
              .replace(' +\n            ".jpg"', "]")
              .replace(
                '"/brand.svg"',
                JSON.stringify(image("brand.svg", "svg+xml")),
              )
              .replace("location.host", '"Offline simulator"')
          );
      },
    },
  ],
});
const js = result.output.find((x) => x.type === "chunk").code;
const css = fs.readFileSync("src/style.css", "utf8");
const html = fs
  .readFileSync("index.html", "utf8")
  .replace(/^ *<link .+\/>\r?\n/gm, "")
  .replace("</head>", () => `<link rel="icon" href="${image("brand.svg","svg+xml")}"></head>`)
  .replace("</head>", () => "<style>" + css + "</style></head>")
  .replace(
    /<script .+<\/script>/,
    () => `<script>
const pictures=${JSON.stringify(images)};
${js.replaceAll("</script", "<\\/script")}</script>`,
  );
fs.writeFileSync("../docs/OneManShow.html", html);
