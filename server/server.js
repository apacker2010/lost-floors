// Lost Floors online server.
// Players connect with a WebSocket, say which mode they're in, and get put in a room for that mode
// (20 people per room, 2 to 8 in Gun Game). The server relays everyone's movement and game events to the rest of
// their room. The first person in a room is its "host": their game runs the bots and the rounds.
// Voice: players send short chunks of their voice (only while talking). The server passes each chunk to
// players in the same room standing within VOICE_RANGE metres, so nobody's internet address is shared.
// There is no typed chat.
import { WebSocketServer } from 'ws';
import http from 'node:http';
import { randomInt, createHash, timingSafeEqual } from 'node:crypto';
import { spawn } from 'node:child_process';

const PORT = process.env.PORT || 8080;
const ROOM_SIZE = { gun1v1: 2, gun2v2: 4, gun3v3: 6, gun4v4: 8, chess: 2, golf: 4, solo: 1 }, DEFAULT_ROOM = 20;      // each Gun Game team size is its own server, a chess table seats 2, a golf group is 4, 'solo' is a game against bots; everything else holds 20 (paintball too)
const VOICE_RANGE = 22;
const MODES = new Set(['lobby', 'normal', 'gym', 'sandbox', 'mine', 'gunpick', 'gun1v1', 'gun2v2', 'gun3v3', 'gun4v4', 'paintffa', 'paintduo', 'tag', 'chess', 'golf', 'solo']);
const rooms = new Map();          // roomId -> { id, mode, players: Map(id -> client), host }
let nextId = 1, nextRoom = 1;

const server = http.createServer((req, res) => {
  // a tiny status page, also handy to wake the server up
  res.writeHead(200, { 'content-type': 'application/json', 'access-control-allow-origin': '*' });
  const counts = {}; for (const r of rooms.values()) counts[r.mode] = (counts[r.mode] || 0) + r.players.size;   // codes are never listed here
  res.end(JSON.stringify({ ok: true, game: 'lost-floors', players: [...rooms.values()].reduce((a, r) => a + r.players.size, 0), modes: counts }));
});
const wss = new WebSocketServer({ server, maxPayload: 64 * 1024 });

// Recording camera streams: the headset gets a code, and a computer that types the code is introduced to it.
// Only the "how to reach me" messages pass through here; the video goes straight from the headset to the computer.
const cams = new Map();           // code -> { host: client, watchers: Map(id -> client) }
const CAM_LETTERS = 'ABCDEFGHJKMNPQRSTUVWXYZ23456789', CAM_WATCHERS = 4;
function camLeave(c) {
  const m = c.cam; if (!m) return; c.cam = null;
  if (m.host === c) { cams.delete(m.code); for (const w of m.watchers.values()) { w.cam = null; send(w.ws, { t: 'cam-end' }); } }
  else { m.watchers.delete(c.id); send(m.host.ws, { t: 'cam-gone', from: c.id }); }
}
function camMessage(c, m) {
  if (m.t === 'cam-host') {
    camLeave(c); leaveRoom(c); let code; do { code = Array.from({ length: 6 }, () => CAM_LETTERS[randomInt(CAM_LETTERS.length)]).join(''); } while (cams.has(code));
    c.cam = { code, host: c, watchers: new Map() }; cams.set(code, c.cam); send(c.ws, { t: 'cam-code', code });
  } else if (m.t === 'cam-watch') {
    if (++c.camTries > 10) { c.ws.close(); return; }           // no guessing codes
    camLeave(c); const k = cams.get(String(m.code || '').toUpperCase().trim());
    if (!k || k.watchers.size >= CAM_WATCHERS) { send(c.ws, { t: 'cam-none', full: !!k }); return; }
    c.cam = k; k.watchers.set(c.id, c); send(k.host.ws, { t: 'cam-join', id: c.id });
  } else if (m.t === 'cam-sig' && c.cam) {
    const k = c.cam, to = k.host === c ? k.watchers.get(m.to) : k.host; if (to) send(to.ws, { t: 'cam-sig', from: c.id, sdp: m.sdp, ice: m.ice });
  }
}

