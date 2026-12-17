// The two themes: graphite (dark, the default) and cream (light). The page's colours are tokens in app.css; this only flips `data-theme`,
// keeps the choice, and tells the shell so the open page redraws (charts read the tokens when they draw).
export const isLight = () => document.documentElement.dataset.theme === "light";

export function setTheme(light) {
  if (light) document.documentElement.dataset.theme = "light"; else delete document.documentElement.dataset.theme;
  try { localStorage.setItem("mazesta.theme", light ? "light" : "dark"); } catch { /* not kept */ }
  window.dispatchEvent(new Event("theme:changed"));
}
