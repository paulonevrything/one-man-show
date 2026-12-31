# StageBraid website

## GitHub Pages

GitHub Pages publishes `/docs` from `main`. Run `node website/build.mjs --pages` with the Windows ZIP in `out/`, or pass the ZIP path before `--pages`. Copy the contents of `out/pages/` into `docs/`, including `.nojekyll`. Review the changes, run `node --test website/pages.test.mjs`, then commit and push to `main`. The site links directly to the latest GitHub release. Keep the asset names `StageBraid-Setup.exe` and `StageBraid-win-x64.zip` when publishing updates.

## Search and hosting

Set the environment variable `SITE_URL` to the final public HTTPS URL, including any subdirectory, before building. For example, in PowerShell run `$env:SITE_URL = 'https://example.org/show/'` with your actual URL, then `./build.ps1`. In GitHub Actions set the repository variable `SITE_URL`. Run `node --test website/pages.test.mjs` to check the generated pages.

The build uses that address for canonical links, social previews, structured data and sitemap.xml. Without it, local previews omit absolute URLs and the sitemap. Serve index.html at the configured root. Redirect alternative domains and /index.html to the canonical home URL. If hosting in a subdirectory, add the generated Sitemap line to the domain's root robots.txt. After launch submit the sitemap to Google Search Console and Bing Webmaster Tools.

Edit website/guides.mjs to maintain the guides. The support links prepare public GitHub issue drafts and require the visitor to submit them. No feedback service or API keys are needed.

Run `./build.ps1` from the repository root on Windows. Each build refreshes the download, simulator, integration requirements and setup manual in **out/site/**. The Windows workflow also produces a **StageBraid-Website** artifact after tests pass. Neither step publishes the site.

Serve **only the contents of out/site/** at the domain root or a subdirectory. Replace those files together when you want a new build to go live. Keep the rest of out/ private. Configure the host to serve ZIP files as application/zip.

For a site-only rebuild with an existing self-contained ZIP, run `node website/build.mjs`. Add `--installer` to include the matching `out/StageBraid-Setup.exe`. For a framework-dependent build use `node website/build.mjs path/to/build.zip --requires-runtime`. Update the guides in website/index.html and refresh docs/dashboard.png when the UI changes. The site resolves GitHub links by repository ID. If GitHub is unavailable it uses the last known URL or the maintainer's project list.
