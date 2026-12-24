// Работает внутри страницы: находит плеер (у VK он не в DOM) и читает название трека
(() => {
  let media = null;
  let notice = "";
  const handlers = {};
  const play = HTMLMediaElement.prototype.play;
  HTMLMediaElement.prototype.play = function (...args) {
    if (!this.muted) media = this;
    return play.apply(this, args);
  };
  document.addEventListener("playing", e => { if (!e.target.muted) media = e.target; }, true);
  if (navigator.mediaSession) {
    const set = navigator.mediaSession.setActionHandler.bind(navigator.mediaSession);
    navigator.mediaSession.setActionHandler = (name, fn) => { handlers[name] = fn; set(name, fn); };
  }
  // Alt+клик запоминает кнопку перемешивания этого сайта
  window.addEventListener("click", e => {
    if (!e.altKey) return;
    e.preventDefault(); e.stopImmediatePropagation();
    let el = e.target.closest('button, a, [role="button"], [data-testid]') || e.target;
    const path = [];
    for (; el && el !== document.body; el = el.parentElement) {
      const id = el.getAttribute("data-testid");
      if (id) { path.unshift(`[data-testid="${CSS.escape(id)}"]`); break; }
      const same = [...el.parentElement.children].filter(x => x.tagName === el.tagName);
      path.unshift(`${el.tagName.toLowerCase()}:nth-of-type(${same.indexOf(el) + 1})`);
    }
    localStorage.setItem("pcIslandShuffle", (path[0]?.startsWith("[") ? "" : "body > ") + path.join(" > "));
    notice = "Кнопка перемешивания запомнена";
    setTimeout(() => (notice = ""), 3000);
  }, true);
  const send = () => {
    if (!media || !media.currentSrc) return;
    const m = navigator.mediaSession?.metadata;
    window.postMessage({ pcIsland: "state", state: {
      title: m?.title || document.title, artist: m?.artist || location.hostname,
      art: m?.artwork?.[m.artwork.length - 1]?.src || "",
      position: media.currentTime || 0, duration: Number.isFinite(media.duration) ? media.duration : 0,
      playing: !media.paused && !media.ended, loop: media.loop, notice,
      video: media.tagName === "VIDEO" && media.videoWidth > 0 && location.hostname !== "music.youtube.com"
    } }, location.origin);
  };
  setInterval(send, 1000);
  window.addEventListener("message", e => {
    if (e.source !== window || e.data?.pcIsland !== "command" || !media) return;
    const c = e.data.command;
    setTimeout(send, 80); setTimeout(send, 500);
    if (c === "toggle") return media.paused ? media.play() : media.pause();
    if (c === "repeat") return (media.loop = !media.loop);
    if (c === "back10") return (media.currentTime = Math.max(0, media.currentTime - 10));
    if (c === "fwd10") return (media.currentTime += 10);
    if (c === "shuffle") {
      const saved = localStorage.getItem("pcIslandShuffle");
      const button = (saved && document.querySelector(saved)) ||
        [...document.querySelectorAll('button, [role="button"]')].find(el =>
          /shuffle|перемеш/i.test(`${el.getAttribute("aria-label")} ${el.title} ${el.textContent}`));
      if (button) return button.click();
      notice = "Alt+клик по кнопке перемешивания на сайте, чтобы запомнить её";
      return setTimeout(() => (notice = ""), 5000);
    }
    const action = c === "next" ? "nexttrack" : "previoustrack";
    if (handlers[action]) handlers[action]({ action });
    else document.querySelector(c === "next" ? ".ytp-next-button" : ".ytp-prev-button")?.click();
  });
})();
