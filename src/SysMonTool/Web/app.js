/* Системный монитор — front-end: опрос API, вкладки, графики, настройки, история */
"use strict";

const SEVERITY_LABEL = {
  Critical: "Критично", Error: "Ошибка", Warning: "Предупреждение", Info: "Информация"
};
const KIND_LABEL = { issue: "Проблема", action: "Действие", stats: "Показатель" };

let snapshot = null;
let selectedId = null;
let seenIssueIds = new Set();
let toastSeq = 0;
let settings = null;
let ignoreRules = [];

const $ = (id) => document.getElementById(id);

function esc(text) {
  return String(text ?? "").replace(/[&<>"']/g, (c) => ({
    "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;"
  }[c]));
}

function fmtBytes(mb) {
  if (!mb) return "—";
  return mb >= 1024 ? (mb / 1024).toFixed(1) + " ГБ" : Math.round(mb) + " МБ";
}

function fmtTime(dt) {
  if (!dt) return "—";
  const d = new Date(dt);
  return d.toLocaleString("ru-RU", { hour: "2-digit", minute: "2-digit", second: "2-digit" });
}

/* ---------- Тосты (без звука) ---------- */

function showToast(title, source, severity, message) {
  const el = document.createElement("div");
  el.className = "toast " + (severity === "Critical" ? "critical" : severity === "Error" ? "error" : "info");
  el.innerHTML = `
    <div class="toast-title">${esc(title)}</div>
    <div class="toast-meta">${esc(source || "")}</div>
    <span class="toast-close" title="Закрыть">×</span>`;
  const close = () => el.remove();
  el.addEventListener("click", () => close());
  el.querySelector(".toast-close").addEventListener("click", (e) => { e.stopPropagation(); close(); });
  $("toasts").appendChild(el);
  const seq = toastSeq++;
  el.dataset.seq = String(seq);
  setTimeout(() => { if (el.dataset.seq === String(seq)) close(); }, 9000);
  const all = $("toasts").querySelectorAll(".toast");
  for (let i = 0; i < all.length - 4; i++) all[i].remove();
}

function checkNewNotifications(issues) {
  const fresh = (issues || []).filter((i) => {
    if (seenIssueIds.has(i.id)) return false;
    seenIssueIds.add(i.id);
    return i.severity === "Critical" || i.severity === "Error";
  });
  fresh.forEach((i) => showToast(i.title, i.source, i.severity, i.message));

  const critical = (issues || []).filter((i) => i.severity === "Critical" && i.status !== "Fixed").length;
  const badge = $("criticalCount");
  badge.textContent = critical + " критичных";
  badge.style.display = critical > 0 ? "inline-block" : "none";
}

/* ---------- Сводка + графики ---------- */

function renderStats(stats) {
  const disks = stats.disks || [];
  const worstDisk = disks.find((d) => d.freePercent < 20) || disks[0];
  const uptime = stats.uptimeSeconds
    ? Math.floor(stats.uptimeSeconds / 3600) + " ч " + Math.floor((stats.uptimeSeconds % 3600) / 60) + " мин"
    : "—";

  const cards = [
    { label: "Загрузка CPU", value: (stats.cpuPercent ?? 0).toFixed(1) + "%", bar: stats.cpuPercent ?? 0, barColor: "var(--blue)" },
    { label: "Память", value: (stats.memoryUsedPercent ?? 0).toFixed(1) + "%", extra: "доступно " + fmtBytes(stats.memoryAvailableMB), bar: stats.memoryUsedPercent ?? 0, barColor: "var(--green)" },
    { label: "Диск C:", value: worstDisk ? worstDisk.freeGB + " ГБ свободно" : "—", extra: worstDisk ? (worstDisk.freePercent ?? 0).toFixed(1) + "% от диска" : "", bar: worstDisk ? worstDisk.freePercent : 0, barColor: "var(--yellow)", invert: true },
    { label: "Время работы", value: uptime, bar: null },
    { label: "Версия / сборка", value: esc(stats.buildNumber || stats.version || "—"), bar: null }
  ];

  $("stats").innerHTML =
    `<div class="stats-cards">` +
    cards.map((c) => `
      <div class="stat-card">
        <div class="label">${c.label}</div>
        <div class="value">${c.value}</div>
        ${c.extra ? `<div class="extra">${c.extra}</div>` : ""}
        ${c.bar !== null ? `<div class="bar"><div style="width:${Math.min(100, Math.max(0, c.invert ? 100 - c.bar : c.bar))}%;background:${c.barColor};"></div></div>` : ""}
      </div>`).join("") +
    `</div>
     <div class="stats-charts">
       <div class="stat-card chart-card"><div class="label">Загрузка CPU (последние 60 проб)</div><canvas id="cpuChart" width="640" height="110"></canvas></div>
       <div class="stat-card chart-card"><div class="label">Память (последние 60 проб)</div><canvas id="memChart" width="640" height="110"></canvas></div>
     </div>`;

  renderStats.lastStats = stats;
}

