/* US Guard service worker.
 * Adapted from the existing ClaudeGuard extension in this workspace and the
 * open-source GeoMirror project (MIT). Proxy/PAC design follows Chrome's
 * chrome.proxy API and ZeroOmega's PAC-profile model.
 */
importScripts('pac.js');

const DEFAULT_SETTINGS = Object.freeze({
  enabled: true,
  expectedIp: '',
  expectedCountry: 'US',
  generalProxy: '127.0.0.1:7898',
  usProxy: '127.0.0.1:7898',
  deadProxy: '127.0.0.1:9',
  usOnlyV2: true,
  probeIntervalSec: 60,
  blockedProbeIntervalSec: 30,
  probeTimeoutMs: 3500,
  failThreshold: 3,
  recoverThreshold: 2,
  probeUrls: [
    'https://ipinfo.io/json',
    'https://api.ipify.org/?format=json'
  ]
});

const DEFAULT_STATE = Object.freeze({
  phase: 'healthy',
  consecutiveFailures: 0,
  consecutiveRecoveries: 0,
  lastAttemptAt: 0,
  lastProbe: null,
  lastTransitionAt: 0,
  blockedAt: 0,
  lastError: null,
  logs: []
});

let probing = false;
let creatingOffscreen = null;
let nativePort = null;
let nativeRetryTimer = null;

const NATIVE_HOST = 'com.usguard.bridge';

function clampInt(value, min, max, fallback) {
  const n = Number.parseInt(value, 10);
  if (!Number.isFinite(n)) return fallback;
  return Math.min(max, Math.max(min, n));
}

function cleanSettings(input) {
  const raw = input || {};
  let probeUrls = Array.isArray(raw.probeUrls)
    ? raw.probeUrls
    : String(raw.probeUrls || '').split(/\r?\n/);
  probeUrls = probeUrls
    .map((u) => String(u).trim())
    .filter((u) => /^https:\/\/[^\s]+$/i.test(u));
  if (probeUrls.length === 0) probeUrls = DEFAULT_SETTINGS.probeUrls.slice();

  return {
    enabled: raw.enabled !== false,
    expectedIp: String(raw.expectedIp == null ? DEFAULT_SETTINGS.expectedIp : raw.expectedIp).trim(),
    expectedCountry: String(raw.expectedCountry || DEFAULT_SETTINGS.expectedCountry).trim().toUpperCase(),
    generalProxy: USG.normalizeProxy(raw.generalProxy || DEFAULT_SETTINGS.generalProxy),
    usProxy: USG.normalizeProxy(raw.usProxy || DEFAULT_SETTINGS.usProxy),
    deadProxy: USG.normalizeProxy(raw.deadProxy || DEFAULT_SETTINGS.deadProxy),
    usOnlyV2: raw.usOnlyV2 === true,
    probeIntervalSec: clampInt(raw.probeIntervalSec, 2, 600, DEFAULT_SETTINGS.probeIntervalSec),
    blockedProbeIntervalSec: clampInt(raw.blockedProbeIntervalSec, 2, 600, DEFAULT_SETTINGS.blockedProbeIntervalSec),
    probeTimeoutMs: clampInt(raw.probeTimeoutMs, 1000, 15000, DEFAULT_SETTINGS.probeTimeoutMs),
    failThreshold: clampInt(raw.failThreshold, 1, 20, DEFAULT_SETTINGS.failThreshold),
    recoverThreshold: clampInt(raw.recoverThreshold, 1, 20, DEFAULT_SETTINGS.recoverThreshold),
    probeUrls: probeUrls.slice(0, 8)
  };
}

async function loadSettings() {
  const stored = await chrome.storage.local.get('settings');
  const raw = Object.assign({}, DEFAULT_SETTINGS, stored.settings || {});
  // v0.2.0: Chrome becomes US-only. The general entry points to the US-only
  // Xray inbound (7898), so Chinese hostnames also exit through the US.
  // The periodic probe is only a status readout now (60s), while leak
  // prevention is structural: no DIRECT/general route for Chrome traffic.
  if (raw.usOnlyV2 !== true) {
    raw.usOnlyV2 = true;
    raw.generalProxy = DEFAULT_SETTINGS.generalProxy;
    raw.usProxy = DEFAULT_SETTINGS.usProxy;
    raw.probeIntervalSec = DEFAULT_SETTINGS.probeIntervalSec;
    raw.blockedProbeIntervalSec = DEFAULT_SETTINGS.blockedProbeIntervalSec;
    const migrated = cleanSettings(raw);
    await chrome.storage.local.set({ settings: migrated });
    return migrated;
  }
  return cleanSettings(raw);
}

