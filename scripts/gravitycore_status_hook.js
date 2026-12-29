'use strict';

const fs = require('fs');
const os = require('os');
const path = require('path');

const MAX_SESSIONS = 20;
const SESSION_TTL_MS = 2 * 60 * 60 * 1000;
const WORKING_STALE_MS = 15 * 60 * 1000;
const WAITING_STALE_MS = 30 * 60 * 1000;

function readStdin() {
  return new Promise(function (resolve) {
    let data = '';
    try {
      process.stdin.setEncoding('utf8');
      process.stdin.on('data', function (chunk) {
        data += chunk;
      });
      process.stdin.on('end', function () {
        resolve(data);
      });
      process.stdin.on('error', function () {
        resolve('');
      });
      setTimeout(function () {
        resolve(data);
      }, 1500).unref();
    } catch (e) {
      resolve('');
    }
  });
}

function getStatusFilePath() {
  const appData = process.env.APPDATA || '';
  if (!appData) return '';
  return path.join(appData, 'WindowDockHub', 'status', 'antigravity.json');
}

function loadState(filePath) {
  try {
    if (fs.existsSync(filePath)) {
      const raw = fs.readFileSync(filePath, 'utf8');
      const parsed = JSON.parse(raw);
      if (parsed && typeof parsed === 'object' && parsed.sessions && typeof parsed.sessions === 'object') {
        return parsed;
      }
    }
  } catch (e) {}
  return { updatedAt: 0, sessions: {} };
}

function isDeletedConversation(convId, ageMs) {
  if (!convId || ageMs < 5000) return false;
  if (!/^[0-9a-f-]{32,36}$/i.test(String(convId))) return false;
  try {
    const home = os.homedir();
    if (!home) return false;
    const convDir = path.join(home, '.gemini', 'antigravity', 'conversations');
    if (!fs.existsSync(convDir)) return false;
    const dbPath = path.join(convDir, convId + '.db');
    const brainPath = path.join(home, '.gemini', 'antigravity', 'brain', convId);
    return !fs.existsSync(dbPath) && !fs.existsSync(brainPath);
  } catch (e) {
    return false;
  }
}

function pruneSessions(sessions, now) {
  const entries = [];
  const keys = Object.keys(sessions || {});
  for (let i = 0; i < keys.length; i++) {
    const k = keys[i];
    const v = sessions[k];
    if (!v || typeof v !== 'object') continue;
    const upd = Number(v.updatedAt) || 0;
    const ageMs = now - upd;
    if (ageMs > SESSION_TTL_MS) continue;
    if (v.state === 'working' && (ageMs > WORKING_STALE_MS || isDeletedConversation(k, ageMs))) {
      continue;
    }
    if (v.state === 'waiting' && (ageMs > WAITING_STALE_MS || isDeletedConversation(k, ageMs))) {
      continue;
    }
    entries.push([k, v, upd]);
  }
  entries.sort(function (a, b) {
    return b[2] - a[2];
  });
  const out = {};
  const limit = Math.min(entries.length, MAX_SESSIONS);
  for (let i = 0; i < limit; i++) {
    out[entries[i][0]] = entries[i][1];
  }
  return out;
}

function saveState(filePath, state) {
  const dir = path.dirname(filePath);
  if (!fs.existsSync(dir)) {
    fs.mkdirSync(dir, { recursive: true });
  }
  const content = JSON.stringify(state);
  const tmpPath = filePath + '.' + process.pid + '.' + Date.now() + '.tmp';
  try {
    fs.writeFileSync(tmpPath, content, 'utf8');
    fs.renameSync(tmpPath, filePath);
  } catch (e) {
    try {
      fs.unlinkSync(tmpPath);
    } catch (e2) {}
    try {
      fs.writeFileSync(filePath, content, 'utf8');
    } catch (e3) {}
  }
}

function isWaitingTool(toolName) {
  if (!toolName) return false;
  const n = String(toolName).toLowerCase();
  return n === 'ask_question' || n.indexOf('ask_user') >= 0 || n.indexOf('confirm') >= 0;
}

async function main() {
  try {
    const raw = await readStdin();
    if (!raw || !raw.trim()) return;
    const payload = JSON.parse(raw);
    if (!payload || typeof payload !== 'object') return;

    const filePath = getStatusFilePath();
    if (!filePath) return;

    const eventName = String(payload.hookEventName || '');
    const convId = String(payload.conversationId || 'default');
    const now = Date.now();

    const state = loadState(filePath);
    const sessions = pruneSessions(state.sessions, now);

    if (eventName === 'SessionStart') {
      state.updatedAt = now;
      state.sessions = sessions;
      saveState(filePath, state);
      return;
    }

    const prev = sessions[convId] && typeof sessions[convId] === 'object'
      ? sessions[convId]
      : { state: 'idle', updatedAt: now, doneSeq: 0 };

    if (eventName === 'PreInvocation' || eventName === 'PostInvocation' || eventName === 'PostToolUse') {
      sessions[convId] = {
        state: 'working',
        updatedAt: now,
        doneSeq: Number(prev.doneSeq) || 0
      };
    } else if (eventName === 'PreToolUse') {
      const toolName = payload.toolCall && payload.toolCall.name ? payload.toolCall.name : '';
      sessions[convId] = {
        state: isWaitingTool(toolName) ? 'waiting' : 'working',
        updatedAt: now,
        doneSeq: Number(prev.doneSeq) || 0
      };
    } else if (eventName === 'Stop') {
      const reason = String(payload.terminationReason || '');
      if (reason === 'USER_CANCELED') {
        sessions[convId] = {
          state: 'idle',
          updatedAt: now,
          doneSeq: Number(prev.doneSeq) || 0
        };
      } else {
        sessions[convId] = {
          state: 'done',
          updatedAt: now,
          doneSeq: now
        };
      }
    } else {
      return;
    }

    state.updatedAt = now;
    state.sessions = pruneSessions(sessions, now);
    saveState(filePath, state);
  } catch (e) {
    // Always fail open and never disturb Antigravity
  }
}

main().then(
  function () {
    process.stdout.write('{}');
    process.exit(0);
  },
  function () {
    process.stdout.write('{}');
    process.exit(0);
  }
);
