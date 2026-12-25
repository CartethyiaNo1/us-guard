const DEFAULTS = {
  expectedIp: '',
  expectedCountry: 'US',
  generalProxy: '127.0.0.1:7898',
  usProxy: '127.0.0.1:7898',
  deadProxy: '127.0.0.1:9',
  probeIntervalSec: 60,
  blockedProbeIntervalSec: 30,
  probeTimeoutMs: 3500,
  failThreshold: 3,
  recoverThreshold: 2,
  probeUrls: ['https://ipinfo.io/json', 'https://api.ipify.org/?format=json']
};

const form = document.getElementById('form');
const saved = document.getElementById('saved');

function send(message) {
  return new Promise((resolve) => {
    chrome.runtime.sendMessage(message, (response) => {
      const err = chrome.runtime.lastError;
      if (err) resolve({ error: err.message || String(err) });
      else resolve(response || {});
    });
  });
}

function fill(settings) {
  const s = Object.assign({}, DEFAULTS, settings || {});
  for (const name of [
    'expectedIp', 'expectedCountry', 'generalProxy', 'usProxy', 'deadProxy',
    'probeIntervalSec', 'blockedProbeIntervalSec', 'probeTimeoutMs', 'failThreshold', 'recoverThreshold'
  ]) {
    form.elements[name].value = s[name];
  }
  form.elements.probeUrls.value = (s.probeUrls || []).join('\n');
}

function readForm() {
  const num = (name) => Number.parseInt(form.elements[name].value, 10);
  return {
    expectedIp: form.elements.expectedIp.value.trim(),
    expectedCountry: form.elements.expectedCountry.value.trim().toUpperCase(),
    generalProxy: form.elements.generalProxy.value.trim(),
    usProxy: form.elements.usProxy.value.trim(),
    deadProxy: form.elements.deadProxy.value.trim(),
    probeIntervalSec: num('probeIntervalSec'),
    blockedProbeIntervalSec: num('blockedProbeIntervalSec'),
    probeTimeoutMs: num('probeTimeoutMs'),
    failThreshold: num('failThreshold'),
    recoverThreshold: num('recoverThreshold'),
    probeUrls: form.elements.probeUrls.value.split(/\r?\n/).map((s) => s.trim()).filter(Boolean)
  };
}

function flash(text) {
  saved.textContent = text;
  saved.hidden = false;
  setTimeout(() => { saved.hidden = true; }, 2500);
}

(async () => {
  const status = await send({ type: 'USG_GET_STATUS' });
  if (status && status.settings) fill(status.settings);
  else fill(DEFAULTS);
})();

form.addEventListener('submit', async (event) => {
  event.preventDefault();
  const next = readForm();
  const btn = form.querySelector('button[type="submit"]');
  btn.disabled = true;
  btn.textContent = '保存中…';
  try {
    const status = await send({ type: 'USG_SAVE_SETTINGS', settings: next });
    if (status && status.error) flash(`保存失败：${status.error}`);
    else flash('已保存，正在复检');
  } finally {
    btn.disabled = false;
    btn.textContent = '保存并立即复检';
  }
});

document.getElementById('btnDefaults').addEventListener('click', () => {
  fill(DEFAULTS);
  flash('已填入默认值，记得点保存');
});
