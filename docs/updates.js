// The repository ID stays the same when its public name changes.
const api = "https://api.github.com/repositories/1512563676";
async function get(path) {
  const response = await fetch(api + path);
  if (!response.ok) throw Error(response.status);
  return response.json();
}
function render(repo, commits) {
  document.querySelector("#changes").replaceChildren(
    ...commits.map(({ sha, commit }) => {
      const link = document.createElement("a");
      link.href = repo + "/commit/" + sha;
      link.textContent = commit.message.split("\n")[0] + " ↗";
      return link;
    }),
  );
}
function showLinks(repo) {
  if (!/^https:\/\/github\.com\/[\w.-]+\/[\w.-]+$/.test(repo)) return;
  for (const link of document.querySelectorAll("[data-github]"))
    link.href = repo + link.dataset.github;
}
async function refresh() {
  try { showLinks(localStorage.getItem(api)); } catch {}
  const {html_url: repo} = await get("");
  showLinks(repo);
  try { localStorage.setItem(api, repo); } catch {}
  if (document.querySelector("#changes"))
    render(repo, await get("/commits?sha=main&per_page=4"));
}
refresh().catch(() => {});