// Going live: the camera sends its video here and ffmpeg passes it on to YouTube or Twitch without changing the picture.
// Only works when LIVE_PASSWORD is set on the server, so strangers can't use up its data. Stream keys are never saved or logged.
const LIVE_MAX = 1, LIVE_BYTES_PER_S = 900e3;      // people live at once; a safety limit far above the 3 to 4.5 Mbit/s the camera sends
let liveNow = 0;
const sha = (s) => createHash('sha256').update(String(s)).digest();
async function liveUrl(site, key) {
  if (process.env.LIVE_TEST_URL) return process.env.LIVE_TEST_URL;
  if (site === 'youtube') return `rtmps://a.rtmps.youtube.com:443/live2/${key}`;
  let t = 'rtmps://ingest.global-contribute.live-video.net:443/app/{stream_key}';
  try {      // Twitch's own list says which of its servers is best from here
    const j = await (await fetch('https://ingest.twitch.tv/ingests', { signal: AbortSignal.timeout(4000) })).json(), best = j.ingests?.[0], u = best?.url_template_secure || '';
    if (/^rtmps:\/\/[a-z0-9.-]+\.live-video\.net(:\d+)?\/app\/\{stream_key\}$/.test(u)) t = u;
  } catch {}
  return t.replace('{stream_key}', key);
}
async function liveStart(c, m) {
  const no = (why) => { send(c.ws, { t: 'live-end', why }); };
  if (c.live) return; if (++c.camTries > 10) { c.ws.close(); return; }
  if (!process.env.LIVE_PASSWORD) return no('off');
  if (!timingSafeEqual(sha(m.pass ?? ''), sha(process.env.LIVE_PASSWORD))) return no('pass');
  if (!['youtube', 'twitch'].includes(m.site) || !/^[A-Za-z0-9_-]{8,120}$/.test(String(m.key || ''))) return no('key');
  if (liveNow >= LIVE_MAX) return no('full');
  liveNow++; leaveRoom(c); const L = c.live = { ff: null, bytes: 0, t0: Date.now(), on: false, over: false };
  const url = await liveUrl(m.site, m.key); if (L.over) return;
  const ff = L.ff = spawn('ffmpeg', ['-hide_banner', '-loglevel', 'error', '-nostdin', '-progress', 'pipe:1', '-f', 'mp4', '-i', 'pipe:0', '-map', '0:v:0', '-map', '0:a:0', '-c:v', 'copy', '-c:a', 'aac', '-b:a', '128k', '-ar', '44100', '-af', 'aresample=async=1', '-f', 'flv', '-flvflags', 'no_duration_filesize', url], { stdio: ['pipe', 'pipe', 'ignore'] });
  ff.stdin.on('error', () => {});
  ff.stdout.on('data', (d) => { const n = /out_time_us=(\d+)/.exec(String(d)); if (!L.on && n && +n[1] > 500000) { L.on = true; send(c.ws, { t: 'live-on' }); } });
  ff.on('error', () => liveStop(c, 'off')); ff.on('close', () => liveStop(c, L.on ? 'stopped' : 'refused'));
  send(c.ws, { t: 'live-ready' });
}
function liveData(c, data) {
  const L = c.live; L.bytes += data.length;
  if (L.bytes > 8e6 + (Date.now() - L.t0) / 1000 * LIVE_BYTES_PER_S || L.ff?.stdin.writableLength > 12e6) { liveStop(c, 'stopped'); return; }
  L.ff?.stdin.write(data);
}
function liveStop(c, why) {
  const L = c.live; if (!L) return; c.live = null; L.over = true; liveNow--;
  if (L.ff) { L.ff.stdin.end(); const k = setTimeout(() => L.ff.kill('SIGKILL'), 5000); L.ff.on('close', () => clearTimeout(k)); }
  if (why) send(c.ws, { t: 'live-end', why });
}

const send = (ws, msg) => { if (ws.readyState === 1) ws.send(typeof msg === 'string' ? msg : JSON.stringify(msg)); };
const cleanCode = (s) => /^\d{4,6}$/.test(String(s || '')) ? String(s) : '';   // private rooms: 4-6 digit codes
const cleanName = (s) => String(s || '').replace(/[^A-Za-z0-9 _-]/g, '').trim().slice(0, 20) || 'Gopher';

