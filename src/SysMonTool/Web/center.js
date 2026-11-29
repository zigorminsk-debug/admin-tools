/* Центр агрегации: список агентов с их текущими проблемами */
"use strict";

let agents = [];

function esc(text) {
  return String(text ?? "").replace(/[&<>"']/g, (c) => ({
    "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;"
  }[c]));
}

function fmtTime(dt) {
  if (!dt) return "—";
  return new Date(dt).toLocaleString("ru-RU", { hour: "2-digit", minute: "2-digit", second: "2-digit" });
}

function render() {
  $("agentsEmpty").style.display = agents.length ? "none" : "block";
  $("agents").innerHTML = agents.map((a) => `
    <div class="agent-card">
      <div class="agent-head">
        <h3>${esc(a.name)}</h3>
        <span class="updated">${fmtTime(a.lastSeen)}</span>
      </div>
      <div class="agent-stats">
        <span>Проблем: <b>${a.issues}</b></span>
        <span class="crit">Критичных: <b>${a.critical}</b></span>
        <span class="err">Ошибок: <b>${a.errors}</b></span>
        <span>CPU: <b>${(a.cpu ?? 0).toFixed(1)}%</b></span>
        <span>Сборка: ${esc(a.version || "—")}</span>
      </div>
    </div>`).join("");
  $("updated").textContent = "обновлено " + fmtTime(new Date());
}

const $ = (id) => document.getElementById(id);

fetch("/api/agents")
  .then((r) => r.json())
  .then((data) => { agents = data; render(); })
  .catch(() => { $("updated").textContent = "связь с хранилищем потеряна"; });

setInterval(() => {
  fetch("/api/agents").then((r) => r.json()).then((data) => { agents = data; render(); }).catch(() => {});
}, 10000);
