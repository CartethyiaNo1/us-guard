const $ = (id) => document.getElementById(id);

const els = {
  badge: $('phaseBadge'), hero: $('hero'), title: $('phaseTitle'), sub: $('phaseSub'),
  currentIp: $('currentIp'), location: $('location'), latency: $('latency'), org: $('org'),
  expectedIp: $('expectedIp'), proxyInfo: $('proxyInfo'), failCount: $('failCount'),
  lastTime: $('lastTime'), errorRow: $('errorRow'), lastError: $('lastError'),
  btnProbe: $('btnProbe'), btnUnblock: $('btnUnblock'), btnToggle: $('btnToggle'),
  logBox: $('logBox'), logs: $('logs'), linkOptions: $('linkOptions')
};

let busy = false;

function fmtTime(ms) {
  if (!ms) return '—';
  try {
    return new Date(ms).toLocaleString('zh-CN', { hour12: false });
  } catch (_) {
    return new Date(ms).toISOString();
  }
}

function send(message) {
  return new Promise((resolve) => {
    chrome.runtime.sendMessage(message, (response) => {
      const err = chrome.runtime.lastError;
      if (err) resolve({ error: err.message || String(err) });
      else resolve(response || {});
    });
  });
}

function render(status) {
  if (!status || status.error) {
    els.badge.className = 'pill waiting';
    els.badge.textContent = '断开';
    els.hero.className = 'hero waiting';
    els.title.textContent = '扩展后台没有响应';
    els.sub.textContent = status && status.error ? status.error : '请重新打开弹窗，或到 chrome://extensions 重载扩展';
    return;
  }

  const { settings, state } = status;
  const probe = state.lastProbe;
  let phase = 'waiting';
  if (!settings.enabled) phase = 'disabled';
  else if (state.phase === 'blocked') phase = 'blocked';
  else if (probe && probe.ok) phase = 'healthy';

  els.hero.className = `hero ${phase}`;
  els.badge.className = `pill ${phase}`;

  if (!settings.enabled) {
    els.badge.textContent = '已暂停';
    els.title.textContent = '保护已暂停';
    els.sub.textContent = 'Chrome 代理已清除，流量恢复系统默认网络';
  } else if (state.phase === 'blocked') {
    els.badge.textContent = '已熔断';
    els.title.textContent = '已熔断 · Chrome 流量冻结';
    els.sub.textContent = '美国出口验证失败；Chrome 新连接被送往死端口，等待自动恢复';
  } else if (probe && probe.ok) {
    els.badge.textContent = '美国在线';
    els.title.textContent = '保护中 · 美国出口正常';
    els.sub.textContent = 'Chrome 只允许美国出口；中文网站同样经美国节点，中国直连已禁用';
  } else {
    els.badge.textContent = '待检测';
    els.title.textContent = '保护中 · 等待出口检测';
    els.sub.textContent = '正在确认 Google 看到的出口 IP';
  }

  els.currentIp.textContent = probe && probe.ip ? probe.ip : '—';
  els.location.textContent = probe && (probe.city || probe.country)
    ? [probe.city, probe.country].filter(Boolean).join(', ')
    : '—';
  els.latency.textContent = probe && Number.isFinite(probe.latencyMs) ? `${probe.latencyMs} ms` : '—';
  els.org.textContent = probe && probe.org ? probe.org : '—';
  els.expectedIp.textContent = settings.expectedIp;
  els.proxyInfo.textContent = state.phase === 'blocked'
    ? `${settings.usProxy}（仅探测）`
    : `${settings.generalProxy} → ${settings.usProxy}`;
  els.failCount.textContent = `${state.consecutiveFailures || 0} / ${settings.failThreshold}`;
  els.lastTime.textContent = fmtTime(probe && probe.at);
  els.lastError.textContent = state.lastError || (probe && probe.error) || '';
  els.errorRow.hidden = !els.lastError.textContent;

  els.btnProbe.disabled = busy;
  els.btnProbe.hidden = !settings.enabled || state.phase === 'blocked';
  els.btnUnblock.hidden = !settings.enabled || state.phase !== 'blocked';
  els.btnUnblock.disabled = busy;
  const managedByDesktop = !!status.nativeBridge;
  els.btnToggle.textContent = managedByDesktop
    ? '由 US Guard 桌面端统一管理'
    : (settings.enabled ? '暂停保护（清除 Chrome 代理）' : '开启保护（接管 Chrome 代理）');
  els.btnToggle.disabled = busy || managedByDesktop;

  const logs = Array.isArray(state.logs) ? state.logs.slice(-8).reverse() : [];
  els.logs.textContent = '';
  if (logs.length === 0) {
    const li = document.createElement('li');
    li.textContent = '暂无事件';
    els.logs.appendChild(li);
  } else {
    for (const item of logs) {
      const li = document.createElement('li');
      li.textContent = `${fmtTime(item.at)} · ${item.text}`;
      els.logs.appendChild(li);
    }
  }
}

async function refresh() {
  const status = await send({ type: 'USG_GET_STATUS' });
  render(status);
  return status;
}

async function withBusy(fn) {
  if (busy) return;
  busy = true;
  els.btnProbe.disabled = true;
  els.btnUnblock.disabled = true;
  els.btnToggle.disabled = true;
  try {
    const status = await fn();
    render(status);
  } finally {
    busy = false;
    const s = await send({ type: 'USG_GET_STATUS' });
    render(s);
  }
}

els.btnProbe.addEventListener('click', () => {
  withBusy(async () => {
    els.btnProbe.textContent = '检测中…';
    try {
      return await send({ type: 'USG_PROBE_NOW' });
    } finally {
      els.btnProbe.textContent = '立即检测';
    }
  });
});

els.btnUnblock.addEventListener('click', () => {
  withBusy(async () => {
    els.btnUnblock.textContent = '正在重试…';
    try {
      return await send({ type: 'USG_FORCE_UNBLOCK' });
    } finally {
      els.btnUnblock.textContent = '解除拦截并重试';
    }
  });
});

els.btnToggle.addEventListener('click', () => {
  withBusy(async () => {
    const status = await send({ type: 'USG_GET_STATUS' });
    const enabled = !(status && status.settings && status.settings.enabled);
    return send({ type: 'USG_SET_ENABLED', enabled });
  });
});

els.linkOptions.addEventListener('click', (event) => {
  event.preventDefault();
  chrome.runtime.openOptionsPage();
});

(async () => {
  await refresh();
  // Refresh the status once after opening; the background scheduler handles the rest.
  const status = await send({ type: 'USG_GET_STATUS' });
  if (status && status.settings && status.settings.enabled) {
    // Trigger an immediate read only when the last probe is older than 2 seconds.
    const lastAt = status.state && status.state.lastProbe && status.state.lastProbe.at || 0;
    if (Date.now() - lastAt > 2000 && !busy) {
      withBusy(async () => send({ type: 'USG_PROBE_NOW' }));
    }
  }
  setInterval(refresh, 2000);
})();