function leaveRoom(c) {
  const r = c.room; if (!r) return;
  r.players.delete(c.id); c.room = null;
  for (const p of r.players.values()) send(p.ws, { t: 'leave', id: c.id });
  if (!r.players.size) { rooms.delete(r.id); return; }
  if (r.host === c.id) { r.host = r.players.keys().next().value; for (const p of r.players.values()) send(p.ws, { t: 'host', id: r.host }); }
}
function joinMode(c, mode, code = '') {
  leaveRoom(c);
  // public players only meet public rooms; a private code only meets the same code
  let r = [...rooms.values()].find(r => r.mode === mode && r.code === code && r.players.size < (ROOM_SIZE[mode] || DEFAULT_ROOM));
  if (!r) { r = { id: 'r' + nextRoom++, mode, code, players: new Map(), host: c.id }; rooms.set(r.id, r); }
  r.players.set(c.id, c); c.room = r; c.mode = mode; c.code = code;
  send(c.ws, { t: 'welcome', id: c.id, room: r.id, mode, code, host: r.host, peers: [...r.players.values()].filter(p => p !== c).map(p => ({ id: p.id, name: p.name, look: p.look })) });
  for (const p of r.players.values()) if (p !== c) send(p.ws, { t: 'join', id: c.id, name: c.name, look: c.look });
}

wss.on('connection', (ws) => {
  const c = { id: nextId++, ws, name: 'Gopher', look: 0, room: null, mode: null, alive: true, msgs: 0, cam: null, camTries: 0, live: null };
  ws.on('pong', () => { c.alive = true; });
  ws.on('message', (data, isBinary) => {
    if (isBinary && c.live) { liveData(c, data); return; }
    if (++c.msgs > 120) return;                       // simple flood limit (reset every second)
    if (isBinary) {                                  // a voice chunk
      if (!c.room || !c.pos || data.length > 1500) return;
      const out = Buffer.concat([Buffer.from([c.id >> 8 & 255, c.id & 255]), data]);
      for (const p of c.room.players.values()) {
        if (p === c || !p.pos || p.ws.readyState !== 1) continue;
        const dx = p.pos[0] - c.pos[0], dy = p.pos[1] - c.pos[1], dz = p.pos[2] - c.pos[2];
        if (dx * dx + dy * dy + dz * dz < VOICE_RANGE * VOICE_RANGE) p.ws.send(out, { binary: true });
      }
      return;
    }
    if (data.length > 16384) return;
    let m; try { m = JSON.parse(data); } catch { return; }
    if (!m || typeof m !== 'object') return;          // 'null' is valid JSON: it must not crash the server
    if (m.t === 'live-start') { liveStart(c, m); return; }
    if (typeof m.t === 'string' && m.t.startsWith('cam-')) { camMessage(c, m); return; }
    if (m.t === 'hello') { c.name = cleanName(m.name); c.look = Number(m.look) | 0; if (MODES.has(m.mode)) joinMode(c, m.mode, cleanCode(m.code)); return; }
    if (m.t === 'mode') { if (MODES.has(m.mode)) joinMode(c, m.mode, cleanCode(m.code)); return; }
    if (!c.room) return;
    // movement, game events and host state are passed on to everyone else in the room
    if (m.t === 'pose' && Array.isArray(m.h)) c.pos = [Number(m.h[0]) || 0, Number(m.h[1]) || 0, Number(m.h[2]) || 0];
    if (m.t === 'pose' || m.t === 'ev' || (m.t === 'state' && c.room.host === c.id)) {
      m.from = c.id; const s = JSON.stringify(m);
      for (const p of c.room.players.values()) if (p !== c) send(p.ws, s);
    }
  });
  ws.on('close', () => { leaveRoom(c); camLeave(c); liveStop(c); });
  ws.on('error', () => {});
  ws.client = c;
});
setInterval(() => { for (const ws of wss.clients) ws.client.msgs = 0; }, 1000);
setInterval(() => {                                    // drop connections that stopped answering
  for (const ws of wss.clients) { if (!ws.client.alive) { ws.terminate(); continue; } ws.client.alive = false; ws.ping(); }
}, 15000);
server.listen(PORT, () => console.log(`Lost Floors server on port ${PORT}`));