async function saveSettings(settings) {
  await chrome.storage.local.set({ settings: cleanSettings(settings) });
}

async function loadState() {
  const stored = await chrome.storage.local.get('guardState');
  const state = Object.assign({}, DEFAULT_STATE, stored.guardState || {});
  state.logs = Array.isArray(state.logs) ? state.logs.slice(-20) : [];
  return state;
}

async function saveState(state) {
  if (state.logs && state.logs.length > 20) state.logs = state.logs.slice(-20);
  await chrome.storage.local.set({ guardState: state });
}

function addLog(state, text) {
  state.logs = Array.isArray(state.logs) ? state.logs : [];
  state.logs.push({ at: Date.now(), text: String(text) });
  if (state.logs.length > 20) state.logs = state.logs.slice(-20);
}

async function updateBadge(settings, state) {
  let text = 'WAIT';
  let color = '#b45309';
  let title = 'US Guard：正在检测美国出口';
  if (!settings.enabled) {
    text = 'OFF';
    color = '#6b7280';
    title = 'US Guard：保护已暂停，Chrome 代理已清除';
  } else if (state.phase === 'blocked') {
    text = 'OFF';
    color = '#b91c1c';
    title = 'US Guard：已熔断！Chrome 流量被冻结，等待美国出口恢复';
  } else if (state.lastProbe && state.lastProbe.ok) {
    text = 'US';
    color = '#15803d';
    title = `US Guard：美国出口正常 ${state.lastProbe.ip}`;
  }
  try {
    await chrome.action.setBadgeText({ text });
    await chrome.action.setBadgeBackgroundColor({ color });
    await chrome.action.setTitle({ title });
  } catch (_) {
    // Badge failures must never break traffic protection.
  }
}

async function applyProxy(settings, state) {
  if (!settings.enabled) return;
  const blocked = state.phase === 'blocked';
  const data = USG.buildPac({ settings, blocked });
  try {
    await chrome.proxy.settings.set({
      value: {
        mode: 'pac_script',
        pacScript: { data, mandatory: true }
      },
      scope: 'regular'
    });
  } catch (err) {
    state.lastError = `PAC 应用失败：${String(err && err.message || err)}`;
    addLog(state, state.lastError);
    await saveState(state);
  }
}

async function ensureOffscreen() {
  if (!chrome.offscreen || !chrome.offscreen.createDocument) return;
  try {
    if (chrome.offscreen.hasDocument && await chrome.offscreen.hasDocument()) return;
  } catch (_) {
    // Fall through and attempt creation.
  }
  if (creatingOffscreen) return creatingOffscreen;
  creatingOffscreen = chrome.offscreen.createDocument({
    url: 'offscreen.html',
    reasons: ['WORKERS'],
    justification: 'Keeps the 24/7 US exit monitor timer alive while Chrome is open.'
  }).catch((err) => {
    const msg = String(err && err.message || err);
    if (!/single offscreen|Only a single/i.test(msg)) throw err;
  }).finally(() => {
    creatingOffscreen = null;
  });
  return creatingOffscreen;
}

async function setWebRtcGuard() {
  try {
    const api = chrome.privacy && chrome.privacy.network && chrome.privacy.network.webRTCIPHandlingPolicy;
    if (api && api.set) {
      await api.set({ value: 'disable_non_proxied_udp', scope: 'regular' });
    }
  } catch (_) {
    // Chrome policy (set by scripts/set-chrome-policy.ps1) is the stronger layer.
  }
}

