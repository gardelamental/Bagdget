const input = document.getElementById("key");
const status = document.getElementById("status");
const pair = document.getElementById("pair");
const forget = document.getElementById("forget");
chrome.storage.local.get("key").then(({ key }) => {
  if (!key) return;
  forget.hidden = false;
  status.textContent = "Extension associée. Lance ton mix ou ta playlist dans YouTube.";
});
forget.addEventListener("click", async () => {
  await chrome.storage.local.remove("key");
  input.value = "";
  forget.hidden = true;
  status.textContent = "Connexion supprimée de ce navigateur.";
});
pair.addEventListener("click", async () => {
  const key = input.value.trim().toUpperCase();
  if (!/^[A-F0-9]{32}$/.test(key)) {
    status.textContent = "Colle le code de connexion affiché dans Bagdget.";
    return;
  }
  pair.disabled = true;
  try {
    const response = await fetch("http://127.0.0.1:47835/pair", {
      method: "POST", headers: { "Authorization": "Bearer " + key },
      redirect: "error", credentials: "omit", signal: AbortSignal.timeout(4000)
    });
    if (!response.ok) {
      status.textContent = "Code refusé. Recopie celui de Bagdget.";
      return;
    }
    await chrome.storage.local.set({ key });
    input.value = "";
    forget.hidden = false;
    status.textContent = "Associé. Recharge l’onglet YouTube si tu viens d’installer l’extension.";
  } catch {
    status.textContent = "Bagdget est injoignable. Laisse-le ouvert et autorise la connexion locale si le navigateur la demande.";
  } finally { pair.disabled = false; }
});
