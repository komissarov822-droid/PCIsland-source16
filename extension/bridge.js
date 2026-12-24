window.addEventListener("message", e => {
  if (e.source !== window || e.data?.pcIsland !== "state" || !chrome.runtime?.id) return;
  chrome.runtime.sendMessage(e.data.state, reply => {
    if (chrome.runtime.lastError || !reply?.command) return;
    window.postMessage({ pcIsland: "command", command: reply.command }, location.origin);
  });
});
