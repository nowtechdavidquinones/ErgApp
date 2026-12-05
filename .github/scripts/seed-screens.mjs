// The box the screenshots show: today's WODs, a challenge and a few members, made through the API as the panel would.
// The coach's temporary password (from the server log) is changed to SCREENS_PASSWORD so the app can sign in with it.
import { API, bootstrapPassword, signIn, member, me } from '../../web/e2e/tests/server.js';

const coach = process.env.SCREENS_EMAIL ?? 'coach@prueba.com';
const password = process.env.SCREENS_PASSWORD;
if (!password) throw new Error('Set SCREENS_PASSWORD.');

async function call(method, path, token, body) {
  const response = await fetch(API + path, {
    method,
    headers: { 'content-type': 'application/json', authorization: 'Bearer ' + token },
    body: body === undefined ? undefined : JSON.stringify(body),
  });
  if (!response.ok) throw new Error(`${method} ${path} → ${response.status} ${await response.text()}`);
  return response.status === 204 ? null : response.json();
}

const temporary = bootstrapPassword(coach);
const first = await signIn(coach, temporary);
await call('PUT', '/v1/me/password', first, { currentPassword: temporary, newPassword: password });
const token = await signIn(coach, password);
const boxId = (await me(token)).boxes[0].boxId;
const box = await call('GET', `/v1/boxes/${boxId}/`, token);
const timeZone = box.timeZone ?? 'Europe/Madrid';
const day = new Intl.DateTimeFormat('en-CA', { timeZone, year: 'numeric', month: '2-digit', day: '2-digit' }).format(new Date());
const month = day.slice(0, 8);
const lastDay = new Date(Date.UTC(Number(day.slice(0, 4)), Number(day.slice(5, 7)), 0)).toISOString().slice(0, 10);

const row = (meters, restMs, extra = {}) => ({ machine: 'row', activity: null, target: 'meters', targetValue: meters, restAfterMs: restMs, ...extra });
await call('POST', `/v1/boxes/${boxId}/wods`, token, {
  day, title: 'Intervalos 2×100', description: 'Fuerte en cada 100 y el descanso de pie.', scoring: 'intervals',
  transitionsIncluded: false, timeCapMs: null, segments: [row(100, 15000, { targetStrokeRate: 28 }), row(100, null, { targetStrokeRate: 28 })],
});
await call('POST', `/v1/boxes/${boxId}/wods`, token, {
  day, title: 'Tres máquinas', description: 'Sin parar entre máquinas.', scoring: 'for_time', transitionsIncluded: true, timeCapMs: null, kind: 'extra',
  segments: [
    { machine: 'ski', activity: null, target: 'meters', targetValue: 100 },
    row(100, null),
    { machine: 'bike', activity: null, target: 'meters', targetValue: 200 },
  ],
});
await call('POST', `/v1/boxes/${boxId}/challenges`, token, {
  name: 'Diciembre: 100 km', description: 'Todo lo que hagas en remo, ski o bici suma.', firstDay: `${month}01`, lastDay,
  metric: 'meters', machines: ['row', 'ski', 'bike'], goal: 100000,
});
for (const [email, name] of [['ana@prueba.com', 'Ana Prueba'], ['marc@prueba.com', 'Marc Prueba']]) {
  await member(token, boxId, email, name, password);
}
await call('POST', `/v1/boxes/${boxId}/announcements`, token, {
  title: 'Sábado: open box', text: 'De 10:00 a 13:00, trae a quien quieras.', expiresAt: new Date(Date.now() + 5 * 86400000).toISOString(),
});
// A plan of four weeks with a session today, which the coach follows from this Monday.
const today = new Date(`${day}T12:00:00Z`);
const weekDay = ((today.getUTCDay() + 6) % 7) + 1;
const monday = new Date(today.getTime() - (weekDay - 1) * 86400000).toISOString().slice(0, 10);
const session = (week, dayOfWeek, title, meters) => ({
  week, day: dayOfWeek, title, notes: 'Ritmo cómodo, nariz.', scoring: 'for_time', transitionsIncluded: true, timeCapMs: null,
  segments: [row(meters, 60000, { targetStrokeRate: 22 }), row(meters, null, { targetStrokeRate: 22 })],
});
const plan = await call('POST', `/v1/boxes/${boxId}/plans`, token, {
  name: 'Base aeróbica 4 semanas', description: 'Tres sesiones a la semana para coger fondo.', weeks: 4,
  sessions: [1, 2, 3, 4].flatMap(week => [session(week, weekDay, `Semana ${week}: rodaje`, 1000 + week * 250), session(week, weekDay === 7 ? 1 : weekDay + 1, `Semana ${week}: técnica`, 500)]),
});
await call('PUT', `/v1/me/plans/${plan.id}`, token, { startMonday: monday });
console.log(`Box ${boxId} ready for ${day} (${timeZone}).`);
