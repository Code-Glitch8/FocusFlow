import fs from "node:fs";
import path from "node:path";
import { spawnSync } from "node:child_process";

const root = process.cwd();
const manifest = JSON.parse(fs.readFileSync(path.join(root, "manifest.json"), "utf8"));
if (manifest.manifest_version !== 3) throw new Error("Manifest V3 is required.");
for (const file of [
  "service-worker.js", "sidepanel.js", "blocked.js", "sidepanel.html", "styles.css",
  "lib/store.js", "lib/auth.js", "lib/firestore.js", "lib/domain.js",
  "lib/timer.js", "lib/calendar.js", "lib/shield.js", "lib/ai.js", "content/youtube.js"
]) {
  if (!fs.existsSync(path.join(root, file))) throw new Error(`Missing extension source: ${file}`);
}
const jsFiles = [];
function walk(dir) {
  for (const name of fs.readdirSync(dir)) {
    const full = path.join(dir, name);
    if (fs.statSync(full).isDirectory()) walk(full);
    else if (full.endsWith(".js")) jsFiles.push(full);
  }
}
walk(root);
for (const file of jsFiles) {
  const result = spawnSync(process.execPath, ["--check", file], { encoding: "utf8" });
  if (result.status !== 0) throw new Error(result.stderr || `Syntax check failed: ${file}`);
}
console.log(`Manifest V3 valid; ${jsFiles.length} JavaScript files syntax-checked.`);
