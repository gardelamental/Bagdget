(() => {
  function publish() {
    // Only the active HTML media element is used as a signal. Audio and video are never transferred.
    const media = document.querySelector(location.hostname === "music.youtube.com"
      ? "ytmusic-player video, video"
      : "#movie_player video");
    if (!media || media.paused || media.ended || media.readyState < 2) return;
    if (location.hostname === "www.youtube.com" && document.querySelector("#movie_player.ad-showing")) return;
    const queue = BagdgetQueue.read(document, location.href);
    if (!queue) return;
    chrome.runtime.sendMessage({ type: "youtube-queue", queue }).catch(() => {});
  }

  window.setInterval(publish, 3500);
  document.addEventListener("playing", publish, true);
})();
