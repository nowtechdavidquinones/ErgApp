// What the tests need from the server besides the panel: its log (where a development server writes the first
// temporary password and the emails it would send) and its API, to make athletes as the app would.
import fs from 'node:fs';

export const API = process.env.API_URL ?? 'http://localhost:5000';
const LOG = process.env.SERVER_LOG ?? 'server.log';

export const log = () => fs.readFileSync(LOG, 'utf8');

/** The temporary password the server printed once for a bootstrap account (the box's manager, the platform admin). */
export function bootstrapPassword(email) {
  const found = new RegExp(`Temporary password for ${email.replace(/[.+]/g, '\\$&')}, shown only now: (\\S+?) \\(`).exec(log());
  if (!found) throw new Error(`The server log has no bootstrap password for ${email}: start it with an empty database and Bootstrap__*.`);
  return found[1];
}

/** The last code the server «sent» to that address after `since` (a length of the log). */
export function mailCode(email, since) {
  const text = log().slice(since);
  const at = text.lastIndexOf(`would send to ${email}`);
  const found = at < 0 ? null : /\b(\d{3,5} ?\d{3,5})\b/.exec(text.slice(at));
  if (!found) throw new Error(`No code was sent to ${email}.`);
  return found[1];
}

async function call(method, path, token, body) {
  const response = await fetch(API + path, {
    method,
    headers: { 'content-type': 'application/json', ...(token ? { authorization: 'Bearer ' + token } : {}) },
    body: body === undefined ? undefined : JSON.stringify(body),
  });
  if (!response.ok) throw new Error(`${method} ${path} → ${response.status} ${await response.text()}`);
  return response.status === 204 ? null : response.json();
}

export const signIn = async (email, password) => (await call('POST', '/v1/auth/sign-in', null, { email, password, device: 'e2e' })).accessToken;

/** A member of the box made by its manager, past their temporary password, as the app leaves them; returns their token. */
export async function member(managerToken, boxId, email, name, password) {
  const created = await call('POST', `/v1/boxes/${boxId}/members`, managerToken, { email, displayName: name, canManage: false, isCoach: false });
  const first = await signIn(email, created.temporaryPassword);
  await call('PUT', '/v1/me/password', first, { currentPassword: created.temporaryPassword, newPassword: password });
  return signIn(email, password);
}

export const me = (token) => call('GET', '/v1/me', token);

export const liveSessions = (token, boxId) => call('GET', `/v1/boxes/${boxId}/live`, token);

export const join = (token, sessionId) => call('POST', `/v1/live/${sessionId}/join`, token);
