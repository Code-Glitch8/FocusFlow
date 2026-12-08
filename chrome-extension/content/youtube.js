(() => {
  const STORE_KEY = "focusflowWorkspaceV1";
  let lastMode = "";
  let styleNode;

  function activeSession(workspace) {
    const active = workspace?.sessions?.find(s => s.id === workspace.activeSessionId && s.status === "ACTIVE");
    return Boolean(active);
  }

  function apply(workspace) {
    if (!workspace) return;
    const active = activeSession(workspace);
    const shortsMode = workspace.settings?.blockYoutubeShorts || "DURING_SESSIONS";
    const blockShorts = shortsMode === "ALWAYS" || (shortsMode === "DURING_SESSIONS" && active);
    const skipHome = Boolean(workspace.settings?.skipYoutubeHomeFeed && active);
    const key = `${blockShorts}:${skipHome}:${active}`;
    if (key === lastMode) return;
    lastMode = key;

    if (skipHome && ["/", "/feed/trending"].includes(location.pathname)) {
      location.replace("https://www.youtube.com/feed/subscriptions");
      return;
    }
    if (blockShorts && location.pathname.startsWith("/shorts/")) {
      location.replace("https://www.youtube.com/");
      return;
    }

    if (!styleNode) {
      styleNode = document.createElement("style");
      styleNode.id = "focusflow-youtube-guard";
      document.documentElement.appendChild(styleNode);
    }
    const hideShorts = blockShorts ? `ytd-reel-shelf-renderer, ytd-rich-section-renderer:has(a[href^="/shorts"]), a[href^="/shorts/"], ytd-mini-guide-entry-renderer[aria-label*="Shorts" i] { display:none !important; }` : "";
    const hideHome = skipHome ? `ytd-rich-grid-renderer, ytd-browse[page-subtype="home"] #contents { display:none !important; }` : "";
    styleNode.textContent = `${hideShorts}${hideHome}`;
  }

  async function refresh() {
    try {
      const data = await chrome.storage.local.get(STORE_KEY);
      apply(data[STORE_KEY]);
    } catch { /* Extension may be updating or storage is unavailable. */ }
  }

  refresh();
  chrome.storage.onChanged.addListener((changes, area) => {
    if (area === "local" && changes[STORE_KEY]) refresh();
  });
  const observer = new MutationObserver(() => {
    if (location.pathname.startsWith("/shorts/") && lastMode.startsWith("true:")) {
      location.replace("https://www.youtube.com/");
    }
  });
  observer.observe(document.documentElement, { childList: true, subtree: true });
  window.addEventListener("yt-navigate-finish", refresh);
})();
