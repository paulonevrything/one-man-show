import test from "node:test";
import assert from "node:assert/strict";
import { readFileSync, mkdtempSync, rmSync, existsSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { generate } from "./pages.mjs";
import { guides } from "./guides.mjs";

const template = readFileSync(new URL("./index.html", import.meta.url), "utf8")
  .replace("{{integrations}}", "")
  .replace("{{requirements}}", "")
  .replace("{{installer}}", "")
  .replace("{{version}}", "1.2.3")
  .replace("{{size}}", "10");
const base = "https://example.org/show/";
test("Hosted pages, local previews and support links", (t) => {
  const dir = mkdtempSync(join(tmpdir(), "show-pages-"));
  t.after(() => rmSync(dir, { recursive: true, force: true }));
  const read = (name) => readFileSync(join(dir, name), "utf8");
  generate(template, dir, base);
  assert.ok(read("index.html").includes("StageBraid 1.2.3"));
  const files = ["index.html", ...guides.map((g) => g.slug + ".html")];
  const titles = new Set(),
    descriptions = new Set();
  assert.match(
    read("robots.txt"),
    /Sitemap: https:\/\/example.org\/show\/sitemap.xml/,
  );
  for (const file of files) {
    const html = read(file);
    assert.ok(!html.includes("{{"));
    assert.equal(html.match(/<h1>/g)?.length, 1);
    const url = base + (file === "index.html" ? "" : file);
    assert.ok(html.includes('rel="canonical" href="' + url + '"'));
    assert.ok(read("sitemap.xml").includes("<loc>" + url + "</loc>"));
    const data = JSON.parse(
      html.match(/application\/ld\+json">(.+?)<\/script>/)[1],
    );
    assert.equal(data.url, url);
    titles.add(html.match(/<title>(.*?)<\/title>/)[1]);
    descriptions.add(html.match(/name="description" content="([^"]+)"/)[1]);
    for (const [, link] of html.matchAll(/href="([^"]+)"/g)) {
      if (link.startsWith("https:")) continue;
      const [target, fragment] = link.split("#");
      if (fragment)
        assert.ok(read(target || file).includes('id="' + fragment + '"'), link);
      if (target.endsWith(".html") && target !== "StageBraid.html")
        assert.ok(files.includes(target), target);
    }
  }
  assert.equal(titles.size, files.length);
  assert.equal(descriptions.size, files.length);
  const drafts = [
    ...read("index.html").matchAll(
      /data-github="(\/issues\/new\?[^"]+)"/g,
    ),
  ].map((m) => new URL(m[1].replaceAll("&amp;", "&"), "https://github.com").searchParams);
  assert.deepEqual(
    drafts.map((d) => d.get("title").trim()),
    ["[Bug]", "[Feature]", "[Question]"],
  );
  for (const draft of drafts) assert.ok(draft.get("body").includes("###"));
  const installer = "https://github.com/paulonevrything/stagebraid/releases/latest/download/StageBraid-Setup.exe";
  generate(template, dir, base, installer);
  assert.ok(read("index.html").includes('"downloadUrl":"' + installer + '"'));
  generate(template, dir, "");
  assert.ok(!existsSync(join(dir, "sitemap.xml")));
  for (const file of files) assert.ok(!read(file).includes(base));
});
