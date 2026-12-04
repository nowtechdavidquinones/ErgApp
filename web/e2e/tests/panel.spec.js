// The coach panel from its very first sign-in: everything a coach and a manager do in it, in order, on one box.
import { test, expect } from '@playwright/test';
import * as server from './server.js';

const COACH = process.env.COACH_EMAIL ?? 'coach@prueba.com';
const PASSWORD = 'Panel-E2E-' + Date.now().toString(36) + '!';
const ATHLETE_PASSWORD = 'Atleta-E2E-' + Date.now().toString(36) + '!';

let athletes = [];
let boxId;

test.describe.configure({ mode: 'serial' });

async function signIn(page, email = COACH, password = PASSWORD) {
  await page.goto('/login');
  await page.getByLabel('Correo').fill(email);
  await page.getByLabel('Contraseña', { exact: true }).fill(password);
  await page.getByRole('button', { name: 'Entrar' }).click();
}

async function closeLive(page) {
  await page.getByRole('button', { name: 'Cerrar directo' }).click();
  await page.locator('button.danger', { hasText: 'Cerrar directo' }).click();
  await expect(page.getByRole('status')).toContainText('cerrado');
}

test('el coach entra con la contraseña temporal y la cambia antes de nada', async ({ page }) => {
  await signIn(page, COACH, server.bootstrapPassword());
  await expect(page).toHaveURL(/\/password$/);
  await page.getByLabel('Contraseña actual').fill(server.bootstrapPassword());
  await page.getByLabel('Nueva (10 caracteres o más)').fill(PASSWORD);
  await page.getByLabel('Repite la nueva').fill(PASSWORD);
  await page.getByRole('button', { name: 'Guardar' }).click();
  await expect(page.getByRole('heading', { name: 'Planificar WODs' })).toBeVisible();

  const token = await server.signIn(COACH, PASSWORD);
  boxId = (await server.me(token)).boxes[0].boxId;
  for (const [index, name] of ['Ana Remo', 'Bru Ski', 'Carla Bici'].entries()) {
    athletes.push({ name, email: `atleta${index + 1}.${Date.now()}@prueba.com`, token: null });
  }
  for (const athlete of athletes) {
    athlete.token = await server.member(token, boxId, athlete.email, athlete.name, ATHLETE_PASSWORD);
  }
});

test('un atleta no entra, una contraseña mal escrita tampoco, y al recargar se sigue dentro', async ({ page }) => {
  await signIn(page, athletes[0].email, ATHLETE_PASSWORD);
  await expect(page.getByRole('alert')).toHaveText('El panel web es para coaches y gestores de un box. Los atletas entrenan desde la app.');
  await signIn(page, COACH, 'mal-mal-mal-mal');
  await expect(page.getByRole('alert')).toHaveText('Correo o contraseña incorrectos.');
  await signIn(page);
  await expect(page.getByRole('heading', { name: 'Planificar WODs' })).toBeVisible();
  await page.reload();
  await expect(page.getByRole('heading', { name: 'Planificar WODs' })).toBeVisible();
});

test('el panel habla el idioma elegido y lo recuerda', async ({ page }) => {
  await signIn(page);
  await expect(page.getByRole('heading', { name: 'Planificar WODs' })).toBeVisible();
  await page.getByLabel('Idioma').selectOption('en');
  await expect(page.getByRole('heading', { name: 'Plan WODs' })).toBeVisible();
  await page.reload();
  await expect(page.getByRole('heading', { name: 'Plan WODs' })).toBeVisible();
  await page.getByLabel('Language').selectOption('es');
  await expect(page.getByRole('heading', { name: 'Planificar WODs' })).toBeVisible();
});

test('planifica un WOD con vatios y vueltas, lo cambia y borra otro', async ({ page }) => {
  await signIn(page);
  const today = page.locator('section.day.today');
  await today.getByRole('link', { name: '+ WOD' }).click();
  await page.getByLabel('Título').fill('Web 3 vueltas');
  await page.getByRole('button', { name: '+ Remo 500 m' }).click();
  await page.getByRole('button', { name: '+ Sin máquina' }).click();
  await page.getByLabel('Ritmo o potencia').selectOption('watts');
  await page.getByLabel('Vatios', { exact: true }).fill('200');
  await page.getByLabel('Vueltas').fill('3');
  await page.getByRole('button', { name: 'Repetir todo' }).click();
  await expect(page.getByText(/^Tramo \d+$/)).toHaveCount(6);
  await page.getByRole('button', { name: 'Guardar' }).click();

  await expect(today.getByRole('heading', { name: 'Web 3 vueltas' })).toBeVisible();
  await expect(today).toContainText('Remo 500 m + Correr 400 m + Remo 500 m');
  await today.getByRole('link', { name: 'Cambiar' }).first().click();
  await expect(page.getByLabel('Vatios', { exact: true }).first()).toHaveValue('200');
  await page.getByLabel('Título').fill('Web 3 vueltas (cambiado)');
  await page.getByRole('button', { name: 'Guardar' }).click();
  await expect(today.getByRole('heading', { name: 'Web 3 vueltas (cambiado)' })).toBeVisible();

  const tomorrow = page.locator('section.day.today + section.day');
  if (await tomorrow.count()) {
    await tomorrow.getByRole('link', { name: '+ WOD' }).click();
    await page.getByLabel('Título').fill('Para borrar');
    await page.getByRole('button', { name: '+ Bici 1000 m' }).click();
    await page.getByRole('button', { name: 'Guardar' }).click();
    await tomorrow.getByRole('button', { name: 'Borrar' }).click();
    await tomorrow.locator('button.danger', { hasText: 'Borrar' }).click();
    await expect(tomorrow.getByRole('heading', { name: 'Para borrar' })).toHaveCount(0);
  }
});

