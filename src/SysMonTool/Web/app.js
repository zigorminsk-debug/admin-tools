/* Системный монитор — front-end: опрос /api/state, фильтры, детали и исправления */
"use strict";

const SEVERITY_ORDER = { Critical: 4, Error: 3, Warning: 2, Info: 1 };
const SEVERITY_LABEL = {
  Critical: "Критично", Error: "Ошибка", Warning: "Предупреждение", Info: "Информация"
};

let snapshot = null;
let selectedId = null;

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
      extra: "",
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
      extra: "", bar: null
    },
    {
      label: "Версия / сборка",
      value: esc(stats.buildNumber || stats.version || "—"),
      extra: "", bar: null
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
  if (btnAck) btnAck.addEventListener("click", () => doAction("/api/ack", issue.id));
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
  } catch (e) {
    alert("Ошибка связи с ядром мониторинга: " + e.message);
  }
}

function refresh() {
  fetch("/api/state")
    .then((r) => r.json())
    .then((data) => {
      snapshot = data;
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

$("filterSeverity").addEventListener("change", renderIssues);
$("filterCategory").addEventListener("change", renderIssues);
$("filterText").addEventListener("input", renderIssues);

refresh();
setInterval(refresh, 5000);
