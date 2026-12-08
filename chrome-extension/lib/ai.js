import { parseStudyPlan } from "./domain.js";
import { makeId } from "./store.js";

export const FREE_LLM_API_ROUTING_MODES = ["auto", "auto:fast", "auto:smart", "auto:reliable"];

const API_DEFAULTS = {
  FREE_LLM_API: { baseUrl: "http://localhost:3001/v1", model: "auto" },
  OPENAI: { baseUrl: "https://api.openai.com/v1", model: "gpt-4o-mini" },
  OPENROUTER: { baseUrl: "https://openrouter.ai/api/v1", model: "openai/gpt-4o-mini" },
  GEMINI: { baseUrl: "https://generativelanguage.googleapis.com/v1beta", model: "gemini-3.8-flash" }
};

function resolveProvider(provider) {
  const defaults = API_DEFAULTS[provider?.type] || {};
  let base = String(provider?.baseUrl || defaults.baseUrl || "").trim().replace(/\/+$/, "");
  for (const suffix of ["/chat/completions", "/completions", "/models"]) {
    if (base.toLowerCase().endsWith(suffix)) {
      base = base.slice(0, -suffix.length).replace(/\/+$/, "");
      break;
    }
  }
  if (provider?.type === "FREE_LLM_API" && base) {
    try {
      const path = new URL(base).pathname;
      if (!path || path === "/") base += "/v1";
    } catch { /* validate url in caller */ }
  }
  return { ...provider, baseUrl: base, model: String(provider?.model || defaults.model || "gpt-4o-mini").trim() };
}

export async function requestProviderPermission(baseUrl) {
  const url = new URL(baseUrl);
  if (!/^https?:$/.test(url.protocol)) throw new Error("Provider URL must start with http:// or https://.");
  const originPattern = `${url.protocol}//${url.hostname}/*`;
  const alreadyGranted = await chrome.permissions.contains({ origins: [originPattern] });
  if (alreadyGranted) return true;
  const granted = await chrome.permissions.request({ origins: [originPattern] });
  if (!granted) throw new Error("Chrome did not grant access to this AI provider host.");
  return true;
}

function providerHeaders(provider) {
  const headers = { Accept: "application/json" };
  if (provider.type !== "GEMINI" && provider.apiKey) headers.Authorization = `Bearer ${provider.apiKey.trim()}`;
  return headers;
}

