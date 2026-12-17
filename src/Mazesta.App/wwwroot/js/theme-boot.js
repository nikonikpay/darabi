// Runs before the page is drawn (a classic script in the head, so the cream theme never flashes dark first). The choice is the viewer's, kept in the browser profile.
try { if (localStorage.getItem("mazesta.theme") === "light") document.documentElement.dataset.theme = "light"; } catch { /* dark */ }