function drawChart(canvas, values, color, max) {
  if (!canvas || values.length === 0) return;
  const ctx = canvas.getContext("2d");
  const w = canvas.width, h = canvas.height;
  ctx.clearRect(0, 0, w, h);
  const m = { l: 30, r: 8, t: 10, b: 16 };
  const iw = w - m.l - m.r, ih = h - m.t - m.b;
  const limit = max ?? 100;

  ctx.strokeStyle = "#2c3446";
  ctx.beginPath();
  ctx.moveTo(m.l, m.t);
  ctx.lineTo(m.l, m.t + ih);
  ctx.lineTo(m.l + iw, m.t + ih);
  ctx.stroke();

  ctx.fillStyle = "#8a93a8";
  ctx.font = "10px sans-serif";
  ctx.fillText(limit.toFixed(0), 4, m.t + 8);
  ctx.fillText("0", 4, m.t + ih);

  ctx.strokeStyle = color;
  ctx.lineWidth = 2;
  ctx.beginPath();
  values.forEach((v, i) => {
    const x = m.l + (values.length === 1 ? iw / 2 : (iw * i) / (values.length - 1));
    const y = m.t + ih - (Math.min(v, limit) / limit) * ih;
    i === 0 ? ctx.moveTo(x, y) : ctx.lineTo(x, y);
  });
  ctx.stroke();
}

async function renderCharts() {
  try {
    const resp = await fetch("/api/history/stats");
    const entries = await resp.json();
    const cpu = [], mem = [];
    for (const e of entries) {
      const m = /cpu=([0-9.]+);mem=([0-9.]+)/.exec(e.detail || "");
      if (m) { cpu.push(parseFloat(m[1])); mem.push(parseFloat(m[2])); }
    }
    drawChart($("cpuChart"), cpu.slice(-60), "#4c8dff", 100);
    drawChart($("memChart"), mem.slice(-60), "#2fbf71", 100);
  } catch { }
}

/* ---------- Проблемы ---------- */

function renderIssues(issues) {
  const sev = $("filterSeverity").value;
  const cat = $("filterCategory").value;
  const text = $("filterText").value.trim().toLowerCase();

  const filtered = (issues || []).filter((i) =>
    (!sev || i.severity === sev) &&
    (!cat || i.category === cat) &&
    (!text || (i.title + " " + i.source + " " + i.message).toLowerCase().includes(text))
  );

  $("empty").style.display = filtered.length ? "none" : "block";

  $("issues").innerHTML = filtered.map((i) => `
    <div class="issue ${i.id === selectedId ? "active" : ""} ${i.status === "Fixed" ? "fixed" : ""}"
         data-id="${i.id}">
      <span class="badge ${i.severity}">${SEVERITY_LABEL[i.severity] || i.severity}</span>
      <div class="issue-main">
        <div class="issue-title">${esc(i.title)}</div>
        <div class="issue-meta">${esc(i.source)}${i.eventId ? " · событие " + i.eventId : ""} · ${fmtTime(i.timestamp)}${i.occurrences > 1 ? " · ×" + i.occurrences : ""}${i.status === "Fixed" ? " · исправлено" : ""}</div>
        <div class="issue-msg">${esc(i.message)}</div>
      </div>
    </div>`).join("");

  document.querySelectorAll(".issue").forEach((el) => {
    el.addEventListener("click", () => selectIssue(el.dataset.id));
  });
}