function parseProbeBody(text) {
  const raw = String(text || '').trim();
  try {
    const data = JSON.parse(raw);
    if (data && typeof data.ip === 'string') {
      return {
        ip: data.ip.trim(),
        country: String(data.country || data.country_code || '').trim(),
        city: String(data.city || '').trim(),
        org: String(data.org || data.asn_organization || data.isp || '').trim()
      };
    }
  } catch (_) {
    // Fall through to plain-text parsing.
  }
  const m = raw.match(/\b(?:\d{1,3}\.){3}\d{1,3}\b/);
  if (m) return { ip: m[0], country: '', city: '', org: '' };
  return null;
}

async function fetchProbe(url, timeoutMs) {
  const controller = new AbortController();
  const timer = setTimeout(() => controller.abort(), timeoutMs);
  const started = performance.now();
  try {
    const res = await fetch(url, {
      method: 'GET',
      cache: 'no-store',
      credentials: 'omit',
      redirect: 'follow',
      signal: controller.signal
    });
    const text = await res.text();
    if (!res.ok) throw new Error(`HTTP ${res.status}`);
    const parsed = parseProbeBody(text);
    if (!parsed) throw new Error('回显内容无法解析');
    return Object.assign(parsed, {
      url,
      latencyMs: Math.max(0, Math.round(performance.now() - started))
    });
  } catch (err) {
    if (err && err.name === 'AbortError') throw new Error(`超时 ${timeoutMs}ms`);
    throw err;
  } finally {
    clearTimeout(timer);
  }
}

async function getStatus() {
  const settings = await loadSettings();
  const state = await loadState();
  return { settings, state, nativeBridge: !!nativePort };
}

// ---------------------------------------------------------------------------
// Desktop bridge (Chrome native messaging). The native host is a dumb pipe:
// it forwards length-prefixed UTF-8 JSON frames to USGuard.exe over a named
// pipe. All policy and state still live here and in the desktop controller.
// ---------------------------------------------------------------------------
async function sendNative(payload) {
  if (!nativePort) return false;
  try {
    nativePort.postMessage(payload);
    return true;
  } catch (_) {
    return false;
  }
}

async function pushNativeStatus() {
  if (!nativePort) return;
  try {
    const status = await getStatus();
    await sendNative({
      type: 'status',
      native: true,
      extVersion: chrome.runtime.getManifest().version,
      status,
      bridgeAt: Date.now()
    });
  } catch (_) {}
}

async function handleNativeCommand(msg) {
  const id = msg.id || '';
  try {
    let result;
    if (msg.action === 'setEnabled') result = await setEnabled(!!msg.enabled);
    else if (msg.action === 'getStatus') result = await getStatus();
    else if (msg.action === 'probeNow') result = await probeOnce('native', true);
    else if (msg.action === 'forceUnblock') result = await forceUnblock();
    else throw new Error('unknown native action: ' + msg.action);
    await sendNative({ type: 'reply', id, ok: true, data: result });
  } catch (err) {
    await sendNative({ type: 'reply', id, ok: false, error: String(err && err.message || err) });
  }
  await pushNativeStatus();
}

function scheduleNativeReconnect() {
  if (nativeRetryTimer) return;
  nativeRetryTimer = setTimeout(() => {
    nativeRetryTimer = null;
    ensureNativeBridge();
  }, 2500);
}

async function ensureNativeBridge() {
  if (nativePort) return true;
  let port;
  try {
    port = chrome.runtime.connectNative(NATIVE_HOST);
  } catch (_) {
    scheduleNativeReconnect();
    return false;
  }
  nativePort = port;
  port.onMessage.addListener((msg) => {
    if (!msg || typeof msg !== 'object') return;
    if (msg.type === 'command') {
      handleNativeCommand(msg).catch(() => {});
    }
  });
  port.onDisconnect.addListener(() => {
    const err = chrome.runtime.lastError;
    if (nativePort === port) nativePort = null;
    if (err) {
      try { console.debug('US Guard native bridge:', err.message || String(err)); } catch (_) {}
    }
    scheduleNativeReconnect();
  });
  try {
    const status = await getStatus();
    if (nativePort === port) {
      port.postMessage({
        type: 'hello',
        extVersion: chrome.runtime.getManifest().version,
        status,
        at: Date.now()
      });
    }
  } catch (_) {}
  return true;
}

