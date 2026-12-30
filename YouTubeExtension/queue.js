const BagdgetQueue = (() => {
  const clean = value => String(value ?? "").replace(/[\u200b-\u200f\u202a-\u202e]/g, "").trim().slice(0, 240);

  function text(row, selectors) {
    for (const selector of selectors) {
      const element = row.querySelector(selector);
      const value = clean(element?.textContent || element?.getAttribute("title"));
      if (value) return value;
    }
    return "";
  }

  function seconds(value) {
    if (!/^\d{1,2}(?::[0-5]\d){1,2}$/.test(value)) return null;
    return value.split(":").reduce((total, part) => total * 60 + Number(part), 0);
  }

  function videoId(row, url) {
    const link = row.querySelector("a[href*='watch']");
    const address = link?.getAttribute("href");
    return address ? new URL(address, url).searchParams.get("v") : null;
  }

  function read(document, href) {
    const url = new URL(href);
    const music = url.hostname === "music.youtube.com";
    if (!music && (url.hostname !== "www.youtube.com" || url.pathname !== "/watch" ||
        !url.searchParams.has("list"))) return null;
    const queue = document.querySelector(music ? "ytmusic-player-queue" : "ytd-playlist-panel-renderer");
    if (!queue) return null;
    const rows = [...queue.querySelectorAll(music
      ? "ytmusic-player-queue-item"
      : "ytd-playlist-panel-video-renderer")];
    const currentRows = rows.filter(row => row.hasAttribute("selected") || row.getAttribute("aria-selected") === "true");
    const routeId = url.searchParams.get("v");
    const matchesById = routeId ? rows.filter(row => videoId(row, url) === routeId) : [];
    const selected = currentRows.length === 1 ? currentRows[0]
      : !music && matchesById.length === 1 ? matchesById[0] : null;
    if (!selected) return null;

    const selectedId = videoId(selected, url);
    if (!music && selectedId && routeId && selectedId !== routeId) return null;
    // The usual YouTube playlist list is not proof of playback order when its shuffle toggle is on.
    if (!music && queue.querySelector('#shuffle-button [aria-pressed="true"], #shuffle-button[aria-pressed="true"]')) return null;

    const titles = music ? [".song-title", "#song-title", "yt-formatted-string.title"] : ["#video-title"];
    const lengths = music ? [".song-duration", ".duration", "#song-duration"]
      : ["ytd-thumbnail-overlay-time-status-renderer #text", "#length", ".ytd-thumbnail-overlay-time-status-renderer"];
    const current = text(selected, titles);
    if (!current) return null;
    const barTitle = music ? text(document, ["ytmusic-player-bar .title"]) : "";
    if (barTitle && barTitle !== current) return null;
    const upcoming = [];
    for (const row of rows.slice(rows.indexOf(selected) + 1, rows.indexOf(selected) + 6)) {
      const title = text(row, titles);
      if (!title) break;
      upcoming.push({ title, seconds: seconds(text(row, lengths)) });
    }
    return { service: music ? "YouTube Music" : "YouTube", current, upcoming };
  }

  return { read, seconds };
})();

if (typeof module !== "undefined") module.exports = BagdgetQueue;