function renderDetail(issue) {
  const box = $("detail");
  if (!issue) {
    box.innerHTML = `<div class="detail-placeholder"><p>Выберите проблему слева, чтобы увидеть причину и пошаговый путь устранения.</p></div>`;
    return;
  }

  const steps = (issue.fixSteps || []).map((s) => `<li>${esc(s)}</li>`).join("");
  const fixBtn = issue.allowAutoFix && issue.status !== "Fixed"
    ? `<button class="btn danger" id="btnFix">🔧 Выполнить исправление</button>` : "";
  const ackBtn = issue.status !== "Fixed"
    ? `<button class="btn ghost" id="btnAck">Отметить как просмотрено</button>` : "";

  box.innerHTML = `
    <div class="detail-inner">
      <span class="badge ${issue.severity}">${SEVERITY_LABEL[issue.severity] || issue.severity}</span>
      <h3 style="margin-top:8px;">${esc(issue.title)}</h3>
      <div class="meta-row">
        источник: ${esc(issue.source)}${issue.eventId ? " · событие " + issue.eventId : ""}<br>
        время: ${fmtTime(issue.timestamp)}${issue.occurrences > 1 ? " · повторений: " + issue.occurrences : ""}<br>
        статус: ${issue.status}
      </div>
      <p>${esc(issue.cause || "—")}</p>
      <h4>Сообщение системы</h4>
      <p>${esc(issue.message)}</p>
      <h4>Путь устранения</h4>
      <ol>${steps}</ol>
      ${issue.fixResult ? `<div class="fix-result">${esc(issue.fixResult)}</div>` : ""}
      <div class="detail-actions">${fixBtn}${ackBtn}</div>
    </div>`;

  const btnFix = $("btnFix");
  if (btnFix) btnFix.addEventListener("click", () => confirmFix(issue));
  const btnAck = $("btnAck");
  if (btnAck) btnAck.addEventListener("click", () => doAction("/api/ack", issue.id, null));
}

function confirmFix(issue) {
  $("modalText").textContent =
    `Для проблемы «${issue.title}» будет выполнена команда исправления. ` +
    "Действие безопасно, но подтверждение обязательно. Продолжить?";
  $("modal").style.display = "flex";
  $("modalOk").onclick = () => { $("modal").style.display = "none"; doAction("/api/fix", issue.id, true); };
  $("modalCancel").onclick = () => { $("modal").style.display = "none"; };
}

async function doAction(endpoint, id, isFix) {
  try {
    const resp = await fetch(endpoint, {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ id })
    });
    const data = await resp.json();
    if (!data.ok && isFix) alert("Исправление не выполнено:\n" + (data.output || data.error || "неизвестная ошибка"));
    refresh();
    refreshServices();
  } catch (e) {
    alert("Ошибка связи с ядром мониторинга: " + e.message);
  }
}

async function startService(name) {
  try {
    const resp = await fetch("/api/service/start", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ name })
    });
    const data = await resp.json();
    if (data.ok) showToast("Служба запущена", name, "Info");
    else alert("Не удалось запустить службу «" + name + "»:\n" + (data.output || data.error || "неизвестная ошибка"));
    refreshServices();
    refresh();
  } catch (e) {
    alert("Ошибка связи с ядром мониторинга: " + e.message);
  }
}

/* ---------- Службы ---------- */

let services = [];

