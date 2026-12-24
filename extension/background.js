chrome.runtime.onMessage.addListener((state, sender, reply) => {
  const id = `${sender.tab?.id}:${sender.frameId}`;
  fetch("http://localhost:47831/", { method: "POST", body: JSON.stringify({ ...state, id }) })
    .then(r => r.json()).then(reply).catch(() => reply({}));
  return true;
});
