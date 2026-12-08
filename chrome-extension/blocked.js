const params = new URLSearchParams(location.search);
document.getElementById("blockedReason").textContent = params.get("reason") || "This website is unavailable during your focus session.";
document.getElementById("backBtn").addEventListener("click", () => history.length > 1 ? history.back() : location.replace("https://www.google.com/"));
document.getElementById("dashboardBtn").addEventListener("click", () => chrome.tabs.create({ url: chrome.runtime.getURL("sidepanel.html") }));