function renderServices() {
  const statusFilter = $("serviceStatusFilter").value;
  const text = $("serviceSearch").value.trim().toLowerCase();

  const filtered = services.filter((s) =>
    (!statusFilter || s.status === statusFilter) &&
    (!text || (s.displayName + " " + s.name).toLowerCase().includes(text))
  );

  $("servicesEmpty").style.display = services.length ? "none" : "block";

  $("services").innerHTML = filtered.map((s) => {
    const stopped = s.status === "Stopped";
    const btn = stopped ? `<button class="btn primary btn-sm" data-start="${esc(s.name)}">Запустить</button>` : "";
    return `
      <div class="service-row ${stopped ? "stopped" : "running"}">
        <span class="service-status ${s.status === "Running" ? "ok" : "bad"}">${s.status === "Running" ? "Работает" : "Остановлена"}</span>
        <span class="service-name" title="${esc(s.name)}">${esc(s.displayName || s.name)}</span>
        <span class="service-type">${esc(s.startType)}</span>
        <span class="service-sysname" title="${esc(s.name)}">${esc(s.name)}</span>
        ${btn}
      </div>`;
  }).join("");

  document.querySelectorAll("[data-start]").forEach((btn) => {
    btn.addEventListener("click", () => startService(btn.dataset.start));
  });
}

async function refreshServices() {
  try {
    const resp = await fetch("/api/services");
    if (!resp.ok) return;
    services = await resp.json();
    renderServices();
  } catch { }
}

/* ---------- Сеть / Загрузка / Процессы / История ---------- */

function renderNetwork(stats) {
  const networks = (stats && stats.networks) || [];
  $("network").innerHTML = networks.length
    ? networks.map((n) => `
        <div class="service-row ${n.ok ? "running" : "stopped"}">
          <span class="service-status ${n.ok ? "ok" : "bad"}">${n.ok ? "Доступно" : "Недоступно"}</span>
          <span class="service-name">${esc(n.target)}</span>
          <span class="service-sysname">${esc(n.message || "")}</span>
        </div>`).join("")
    : `<div class="empty">Сетевые проверки отключены в настройках</div>`;
}

async function refreshStartup() {
  try {
    const resp = await fetch("/api/startup");
    const items = await resp.json();
    $("startupEmpty").style.display = items.length ? "none" : "block";
    $("startup").innerHTML = items.map((s) => `
      <div class="service-row">
        <span class="service-status ok">загрузка</span>
        <span class="service-name" title="${esc(s.command)}">${esc(s.name)}</span>
        <span class="service-sysname" title="${esc(s.command)}">${esc(s.command)}</span>
      </div>`).join("");
  } catch { }
}

async function refreshProcesses() {
  try {
    const resp = await fetch("/api/processes");
    const procs = await resp.json();
    $("processesEmpty").style.display = procs.length ? "none" : "block";
    $("processes").innerHTML = procs.map((p) => `
      <div class="service-row">
        <span class="service-status ok">процесс</span>
        <span class="service-name">${esc(p.name)} <span class="service-sysname">PID ${p.id}</span></span>
        <span class="service-type">${p.memoryMb} МБ</span>
        <span class="service-sysname">${Math.floor(p.cpuSeconds / 60)} мин CPU</span>
      </div>`).join("");
  } catch { }
}

async function refreshHistory() {
  try {
    const resp = await fetch("/api/history");
    const entries = await resp.json();
    const kind = $("historyKind").value;
    const filtered = kind ? entries.filter((e) => e.kind === kind) : entries;
    $("historyEmpty").style.display = filtered.length ? "none" : "block";
    $("history").innerHTML = filtered.slice(0, 150).map((e) => `
      <div class="history-row">
        <span class="history-time">${fmtTime(e.timestamp)}</span>
        <span class="history-kind kind-${esc(e.kind)}">${KIND_LABEL[e.kind] || e.kind}</span>
        <span class="history-title">${esc(e.title || "")}</span>
        <span class="history-source">${esc(e.source || "")}</span>
        <span class="history-detail" title="${esc((e.detail || "") + (e.output || ""))}">${esc(e.detail || e.output || "")}</span>
      </div>`).join("");
  } catch { }
}

