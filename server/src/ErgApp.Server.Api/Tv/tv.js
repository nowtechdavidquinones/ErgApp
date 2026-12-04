// Splitbox · the box's screen. Shows a code until a coach pairs it from the app, then watches that one live session.
// Every name comes from people, so text only ever goes in with textContent, never as markup.
(() => {
  'use strict';

  const TOKEN_KEY = 'splitbox.screen.token';
  const POLL_MS = 1000;
  const WAIT_POLL_MS = 2000;
  const GO_MS = 1500;

  const TEXTS = {
    es: {
      pairTitle: 'Empareja esta pantalla',
      pairHelp: 'En la app (Gestión › Directo › Pantalla) o en el panel web (Directo › Pantallas del box), escribe este código.',
      pairExpires: 'El código cambia en {time}',
      offline: 'Sin conexión con el servidor · reintentando',
      busy: 'Demasiadas pantallas esperando · reintentando',
      fullscreen: 'Pantalla completa',
      free: 'Cada uno cuando quiere',
      together: 'Todos a la vez',
      heats: 'Por salidas',
      inLive: '{n} en el directo',
      heatOf: 'Salida {n} de {m}',
      waiting: 'Esperando la salida',
      preparing: 'Preparando los monitores',
      countdown: 'Atentos…',
      racing: 'En carrera',
      heatDone: 'Salida terminada',
      closed: 'Directo cerrado',
      go: '¡YA!',
      now: 'Ahora mismo',
      nobodyNow: 'Nadie entrenando ahora · únete desde Inicio en la app',
      noAthletes: 'Esperando atletas · únete desde Inicio en la app',
      ranking: 'Clasificación del WOD',
      overall: 'Clasificación conjunta',
      rx: 'RX',
      scaled: 'Escalado',
      women: 'Mujeres',
      men: 'Hombres',
      hidden: 'La clasificación se verá al cerrar el WOD',
      noResults: 'Todavía no hay resultados',
      lastHeat: 'Resultado de la salida {n}',
      lastRound: 'Resultado de la salida',
      nextHeat: 'Siguiente: salida {n}',
      noNext: 'No quedan salidas',
      podium: 'Podio',
      general: 'General',
      noSignal: 'sin señal',
      falseStart: 'salida nula',
      rateCap: 'tope de paladas',
      ready: 'listo',
      notReady: 'preparando',
      connecting: 'conectando máquina',
      finished: 'meta',
      segment: 'Tramo {i}/{n}',
      segShort: '{n} tr.',
      sexF: 'M',
      sexM: 'H',
      row: 'Remo',
      ski: 'SkiErg',
      bike: 'Bike',
      station: 'Estación',
      pace: 'ritmo',
      watts: 'vatios',
      rate: 'paladas',
      rpm: 'rpm',
      heart: 'pulso',
      gap: 'diferencia',
    },
    en: {
      pairTitle: 'Pair this screen',
      pairHelp: 'In the app (Manage › Live › Screen) or the web panel (Live › Box screens), type this code.',
      pairExpires: 'The code changes in {time}',
      offline: 'No connection to the server · retrying',
      busy: 'Too many screens waiting · retrying',
      fullscreen: 'Full screen',
      free: 'Each one when they like',
      together: 'Everybody at once',
      heats: 'By heats',
      inLive: '{n} in the live session',
      heatOf: 'Heat {n} of {m}',
      waiting: 'Waiting for the start',
      preparing: 'Preparing the monitors',
      countdown: 'Ready…',
      racing: 'Racing',
      heatDone: 'Heat over',
      closed: 'Live session closed',
      go: 'GO!',
      now: 'Right now',
      nobodyNow: 'Nobody training right now · join from Home in the app',
      noAthletes: 'Waiting for athletes · join from Home in the app',
      ranking: 'WOD ranking',
      overall: 'Overall ranking',
      rx: 'RX',
      scaled: 'Scaled',
      women: 'Women',
      men: 'Men',
      hidden: 'The ranking will show when the WOD closes',
      noResults: 'No results yet',
      lastHeat: 'Heat {n} result',
      lastRound: 'Heat result',
      nextHeat: 'Next: heat {n}',
      noNext: 'No heats left',
      podium: 'Podium',
      general: 'Overall',
      noSignal: 'no signal',
      falseStart: 'false start',
      rateCap: 'rate cap',
      ready: 'ready',
      notReady: 'preparing',
      connecting: 'connecting machine',
      finished: 'finish',
      segment: 'Piece {i}/{n}',
      segShort: '{n} pcs',
      sexF: 'F',
      sexM: 'M',
      row: 'Row',
      ski: 'SkiErg',
      bike: 'Bike',
      station: 'Station',
      pace: 'pace',
      watts: 'watts',
      rate: 'spm',
      rpm: 'rpm',
      heart: 'heart',
      gap: 'gap',
    },
    ca: {
      pairTitle: 'Aparella aquesta pantalla',
      pairHelp: "A l'app (Gestió › Directe › Pantalla) o al panell web (Directe › Pantalles del box), escriu aquest codi.",
      pairExpires: 'El codi canvia en {time}',
      offline: 'Sense connexió amb el servidor · reintentant',
      busy: 'Massa pantalles esperant · reintentant',
      fullscreen: 'Pantalla completa',
      free: 'Cadascú quan vol',
      together: 'Tots alhora',
      heats: 'Per sortides',
      inLive: '{n} al directe',
      heatOf: 'Sortida {n} de {m}',
      waiting: 'Esperant la sortida',
      preparing: 'Preparant els monitors',
      countdown: 'Atents…',
      racing: 'En cursa',
      heatDone: 'Sortida acabada',
      closed: 'Directe tancat',
      go: 'JA!',
      now: 'Ara mateix',
      nobodyNow: "Ningú entrenant ara · uneix-t'hi des d'Inici a l'app",
      noAthletes: "Esperant atletes · uneix-t'hi des d'Inici a l'app",
      ranking: 'Classificació del WOD',
      overall: 'Classificació conjunta',
      rx: 'RX',
      scaled: 'Escalat',
      women: 'Dones',
      men: 'Homes',
      hidden: 'La classificació es veurà en tancar el WOD',
      noResults: 'Encara no hi ha resultats',
      lastHeat: 'Resultat de la sortida {n}',
      lastRound: 'Resultat de la sortida',
      nextHeat: 'Següent: sortida {n}',
      noNext: 'No queden sortides',
      podium: 'Podi',
      general: 'General',
      noSignal: 'sense senyal',
      falseStart: 'sortida nul·la',
      rateCap: 'topall de palades',
      ready: 'a punt',
      notReady: 'preparant',
      connecting: 'connectant màquina',
      finished: 'meta',
      segment: 'Tram {i}/{n}',
      segShort: '{n} tr.',
      sexF: 'D',
      sexM: 'H',
      row: 'Rem',
      ski: 'SkiErg',
      bike: 'Bike',
      station: 'Estació',
      pace: 'ritme',
      watts: 'watts',
      rate: 'palades',
      rpm: 'rpm',
      heart: 'pols',
      gap: 'diferència',
    },
    fr: {
      pairTitle: 'Associez cet écran',
      pairHelp: "Dans l'app (Gestion › Direct › Écran) ou le panneau web (Direct › Écrans du box), saisissez ce code.",
      pairExpires: 'Le code change dans {time}',
      offline: 'Pas de connexion au serveur · nouvel essai',
      busy: "Trop d'écrans en attente · nouvel essai",
      fullscreen: 'Plein écran',
      free: 'Chacun quand il veut',
      together: 'Tous en même temps',
      heats: 'Par séries',
      inLive: '{n} dans le direct',
      heatOf: 'Série {n} sur {m}',
      waiting: 'En attente du départ',
      preparing: 'Préparation des moniteurs',
      countdown: 'Attention…',
      racing: 'En course',
      heatDone: 'Série terminée',
      closed: 'Direct terminé',
      go: 'GO !',
      now: 'En ce moment',
      nobodyNow: "Personne ne s'entraîne · rejoignez depuis l'Accueil de l'app",
      noAthletes: "En attente d'athlètes · rejoignez depuis l'Accueil de l'app",
      ranking: 'Classement du WOD',
      overall: 'Classement général',
      rx: 'RX',
      scaled: 'Adapté',
      women: 'Femmes',
      men: 'Hommes',
      hidden: 'Le classement sera visible à la fermeture du WOD',
      noResults: 'Pas encore de résultats',
      lastHeat: 'Résultat de la série {n}',
      lastRound: 'Résultat de la série',
      nextHeat: 'Suivante : série {n}',
      noNext: 'Plus de séries',
      podium: 'Podium',
      general: 'Général',
      noSignal: 'sans signal',
      falseStart: 'faux départ',
      rateCap: 'cadence max',
      ready: 'prêt',
      notReady: 'préparation',
      connecting: 'connexion machine',
      finished: 'arrivée',
      segment: 'Bloc {i}/{n}',
      segShort: '{n} bl.',
      sexF: 'F',
      sexM: 'H',
      row: 'Rameur',
      ski: 'SkiErg',
      bike: 'Bike',
      station: 'Atelier',
      pace: 'allure',
      watts: 'watts',
      rate: 'cadence',
      rpm: 'tr/min',
      heart: 'cardio',
      gap: 'écart',
    },
  };

  // The browser's language, or the one in the address (/tv?lang=es) for a TV set up in another language.
  const asked = new URLSearchParams(window.location.search).get('lang');
  const lang = [asked, ...(navigator.languages || [navigator.language || 'es'])]
    .filter(Boolean)
    .map((code) => String(code).slice(0, 2).toLowerCase())
    .find((code) => TEXTS[code]) || 'es';
  const TEXT = TEXTS[lang];
  const t = (key, values) => String(TEXT[key] ?? TEXTS.es[key] ?? key).replace(/\{(\w+)\}/g, (_, name) => (values && values[name] !== undefined ? String(values[name]) : ''));
  document.documentElement.lang = lang;

  const $ = (id) => document.getElementById(id);
  const stage = $('stage');
  const wodEl = $('wod');
  const subEl = $('sub');
  const clockEl = $('clock');
  const countdownEl = $('countdown');
  const statusEl = $('status');
  const fullscreenButton = $('fullscreen');

  let token = readToken();
  let offset = 0;
  let live = null;
  let pairing = null;
  let failures = 0;
  let layoutKey = '';
  let goUntil = 0;
  let lastCountdownStart = null;

  // ---------- small helpers ----------

  function readToken() {
    try { return window.localStorage.getItem(TOKEN_KEY); } catch { return null; }
  }

  function saveToken(value) {
    token = value;
    try {
      if (value) window.localStorage.setItem(TOKEN_KEY, value); else window.localStorage.removeItem(TOKEN_KEY);
    } catch { /* a private window keeps the token only in memory */ }
  }

  function el(tag, className, text) {
    const node = document.createElement(tag);
    if (className) node.className = className;
    if (text !== undefined && text !== null) node.textContent = String(text);
    return node;
  }

  function clear(node) {
    while (node.firstChild) node.removeChild(node.firstChild);
  }

  function serverNow() {
    return Date.now() + offset;
  }

  function pad(value, size) {
    return String(value).padStart(size, '0');
  }

  function time(ms, tenths) {
    const total = Math.max(0, Math.round(ms));
    const hours = Math.floor(total / 3600000);
    const minutes = Math.floor((total % 3600000) / 60000);
    const seconds = Math.floor((total % 60000) / 1000);
    const tenth = Math.floor((total % 1000) / 100);
    const base = hours > 0 ? `${hours}:${pad(minutes, 2)}:${pad(seconds, 2)}` : `${minutes}:${pad(seconds, 2)}`;
    return tenths && hours === 0 ? `${base}.${tenth}` : base;
  }

  function number(value) {
    return Number(value || 0).toLocaleString(lang);
  }

  function machineColor(machine) {
    return machine === 'row' || machine === 'ski' || machine === 'bike' ? `var(--${machine})` : 'var(--station)';
  }

  function machineName(machine) {
    return machine ? t(machine) : t('station');
  }

  function category(sex, ageGroup) {
    const letter = sex === 'female' ? t('sexF') : sex === 'male' ? t('sexM') : '';
    return [letter, ageGroup || ''].filter(Boolean).join(' ');
  }

  function work(athlete) {
    if (athlete.meters > 0 || athlete.calories === 0) return { value: number(athlete.meters), unit: 'm' };
    return { value: number(athlete.calories), unit: 'cal' };
  }

  function paceText(athlete) {
    if (!athlete.paceMs) return '—';
    return time(athlete.paceMs, true);
  }

  function paceUnit(athlete) {
    return athlete.machine === 'bike' ? '/1000 m' : '/500 m';
  }

  function score(row, segments) {
    if (row.isFinished) return { main: time(row.totalTimeMs, true), note: row.totalMeters > 0 ? `${number(row.totalMeters)} m` : '' };
    const done = t('segShort', { n: `${row.completedSegments}/${segments}` });
    return { main: row.partialWork > 0 ? `${done} +${number(row.partialWork)}` : done, note: row.totalMeters > 0 ? `${number(row.totalMeters)} m` : '' };
  }

  function setStatus(text, bad) {
    statusEl.textContent = text || '';
    statusEl.classList.toggle('bad', Boolean(bad));
  }

  // ---------- talking to the server ----------

  async function startPairing() {
    const response = await fetch('/v1/tv', { method: 'POST', cache: 'no-store', credentials: 'omit' });
    if (response.status === 429 || response.status === 503) {
      setStatus(t('busy'), true);
      return 15000;
    }

    if (!response.ok) throw new Error(`pairing ${response.status}`);
    const started = await response.json();
    saveToken(started.token);
    pairing = { code: started.code, expiresAt: Date.parse(started.expiresAt) };
    live = null;
    renderPairing();
    return WAIT_POLL_MS;
  }

  async function poll() {
    const sentAt = Date.now();
    const response = await fetch('/v1/tv', { cache: 'no-store', credentials: 'omit', headers: { 'X-Screen-Token': token } });
    const receivedAt = Date.now();
    if (response.status === 404) {
      saveToken(null);
      pairing = null;
      live = null;
      return 100;
    }

    if (response.status === 429) return 5000;
    if (!response.ok) throw new Error(`screen ${response.status}`);
    const state = await response.json();
    if (state.paired && state.live) {
      offset = Date.parse(state.live.serverNow) - (sentAt + receivedAt) / 2;
      live = state.live;
      pairing = null;
      render();
      return POLL_MS;
    }

    pairing = { code: state.code, expiresAt: Date.parse(state.codeExpiresAt) };
    live = null;
    renderPairing();
    return WAIT_POLL_MS;
  }

  async function tick() {
    let delay = POLL_MS;
    try {
      delay = token ? await poll() : await startPairing();
      failures = 0;
      if (statusEl.classList.contains('bad') && delay < 15000) setStatus('');
    } catch {
      failures += 1;
      setStatus(t('offline'), true);
      delay = Math.min(10000, 1000 * failures);
    }

    window.setTimeout(tick, delay);
  }

  // ---------- the bar and the clock ----------

  function phaseText(snapshot) {
    return t({
      waiting: 'waiting', preparing: 'preparing', countdown: 'countdown', racing: 'racing', heat_done: 'heatDone', closed: 'closed',
    }[snapshot.phase] || 'waiting');
  }

  function renderBar(snapshot) {
    wodEl.textContent = snapshot.wod.title;
    let sub;
    if (snapshot.phase === 'closed') sub = t('closed');
    else if (snapshot.mode === 'free') sub = `${t('free')} · ${t('inLive', { n: snapshot.participants })}`;
    else if (snapshot.mode === 'heats') sub = `${t('heatOf', { n: snapshot.currentHeat, m: snapshot.heatCount })} · ${phaseText(snapshot)}`;
    else sub = `${t('together')} · ${phaseText(snapshot)}`;
    subEl.textContent = sub;
  }

  function frame() {
    const now = serverNow();
    if (live && live.startsAt && (live.phase === 'countdown' || live.phase === 'racing')) {
      const startsAt = Date.parse(live.startsAt);
      if (lastCountdownStart !== live.startsAt) {
        lastCountdownStart = live.startsAt;
        goUntil = 0;
      }

      const left = startsAt - now;
      if (left > 0) {
        countdownEl.hidden = false;
        countdownEl.classList.remove('go');
        countdownEl.textContent = String(Math.ceil(left / 1000));
        clockEl.textContent = '0:00';
      } else {
        // «GO!» only right at the start, not when the screen opens in the middle of a race.
        if (goUntil === 0) goUntil = now - startsAt < GO_MS ? Date.now() + GO_MS - (now - startsAt) : -1;
        const showGo = Date.now() < goUntil;
        countdownEl.hidden = !showGo;
        if (showGo) {
          countdownEl.classList.add('go');
          countdownEl.textContent = t('go');
        }

        clockEl.textContent = time(now - startsAt, false);
      }
    } else {
      countdownEl.hidden = true;
      const date = new Date(now);
      clockEl.textContent = live || pairing ? `${pad(date.getHours(), 2)}:${pad(date.getMinutes(), 2)}` : '';
    }

    if (pairing) {
      const expires = stage.querySelector('.pair-expires');
      if (expires) expires.textContent = t('pairExpires', { time: time(Math.max(0, pairing.expiresAt - Date.now()), false) });
    }

    window.requestAnimationFrame(frame);
  }

  // ---------- views ----------

  function renderPairing() {
    wodEl.textContent = '';
    subEl.textContent = '';
    if (layoutKey === `pair:${pairing.code}`) return;
    layoutKey = `pair:${pairing.code}`;
    clear(stage);
    const box = el('section', 'pair');
    box.append(el('div', 'pair-title', t('pairTitle')));
    const code = el('div', 'pair-code');
    const half = Math.ceil(pairing.code.length / 2);
    code.append(document.createTextNode(pairing.code.slice(0, half)), el('span', 'dash', '-'), document.createTextNode(pairing.code.slice(half)));
    box.append(code, el('div', 'pair-help', t('pairHelp')), el('div', 'pair-expires', ''));
    stage.append(box);
  }

  function render() {
    renderBar(live);
    switch (live.view) {
      case 'race': renderRace(live); break;
      case 'cards': renderCards(live); break;
      case 'between': renderBetween(live); break;
      case 'podium': renderPodium(live); break;
      default: renderDay(live); break;
    }
  }

  function swap(key, build) {
    if (layoutKey === key) return false;
    layoutKey = key;
    clear(stage);
    stage.append(build());
    return true;
  }

  // The ranking, Rx split by sex when both are there, and scaled apart: as many columns as fit.
  function rankingColumns(snapshot, title) {
    if (snapshot.rankingHidden) return [{ title, rows: null, note: t('hidden') }];
    const rx = snapshot.ranking.filter((row) => !row.scaled);
    const scaled = snapshot.ranking.filter((row) => row.scaled);
    const columns = [];
    const women = rx.filter((row) => row.sex === 'female');
    const men = rx.filter((row) => row.sex === 'male');
    if (women.length > 0 && men.length > 0 && women.length + men.length === rx.length) {
      // Each column already says the sex: only the age group is left to show.
      columns.push({ title: `${t('rx')} · ${t('women')}`, rows: women, relative: true, ageOnly: true }, { title: `${t('rx')} · ${t('men')}`, rows: men, relative: true, ageOnly: true });
    } else {
      columns.push({ title: scaled.length > 0 ? t('rx') : title, rows: rx });
    }

    if (scaled.length > 0) columns.push({ title: t('scaled'), rows: scaled, relative: true });
    return columns;
  }

  function rankingPanel(column, segments, limit) {
    const panel = el('section', 'panel');
    const head = el('div', 'panel-title');
    head.append(el('strong', null, column.title));
    panel.append(head);
    if (!column.rows) {
      panel.append(el('div', 'empty', column.note));
      return panel;
    }

    if (column.rows.length === 0) {
      panel.append(el('div', 'empty', t('noResults')));
      return panel;
    }

    const list = el('ol', 'rank-list');
    let shown = 0;
    let previous = null;
    column.rows.slice(0, limit).forEach((row, index) => {
      // Within a column cut out of the whole ranking, the positions start again at 1 (ties share one).
      const position = column.relative
        ? (previous && previous.isFinished === row.isFinished && previous.totalTimeMs === row.totalTimeMs && previous.completedSegments === row.completedSegments && previous.partialWork === row.partialWork ? shown : index + 1)
        : row.position;
      shown = position;
      previous = row;
      const item = el('li', `rank-row${position <= 3 ? ' top' : ''}`);
      const name = el('div', 'rank-name', row.name);
      const group = column.grouped ? '' : column.ageOnly ? row.ageGroup || '' : category(row.sex, row.ageGroup);
      if (group) name.append(el('span', 'rank-cat', group));
      const result = score(row, segments);
      const scoreNode = el('div', 'rank-score', result.main);
      if (result.note) scoreNode.append(el('small', null, result.note));
      item.append(el('div', 'rank-pos', position), name, scoreNode);
      list.append(item);
    });
    panel.append(list);
    return panel;
  }

  function rankingGrid(snapshot, title, limit) {
    const grid = el('div', 'ranking');
    rankingColumns(snapshot, title).slice(0, 3).forEach((column) => grid.append(rankingPanel(column, snapshot.wod.segments, limit)));
    return grid;
  }

  function where(athlete) {
    if (!athlete.machine && athlete.station) return athlete.station;
    const parts = [machineName(athlete.machine)];
    if (athlete.segmentCount > 1) parts.push(t('segment', { i: athlete.segmentIndex + 1, n: athlete.segmentCount }));
    return parts.join(' · ');
  }

  function renderDay(snapshot) {
    layoutKey = '';
    clear(stage);
    const day = el('div', 'day');
    day.append(rankingGrid(snapshot, t('ranking'), 14));
    const strip = el('section', 'strip');
    const title = el('div', 'strip-title');
    title.append(el('span', 'dot'), el('span', null, t('now')));
    strip.append(title);
    if (snapshot.athletes.length === 0) {
      strip.append(el('div', 'empty', t('nobodyNow')));
    }

    snapshot.athletes.slice(0, 12).forEach((athlete) => {
      const card = el('div', 'mini');
      card.style.setProperty('--machine', machineColor(athlete.machine));
      card.append(el('div', 'mini-name', athlete.name), el('div', 'mini-line', where(athlete)));
      if (athlete.finished) {
        card.append(el('div', 'mini-big', `${t('finished')} ${time(athlete.elapsedMs, true)}`));
      } else {
        const amount = work(athlete);
        card.append(el('div', 'mini-big', `${amount.value} ${amount.unit}`), el('div', 'mini-line', `${paceText(athlete)} ${paceUnit(athlete)}${athlete.signal ? '' : ` · ${t('noSignal')}`}`));
      }

      strip.append(card);
    });
    day.append(strip);
    stage.append(day);
  }

  function columnsFor(count) {
    if (count <= 4) return 2;
    if (count <= 9) return 3;
    if (count <= 16) return 4;
    if (count <= 20) return 5;
    return 6;
  }

  function stat(value, label, className) {
    const node = el('div', `stat${className ? ` ${className}` : ''}`);
    node.append(el('b', null, value), el('span', null, label));
    return node;
  }

  function renderCards(snapshot) {
    layoutKey = '';
    clear(stage);
    const grid = el('div', 'cards');
    grid.style.setProperty('--cols', String(columnsFor(snapshot.athletes.length)));
    if (snapshot.athletes.length === 0) {
      grid.append(el('div', 'empty', t('noAthletes')));
    }

    snapshot.athletes.forEach((athlete) => {
      const card = el('article', `card${athlete.overRateCap ? ' cap' : ''}${athlete.signal || !athlete.started ? '' : ' lost'}`);
      card.style.setProperty('--machine', machineColor(athlete.machine));
      const head = el('div', 'card-head');
      head.append(el('div', 'card-name', athlete.name));
      if (athlete.position > 0) head.append(el('div', 'card-pos', athlete.position));
      const flags = el('div', 'card-where', where(athlete));
      if (athlete.falseStart) flags.append(document.createTextNode(' '), el('span', 'flag', t('falseStart')));
      if (athlete.overRateCap) flags.append(document.createTextNode(' '), el('span', 'flag', t('rateCap')));
      if (!athlete.signal && athlete.started) flags.append(document.createTextNode(' '), el('span', 'flag soft', t('noSignal')));
      if (!athlete.started && snapshot.phase === 'preparing') flags.append(document.createTextNode(' '), el('span', athlete.ready ? 'flag ok' : 'flag soft', athlete.ready ? t('ready') : t('notReady')));
      const amount = work(athlete);
      const big = el('div', 'card-work', athlete.finished ? time(athlete.elapsedMs, true) : amount.value);
      if (!athlete.finished) big.append(el('small', null, amount.unit));
      const stats = el('div', 'card-stats');
      const heart = stat(athlete.heartRate ? String(athlete.heartRate) : '—', t('heart'), 'zone');
      if (athlete.heartZone) heart.style.setProperty('--zone', `var(--z${athlete.heartZone})`);
      stats.append(
        stat(paceText(athlete), t('pace')),
        stat(athlete.watts ? String(athlete.watts) : '—', t('watts')),
        stat(athlete.strokeRate ? String(athlete.strokeRate) : '—', athlete.machine === 'bike' ? t('rpm') : t('rate')),
        heart,
      );
      const progress = el('div', 'bar-progress');
      const fill = el('i');
      fill.style.transform = `scaleX(${Math.max(0, Math.min(1, athlete.progress))})`;
      progress.append(fill);
      card.append(head, flags, big, stats, progress);
      grid.append(card);
    });
    stage.append(grid);
  }

  // ---------- the course: each piece of the WOD is a stretch of the lane, on its own surface ----------

  const SVG = 'http://www.w3.org/2000/svg';
  const MOVING_FOR = 2500;
  const motions = new Map();
  const pictograms = new Map();
  const stillMotion = window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches;
  let movesLoaded = false;

  // The poses of the movements' pictograms (moves.js draws them); until they come, a plain figure stands in.
  async function loadMoves() {
    if (!window.SplitboxMoves) return;
    try {
      const response = await fetch('/tv/moves.json', { cache: 'no-cache', credentials: 'omit' });
      if (!response.ok) return;
      window.SplitboxMoves.load(await response.json());
      movesLoaded = true;
    } catch {
      // Without them the screen shows the plain figure; nothing else depends on it.
    }
  }

  function svgEl(tag, attributes, className) {
    const node = document.createElementNS(SVG, tag);
    Object.entries(attributes || {}).forEach(([name, value]) => node.setAttribute(name, String(value)));
    if (className) node.setAttribute('class', className);
    return node;
  }

  function line(x1, y1, x2, y2, className) {
    return svgEl('line', { x1, y1, x2, y2 }, className);
  }

  // What the athlete is doing on a piece: a machine, running, or a station off the machines.
  function kindOf(machine, movement) {
    if (machine === 'row' || machine === 'ski' || machine === 'bike') return machine;
    if (movement === 'air_bike') return 'bike';
    if (movement === 'run' || movement === 'shuttle_run') return 'run';
    return 'station';
  }

  // The figure of a lane: a machine's own drawing, or the pictogram of the movement (the runner for a run, a figure
  // that just works for a movement without one).
  function lookOf(kind, movement) {
    if (kind === 'row' || kind === 'ski' || kind === 'bike') return kind;
    const move = movesLoaded ? window.SplitboxMoves.of(kind === 'run' ? movement || 'run' : movement) : null;
    return move ? `move:${move}` : kind;
  }

  function surfaceOf(kind) {
    return { row: 'water', ski: 'snow', bike: 'road', run: 'track' }[kind] || 'floor';
  }

  // A small figure per activity, drawn and moved by the style sheet: the rower pulls, the skier poles, the bike
  // pedals at the athlete's real rate; the runner runs and a station figure works.
  function figure(kind) {
    const svg = svgEl('svg', { viewBox: '0 0 80 40', 'aria-hidden': 'true' }, `figure figure-${kind}`);
    if (kind === 'row') {
      svg.append(
        svgEl('path', { d: 'M3 20 C 16 11, 52 11, 77 20 C 52 29, 16 29, 3 20 Z' }, 'hull'),
        svgEl('g', {}, 'oars'),
        svgEl('g', {}, 'body'));
      svg.querySelector('.oars').append(line(36, 2, 36, 38, 'oar'), svgEl('rect', { x: 31, y: 0, width: 10, height: 5, rx: 2 }, 'blade'), svgEl('rect', { x: 31, y: 35, width: 10, height: 5, rx: 2 }, 'blade'));
      svg.querySelector('.body').append(svgEl('ellipse', { cx: 44, cy: 20, rx: 7, ry: 5 }, 'torso'), svgEl('circle', { cx: 52, cy: 20, r: 4 }, 'head'));
    } else if (kind === 'ski') {
      svg.append(line(18, 36, 66, 36, 'ski'), svgEl('g', {}, 'poles'), svgEl('g', {}, 'person'));
      svg.querySelector('.person').append(line(40, 34, 40, 14, 'limb'), svgEl('circle', { cx: 40, cy: 8, r: 5 }, 'head'));
      svg.querySelector('.poles').append(line(40, 16, 54, 34, 'pole'), line(40, 16, 52, 30, 'limb'));
    } else if (kind === 'bike') {
      svg.append(
        svgEl('g', {}, 'wheel wheel-back'), svgEl('g', {}, 'wheel wheel-front'),
        line(22, 28, 38, 28, 'frame'), line(38, 28, 54, 28, 'frame'), line(30, 16, 38, 28, 'frame'), line(30, 16, 48, 14, 'frame'), line(48, 14, 54, 28, 'frame'),
        svgEl('g', {}, 'crank'),
        line(32, 14, 40, 6, 'limb'), line(40, 6, 48, 12, 'limb'), svgEl('circle', { cx: 42, cy: 3, r: 3.5 }, 'head'));
      ['.wheel-back', '.wheel-front'].forEach((selector, index) => {
        const cx = index === 0 ? 22 : 56;
        svg.querySelector(selector).append(svgEl('circle', { cx, cy: 28, r: 9 }, 'tyre'), line(cx - 8, 28, cx + 8, 28, 'spoke'), line(cx, 20, cx, 36, 'spoke'));
      });
      svg.querySelector('.crank').append(line(32, 28, 44, 28, 'pedal'));
    } else if (kind === 'run') {
      svg.append(svgEl('g', {}, 'leg leg-a'), svgEl('g', {}, 'leg leg-b'), line(40, 22, 44, 10, 'limb'), svgEl('circle', { cx: 46, cy: 5, r: 4.5 }, 'head'), svgEl('g', {}, 'arm arm-a'), svgEl('g', {}, 'arm arm-b'));
      svg.querySelectorAll('.leg').forEach((leg) => leg.append(line(40, 22, 40, 37, 'limb')));
      svg.querySelectorAll('.arm').forEach((arm) => arm.append(line(43, 13, 43, 24, 'limb')));
    } else {
      svg.append(svgEl('g', {}, 'worker'));
      const worker = svg.querySelector('.worker');
      worker.append(line(34, 38, 40, 26, 'limb'), line(46, 38, 40, 26, 'limb'), line(40, 26, 40, 13, 'limb'), line(40, 15, 31, 7, 'limb'), line(40, 15, 49, 7, 'limb'), svgEl('circle', { cx: 40, cy: 8, r: 4.5 }, 'head'));
    }

    return svg;
  }

  // The pieces' shares of the lane by how long each usually takes; even the shortest station gets a visible stretch.
  function courseOf(snapshot) {
    const pieces = snapshot.wod.pieces || [];
    if (snapshot.wod.scoring !== 'for_time' || pieces.length === 0) return null;
    const minimum = 0.05;
    const total = pieces.reduce((sum, piece) => sum + piece.estimateMs, 0) || 1;
    let widths = pieces.map((piece) => Math.max(minimum, piece.estimateMs / total));
    const sum = widths.reduce((all, width) => all + width, 0);
    widths = widths.map((width) => width / sum);
    const starts = [];
    widths.reduce((at, width) => { starts.push(at); return at + width; }, 0);
    return { pieces, widths, starts };
  }

  // Where the athlete is now along the lane, from 0 to 1: their piece and its share, moved on between two answers
  // with their real speed on a machine (or the clock at a station against the clock), never past their piece.
  function along(model, now) {
    if (model.finished) return 1;
    if (!model.started) return 0;
    if (!model.course) return model.x;
    const piece = model.course.pieces[model.segment];
    if (!piece) return model.x;
    const share = Math.min(0.999, model.share + model.rate * Math.min(MOVING_FOR, now - model.at));
    return model.course.starts[model.segment] + model.course.widths[model.segment] * share;
  }

  function modelOf(athlete, snapshot, course, relative) {
    const piece = course ? course.pieces[athlete.segmentIndex] : null;
    let rate = 0;
    if (piece && athlete.started && !athlete.finished && athlete.segmentShare !== null && athlete.segmentShare !== undefined) {
      if (athlete.machine && athlete.paceMs && piece.target === 'meters' && piece.targetValue > 0) {
        rate = (athlete.machine === 'bike' ? 1000 : 500) / athlete.paceMs / piece.targetValue;
      } else if (piece.target === 'time' && piece.targetValue > 0) {
        rate = 1 / piece.targetValue;
      }
    }

    const hasShare = athlete.segmentShare !== null && athlete.segmentShare !== undefined;
    return {
      course: course && hasShare ? course : null,
      segment: athlete.segmentIndex,
      share: hasShare ? athlete.segmentShare : 0,
      rate: snapshot.phase === 'racing' || snapshot.mode === 'free' ? rate : 0,
      x: relative.get(athlete.lane) || 0,
      started: athlete.started,
      finished: athlete.finished,
      at: performance.now(),
    };
  }

  // Without a course (an AMRAP, a max of metres): how far each one is against the leader's work.
  function relativeOf(snapshot) {
    const athletes = snapshot.athletes;
    if (snapshot.wod.scoring === 'for_time') return new Map(athletes.map((athlete) => [athlete.lane, athlete.finished ? 1 : athlete.progress]));
    const most = Math.max(0, ...athletes.map((athlete) => athlete.meters || athlete.calories));
    const furthest = Math.max(0, ...athletes.map((athlete) => athlete.progress));
    return new Map(athletes.map((athlete) => [athlete.lane, most > 0 ? ((athlete.meters || athlete.calories) / most) * furthest : athlete.progress]));
  }

  // The lane: a start box the size of the figure, then the course (one stretch per piece, buoys between them, the
  // finish line at the end) with the figure on a rail over it.
  function trackOf(course) {
    const track = el('div', 'track');
    const stretch = el('div', 'course');
    if (course) {
      course.pieces.forEach((piece, index) => {
        const section = el('div', `section surface-${surfaceOf(kindOf(piece.machine, piece.movement))}`);
        section.style.left = `${(course.starts[index] * 100).toFixed(3)}%`;
        section.style.width = `${(course.widths[index] * 100).toFixed(3)}%`;
        stretch.append(section);
        if (index > 0) {
          const buoy = el('div', 'buoy');
          buoy.style.left = `${(course.starts[index] * 100).toFixed(3)}%`;
          stretch.append(buoy);
        }
      });
    } else {
      stretch.append(el('div', 'section whole surface-floor'));
    }

    const rail = el('div', 'rail');
    rail.append(el('div', 'wake'), el('div', 'racer'));
    stretch.append(rail);
    track.append(el('div', 'start'), stretch);
    return track;
  }

  function moveRacers() {
    const now = performance.now();
    motions.forEach((model, lane) => {
      const node = stage.querySelector(`.lane[data-lane="${lane}"]`);
      if (!node) return;
      const x = Math.max(0, Math.min(1, along(model, now)));
      node.querySelector('.racer').style.transform = `translateX(${(x * 100).toFixed(3)}%)`;
      node.querySelector('.wake').style.transform = `scaleX(${x.toFixed(4)})`;
    });

    // Each pictogram goes round its movement at its own tempo, out of step with the others; a still one rests.
    pictograms.forEach((pictogram, lane) => {
      if (!pictogram.svg.isConnected) {
        pictograms.delete(lane);
        return;
      }

      if (pictogram.still || stillMotion) {
        if (!pictogram.resting) pictogram.paint(pictogram.rest);
        pictogram.resting = true;
        return;
      }

      pictogram.resting = false;
      pictogram.paint(now / pictogram.beat + pictogram.offset);
    });
    window.requestAnimationFrame(moveRacers);
  }

  function renderRace(snapshot) {
    const lanes = [...snapshot.athletes].sort((left, right) => left.lane - right.lane);
    const course = courseOf(snapshot);
    const shape = course ? course.pieces.map((piece) => `${piece.machine}/${piece.movement}/${piece.estimateMs}`).join(',') : 'free';
    const key = `race:${snapshot.id}:${snapshot.currentHeat}:${shape}:${lanes.map((athlete) => athlete.name).join('|')}`;
    if (lanes.length === 0) {
      layoutKey = '';
      motions.clear();
      pictograms.clear();
      clear(stage);
      stage.append(el('div', 'empty', t('noAthletes')));
      return;
    }

    if (swap(key, () => {
      const race = el('div', 'race');
      race.style.setProperty('--lanes', String(lanes.length));
      lanes.forEach((athlete) => {
        const lane = el('div', 'lane');
        lane.dataset.lane = String(athlete.lane);
        const who = el('div', 'lane-who');
        who.append(el('div', 'lane-name', athlete.name), el('div', 'lane-note'));
        const pace = el('div', 'lane-pace');
        pace.append(el('span', 'value'), el('small', null, ''));
        const gap = el('div', 'lane-gap');
        gap.append(el('span', 'value'), el('small', null, ''));
        lane.append(el('div', 'lane-number', athlete.lane), who, trackOf(course), el('div', 'lane-pos'), pace, gap);
        race.append(lane);
      });
      return race;
    })) {
      motions.clear();
      pictograms.clear();
    }

    const relative = relativeOf(snapshot);
    lanes.forEach((athlete) => {
      const lane = stage.querySelector(`.lane[data-lane="${athlete.lane}"]`);
      if (!lane) return;
      const pieces = snapshot.wod.pieces || [];
      const piece = pieces.length > 0 ? pieces[Math.max(0, Math.min(athlete.segmentIndex, pieces.length - 1))] : null;
      const onPiece = athlete.started && !athlete.finished;
      const kind = onPiece ? kindOf(athlete.machine, athlete.machine ? null : piece && piece.movement) : kindOf(piece ? piece.machine : athlete.machine, piece && piece.movement);
      const movement = (onPiece && athlete.machine) || !piece ? null : piece.movement;
      lane.style.setProperty('--machine', machineColor(athlete.machine || (piece && piece.machine)));
      lane.classList.toggle('false', athlete.falseStart);
      lane.classList.toggle('lost', athlete.started && !athlete.signal);
      if (!course) lane.querySelector('.section').className = `section whole surface-${surfaceOf(kind)}`;

      // The figure changes with the activity; it moves at the athlete's own rate, and stands still until they start.
      const racer = lane.querySelector('.racer');
      const look = lookOf(kind, movement);
      if (racer.dataset.look !== look) {
        clear(racer);
        pictograms.delete(athlete.lane);
        const pictogram = look.startsWith('move:') ? window.SplitboxMoves.figure(look.slice(5)) : null;
        if (pictogram) {
          racer.append(pictogram.svg);
          pictograms.set(athlete.lane, { ...pictogram, offset: Math.random(), still: true, resting: false });
        } else {
          racer.append(figure(kind));
        }
        racer.dataset.look = look;
      }

      const rate = athlete.strokeRate > 0 ? athlete.strokeRate : kind === 'run' ? 85 : kind === 'station' ? 38 : 0;
      const still = !athlete.started || athlete.finished || !athlete.signal || rate === 0;
      racer.style.setProperty('--beat', `${(60 / Math.max(10, rate)).toFixed(2)}s`);
      racer.classList.toggle('still', still);
      const pictogram = pictograms.get(athlete.lane);
      if (pictogram) pictogram.still = still;
      motions.set(athlete.lane, modelOf(athlete, snapshot, course, relative));

      const notes = [];
      if (athlete.falseStart) notes.push(t('falseStart'));
      if (athlete.overRateCap) notes.push(t('rateCap'));
      if (athlete.started && !athlete.signal) notes.push(t('noSignal'));
      if (!athlete.started && (snapshot.phase === 'preparing' || snapshot.phase === 'waiting')) notes.push(athlete.ready ? `✓ ${t('ready')}` : athlete.signal ? t('connecting') : t('notReady'));
      if (athlete.started && notes.length === 0) notes.push(where(athlete));
      if (notes.length === 0) notes.push(category(athlete.sex, athlete.ageGroup));
      lane.querySelector('.lane-note').textContent = notes.join(' · ');
      const position = lane.querySelector('.lane-pos');
      position.textContent = athlete.position > 0 ? String(athlete.position) : '';
      position.classList.toggle('first', athlete.position === 1);
      const pace = lane.querySelector('.lane-pace');
      pace.querySelector('.value').textContent = athlete.finished ? time(athlete.elapsedMs, true) : athlete.started && athlete.machine ? paceText(athlete) : '';
      pace.querySelector('small').textContent = athlete.finished ? t('finished') : athlete.started && athlete.machine ? paceUnit(athlete) : '';
      const gap = lane.querySelector('.lane-gap');
      let gapText = '';
      if (athlete.gapMs !== null && athlete.gapMs !== undefined) gapText = `+${(athlete.gapMs / 1000).toFixed(1)} s`;
      else if (athlete.gapMeters) gapText = `−${number(athlete.gapMeters)} m`;
      else if (athlete.started) gapText = `${work(athlete).value} ${work(athlete).unit}`;
      gap.querySelector('.value').textContent = gapText;
      gap.querySelector('small').textContent = athlete.gapMs !== null && athlete.gapMs !== undefined ? t('gap') : athlete.gapMeters ? t('gap') : '';
    });
  }

  function placesPanel(snapshot) {
    const panel = el('section', 'panel');
    const head = el('div', 'panel-title');
    const last = snapshot.lastHeat;
    head.append(el('strong', null, snapshot.mode === 'heats' && last ? t('lastHeat', { n: last.number }) : t('lastRound')));
    panel.append(head);
    if (!last || last.places.length === 0) {
      panel.append(el('div', 'empty', t('noResults')));
      return panel;
    }

    const list = el('ol', 'rank-list');
    last.places.forEach((place) => {
      const item = el('li', `rank-row${place.position > 0 && place.position <= 3 ? ' top' : ''}`);
      const name = el('div', 'rank-name', place.name);
      if (place.falseStart) name.append(document.createTextNode(' '), el('span', 'flag', t('falseStart')));
      const scoreNode = el('div', 'rank-score', place.finished ? time(place.elapsedMs, true) : '—');
      scoreNode.append(el('small', null, place.meters > 0 ? `${number(place.meters)} m` : place.calories > 0 ? `${number(place.calories)} cal` : ''));
      item.append(el('div', 'rank-pos', place.position > 0 ? place.position : '—'), name, scoreNode);
      list.append(item);
    });
    panel.append(list);
    return panel;
  }

  function nextPanel(snapshot) {
    const panel = el('section', 'panel');
    const head = el('div', 'panel-title');
    const next = snapshot.heats.find((heat) => heat.number === snapshot.currentHeat + 1);
    head.append(el('strong', null, next ? t('nextHeat', { n: next.number }) : t('noNext')));
    panel.append(head);
    if (!next) return panel;
    const list = el('ol', 'next-list');
    next.athletes.forEach((entry) => {
      const item = el('li', 'next-row');
      item.append(el('div', 'next-lane', entry.lane), el('div', 'rank-name', entry.name), el('div', 'rank-cat', category(entry.sex, entry.ageGroup)));
      list.append(item);
    });
    panel.append(list);
    return panel;
  }

  function renderBetween(snapshot) {
    layoutKey = '';
    clear(stage);
    const between = el('div', 'between');
    between.append(placesPanel(snapshot));
    if (snapshot.mode === 'heats') between.append(nextPanel(snapshot));
    const overall = rankingColumns(snapshot, t('overall'))[0];
    overall.title = t('overall');
    between.append(rankingPanel({ ...overall, rows: overall.rows ? snapshot.ranking.filter((row) => !row.scaled) : null }, snapshot.wod.segments, 14));
    if (snapshot.mode !== 'heats') between.style.setProperty('grid-template-columns', 'minmax(0, 1fr) minmax(0, 1fr)');
    stage.append(between);
  }

  function renderPodium(snapshot) {
    layoutKey = '';
    clear(stage);
    const podium = el('div', 'podium');
    const rx = snapshot.ranking.filter((row) => !row.scaled);
    const steps = el('section', 'steps');
    if (snapshot.rankingHidden) {
      podium.append(el('div', 'empty', t('hidden')));
      stage.append(podium);
      return;
    }

    rx.slice(0, 3).forEach((row, index) => {
      const step = el('div', `step p${index + 1}`);
      const result = score(row, snapshot.wod.segments);
      step.append(el('div', 'step-name', row.name), el('div', 'step-score', result.main));
      step.append(el('div', 'step-block', row.position));
      steps.append(step);
    });
    if (rx.length === 0) steps.append(el('div', 'empty', t('noResults')));
    podium.append(steps);

    const cats = el('section', 'cats');
    const groups = new Map();
    rx.forEach((row) => {
      const key = category(row.sex, row.ageGroup);
      if (!key) return;
      if (!groups.has(key)) groups.set(key, []);
      groups.get(key).push(row);
    });
    const scaled = snapshot.ranking.filter((row) => row.scaled);
    const entries = [...groups.entries()].sort(([left], [right]) => left.localeCompare(right, lang));
    if (scaled.length > 0) entries.push([t('scaled'), scaled]);
    entries.forEach(([title, rows]) => {
      cats.append(rankingPanel({ title, rows, relative: true, grouped: title !== t('scaled') }, snapshot.wod.segments, 3));
    });
    podium.append(cats);
    stage.append(podium);
    // A category that would only show in part is left out.
    window.requestAnimationFrame(() => {
      [...cats.children].forEach((panel) => {
        panel.hidden = panel.offsetTop + panel.offsetHeight > cats.offsetTop + cats.clientHeight + 1;
      });
    });
  }

  // ---------- full screen and an idle cursor ----------

  fullscreenButton.textContent = t('fullscreen');
  fullscreenButton.addEventListener('click', () => {
    const root = document.documentElement;
    if (root.requestFullscreen) root.requestFullscreen().catch(() => { /* the browser said no */ });
  });
  document.addEventListener('fullscreenchange', () => {
    fullscreenButton.hidden = Boolean(document.fullscreenElement);
  });

  let idleTimer = 0;
  document.addEventListener('mousemove', () => {
    document.body.classList.remove('idle');
    window.clearTimeout(idleTimer);
    idleTimer = window.setTimeout(() => document.body.classList.add('idle'), 3000);
  });

  window.requestAnimationFrame(frame);
  window.requestAnimationFrame(moveRacers);
  // The poses come on their own: the next answer from the server draws the pictograms once they are in.
  loadMoves();
  tick();
})();
