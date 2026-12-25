// US Guard offscreen timer. MV3 service workers are evicted when idle; this
// tiny offscreen document keeps a 1-second tick alive and wakes the service
// worker via runtime messaging. The service worker throttles actual probes.
let timer = null;

async function tick() {
  try {
    await chrome.runtime.sendMessage({ type: 'USG_TICK' });
  } catch (_) {
    // Service worker is starting or busy; the next tick retries.
  }
}

function startTimer() {
  if (timer) clearInterval(timer);
  timer = setInterval(tick, 1000);
}

chrome.runtime.onMessage.addListener((msg, sender, sendResponse) => {
  if (msg && msg.type === 'USG_OFFSCREEN_PING') {
    startTimer();
    sendResponse({ ok: true });
  }
  return false;
});

startTimer();
tick();
