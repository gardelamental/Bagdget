chrome.runtime.onMessage.addListener((message, sender) => {
  if (message?.type !== "youtube-queue" || sender.frameId !== 0 || !sender.url) return;
  const origin = new URL(sender.url).origin;
  const service = origin === "https://music.youtube.com" ? "YouTube Music"
    : origin === "https://www.youtube.com" ? "YouTube" : null;
  if (!service || !message.queue) return;
  const current = typeof message.queue.current === "string" ? message.queue.current.slice(0, 240) : "";
  if (!current || !Array.isArray(message.queue.upcoming)) return;
  const upcoming = [];
  for (const track of message.queue.upcoming.slice(0, 5)) {
    if (typeof track?.title !== "string" || !track.title.trim()) break;
    upcoming.push({
      title: track.title.slice(0, 240),
      seconds: Number.isInteger(track.seconds) && track.seconds >= 0 && track.seconds <= 86400 ? track.seconds : null
    });
  }
  chrome.storage.local.get("key").then(({ key }) => {
    if (typeof key !== "string" || !/^[a-f0-9]{32}$/i.test(key)) return;
    return fetch("http://127.0.0.1:47835/queue", {
      method: "POST",
      headers: { "Content-Type": "application/json", "Authorization": "Bearer " + key },
      body: JSON.stringify({ service, current, upcoming }),
      redirect: "error", credentials: "omit", signal: AbortSignal.timeout(2500)
    });
  }).catch(() => {});
});