async function probeOnce(trigger, force) {
  if (probing) return getStatus();
  probing = true;
  try {
    const settings = await loadSettings();
    const state = await loadState();
    if (!settings.enabled) return { settings, state };

    const now = Date.now();
    const interval = (state.phase === 'blocked'
      ? settings.blockedProbeIntervalSec
      : settings.probeIntervalSec) * 1000;
    if (!force && state.lastAttemptAt && now - state.lastAttemptAt < interval) {
      return { settings, state };
    }

    state.lastAttemptAt = now;
    let result = null;
    let lastError = '探测失败';

    for (const url of settings.probeUrls) {
      try {
        const r = await fetchProbe(url, settings.probeTimeoutMs);
        result = r;
        lastError = '';
        break;
      } catch (err) {
        lastError = String(err && err.message || err);
      }
    }

    let ok = false;
    let failReason = '';
    if (result) {
      const ipOk = !settings.expectedIp || result.ip === settings.expectedIp;
      const countryOk = !result.country || !settings.expectedCountry ||
        result.country.toUpperCase() === settings.expectedCountry;
      ok = ipOk && countryOk;
      if (!ipOk) failReason = `出口 IP ${result.ip} ≠ 期望 ${settings.expectedIp}`;
      else if (!countryOk) failReason = `出口国家 ${result.country} ≠ 期望 ${settings.expectedCountry}`;
    } else {
      failReason = lastError || '探测失败';
    }

    state.lastProbe = result
      ? {
          ok,
          ip: result.ip,
          country: result.country,
          city: result.city,
          org: result.org,
          latencyMs: result.latencyMs,
          url: result.url,
          at: now,
          error: ok ? null : failReason
        }
      : {
          ok: false,
          ip: '',
          country: '',
          city: '',
          org: '',
          latencyMs: null,
          url: '',
          at: now,
          error: failReason
        };

    if (ok) {
      state.consecutiveFailures = 0;
      state.lastError = null;
      if (state.phase === 'blocked') {
        state.consecutiveRecoveries = (state.consecutiveRecoveries || 0) + 1;
        if (state.consecutiveRecoveries >= settings.recoverThreshold) {
          state.phase = 'healthy';
          state.consecutiveRecoveries = 0;
          state.lastTransitionAt = now;
          state.blockedAt = 0;
          addLog(state, `恢复：美国出口 ${result.ip} 验证通过，Chrome 流量放行`);
          await saveState(state);
          await applyProxy(settings, state);
        } else {
          await saveState(state);
        }
      } else {
        state.phase = 'healthy';
        state.consecutiveRecoveries = 0;
        state.lastTransitionAt = state.lastTransitionAt || now;
        await saveState(state);
      }
    } else {
      state.lastError = failReason;
      state.consecutiveRecoveries = 0;
      if (state.phase === 'blocked') {
        state.consecutiveFailures = (state.consecutiveFailures || 0) + 1;
        await saveState(state);
      } else {
        state.consecutiveFailures = (state.consecutiveFailures || 0) + 1;
        if (state.consecutiveFailures >= settings.failThreshold) {
          state.phase = 'blocked';
          state.blockedAt = now;
          state.lastTransitionAt = now;
          state.consecutiveRecoveries = 0;
          addLog(state, `熔断：${failReason}；Chrome 流量已冻结`);
          await saveState(state);
          await applyProxy(settings, state);
        } else {
          await saveState(state);
        }
      }
    }

    await updateBadge(settings, state);
    return { settings, state };
  } finally {
    probing = false;
  }
}