function listModelNames(payload) {
  const rows = payload?.data || payload?.models || [];
  return rows.map(item => String(item.id || item.name || "").replace(/^models\//, "")).filter(Boolean);
}

export async function testProvider(rawProvider) {
  const provider = resolveProvider(rawProvider);
  if (!provider.baseUrl) throw new Error("Add a provider base URL first.");
  if (["OPENAI", "OPENROUTER", "GEMINI"].includes(provider.type) && !provider.apiKey) throw new Error(`${provider.type} requires an API key.`);
  await requestProviderPermission(provider.baseUrl);
  const url = provider.type === "GEMINI"
    ? `${provider.baseUrl}/models?key=${encodeURIComponent(provider.apiKey || "")}`
    : `${provider.baseUrl}/models`;
  if (provider.type === "GEMINI" && !provider.apiKey) throw new Error("Gemini requires an API key.");
  const response = await fetch(url, { headers: providerHeaders(provider) });
  const payload = await response.json().catch(() => ({}));
  if (!response.ok) throw new Error(`Provider test failed (${response.status}): ${payload.error?.message || "Check the URL and API key."}`);
  const models = listModelNames(payload);
  if (provider.type === "FREE_LLM_API") return [...new Set([...FREE_LLM_API_ROUTING_MODES, ...models])];
  return models.length ? models : ["Connection successful"];
}

function extractJson(text) {
  const clean = String(text || "").trim().replace(/^```(?:json)?\s*/i, "").replace(/\s*```$/, "");
  const start = clean.indexOf("{");
  const end = clean.lastIndexOf("}");
  if (start < 0 || end <= start) throw new Error("The AI provider did not return a JSON task list.");
  return JSON.parse(clean.slice(start, end + 1));
}

async function chatCompletion(rawProvider, prompt, { json = false, temperature = 0.2 } = {}) {
  const provider = resolveProvider(rawProvider);
  if (["OPENAI", "OPENROUTER", "GEMINI"].includes(provider.type) && !provider.apiKey) throw new Error(`${provider.type} requires an API key.`);
  await requestProviderPermission(provider.baseUrl);
  if (provider.type === "GEMINI") {
    if (!provider.apiKey) throw new Error("Gemini requires an API key.");
    const body = {
      contents: [{ parts: [{ text: prompt }] }],
      generationConfig: { temperature, ...(json ? { responseMimeType: "application/json" } : {}) }
    };
    const response = await fetch(`${provider.baseUrl}/models/${encodeURIComponent(provider.model)}:generateContent?key=${encodeURIComponent(provider.apiKey)}`, {
      method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify(body)
    });
    const payload = await response.json().catch(() => ({}));
    if (!response.ok) throw new Error(`Gemini request failed (${response.status}): ${payload.error?.message || "Check the API key, model and provider URL."}`);
    const text = payload.candidates?.[0]?.content?.parts?.map(p => p.text || "").join("").trim();
    if (!text) throw new Error("Gemini returned an empty response.");
    return { text, model: provider.model };
  }

  const baseHeaders = { ...providerHeaders(provider), "Content-Type": "application/json" };
  const send = async includeJsonFormat => {
    const body = {
      model: provider.model,
      temperature,
      messages: [{ role: "user", content: prompt }],
      ...(includeJsonFormat ? { response_format: { type: "json_object" } } : {})
    };
    const response = await fetch(`${provider.baseUrl}/chat/completions`, {
      method: "POST", headers: baseHeaders, body: JSON.stringify(body)
    });
    return { response, payload: await response.json().catch(() => ({})) };
  };
  let result = await send(json);
  if ([400, 422].includes(result.response.status) && json) result = await send(false);
  if (!result.response.ok) throw new Error(`AI request failed (${result.response.status}): ${result.payload.error?.message || "Check the endpoint and API key."}`);
  const content = result.payload.choices?.[0]?.message?.content;
  const text = Array.isArray(content) ? content.map(p => p.text || "").join("") : String(content || "");
  if (!text.trim()) throw new Error("The AI provider returned an empty response.");
  return {
    text: text.trim(),
    model: result.payload.model || result.response.headers.get("x-freellmapi-model") || result.response.headers.get("x-model") || result.response.headers.get("x-freellmapi-provider") || provider.model
  };
}

export async function extractStudyTasks(raw, workspace, provider, { daily = false } = {}) {
  const local = parseStudyPlan(raw, workspace, { daily });
  if (!provider || (!provider.baseUrl && !API_DEFAULTS[provider.type]?.baseUrl)) {
    return { tasks: local, providerUsed: "FocusFlow local parser" };
  }
  const timeRule = daily
    ? "Estimate minutes ONLY if the user mentioned a duration or workload; otherwise set minutes to null."
    : "Do not invent work, chapters, or quantities. Preserve each separate task.";
  const prompt = `Convert the student's exact study plan into JSON only: {"tasks":[{"title":"...","subject":"Mathematics|Physics|Chemistry|Biology|Other or null","chapter":"exact existing chapter or null","minutes":integer or null}]}. ${timeRule} Plan: ${raw}\nSubjects and chapters: ${JSON.stringify(workspace.chapters)}`;
  const reply = await chatCompletion(provider, prompt, { json: true, temperature: 0.1 });
  const parsed = extractJson(reply.text);
  const allowed = new Set(local.map(t => t.title.toLowerCase()));
  const tasks = (parsed.tasks || parsed.items || []).slice(0, 30).flatMap(item => {
    const title = String(item.title || "").trim();
    if (!title || (!allowed.has(title.toLowerCase()) && !raw.toLowerCase().includes(title.toLowerCase()))) return [];
    const subject = workspace.subjects.find(s => s.name.toLowerCase() === String(item.subject || "").toLowerCase());
    const chapters = subject ? workspace.chapters[subject.id] || [] : Object.values(workspace.chapters).flat();
    const chapter = chapters.find(c => c.toLowerCase() === String(item.chapter || "").toLowerCase()) || null;
    const minutes = item.minutes == null || item.minutes === "" ? null : Number(item.minutes);
    return [{
      id: makeId(daily ? "todo" : "task"),
      title,
      subjectId: subject?.id || null,
      chapter,
      estimatedMinutes: Number.isFinite(minutes) && minutes > 0
        ? Math.max(1, Math.min(600, Math.round(minutes)))
        : (local.find(t => t.title.toLowerCase() === title.toLowerCase())?.estimatedMinutes ?? null),
      subtasks: [],
      status: "PENDING",
      origin: "AI_TEXT",
      carryoverDismissed: false,
      scheduledDateKey: local[0]?.scheduledDateKey || ""
    }];
  });
  return {
    tasks: tasks.length ? tasks : local,
    providerUsed: `${provider.name || provider.type}${reply.model ? ` (${reply.model})` : ""}`
  };
}

export async function generateSessionSummaryWithMeta(session, tasks, provider) {
  const done = tasks.filter(t => t.completed);
  const durationMinutes = Math.max(0, Math.round(((session.endedAt || Date.now()) - session.startedAt - (session.breakMsCompleted || 0)) / 60000));
  const facts = {
    label: session.label,
    mode: session.mode,
    durationMinutes,
    completed: done.map(t => t.title),
    pending: tasks.filter(t => !t.completed).map(t => t.title)
  };
  if (!provider || (!provider.baseUrl && !API_DEFAULTS[provider.type]?.baseUrl)) {
    return {
      text: `You focused for about ${facts.durationMinutes} minutes. You completed ${done.length} of ${tasks.length} session tasks. ${facts.pending.length ? `Still pending: ${facts.pending.join(", ")}.` : "All session tasks were completed."}`,
      providerUsed: "FocusFlow local summary"
    };
  }
  const reply = await chatCompletion(provider, `Write a short, accurate study reflection using only these facts. Do not claim pending tasks were completed. Facts: ${JSON.stringify(facts)}`, { temperature: 0.2 });
  return {
    text: reply.text || "Your session was saved.",
    providerUsed: `${provider.name || provider.type}${reply.model ? ` (${reply.model})` : ""}`
  };
}

export async function generateSessionSummary(session, tasks, provider) {
  const result = await generateSessionSummaryWithMeta(session, tasks, provider);
  return result.text;
}