/* ---------- Настройки ---------- */

function renderSettings() {
  if (!settings) return;
  $("setPoll").value = settings.pollIntervalSeconds;
  $("setDiskGb").value = settings.diskFreeGbThreshold;
  $("setDiskPct").value = settings.diskFreePctThreshold;
  $("setCpu").value = settings.cpuPercentThreshold;
  $("setMem").value = settings.memoryUsedPctThreshold;
  $("setProcMem").value = settings.processMemoryGbThreshold;
  $("setStorm").value = settings.stormThreshold;

  $("setMonEvents").checked = settings.monitorEvents;
  $("setMonServices").checked = settings.monitorServices;
  $("setMonDisks").checked = settings.monitorDisks;
  $("setMonPerf").checked = settings.monitorPerformance;
  $("setMonNetwork").checked = settings.monitorNetwork;
  $("setMonStartup").checked = settings.monitorStartup;
  $("setMonProcesses").checked = settings.monitorProcesses;

  $("setToasts").checked = settings.toastsEnabled;
  $("setWebhook").checked = settings.webhookEnabled;
  $("setWebhookUrl").value = settings.webhookUrl || "";
  $("setWebhookChat").value = settings.webhookChatId || "";
  $("setNetworkTargets").value = (settings.networkTargets || []).join("\n");
  $("setCentralUrl").value = settings.centralUrl || "";
  $("setAutostart").checked = settings.autostartEnabled;

  renderIgnoreList();
}

function renderIgnoreList() {
  ignoreRules = settings ? settings.ignoreRules || [] : [];
  $("ignoreList").innerHTML = ignoreRules.length
    ? ignoreRules.map((r, i) => `
        <div class="ignore-row">
          <span class="history-kind">${esc(r.kind)}</span>
          <span class="history-title">${esc(r.source || r.keyword || "")}${r.eventId ? " · " + esc(r.eventId) : ""}</span>
          <button class="btn btn-sm" data-ignore-del="${i}">×</button>
        </div>`).join("")
    : `<div class="services-info" style="border:none;padding:0;">Список пуст</div>`;
  document.querySelectorAll("[data-ignore-del]").forEach((btn) => {
    btn.addEventListener("click", () => {
      ignoreRules.splice(parseInt(btn.dataset.ignoreDel, 10), 1);
      renderIgnoreList();
    });
  });
}

async function loadSettings() {
  try {
    const resp = await fetch("/api/settings");
    settings = await resp.json();
    renderSettings();
  } catch { }
}

async function saveSettings() {
  const payload = {
    pollIntervalSeconds: parseInt($("setPoll").value, 10) || 10,
    diskFreeGbThreshold: parseFloat($("setDiskGb").value) || 5,
    diskFreePctThreshold: parseFloat($("setDiskPct").value) || 10,
    cpuPercentThreshold: parseFloat($("setCpu").value) || 95,
    memoryUsedPctThreshold: parseFloat($("setMem").value) || 90,
    processMemoryGbThreshold: parseFloat($("setProcMem").value) || 1.5,
    stormThreshold: parseInt($("setStorm").value, 10) || 10,
    monitorEvents: $("setMonEvents").checked,
    monitorServices: $("setMonServices").checked,
    monitorDisks: $("setMonDisks").checked,
    monitorPerformance: $("setMonPerf").checked,
    monitorNetwork: $("setMonNetwork").checked,
    monitorStartup: $("setMonStartup").checked,
    monitorProcesses: $("setMonProcesses").checked,
    toastsEnabled: $("setToasts").checked,
    webhookEnabled: $("setWebhook").checked,
    webhookUrl: $("setWebhookUrl").value.trim(),
    webhookChatId: $("setWebhookChat").value.trim(),
    networkTargets: $("setNetworkTargets").value.split("\n").map((s) => s.trim()).filter(Boolean),
    centralUrl: $("setCentralUrl").value.trim(),
    ignoreRules: ignoreRules
  };
  try {
    const resp = await fetch("/api/settings", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify(payload)
    });
    const data = await resp.json();
    if (data.ok) {
      $("settingsSaved").textContent = "сохранено " + fmtTime(new Date());
      settings = await (await fetch("/api/settings")).json();
      renderSettings();
    } else {
      alert("Не удалось сохранить настройки");
    }
  } catch (e) {
    alert("Ошибка сохранения: " + e.message);
  }
}

