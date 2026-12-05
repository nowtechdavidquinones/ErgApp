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
  await signIn(page, COACH, server.bootstrapPassword(COACH));
  await expect(page).toHaveURL(/\/password$/);
  await page.getByLabel('Contraseña actual').fill(server.bootstrapPassword(COACH));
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

test('planifica un WOD por bloques con vatios, lo cambia, ve su clasificación y borra otro', async ({ page }) => {
  await signIn(page);
  const today = page.locator('section.day.today');
  await today.getByRole('link', { name: '+ WOD' }).click();
  await page.getByLabel('Título').fill('Web por bloques');
  await page.getByRole('button', { name: '+ Bici 1000 m' }).click();
  await page.getByRole('button', { name: '+ Añadir bloque' }).click();
  const second = page.locator('.block').nth(1);
  await second.getByRole('button', { name: '+ Remo 500 m' }).click();
  await second.getByRole('button', { name: '+ Ski 250 m' }).click();
  await second.getByLabel('Ritmo o potencia').first().selectOption('watts');
  await second.getByLabel('Vatios', { exact: true }).fill('200');
  await second.getByLabel('Vueltas de este bloque').fill('2');
  await page.getByRole('button', { name: '+ Añadir bloque' }).click();
  await page.locator('.block').nth(2).getByRole('button', { name: '+ Bici 1000 m' }).click();
  await expect(page.getByText(/^En total: 6 tramos/)).toBeVisible();
  await page.getByRole('button', { name: 'Guardar' }).click();

  await expect(today.getByRole('heading', { name: 'Web por bloques' })).toBeVisible();
  await expect(today).toContainText('Bici 1.000 m + Remo 500 m + Ski 250 m + Remo 500 m + Ski 250 m + Bici 1.000 m');
  await today.getByRole('link', { name: 'Cambiar' }).first().click();
  await expect(page.locator('.block')).toHaveCount(1);
  await expect(page.getByLabel('Vatios', { exact: true })).toHaveCount(2);
  await page.getByLabel('Título').fill('Web por bloques (cambiado)');
  await page.getByRole('button', { name: 'Guardar' }).click();
  await expect(today.getByRole('heading', { name: 'Web por bloques (cambiado)' })).toBeVisible();

  await today.getByRole('link', { name: 'Clasificación' }).first().click();
  await expect(page.getByRole('heading', { name: 'Web por bloques (cambiado)' })).toBeVisible();
  await expect(page.getByText('Aún no hay resultados.')).toBeVisible();
  await page.getByRole('link', { name: 'Volver' }).click();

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

test('duplica un WOD a la semana siguiente, usa la biblioteca y copia la semana', async ({ page }) => {
  await signIn(page);
  const today = page.locator('section.day.today');
  await today.getByRole('link', { name: 'Duplicar' }).first().click();
  await expect(page.getByLabel('Título')).toHaveValue('Web por bloques (cambiado)');
  await page.getByLabel('Título').fill('Copia de la semana que viene');
  await page.getByRole('button', { name: 'Guardar' }).click();
  await expect(page.getByRole('heading', { name: 'Copia de la semana que viene' })).toBeVisible();

  await page.getByRole('link', { name: '+ WOD' }).first().click();
  await page.getByRole('button', { name: 'Buscar' }).click();
  const found = page.locator('article', { hasText: 'Web por bloques (cambiado)' });
  await found.getByRole('button', { name: 'Usar este' }).click();
  await expect(page.getByLabel('Título')).toHaveValue('Web por bloques (cambiado)');
  await page.getByRole('link', { name: 'Cancelar' }).click();

  await page.getByRole('button', { name: 'Copiar esta semana a la siguiente' }).click();
  await page.getByRole('button', { name: 'Copiar', exact: true }).click();
  await expect(page.getByRole('status')).toContainText('copiados');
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

test('el gestor lleva los miembros: código, alta a mano con contraseña temporal y roles', async ({ page }) => {
  await signIn(page);
  await page.getByRole('link', { name: 'Miembros' }).click();
  await expect(page.getByRole('heading', { name: 'Miembros' })).toBeVisible();
  await page.getByRole('button', { name: 'Crear código' }).click();
  await expect(page.locator('.join-code')).toHaveText(/^[A-Z0-9]{4}-[A-Z0-9]{4}$/);

  await page.getByLabel('Correo', { exact: true }).fill(`nuevo.${Date.now()}@prueba.com`);
  await page.getByLabel('Nombre (opcional)').fill('Dani Nuevo');
  await page.getByRole('button', { name: 'Añadir', exact: true }).click();
  await expect(page.locator('.password code')).not.toBeEmpty();
  await page.getByRole('button', { name: 'Hecho' }).click();
  await expect(page.locator('.password')).toHaveCount(0);

  await page.getByLabel('Buscar por nombre o correo').fill('Dani');
  const dani = page.locator('article.member', { hasText: 'Dani Nuevo' });
  await dani.getByLabel('Coach').check();
  await expect(dani.getByLabel('Coach')).toBeChecked();
  await page.getByLabel('Todos').selectOption('coaches');
  await expect(page.locator('article.member', { hasText: 'Dani Nuevo' })).toHaveCount(1);
});

test('el gestor cambia los datos del box', async ({ page }) => {
  await signIn(page);
  await page.getByRole('link', { name: 'Box', exact: true }).click();
  await page.getByLabel(/Tramos de edad/).fill('19, 30, 40, 50');
  await page.getByRole('button', { name: 'Guardar' }).click();
  await expect(page.getByRole('status')).toHaveText('Guardado.');
  await page.reload();
  await expect(page.getByLabel(/Tramos de edad/)).toHaveValue('19, 30, 40, 50');
});

test('el coach crea un reto, ve su clasificación y lo borra', async ({ page }) => {
  await signIn(page);
  await page.getByRole('link', { name: 'Retos' }).click();
  await page.getByRole('link', { name: '+ Nuevo reto' }).click();
  await page.getByLabel('Nombre', { exact: true }).fill('Metros de diciembre');
  await page.getByRole('button', { name: 'Este mes' }).click();
  await page.getByLabel('Objetivo por atleta').fill('20000');
  await page.getByRole('button', { name: 'Guardar' }).click();
  const challenge = page.locator('article', { hasText: 'Metros de diciembre' });
  await expect(challenge).toContainText('20.000 m');
  await challenge.getByRole('link', { name: 'Clasificación' }).click();
  await expect(page.getByText('Aún no ha sumado nadie.')).toBeVisible();
  await page.getByRole('link', { name: 'Volver' }).click();
  await challenge.getByRole('button', { name: 'Borrar' }).click();
  await challenge.locator('button.danger').click();
  await expect(page.locator('article', { hasText: 'Metros de diciembre' })).toHaveCount(0);
});

test('el coach publica un anuncio, lo cambia y lo quita', async ({ page }) => {
  await signIn(page);
  await page.getByRole('link', { name: 'Anuncios' }).click();
  await expect(page.getByText('Aún no hay anuncios.', { exact: false })).toBeVisible();
  await page.getByLabel('Título').fill('Sábado: open box');
  await page.getByLabel('Texto (opcional)').fill('De 10:00 a 13:00');
  await page.getByRole('button', { name: 'Publicar y avisar' }).click();
  await expect(page.getByRole('status')).toHaveText('Publicado: el box ya tiene el aviso.');
  const announcement = page.locator('article', { hasText: 'Sábado: open box' });
  await expect(announcement).toContainText('hasta el');
  await announcement.getByRole('button', { name: 'Cambiar' }).click();
  await page.getByLabel('Título').fill('Sábado: open box hasta las 14:00');
  await page.getByRole('button', { name: 'Guardar' }).click();
  await expect(page.getByRole('status')).toHaveText('Anuncio cambiado.');
  const changed = page.locator('article', { hasText: 'hasta las 14:00' });
  await changed.getByRole('button', { name: 'Borrar' }).click();
  await changed.locator('button.danger').click();
  await expect(page.locator('article', { hasText: 'Sábado: open box' })).toHaveCount(0);
});

test('el coach escribe un plan de dos semanas, copia la primera y lo borra', async ({ page }) => {
  await signIn(page);
  await page.getByRole('link', { name: 'Planes' }).click();
  await expect(page.getByText('Aún no hay planes.', { exact: false })).toBeVisible();
  await page.getByRole('link', { name: 'Nuevo plan' }).click();
  await page.getByLabel('Nombre').fill('Base aeróbica');
  await page.getByLabel('Semanas').fill('2');
  await page.getByRole('button', { name: 'Añadir una sesión el lunes de la semana 1' }).click();
  await page.getByLabel('Título').fill('Rodaje 2k');
  await page.getByRole('button', { name: 'Listo' }).click();
  await page.getByRole('button', { name: 'Copiar a la semana 2' }).click();
  await page.getByRole('button', { name: 'Copiar', exact: true }).click();
  await expect(page.getByRole('status')).toContainText('1 sesiones');
  await expect(page.locator('.plan-session', { hasText: 'Rodaje 2k' })).toHaveCount(2);
  await page.getByRole('button', { name: 'Guardar' }).click();
  await expect(page.getByRole('status')).toHaveText('Plan guardado.');
  await expect(page).toHaveURL(/plans\/[0-9a-f-]{36}$/);
  await expect(page.getByText('Nadie se ha apuntado aún.', { exact: false })).toBeVisible();
  await page.getByRole('link', { name: 'Volver' }).click();
  await expect(page.locator('article', { hasText: 'Base aeróbica' })).toContainText('2 semanas · 2 sesiones · 0 lo siguen');
  await page.getByRole('link', { name: 'Base aeróbica' }).click();
  await page.getByRole('button', { name: 'Borrar plan' }).click();
  await page.locator('button.danger').click();
  await expect(page.getByText('Aún no hay planes.', { exact: false })).toBeVisible();
});

test('las estadísticas del box se abren y llevan al historial de un atleta', async ({ page }) => {
  await signIn(page);
  await page.getByRole('link', { name: 'Estadísticas' }).click();
  await expect(page.getByRole('heading', { name: 'Metros por semana' })).toBeVisible();
  await expect(page.locator('.bar')).toHaveCount(12);
  const athlete = page.getByLabel('Atleta');
  const name = (await athlete.locator('option').nth(1).textContent()).trim();
  await athlete.selectOption({ index: 1 });
  await expect(page.getByRole('heading', { name })).toBeVisible();
  await expect(page.getByText('Solo lo que ha compartido con el box')).toBeVisible();
});

test('revisar y resultados del box se abren aunque no haya nada', async ({ page }) => {
  await signIn(page);
  await page.getByRole('link', { name: 'Revisar resultados' }).click();
  await expect(page.getByText('Nada por revisar.')).toBeVisible();
  await page.getByRole('link', { name: 'Resultados', exact: true }).click();
  await expect(page.getByText('Aún no hay resultados.')).toBeVisible();
});

test('el admin de plataforma sin box entra a la plataforma, crea un box y un reto global', async ({ page }) => {
  const admin = process.env.ADMIN_EMAIL ?? 'admin@prueba.com';
  await signIn(page, admin, server.bootstrapPassword(admin));
  await page.getByLabel('Contraseña actual').fill(server.bootstrapPassword(admin));
  await page.getByLabel('Nueva (10 caracteres o más)').fill(PASSWORD);
  await page.getByLabel('Repite la nueva').fill(PASSWORD);
  await page.getByRole('button', { name: 'Guardar' }).click();
  await expect(page.getByRole('heading', { name: 'Plataforma', exact: true })).toBeVisible();

  await page.getByLabel('Motivo').fill('Alta de prueba');
  await page.getByLabel('Nombre del box').fill('Box Nuevo');
  await page.getByLabel('Correo del gestor').fill(`gestor.${Date.now()}@prueba.com`);
  await page.getByLabel(/Nombre del gestor/).fill('Gestora Nueva');
  await page.getByRole('button', { name: 'Crear box' }).click();
  await expect(page.locator('.password code')).not.toBeEmpty();
  await expect(page.locator('article.member', { hasText: 'Box Nuevo' })).toHaveCount(1);

  await page.getByPlaceholder('Correo', { exact: true }).fill(athletes[0].email);
  await page.getByRole('button', { name: 'Buscar' }).click();
  await expect(page.getByText(athletes[0].name)).toBeVisible();
  await page.getByLabel('Motivo').fill('Prueba de cierre');
  await page.getByRole('button', { name: 'Cerrar todas sus sesiones' }).click();
  await expect(page.locator('p.ok[role=status]')).toHaveText('Sesiones cerradas en todos los dispositivos.');

  await page.getByRole('link', { name: 'Eventos globales' }).first().click();
  await page.getByRole('link', { name: 'Nuevo reto global' }).click();
  await page.getByLabel('Nombre', { exact: true }).fill('Global de prueba');
  await page.getByLabel('Motivo').fill('Evento de prueba');
  await page.getByRole('button', { name: 'Guardar' }).click();
  const global = page.locator('article', { hasText: 'Global de prueba' });
  await expect(global).toHaveCount(1);
  await page.getByLabel('Motivo').fill('Fin de la prueba');
  await global.getByRole('button', { name: 'Borrar' }).click();
  await global.locator('button.danger').click();
  await expect(page.locator('article', { hasText: 'Global de prueba' })).toHaveCount(0);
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
