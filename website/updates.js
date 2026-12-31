const repo = "paulonevrything/one-man-show";
const api = "https://api.github.com/repos/" + repo;
async function get(path) {
  const response = await fetch(api + path);
  if (!response.ok) throw Error(response.status);
  return response.json();
}
function render(commits) {
  document.querySelector("#changes").replaceChildren(
    ...commits.map(({ sha, commit }) => {
      const link = document.createElement("a");
      link.href = "https://github.com/" + repo + "/commit/" + sha;
      link.textContent = commit.message.split("\n")[0] + " ↗";
      return link;
    }),
  );
}
render([
  {
    sha: "e9597e2",
    commit: {
      message:
        "Restore the selected simulator profile on reload and report failed saves",
    },
  },
]);
get("/commits?sha=main&per_page=4")
  .then(render)
  .catch(() => {});