async function applyAutostart() {
  const enable = $("setAutostart").checked;
  try {
    const resp = await fetch("/api/autostart", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ enable })
    });
    const data = await resp.json();
    $("autostartResult").textContent = data.output || (data.ok ? "применено" : "ошибка");
  } catch (e) {
    $("autostartResult").textContent = "ошибка: " + e.message;
  }
}

/* ---------- Вкладки ---------- */

const PANELS = ["issues", "services", "network", "startup", "processes", "history", "settings"];

document.querySelectorAll(".tab").forEach((tab) => {
  tab.addEventListener("click", () => {
    document.querySelectorAll(".tab").forEach((t) => t.classList.remove("active"));
    tab.classList.add("active");
    const which = tab.dataset.tab;
    PANELS.forEach((p) => {
      $("panel" + p[0].toUpperCase() + p.slice(1)).style.display = p === which ? "" : "none";
    });
    $("detail").style.display = which === "issues" ? "" : "none";
    if (which === "services") refreshServices();
    if (which === "startup") refreshStartup();
    if (which === "processes") refreshProcesses();
    if (which === "history") refreshHistory();
    if (which === "settings") loadSettings();
  });
});

$("filterSeverity").addEventListener("change", renderIssues);
$("filterCategory").addEventListener("change", renderIssues);
$("filterText").addEventListener("input", renderIssues);
$("serviceStatusFilter").addEventListener("change", renderServices);
$("serviceSearch").addEventListener("input", renderServices);
$("historyKind").addEventListener("change", refreshHistory);
$("btnSaveSettings").addEventListener("click", saveSettings);
$("btnAutostart").addEventListener("click", applyAutostart);
$("btnIgnoreAdd").addEventListener("click", () => {
  const kind = $("ignoreKind").value;
  const v1 = $("ignoreVal1").value.trim();
  const v2 = $("ignoreVal2").value.trim();
  if (!v1) return;
  ignoreRules.push({
    kind,
    eventId: kind === "event" ? v2 : "",
    source: (kind === "event" || kind === "source" || kind === "service") ? v1 : "",
    keyword: kind === "keyword" ? (v1 + (v2 ? " " + v2 : "")) : ""
  });
  $("ignoreVal1").value = "";
  $("ignoreVal2").value = "";
  renderIgnoreList();
});

/* ---------- Основной опрос ---------- */

function refresh() {
  fetch("/api/state")
    .then((r) => r.json())
    .then((data) => {
      snapshot = data;
      checkNewNotifications(data.issues || []);
      renderStats(data.stats || {});
      renderNetwork(data.stats || {});
      renderIssues(data.issues || []);
      if (selectedId) {
        const issue = (data.issues || []).find((i) => i.id === selectedId);
        renderDetail(issue || null);
      }
      $("updated").textContent = "обновлено " + fmtTime(data.generatedAt);
      renderCharts();
    })
    .catch(() => { $("updated").textContent = "связь с ядром потеряна"; });
}

function selectIssue(id) {
  selectedId = id;
  renderIssues((snapshot ? snapshot.issues : []));
  const issue = (snapshot ? snapshot.issues : []).find((i) => i.id === id);
  renderDetail(issue || null);
}

refresh();
refreshServices();
setInterval(refresh, 5000);
setInterval(refreshServices, 15000);
setInterval(renderCharts, 15000);
