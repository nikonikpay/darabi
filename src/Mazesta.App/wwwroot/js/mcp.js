// The connection for AI programs (MCP): its box in the settings, and the question asked here before one of them runs a test or changes something.
import { call, on } from "./bridge.js";
import { t } from "./i18n.js";
import { h, icon, toast } from "./ui.js";
import { box } from "./groups.js";
import { lengthText } from "./duration.js";

export function mcpBox(i) {
  const flip = (field) => (e) => call("mcp.set", { field, value: e.target.checked }).then(show).catch((x) => { toast(String(x.message || x), "fail"); call("mcp.state").then(show); });
  const power = h("input", { type: "checkbox", class: "switch", "aria-label": t("Mcp_On"), onchange: flip("on") });
  const noAsk = h("input", { type: "checkbox", class: "switch", "aria-label": t("Mcp_NoAsk"), onchange: flip("noAsk") });
  const setup = h("div", {}), status = h("p", { class: "caption", "aria-live": "polite" });
  const copy = (text) => h("button", { class: "btn", type: "button", onclick: async () => { try { await navigator.clipboard.writeText(text); toast(t("Mcp_Copied")); } catch (e) { toast(String(e.message || e), "fail"); } } }, t("Mcp_Copy"));
  const step = (title, how, text) => [h("h3", { class: "h3 set-group" }, title), h("p", { class: "caption" }, how), h("pre", { class: "lat as-out", dir: "ltr" }, text), h("div", { class: "btn-row" }, copy(text))];
  let exe = "";
  function show(s) {
    power.checked = s.on; noAsk.checked = s.noAsk; setup.hidden = !s.on; status.hidden = !s.on;
    status.textContent = s.error ? t("Mcp_Failed", s.error) : s.last ? t("Mcp_Last", s.last, s.lastAt) : t("Mcp_NoneYet");
    if (exe === s.exe) return; exe = s.exe;
    setup.replaceChildren(
      ...step(t("Mcp_Claude"), t("Mcp_Claude_How"), JSON.stringify({ mcpServers: { mazesta: { command: exe, args: ["--mcp"] } } }, null, 2)),
      ...step("Claude Code", t("Mcp_Code_How"), `claude mcp add --scope user mazesta -- "${exe}" --mcp`),
      ...step("Codex", t("Mcp_Codex_How"), `[mcp_servers.mazesta]\ncommand = '${exe}'\nargs = ["--mcp"]`),
      h("p", { class: "note" }, t("Mcp_Cloud")));
  }
  call("mcp.state").then(show);
  const off = on("mcp", show);
  return { off, node: box({ kind: "Network", ico: "chat", a: "mcp", title: t("Mcp_Title"), sub: t("Mcp_Sub"), i, body: [
    h("p", { class: "caption set-note" }, t("Mcp_Note")),
    h("label", { class: "ov-show" }, power, h("span", {}, h("b", {}, t("Mcp_On")), h("small", {}, t("Mcp_On_Sub")))),
    h("label", { class: "ov-show" }, noAsk, h("span", {}, h("b", {}, t("Mcp_NoAsk")), h("small", {}, t("Mcp_NoAsk_Sub")))), status, setup] }) };
}

export function start() {
  let open = null;
  on("mcpAsk", (q) => {
    open?.remove(); open = null; if (!q) return;
    const end = (value) => { open?.remove(); open = null; call("mcp.answer", { value }); };
    open = h("dialog", { class: "sheet mz-ask", oncancel: (e) => { e.preventDefault(); end(false); } }, h("span", { class: "ask-ico" }, icon("chat")),
      h("h2", {}, t("Mcp_Ask_" + (q.kind === "tests" || q.kind === "benchmark" ? "Run" : q.kind === "command" ? "Command" : "Change"))),
      h("ul", { class: "as-confirm-list" }, q.items.map((x) => h("li", {}, h("span", {}, x.name), x.duration ? h("span", { class: "caption" }, t("Assist_About", lengthText(x.duration))) : null))),
      h("p", {}, t("Mcp_Ask_Text")),
      h("div", { class: "ask-acts" }, h("button", { type: "button", class: "btn", autofocus: true, onclick: () => end(false) }, t("Assist_Confirm_No")), h("button", { type: "button", class: "btn primary", onclick: () => end(true) }, t("Assist_Confirm_Yes"))));
    document.body.append(open); open.showModal();
  });
}