test('directo libre: se ve a quien está dentro, la tele se empareja y pasa sola al siguiente', async ({ page, context }) => {
  await signIn(page);
  await page.getByRole('link', { name: 'Directo' }).click();
  await page.getByLabel('Forma de salir').selectOption('free');
  await page.getByRole('button', { name: 'Abrir', exact: true }).first().click();
  await expect(page.getByRole('button', { name: 'Cerrar directo' })).toBeVisible();

  const open = (await server.liveSessions(athletes[0].token, boxId)).find((session) => session.phase !== 'closed');
  await server.join(athletes[0].token, open.id);
  await expect(page.locator('tr.idle')).toContainText('Ana Remo');
  await expect(page.locator('tr.idle')).toContainText('Dentro, sin empezar');

  const tv = await context.newPage();
  await tv.goto(server.API + '/tv');
  const code = (await tv.locator('.pair-code').textContent()).replace(/-/g, '');
  await page.getByLabel('Código de la tele').fill(code);
  await page.getByRole('button', { name: 'Emparejar pantalla' }).click();
  await expect(page.getByRole('button', { name: 'Desconectar' })).toHaveCount(1);
  await expect(tv.locator('.pair-code')).toHaveCount(0);

  await closeLive(page);
  await expect(page.getByRole('heading', { name: 'Abrir un directo' })).toBeVisible();
  await page.getByRole('button', { name: 'Abrir', exact: true }).first().click();
  await expect(page.getByRole('status')).toHaveCount(0);
  await expect(page.getByRole('button', { name: 'Desconectar' })).toHaveCount(1);

  await page.getByRole('button', { name: '‹ Todos los directos' }).click();
  await expect(page.getByRole('heading', { name: 'Directos abiertos' })).toBeVisible();
  await page.getByRole('button', { name: 'Llevarlo' }).click();
  await closeLive(page);
});

test('directo por salidas: reparte, sale, termina y pasa a la siguiente', async ({ page }) => {
  await signIn(page);
  await page.getByRole('link', { name: 'Directo' }).click();
  await page.getByLabel('Forma de salir').selectOption('heats');
  await page.getByLabel('Calles por salida').fill('2');
  await page.getByRole('button', { name: 'Abrir', exact: true }).first().click();
  for (const athlete of athletes) {
    await page.getByLabel('Añadir a alguien sin el móvil a mano…').selectOption({ label: athlete.name });
    await page.getByRole('button', { name: 'Añadir', exact: true }).click();
    await expect(page.locator('.heat li', { hasText: athlete.name })).toHaveCount(1);
  }
  await page.getByRole('button', { name: 'Repartir por orden' }).click();
  await expect(page.locator('.heat h3')).toHaveCount(2);

  await page.getByRole('button', { name: 'Preparar' }).click();
  await page.getByRole('button', { name: 'Dar la salida igualmente' }).click();
  await expect(page.locator('.pill')).toHaveText(/Cuenta atrás|En carrera/);
  await expect(page.getByRole('button', { name: 'Terminar salida' })).toBeEnabled({ timeout: 20_000 });
  await page.getByRole('button', { name: 'Terminar salida' }).click();
  await expect(page.getByRole('heading', { name: 'Resultado de la salida 1' })).toBeVisible();
  await page.getByRole('button', { name: 'Siguiente salida' }).click();
  await expect(page.locator('.heat.current h3')).toContainText('Salida 2');
  await closeLive(page);
});

test('quien olvida la contraseña la cambia con el código del correo', async ({ page }) => {
  const since = server.log().length;
  await page.goto('/forgot');
  await page.getByLabel('Correo').fill(athletes[1].email);
  await page.getByRole('button', { name: 'Enviar el código' }).click();
  await expect(page.getByLabel('Código')).toBeVisible();
  await expect.poll(() => { try { return server.mailCode(athletes[1].email, since); } catch { return null; } }).not.toBeNull();
  await page.getByLabel('Código').fill(server.mailCode(athletes[1].email, since));
  await page.getByLabel('Contraseña nueva (10 caracteres o más)').fill(ATHLETE_PASSWORD + '2');
  await page.getByRole('button', { name: 'Cambiar la contraseña' }).click();
  await expect(page.getByRole('status')).toHaveText('Contraseña cambiada. Ya puedes entrar con ella.');
});

test('en el móvil se ve entero, sin moverse de lado', async ({ page }) => {
  await page.setViewportSize({ width: 400, height: 860 });
  await signIn(page);
  await expect(page.getByRole('heading', { name: 'Planificar WODs' })).toBeVisible();
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(400);
  await page.getByRole('link', { name: 'Directo' }).click();
  await expect(page.getByRole('heading', { name: 'Abrir un directo' })).toBeVisible();
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(400);
});
