/* Системный монитор — front-end: опрос API, вкладки, панель служб, тосты-оповещения */
"use strict";

const SEVERITY_LABEL = {
  Critical: "Критично", Error: "Ошибка", Warning: "Предупреждение", Info: "Информация"
};

let snapshot = null;
let selectedId = null;
let seenIssueIds = new Set();
let toastSeq = 0;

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

/* ---------- Оповещения (тосты, без звука) ---------- */

function showToast(issue) {
  const el = document.createElement("div");
  el.className = "toast " + (issue.severity === "Critical" ? "critical" : "error");
  el.innerHTML = `
    <div class="toast-title">${esc(issue.title)}</div>
    <div class="toast-meta">${esc(issue.source)}${issue.eventId ? " · событие " + issue.eventId : ""}</div>
    <span class="toast-close" title="Закрыть">×</span>`;
  el.addEventListener("click", () => {
    el.remove();
    selectIssue(issue.id);
  });
  el.querySelector(".toast-close").addEventListener("click", (e) => {
    e.stopPropagation();
    el.remove();
  });
  $("toasts").appendChild(el);
  const seq = toastSeq++;
  setTimeout(() => { if (el.dataset.seq === String(seq)) el.remove(); }, 9000);
  el.dataset.seq = String(seq);
  // Максимум 4 тоста одновременно
  const all = $("toasts").querySelectorAll(".toast");
  for (let i = 0; i < all.length - 4; i++) all[i].remove();
}

function checkNewNotifications(issues) {
  const fresh = (issues || []).filter((i) => {
    if (seenIssueIds.has(i.id)) return false;
    seenIssueIds.add(i.id);
    return i.severity === "Critical" || i.severity === "Error";
  });
  fresh.forEach(showToast);

  const critical = (issues || []).filter((i) => i.severity === "Critical" && i.status !== "Fixed").length;
  const badge = $("criticalCount");
  badge.textContent = critical + " критичных";
  badge.style.display = critical > 0 ? "inline-block" : "none";
}

/* ---------- Сводка ---------- */

function renderStats(stats) {
  const disks = stats.disks || [];
  const worstDisk = disks.find((d) => d.freePercent < 20) || disks[0];
  const uptime = stats.uptimeSeconds
    ? Math.floor(stats.uptimeSeconds / 3600) + " ч " + Math.floor((stats.uptimeSeconds % 3600) / 60) + " мин"
    : "—";

  const cards = [
    {
      label: "Загрузка CPU",
      value: (stats.cpuPercent ?? 0).toFixed(1) + "%",
      bar: stats.cpuPercent ?? 0, barColor: "var(--blue)"
    },
    {
      label: "Память",
      value: (stats.memoryUsedPercent ?? 0).toFixed(1) + "%",
      extra: "доступно " + fmtBytes(stats.memoryAvailableMB),
      bar: stats.memoryUsedPercent ?? 0, barColor: "var(--green)"
    },
    {
      label: "Диск C:",
      value: worstDisk ? worstDisk.freeGB + " ГБ свободно" : "—",
      extra: worstDisk ? (worstDisk.freePercent ?? 0).toFixed(1) + "% от диска" : "",
      bar: worstDisk ? worstDisk.freePercent : 0, barColor: "var(--yellow)", invert: true
    },
    {
      label: "Время работы",
      value: uptime,
      bar: null
    },
    {
      label: "Версия / сборка",
      value: esc(stats.buildNumber || stats.version || "—"),
      bar: null
    }
  ];

  $("stats").innerHTML = cards.map((c) => `
    <div class="stat-card">
      <div class="label">${c.label}</div>
      <div class="value">${c.value}</div>
      ${c.extra ? `<div class="extra">${c.extra}</div>` : ""}
      ${c.bar !== null ? `<div class="bar"><div style="width:${Math.min(100, Math.max(0, c.invert ? 100 - c.bar : c.bar))}%;background:${c.barColor};"></div></div>` : ""}
    </div>`).join("");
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
    ? `<button class="btn danger" id="btnFix">🔧 Выполнить исправление</button>`
    : "";
  const ackBtn = issue.status !== "Fixed"
    ? `<button class="btn ghost" id="btnAck">Отметить как просмотрено</button>`
    : "";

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

  $("modalOk").onclick = () => {
    $("modal").style.display = "none";
    doAction("/api/fix", issue.id, true);
  };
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
    if (data.ok) {
      showToast({ title: "Служба запущена", source: name, severity: "Info" });
    } else {
      alert("Не удалось запустить службу «" + name + "»:\n" + (data.output || data.error || "неизвестная ошибка"));
    }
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
    const auto = s.startType === "Automatic";
    const btn = stopped
      ? `<button class="btn primary btn-sm" data-start="${esc(s.name)}">Запустить</button>`
      : "";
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
  } catch {
    // Ядро недоступно — оставляем предыдущий список
  }
}

/* ---------- Основной опрос ---------- */

function refresh() {
  fetch("/api/state")
    .then((r) => r.json())
    .then((data) => {
      snapshot = data;
      checkNewNotifications(data.issues || []);
      renderStats(data.stats || {});
      renderIssues(data.issues || []);
      if (selectedId) {
        const issue = (data.issues || []).find((i) => i.id === selectedId);
        renderDetail(issue || null);
      }
      $("updated").textContent = "обновлено " + fmtTime(data.generatedAt);
    })
    .catch(() => {
      $("updated").textContent = "связь с ядром потеряна";
    });
}

function selectIssue(id) {
  selectedId = id;
  renderIssues((snapshot ? snapshot.issues : []));
  const issue = (snapshot ? snapshot.issues : []).find((i) => i.id === id);
  renderDetail(issue || null);
}

/* ---------- Вкладки ---------- */

document.querySelectorAll(".tab").forEach((tab) => {
  tab.addEventListener("click", () => {
    document.querySelectorAll(".tab").forEach((t) => t.classList.remove("active"));
    tab.classList.add("active");
    const which = tab.dataset.tab;
    $("panelIssues").style.display = which === "issues" ? "" : "none";
    $("panelServices").style.display = which === "services" ? "" : "none";
    $("detail").style.display = which === "issues" ? "" : "none";
    if (which === "services") refreshServices();
  });
});

$("filterSeverity").addEventListener("change", renderIssues);
$("filterCategory").addEventListener("change", renderIssues);
$("filterText").addEventListener("input", renderIssues);
$("serviceStatusFilter").addEventListener("change", renderServices);
$("serviceSearch").addEventListener("input", renderServices);

refresh();
refreshServices();
setInterval(refresh, 5000);
setInterval(refreshServices, 15000);
