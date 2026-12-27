(() => {
  const STORE_KEY = "focusflowWorkspaceV1";
  let lastMode = "";
  let styleNode;
  let lastShortFingerprint = "";

  function activeSession(workspace) {
    const active = workspace?.sessions?.find(s => s.id === workspace.activeSessionId && s.status === "ACTIVE");
    return Boolean(active);
  }

  function apply(workspace) {
    if (!workspace) return;
    const active = activeSession(workspace);
    const shortsMode = workspace.settings?.blockYoutubeShorts || "DURING_SESSIONS";
    const dailyEnabled = Boolean(workspace.settings?.shortsDailyLimitEnabled);
    const dailyLimit = Math.max(1, Number(workspace.settings?.shortsDailyLimit || 20));
    const dailyCount = Math.max(0, Number(workspace.settings?.shortsDailyCount || 0)) + Math.max(0, Number(workspace.settings?.cloudOtherShortsCount || 0));
    const dailyExhausted = dailyEnabled && dailyCount >= dailyLimit;
    const blockShorts = dailyExhausted || shortsMode === "ALWAYS" || (shortsMode === "DURING_SESSIONS" && active);
    const skipHome = Boolean(workspace.settings?.skipYoutubeHomeFeed && active);
    const key = `${blockShorts}:${skipHome}:${active}:${dailyExhausted}`;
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

  async function countShortView() {
    if (!location.pathname.startsWith("/shorts/")) { lastShortFingerprint = ""; return; }
    const fingerprint = location.pathname + location.search;
    if (fingerprint === lastShortFingerprint) return;
    lastShortFingerprint = fingerprint;
    try {
      const data = await chrome.storage.local.get(STORE_KEY);
      const workspace = data[STORE_KEY];
      if (!workspace?.settings?.shortsDailyLimitEnabled) return;
      const day = new Intl.DateTimeFormat("en-CA", { timeZone: workspace.settings.timezone || "Asia/Kolkata", year: "numeric", month: "2-digit", day: "2-digit" }).format(new Date());
      const local = day === workspace.settings.shortsCountDay ? Number(workspace.settings.shortsDailyCount || 0) : 0;
      const other = Number(workspace.settings.cloudOtherShortsCount || 0);
      if (local + other >= Number(workspace.settings.shortsDailyLimit || 20)) { location.replace("https://www.youtube.com/"); return; }
      chrome.runtime.sendMessage({ type: "COUNT_SHORTS_VIEW" }, response => {
        if (chrome.runtime.lastError) return;
        if (response?.exhausted && Number(response.count) >= Number(response.limit)) location.replace("https://www.youtube.com/");
        void refresh();
      });
    } catch { /* Extension may be updating or storage is unavailable. */ }
  }

  async function refresh() {
    try {
      const data = await chrome.storage.local.get(STORE_KEY);
      apply(data[STORE_KEY]);
    } catch { /* Extension may be updating or storage is unavailable. */ }
  }

  refresh();
  void countShortView();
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
  window.addEventListener("yt-navigate-finish", countShortView);
})();
