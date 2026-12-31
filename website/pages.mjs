import { guides } from "./guides.mjs";
import { writeFileSync, rmSync } from "node:fs";
const repo = "https://api.github.com/repositories/1512563676";
const home = {
  title: "Control Multiple Presentation Apps on One Tablet | StageBraid",
  description:
    "Control EasyWorship, FreeShow and vMix from one dashboard. Switch cameras, advance worship slides and run a livestream with the free Windows preview.",
};
const support = [
  [
    "Bug",
    "Report a bug",
    "Tell us what went wrong and how to reproduce it.",
    [
      "Windows and tablet versions",
      "App build and connected apps",
      "Simulator or live mode",
      "Steps to reproduce",
      "Expected result",
      "Actual result",
    ],
  ],
  [
    "Feature",
    "Request a feature",
    "Suggest a new integration, control or workflow.",
    [
      "What are you trying to do?",
      "Which apps and devices are involved?",
      "How do you do it today?",
      "How would the new control work?",
    ],
  ],
  [
    "Question",
    "Ask a question",
    "Get help with setup, pairing or connections.",
    [
      "What are you setting up?",
      "Apps, versions and device types",
      "Where did you get stuck?",
      "What have you tried?",
    ],
  ],
];
const escape = (s) =>
  s
    .replaceAll("&", "&amp;")
    .replaceAll('"', "&quot;")
    .replaceAll("<", "&lt;")
    .replaceAll(">", "&gt;");
const feedback = support
  .map(([kind, label, description, fields]) => {
    const body =
      "Please remove secrets, pairing codes and private information before submitting.\n\n" +
      fields.map((x) => "### " + x + "\n\n").join("\n");
    const query = new URLSearchParams({ title: "[" + kind + "] ", body });
    return (
      "<article><h3>" +
      label +
      "</h3><p>" +
      description +
      '</p><a href="https://github.com/paulonevrything?tab=repositories" data-github="/issues/new?' +
      escape(query.toString()) +
      '">Open ' +
      kind.toLowerCase() +
      " draft ↗</a></article>"
    );
  })
  .join("");
const path = (g) => (g.slug ? g.slug + ".html" : "");
const links = (current) =>
  guides
    .filter((g) => g !== current)
    .map((g) => '<a href="' + path(g) + '">' + escape(g.title) + " →</a>")
    .join("");
function siteRoot(value) {
  if (!value) return null;
  const u = new URL(value);
  if (
    !["http:", "https:"].includes(u.protocol) ||
    u.search ||
    u.hash ||
    u.username ||
    u.password
  )
    throw Error(
      "Set SITE_URL to the public site root without credentials, query or fragment",
    );
  if (!u.pathname.endsWith("/")) u.pathname += "/";
  return u;
}
function metadata(g, base, downloadURL) {
  const title = g.slug ? g.title + " | StageBraid" : g.title;
  const url = base ? new URL(path(g), base).href : undefined;
  const image = base ? new URL("dashboard.png", base).href : undefined;
  const data = {
    "@context": "https://schema.org",
    url,
    image,
    description: g.description,
    inLanguage: "en",
    ...(g.slug
      ? {
          "@type": "TechArticle",
          headline: g.title,
          about: { "@type": "SoftwareApplication", name: "StageBraid" },
        }
      : {
          "@type": "SoftwareApplication",
          name: "StageBraid",
          applicationCategory: "MultimediaApplication",
          operatingSystem: "Windows x64",
          offers: { "@type": "Offer", price: "0", priceCurrency: "USD" },
          sameAs: repo,
          downloadUrl: downloadURL ?? (base
            ? new URL("StageBraid-win-x64.zip", base).href
            : undefined),
        }),
  };
  return (
    "<title>" +
    escape(title) +
    '</title><meta name="description" content="' +
    escape(g.description) +
    '"><meta name="robots" content="max-image-preview:large">' +
    (url ? '<link rel="canonical" href="' + escape(url) + '">' : "") +
    Object.entries({
      "og:title": title,
      "og:type": g.slug ? "article" : "website",
      "og:description": g.description,
      "og:site_name": "StageBraid",
      "og:url": url,
      "og:image": image,
      "twitter:card": image ? "summary_large_image" : "summary",
      "twitter:title": title,
      "twitter:description": g.description,
      "twitter:image": image,
    })
      .filter(([, v]) => v)
      .map(
        ([k, v]) =>
          "<meta " +
          (k.startsWith("og:") ? "property" : "name") +
          '="' +
          k +
          '" content="' +
          escape(v) +
          '">',
      )
      .join("") +
    '<script type="application/ld+json">' +
    JSON.stringify(data).replaceAll("<", "\\u003c") +
    "</script>"
  );
}
export function generate(template, dir, siteURL, downloadURL) {
  const base = siteRoot(siteURL);
  const write = (name, body) => writeFileSync(dir + "/" + name, body);
  const page = template
    .replace("{{guides}}", links())
    .replace("{{feedback}}", feedback);
  write(
    "index.html",
    page.replace("{{metadata}}", () => metadata(home, base, downloadURL)),
  );
  for (const g of guides) {
    const steps = g.steps
      .map(
        ([heading, body, example]) =>
          "<h2>" +
          escape(heading) +
          "</h2><p>" +
          escape(body) +
          "</p>" +
          (example
            ? "<p>Merge this entry with your existing tray configuration before restarting. A restart interrupts all controllers.</p><pre><code>" +
              escape(JSON.stringify(JSON.parse(example), null, 2)) +
              "</code></pre>"
            : ""),
      )
      .join("");
    const content =
      '<main class="wrap tutorial"><section><a href="index.html#guides">← All setup guides</a><h1>' +
      escape(g.title) +
      "</h1><p>" +
      escape(g.description) +
      "</p>" +
      steps +
      '<div class="actions"><a class="btn" href="index.html#download">Download free</a><a class="btn alt" href="StageBraid.html">Try simulator</a></div><p><a href="README.md" download>Download setup manual</a> · <a href="index.html#support">Ask a question or report a bug</a></p></section><section><h2>Related guides</h2><div class="guide-list">' +
      links(g) +
      "</div></section></main>";
    write(
      path(g),
      page
        .replace(/<main>[\s\S]*?<\/main>/, "<main></main>")
        .replaceAll('href="#', 'href="index.html#')
        .replace("<main></main>", () => content)
        .replace("{{metadata}}", () => metadata(g, base)),
    );
  }
  let robots = "User-agent: *\nAllow: /\n";
  if (base) {
    const urls = [home, ...guides].map(
      (g) =>
        "<url><loc>" + escape(new URL(path(g), base).href) + "</loc></url>",
    );
    write(
      "sitemap.xml",
      '<?xml version="1.0" encoding="UTF-8"?>\n<urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9">\n' +
        urls.join("\n") +
        "\n</urlset>",
    );
    robots += "Sitemap: " + new URL("sitemap.xml", base).href + "\n";
  } else rmSync(dir + "/sitemap.xml", { force: true });
  write("robots.txt", robots);
}