async function setEnabled(enabled) {
  const settings = await loadSettings();
  settings.enabled = !!enabled;
  await saveSettings(settings);
  const state = await loadState();

  if (settings.enabled) {
    state.phase = 'healthy';
    state.consecutiveFailures = 0;
    state.consecutiveRecoveries = 0;
    state.lastError = null;
    state.lastAttemptAt = 0;
    state.lastProbe = null;
    state.blockedAt = 0;
    addLog(state, '保护已开启，应用 PAC 并开始监测');
    await saveState(state);
    await applyProxy(settings, state);
    await ensureOffscreen();
    try {
      await chrome.alarms.create('usg-alarm', { periodInMinutes: 1 });
    } catch (_) {}
    await probeOnce('enable', true);
  } else {
    state.phase = 'disabled';
    addLog(state, '保护已暂停，清除 Chrome 代理');
    await saveState(state);
    try {
      await chrome.proxy.settings.clear({ scope: 'regular' });
    } catch (_) {}
    try {
      if (chrome.offscreen && chrome.offscreen.closeDocument) await chrome.offscreen.closeDocument();
    } catch (_) {}
    await updateBadge(settings, state);
  }
  return getStatus();
}

async function forceUnblock() {
  const settings = await loadSettings();
  const state = await loadState();
  if (!settings.enabled) return { settings, state };
  state.phase = 'healthy';
  state.consecutiveFailures = 0;
  state.consecutiveRecoveries = 0;
  state.blockedAt = 0;
  state.lastError = null;
  state.lastAttemptAt = 0;
  addLog(state, '手动解除拦截：重新走常规入口并立即复检');
  await saveState(state);
  await applyProxy(settings, state);
  await ensureOffscreen();
  await probeOnce('manual-unblock', true);
  return getStatus();
}

async function saveSettingsFromMessage(incoming) {
  const current = await loadSettings();
  const next = cleanSettings(Object.assign({}, current, incoming || {}));
  await saveSettings(next);
  const state = await loadState();
  if (next.enabled && state.phase === 'disabled') state.phase = 'healthy';
  state.consecutiveFailures = 0;
  state.consecutiveRecoveries = 0;
  state.lastError = null;
  state.lastAttemptAt = 0;
  addLog(state, '设置已更新');
  await saveState(state);
  if (next.enabled) {
    await applyProxy(next, state);
    await ensureOffscreen();
    await probeOnce('settings', true);
  } else {
    await updateBadge(next, state);
  }
  return getStatus();
}

async function init() {
  const settings = await loadSettings();
  const state = await loadState();
  if (state.phase !== 'blocked' && state.phase !== 'disabled' && state.phase !== 'healthy') {
    state.phase = 'healthy';
  }
  if (settings.enabled && state.phase === 'disabled') state.phase = 'healthy';
  await saveState(state);
  await setWebRtcGuard();

  if (settings.enabled) {
    await applyProxy(settings, state);
    await ensureOffscreen();
    try {
      await chrome.alarms.create('usg-alarm', { periodInMinutes: 1 });
    } catch (_) {}
    await probeOnce('init', true);
  } else {
    await updateBadge(settings, state);
  }
  await ensureNativeBridge();
  await pushNativeStatus();
}

chrome.runtime.onInstalled.addListener(() => { init().catch(() => {}); });
chrome.runtime.onStartup.addListener(() => { init().catch(() => {}); });

chrome.alarms.onAlarm.addListener((alarm) => {
  if (alarm.name !== 'usg-alarm') return;
  (async () => {
    await ensureOffscreen();
    await probeOnce('alarm', true);
    await ensureNativeBridge();
    await pushNativeStatus();
  })().catch(() => {});
});

chrome.runtime.onMessage.addListener((msg, sender, sendResponse) => {
  (async () => {
    const type = msg && msg.type;
    if (type === 'USG_GET_STATUS') return getStatus();
    if (type === 'USG_PROBE_NOW') return probeOnce('manual', true);
    if (type === 'USG_SET_ENABLED') return setEnabled(!!msg.enabled);
    if (type === 'USG_FORCE_UNBLOCK') return forceUnblock();
    if (type === 'USG_SAVE_SETTINGS') return saveSettingsFromMessage(msg.settings);
    if (type === 'USG_TICK') return probeOnce('tick', false);
    return { error: 'unknown message' };
  })().then(sendResponse).catch((err) => {
    sendResponse({ error: String(err && err.message || err) });
  });
  return true;
});

// The native port itself keeps the MV3 service worker alive; reconnect again
// whenever the worker is woken by Chrome and the port is gone.
ensureNativeBridge().catch(() => {});
