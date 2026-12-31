# StageBraid local handoff

Open this folder in the Codex desktop app as a local project. The original Cloud chat remains in Cloud. Give a new session this instruction if needed.

> Read LOCAL.md and README.md. Continue StageBraid from the current local branch. Check git status and GitHub permissions before publishing. Keep the incremental history. Never force push. Verify the simulator on GitHub Pages after publishing.

## Run now

* On a tablet or computer, open docs/StageBraid.html in a browser. This standalone simulator works without a server. It has simulated controls and sample images only.
* On Windows x64, the full handoff ZIP includes out/win-x64/StageBraid.Tray.exe. The preview build is unsigned. Keep the folder intact. Select This computer only, leave the configuration as {}, click Apply and restart bridge, then Open dashboard. See README.md for tablet pairing on your Wi-Fi.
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

Check the current remote with `git remote get-url origin` and the current branch with `git status -sb`. The website uses GitHub repository ID 1512563676 for support and updates.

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

If publishing the simulator through GitHub Pages, open the repository's Pages settings and select Deploy from a branch, main, /docs, Save. Check the Pages build under Actions and test camera switching, slides and Auto Bible at the URL shown there. The live Windows bridge stays on the venue network.

The archive excludes credentials, private keys, pairing data, device configurations, package caches and installed dependencies. Browser preferences saved on a different device stay on that device.
