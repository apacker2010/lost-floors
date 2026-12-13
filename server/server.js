// Lost Floors online server.
// Players connect with a WebSocket, say which mode they're in, and get put in a room for that mode
// (20 people per room, 8 in Gun Game). The server relays everyone's movement and game events to the rest of
// their room. The first person in a room is its "host": their game runs the bots and the rounds.
// There is no chat on purpose: strangers can only see each other's gophers and play.
import { WebSocketServer } from 'ws';
import http from 'node:http';

const PORT = process.env.PORT || 8080;
const ROOM_SIZE = { gun: 8 }, DEFAULT_ROOM = 20;      // Gun Game tops out at 4v4; everything else holds 20
const MODES = new Set(['lobby', 'normal', 'gym', 'sandbox', 'mine', 'gun', 'tag']);
const rooms = new Map();          // roomId -> { id, mode, players: Map(id -> client), host }
let nextId = 1, nextRoom = 1;

const server = http.createServer((req, res) => {
  // a tiny status page, also handy to wake the server up
  res.writeHead(200, { 'content-type': 'application/json', 'access-control-allow-origin': '*' });
  const counts = {}; for (const r of rooms.values()) counts[r.mode] = (counts[r.mode] || 0) + r.players.size;
  res.end(JSON.stringify({ ok: true, game: 'lost-floors', players: [...rooms.values()].reduce((a, r) => a + r.players.size, 0), modes: counts }));
});
const wss = new WebSocketServer({ server, maxPayload: 16 * 1024 });

const send = (ws, msg) => { if (ws.readyState === 1) ws.send(typeof msg === 'string' ? msg : JSON.stringify(msg)); };
const cleanName = (s) => String(s || '').replace(/[^A-Za-z0-9 _-]/g, '').trim().slice(0, 14) || 'Gopher';

function leaveRoom(c) {
  const r = c.room; if (!r) return;
  r.players.delete(c.id); c.room = null;
  for (const p of r.players.values()) send(p.ws, { t: 'leave', id: c.id });
  if (!r.players.size) { rooms.delete(r.id); return; }
  if (r.host === c.id) { r.host = r.players.keys().next().value; for (const p of r.players.values()) send(p.ws, { t: 'host', id: r.host }); }
}
function joinMode(c, mode) {
  leaveRoom(c);
  let r = [...rooms.values()].find(r => r.mode === mode && r.players.size < (ROOM_SIZE[mode] || DEFAULT_ROOM));
  if (!r) { r = { id: 'r' + nextRoom++, mode, players: new Map(), host: c.id }; rooms.set(r.id, r); }
  r.players.set(c.id, c); c.room = r; c.mode = mode;
  send(c.ws, { t: 'welcome', id: c.id, room: r.id, mode, host: r.host, peers: [...r.players.values()].filter(p => p !== c).map(p => ({ id: p.id, name: p.name, look: p.look })) });
  for (const p of r.players.values()) if (p !== c) send(p.ws, { t: 'join', id: c.id, name: c.name, look: c.look });
}

wss.on('connection', (ws) => {
  const c = { id: nextId++, ws, name: 'Gopher', look: 0, room: null, mode: null, alive: true, msgs: 0 };
  ws.on('pong', () => { c.alive = true; });
  ws.on('message', (data) => {
    if (++c.msgs > 80) return;                       // simple flood limit (reset every second)
    let m; try { m = JSON.parse(data); } catch { return; }
    if (m.t === 'hello') { c.name = cleanName(m.name); c.look = Number(m.look) | 0; if (MODES.has(m.mode)) joinMode(c, m.mode); return; }
    if (m.t === 'mode') { if (MODES.has(m.mode)) joinMode(c, m.mode); return; }
    if (!c.room) return;
    // movement, game events and host state are passed on to everyone else in the room
    if (m.t === 'pose' || m.t === 'ev' || (m.t === 'state' && c.room.host === c.id)) {
      m.from = c.id; const s = JSON.stringify(m);
      for (const p of c.room.players.values()) if (p !== c) send(p.ws, s);
    }
  });
  ws.on('close', () => leaveRoom(c));
  ws.on('error', () => {});
  ws.client = c;
});
setInterval(() => { for (const ws of wss.clients) ws.client.msgs = 0; }, 1000);
setInterval(() => {                                    // drop connections that stopped answering
  for (const ws of wss.clients) { if (!ws.client.alive) { ws.terminate(); continue; } ws.client.alive = false; ws.ping(); }
}, 15000);
server.listen(PORT, () => console.log(`Lost Floors server on port ${PORT}`));
