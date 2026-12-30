// GravityCore v1.2.5 Browser Bridge Extension - Copyright (c) 2026 ClariS
'use strict';

const BRIDGE_URL = 'http://127.0.0.1:47892/state';

function detectBrowserName() {
  const ua = (navigator.userAgent || '').toLowerCase();
  if (ua.includes('edg/')) return 'msedge';
  if (ua.includes('brave')) return 'brave';
  if (ua.includes('opr/')) return 'opera';
  return 'chrome';
}

async function pushState(extra) {
  try {
    const items = await chrome.downloads.search({ state: 'in_progress' });
    let activeCount = 0;
    let totalRatio = 0;
    let ratioCount = 0;

    for (const d of items) {
      activeCount++;
      if (d.totalBytes && d.totalBytes > 0) {
        totalRatio += Math.max(0, Math.min(1, d.bytesReceived / d.totalBytes));
        ratioCount++;
      }
    }

    const payload = Object.assign({
      browser: detectBrowserName(),
      activeDownloads: activeCount,
      progress: ratioCount > 0 ? (totalRatio / ratioCount) : -1,
      unreadCount: 0,
      siteName: '',
      pageTitle: '',
      domain: '',
      faviconUrl: '',
      activeUrl: '',
      activeTitle: '',
      tabCreated: false,
      protocolUrl: '',
      completedDownloadFile: '',
      isAudible: false
    }, extra || {});

    await fetch(BRIDGE_URL, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(payload)
    });
  } catch (e) {
    // GravityCore not running; ignore silently
  }
}

function parseUnreadFromTabs(tabs) {
  let maxUnread = 0;
  let picked = null;
  for (const t of tabs) {
    if (!t.title) continue;
    const m = /^\((\d+)\)\s*(.+)$/.exec(t.title.trim());
    if (!m) continue;
    const n = parseInt(m[1], 10);
    if (n > 0) {
      maxUnread += n;
      if (!picked || n > picked.n) {
        let domain = '';
        try { domain = new URL(t.url || '').hostname; } catch (e) {}
        picked = { n, title: m[2], domain, faviconUrl: t.favIconUrl || '' };
      }
    }
  }
  if (!picked) return { unreadCount: 0 };
  return {
    unreadCount: maxUnread,
    siteName: picked.domain || picked.title.slice(0, 24),
    pageTitle: picked.title,
    domain: picked.domain,
    faviconUrl: picked.faviconUrl
  };
}

function isCustomProtocolUrl(url) {
  if (!url || typeof url !== 'string') return false;
  const m = /^([a-zA-Z][a-zA-Z0-9+\-.]*):/.exec(url.trim());
  if (!m) return false;
  const s = m[1].toLowerCase();
  const std = ['http', 'https', 'about', 'data', 'blob', 'javascript', 'file', 'edge', 'chrome', 'chrome-extension', 'devtools', 'view-source', 'mailto', 'tel'];
  return !std.includes(s);
}

async function pushActiveTabState(tabObj, tabCreated) {
  try {
    let tab = tabObj;
    if (!tab) {
      const activeTabs = await chrome.tabs.query({ active: true, currentWindow: true });
      tab = activeTabs && activeTabs.length > 0 ? activeTabs[0] : null;
    }
    if (!tab) return;
    const url = tab.url || tab.pendingUrl || '';
    const title = tab.title || '';
    const proto = isCustomProtocolUrl(url) ? url : '';
    await pushState({
      activeUrl: url,
      activeTitle: title,
      tabCreated: !!tabCreated,
      protocolUrl: proto
    });
  } catch (e) {}
}

chrome.downloads.onCreated.addListener(() => pushState());
chrome.downloads.onChanged.addListener(async (delta) => {
  if (delta && delta.state && delta.state.current === 'complete') {
    let fname = '';
    try {
      const found = await chrome.downloads.search({ id: delta.id });
      if (found && found.length > 0 && found[0].filename) {
        const parts = found[0].filename.replace(/\\/g, '/').split('/');
        fname = parts[parts.length - 1] || '';
      }
    } catch (e) {}
    pushState({ completedDownloadFile: fname });
    return;
  }
  pushState();
});
chrome.downloads.onErased.addListener(() => pushState());

chrome.tabs.onCreated.addListener((tab) => {
  const url = (tab && (tab.pendingUrl || tab.url)) || '';
  if (url) {
    pushActiveTabState(tab, true);
  }
});

chrome.tabs.onActivated.addListener(async (activeInfo) => {
  try {
    const tab = await chrome.tabs.get(activeInfo.tabId);
    pushActiveTabState(tab, false);
  } catch (e) {}
});

chrome.tabs.onUpdated.addListener(async (tabId, changeInfo, tab) => {
  if (changeInfo.title || typeof changeInfo.audible === 'boolean') {
    const tabs = await chrome.tabs.query({});
    const unreadExtra = parseUnreadFromTabs(tabs);
    unreadExtra.isAudible = tabs.some(t => !!(t.audible && !(t.mutedInfo && t.mutedInfo.muted)));
    const url = changeInfo.url || (tab && (tab.url || tab.pendingUrl)) || '';
    const title = changeInfo.title || (tab && tab.title) || '';
    unreadExtra.activeUrl = url;
    unreadExtra.activeTitle = title;
    unreadExtra.protocolUrl = isCustomProtocolUrl(url) ? url : '';
    pushState(unreadExtra);
    return;
  }
  if (changeInfo.url || changeInfo.status === 'complete') {
    pushActiveTabState(tab, false);
  }
});

setInterval(async () => {
  const tabs = await chrome.tabs.query({});
  const unreadExtra = parseUnreadFromTabs(tabs);
  unreadExtra.isAudible = tabs.some(t => !!(t.audible && !(t.mutedInfo && t.mutedInfo.muted)));
  const activeTab = tabs.find(t => t.active) || null;
  if (activeTab) {
    unreadExtra.activeUrl = activeTab.url || activeTab.pendingUrl || '';
    unreadExtra.activeTitle = activeTab.title || '';
  }
  pushState(unreadExtra);
}, 1500);
