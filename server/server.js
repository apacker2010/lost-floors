// Lost Floors online server.
// Players connect with a WebSocket, say which mode they're in, and get put in a room for that mode
// (20 people per room, 2 to 8 in Gun Game, 60 in Deathmatch). The server relays everyone's movement and game events to the rest of
// their room. The first person in a room is its "host": their game runs the bots and the rounds.
// Voice: players send short chunks of their voice (only while talking). The server passes each chunk to
// players in the same room standing within VOICE_RANGE metres, so nobody's internet address is shared.
// There is no typed chat.
import { WebSocketServer } from 'ws';
import http from 'node:http';

const PORT = process.env.PORT || 8080;
const ROOM_SIZE = { gun1v1: 2, gun2v2: 4, gun3v3: 6, gun4v4: 8, chess: 2, golf: 4, deathmatch: 60, solo: 1 }, DEFAULT_ROOM = 20;      // each Gun Game team size is its own server, a chess table seats 2, a golf group is 4, 'solo' is a game against bots; everything else holds 20 (paintball too)
const VOICE_RANGE = 22;
const MODES = new Set(['lobby', 'normal', 'gym', 'sandbox', 'mine', 'gunpick', 'gun1v1', 'gun2v2', 'gun3v3', 'gun4v4', 'paintffa', 'paintduo', 'tag', 'chess', 'golf', 'deathmatch', 'solo']);
const BATCHED = new Set(['deathmatch']), BATCH_MS = 125, NEAR = 80;      // rooms too big to pass every movement on one by one: everyone gets one bundle instead
const rooms = new Map();          // roomId -> { id, mode, players: Map(id -> client), host }
let nextId = 1, nextRoom = 1;

const server = http.createServer((req, res) => {
  // a tiny status page, also handy to wake the server up
  res.writeHead(200, { 'content-type': 'application/json', 'access-control-allow-origin': '*' });
  const counts = {}; for (const r of rooms.values()) counts[r.mode] = (counts[r.mode] || 0) + r.players.size;   // codes are never listed here
  res.end(JSON.stringify({ ok: true, game: 'lost-floors', players: [...rooms.values()].reduce((a, r) => a + r.players.size, 0), modes: counts }));
});
const wss = new WebSocketServer({ server, maxPayload: 16 * 1024 });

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
  leaveRoom(c); c.pose = c.pos = null;
  // public players only meet public rooms; a private code only meets the same code
  let r = [...rooms.values()].find(r => r.mode === mode && r.code === code && !(r.locked && !code) && r.players.size < (ROOM_SIZE[mode] || DEFAULT_ROOM));
  if (!r) { r = { id: 'r' + nextRoom++, mode, code, players: new Map(), host: c.id }; rooms.set(r.id, r); }
  r.players.set(c.id, c); c.room = r; c.mode = mode; c.code = code;
  send(c.ws, { t: 'welcome', id: c.id, room: r.id, mode, code, host: r.host, peers: [...r.players.values()].filter(p => p !== c).map(p => ({ id: p.id, name: p.name, look: p.look })) });
  for (const p of r.players.values()) if (p !== c) send(p.ws, { t: 'join', id: c.id, name: c.name, look: c.look });
}

wss.on('connection', (ws) => {
  const c = { id: nextId++, ws, name: 'Gopher', look: 0, room: null, mode: null, alive: true, msgs: 0 };
  ws.on('pong', () => { c.alive = true; });
  ws.on('message', (data, isBinary) => {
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
    let m; try { m = JSON.parse(data); } catch { return; }
    if (m.t === 'hello') { c.name = cleanName(m.name); c.look = Number(m.look) | 0; if (MODES.has(m.mode)) joinMode(c, m.mode, cleanCode(m.code)); return; }
    if (m.t === 'mode') { if (MODES.has(m.mode)) joinMode(c, m.mode, cleanCode(m.code)); return; }
    if (!c.room) return;
    if (m.t === 'lock') { if (c.room.host === c.id && c.mode === 'deathmatch') c.room.locked = !!m.on; return; }     // a match has started: new public players get another room
    // movement, game events and host state are passed on to everyone else in the room
    if (m.t === 'pose' && Array.isArray(m.h)) c.pos = [Number(m.h[0]) || 0, Number(m.h[1]) || 0, Number(m.h[2]) || 0];
    if (m.t === 'pose' || m.t === 'ev' || (m.t === 'state' && c.room.host === c.id)) {
      m.from = c.id; if (m.t === 'pose' && BATCHED.has(c.mode)) { c.pose = m; return; }
      const s = JSON.stringify(m);
      for (const p of c.room.players.values()) if (p !== c) send(p.ws, s);
    }
  });
  ws.on('close', () => leaveRoom(c));
  ws.on('error', () => {});
  ws.client = c;
});
let batchN = 0;
setInterval(() => {                                    // players close by every time, far ones every 4th time
  batchN++; for (const r of rooms.values()) { if (!BATCHED.has(r.mode)) continue; const moved = [...r.players.values()].filter(c => c.pose);
    for (const p of r.players.values()) { const list = moved.filter(c => c !== p && ((batchN + c.id) % 4 === 0 || !p.pos || !c.pos || (c.pos[0] - p.pos[0]) ** 2 + (c.pos[2] - p.pos[2]) ** 2 < NEAR * NEAR)).map(c => c.pose); if (list.length) send(p.ws, { t: 'poses', p: list }); }
    if (batchN % 4 === 3) for (const c of moved) if (c.poseN === c.pose) c.pose = null; else c.poseN = c.pose; }
}, BATCH_MS);
setInterval(() => { for (const ws of wss.clients) ws.client.msgs = 0; }, 1000);
setInterval(() => {                                    // drop connections that stopped answering
  for (const ws of wss.clients) { if (!ws.client.alive) { ws.terminate(); continue; } ws.client.alive = false; ws.ping(); }
}, 15000);
server.listen(PORT, () => console.log(`Lost Floors server on port ${PORT}`));
