# One Man Show local handoff

Open this folder in the Codex desktop app as a local project. The original Cloud chat remains in Cloud. Give a new session this instruction if needed.

> Read LOCAL.md and README.md. Continue One Man Show from the local main branch. Check git status and GitHub permissions before publishing. Keep the incremental history. Never force push. Verify the simulator on GitHub Pages after publishing.

## Run now

* On a tablet or computer, open docs/OneManShow.html in a browser. This standalone simulator works without a server. It has simulated controls and sample images only.
* On Windows x64, the full handoff ZIP includes out/win-x64/OneManShow.Tray.exe. The preview build is unsigned. Keep the folder intact. Select This computer only, leave the configuration as {}, click Apply and restart bridge, then Open dashboard. See README.md for tablet pairing on your Wi-Fi.
* For development install .NET SDK 10 and Node 24. From this folder run the following commands.

```sh
cd Web
npm ci
npm test
npm run offline
npm run build
cd ..
dotnet test tests
dotnet run --project Bridge
```

Open http://127.0.0.1:5080 on the same computer. The Windows release build uses build.ps1. The browser simulator, bridge and source build are independent of live equipment until you configure devices.

## Project state

Main has 12 incremental project commits followed by the local handoff and Pages entry point. The original single-commit snapshot is retained separately. The configured GitHub remote is https://github.com/paulonevrything/one-man-show.git. Cloud Git and the Pages API both returned HTTP 403. The repository was empty at the last check. No deployment was confirmed.

Earlier checks passed for the .NET and web unit tests, Chromium dashboard tests and local protocol doubles. The Windows build was cross-compiled. It predates the Cloud simulator hosting option. The ATEM SDK integration and C++ NDI worker still need vendor builds and hardware tests. Verify the live integrations and production load before using this for a service.

## Publish from a trusted local computer

Sign in to GitHub with an account that can push workflows and administer Pages. If using GitHub CLI, run these commands from the project folder. Inspect any existing remote branches before pushing. If main has unrelated changes, stop and reconcile them first.

```sh
gh auth login --web --git-protocol https --scopes workflow
gh auth setup-git
git remote -v
git ls-remote origin
git push -u origin main
```

After a successful push, open https://github.com/paulonevrything/one-man-show/settings/pages and select Deploy from a branch, main, /docs, Save. Check the Pages build under Actions. The expected public address is https://paulonevrything.github.io/one-man-show/ once deployed. Test camera switching, slides and Auto Bible there. GitHub Pages serves only the static demo. The live Windows bridge stays on the venue network.

The archive excludes credentials, private keys, pairing data, device configurations, package caches and installed dependencies. Browser preferences saved on a different device stay on that device.
