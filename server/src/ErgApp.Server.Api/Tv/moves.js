// Splitbox · animated pictograms of the movements off the machines, for the box's screen.
// A stick figure seen from the side, facing where the race goes. Each movement is a few poses (the angles of the torso
// and of each limb at a moment of the movement) and the figure moves between them; its kit (bar, kettlebell, ball,
// sled, rope) follows the hands. The poses live in moves.json, so the phone can draw the same figures one day.
(() => {
  'use strict';

  const SVG = 'http://www.w3.org/2000/svg';
  const GROUND = 38;
  const CENTRE = 40;
  // A figure small enough that a bar overhead, a jump onto a box or a hang from the rig stay inside its 80×40 box.
  const BONES = { thigh: 7.1, shin: 7.1, torso: 8.8, neck: 1.3, head: 3, upper: 5.4, fore: 5.2 };

  // Angles are directions on the screen in degrees: 0 forward (where the race goes), 90 down, -90 up, 180 back. They
  // are moved between poses as they are written, so a pose says which way round a limb goes (92 to -90 swings the arm
  // up in front; 92 to 200 swings it up behind).
  const STANDING = { x: 0, lift: 0, t: -90, l1: [90, 90], l2: [92, 92], a1: [96, 84], a2: [98, 86] };

  let definitions = {};
  let aliases = {};

  function toward(from, angle, length) {
    const radians = (angle * Math.PI) / 180;
    return [from[0] + Math.cos(radians) * length, from[1] + Math.sin(radians) * length];
  }

  // Where every joint is for a pose, from the pelvis at (0, 0).
  function skeleton(pose, scale) {
    const pelvis = [0, 0];
    const neck = toward(pelvis, pose.t, BONES.torso * scale);
    const head = toward(neck, pose.t, (BONES.neck + BONES.head) * scale);
    const knee1 = toward(pelvis, pose.l1[0], BONES.thigh * scale);
    const knee2 = toward(pelvis, pose.l2[0], BONES.thigh * scale);
    const elbow1 = toward(neck, pose.a1[0], BONES.upper * scale);
    const elbow2 = toward(neck, pose.a2[0], BONES.upper * scale);
    return {
      pelvis, neck, head, knee1, knee2, elbow1, elbow2,
      foot1: toward(knee1, pose.l1[1], BONES.shin * scale),
      foot2: toward(knee2, pose.l2[1], BONES.shin * scale),
      hand1: toward(elbow1, pose.a1[1], BONES.fore * scale),
      hand2: toward(elbow2, pose.a2[1], BONES.fore * scale),
    };
  }

  const BODY = ['pelvis', 'neck', 'knee1', 'knee2', 'foot1', 'foot2', 'elbow1', 'elbow2', 'hand1', 'hand2'];

  function shift(points, dx, dy) {
    const moved = {};
    Object.entries(points).forEach(([name, point]) => { moved[name] = [point[0] + dx, point[1] + dy]; });
    return moved;
  }

  // A pose on the floor: its lowest point on the ground (lifted in a jump), or its hands on the bar when hanging.
  function place(pose, definition) {
    const scale = definition.scale || 1;
    const points = skeleton(pose, scale);
    const dx = CENTRE + pose.x;
    if (definition.hang !== undefined) {
      const top = Math.min(points.hand1[1], points.hand2[1]);
      return shift(points, dx, definition.hang - top);
    }

    const lowest = Math.max(...BODY.map((name) => points[name][1]), points.head[1] + BONES.head * scale);
    return shift(points, dx, GROUND - pose.lift - lowest);
  }

  function rotated(pose, degrees) {
    const turn = (pair) => [pair[0] + degrees, pair[1] + degrees];
    return { ...pose, t: pose.t + degrees, l1: turn(pose.l1), l2: turn(pose.l2), a1: turn(pose.a1), a2: turn(pose.a2) };
  }

  // Hands and feet on the floor (a plank, a push-up): the whole body turns about its feet until the hands touch down.
  function planted(pose, scale) {
    const gap = (degrees) => {
      const points = skeleton(rotated(pose, degrees), scale);
      const feet = Math.max(points.foot1[1], points.foot2[1]);
      return Math.max(points.hand1[1], points.hand2[1]) - feet;
    };
    let low = -80;
    let high = 80;
    if (Math.sign(gap(low)) === Math.sign(gap(high))) return pose;
    for (let step = 0; step < 40; step += 1) {
      const middle = (low + high) / 2;
      if (Math.sign(gap(middle)) === Math.sign(gap(low))) low = middle; else high = middle;
    }
    return rotated(pose, (low + high) / 2);
  }

  // Each key says only what changes from the one before; a jump and a ball in the air last that key only.
  function merged(previous, key) {
    const pose = { ...previous, lift: 0, ball: undefined, ...key };
    if (key.l) { pose.l1 = key.l1 || key.l; pose.l2 = key.l2 || [key.l[0] + 2, key.l[1] + 2]; }
    if (key.a) { pose.a1 = key.a1 || key.a; pose.a2 = key.a2 || [key.a[0] + 2, key.a[1] + 2]; }
    delete pose.l;
    delete pose.a;
    delete pose.plant;
    return pose;
  }

  // A movement written as another one with its own kit or arms («sandbag lunges» are lunges with a bag on the back).
  function expanded(code, seen = new Set()) {
    const own = definitions[code];
    if (!own || !own.from || seen.has(code)) return own;
    seen.add(code);
    const base = expanded(own.from, seen) || {};
    const keys = (own.keys || base.keys || []).map(([at, key]) => [at, { ...key, ...(own.pose || {}) }]);
    return { ...base, ...own, keys, from: undefined };
  }

  function prepared(code) {
    const definition = expanded(code);
    if (!definition || !Array.isArray(definition.keys) || definition.keys.length === 0) return null;
    let previous = STANDING;
    const keys = definition.keys.map(([at, key]) => {
      let pose = merged(previous, key);
      previous = pose;
      if (key.plant === 'hands') pose = planted(pose, definition.scale || 1);
      return { at, pose, points: null };
    });
    keys.forEach((key) => { key.points = place(key.pose, definition); });
    return { ...definition, keys };
  }

  const smooth = (value) => value * value * (3 - 2 * value);
  const mix = (from, to, share) => from + (to - from) * share;
  const mixPair = (from, to, share) => [mix(from[0], to[0], share), mix(from[1], to[1], share)];

  // The pose at a moment of the movement (0 to 1, round and round), between the two keys around it.
  function poseAt(definition, phase) {
    const keys = definition.keys;
    let index = keys.length - 1;
    for (let at = 0; at < keys.length; at += 1) if (keys[at].at <= phase) index = at;
    const from = keys[index];
    const to = keys[(index + 1) % keys.length];
    const end = to.at <= from.at ? to.at + 1 : to.at;
    const now = phase < from.at ? phase + 1 : phase;
    const span = end - from.at;
    const linear = span > 0 ? Math.min(1, Math.max(0, (now - from.at) / span)) : 0;
    const share = definition.ease === 'linear' ? linear : smooth(linear);
    const pose = {
      x: mix(from.pose.x, to.pose.x, share),
      lift: mix(from.pose.lift, to.pose.lift, share),
      t: mix(from.pose.t, to.pose.t, share),
      l1: mixPair(from.pose.l1, to.pose.l1, share),
      l2: mixPair(from.pose.l2, to.pose.l2, share),
      a1: mixPair(from.pose.a1, to.pose.a1, share),
      a2: mixPair(from.pose.a2, to.pose.a2, share),
    };
    return { pose, from, to, share };
  }

  function svgEl(tag, className) {
    const node = document.createElementNS(SVG, tag);
    if (className) node.setAttribute('class', className);
    return node;
  }

  function set(node, attributes) {
    Object.entries(attributes).forEach(([name, value]) => {
      node.setAttribute(name, typeof value === 'number' ? value.toFixed(2) : String(value));
    });
  }

  const pointsOf = (...points) => points.map((point) => `${point[0].toFixed(2)},${point[1].toFixed(2)}`).join(' ');

  // Where a ball is at a key: in the hands, or somewhere in the air (on its way to the target).
  function ballAt(key) {
    const place = key.pose.ball;
    if (Array.isArray(place)) return place;
    const { hand1, hand2 } = key.points;
    return [(hand1[0] + hand2[0]) / 2 + 2.6, (hand1[1] + hand2[1]) / 2 - 0.6];
  }

  // The kit of each movement, drawn from the joints of the moment.
  const KITS = {
    bar: {
      make: (group) => group.append(svgEl('circle', 'plate'), svgEl('circle', 'hub')),
      draw: (nodes, points) => {
        set(nodes[0], { cx: points.hand1[0], cy: points.hand1[1], r: 4 });
        set(nodes[1], { cx: points.hand1[0], cy: points.hand1[1], r: 1 });
      },
    },
    kb: {
      make: (group) => group.append(svgEl('line', 'grip'), svgEl('circle', 'weight')),
      draw: (nodes, points) => {
        // Swung, the bell flies out along the forearm; held up at the chest (a goblet squat), it hangs from the hands.
        const { elbow1, hand1 } = points;
        const length = Math.hypot(hand1[0] - elbow1[0], hand1[1] - elbow1[1]) || 1;
        const along = [(hand1[0] - elbow1[0]) / length, (hand1[1] - elbow1[1]) / length];
        const way = along[1] < -0.2 ? [0, 1] : along;
        const bell = [hand1[0] + way[0] * 3.2, hand1[1] + way[1] * 3.2];
        set(nodes[0], { x1: hand1[0], y1: hand1[1], x2: bell[0], y2: bell[1] });
        set(nodes[1], { cx: bell[0], cy: bell[1], r: 2.5 });
      },
    },
    db: {
      make: (group) => group.append(svgEl('circle', 'weight'), svgEl('circle', 'weight')),
      draw: (nodes, points) => {
        set(nodes[0], { cx: points.hand2[0], cy: points.hand2[1], r: 2 });
        set(nodes[1], { cx: points.hand1[0], cy: points.hand1[1], r: 2 });
      },
    },
    farmers: {
      make: (group) => group.append(svgEl('rect', 'weight'), svgEl('rect', 'weight')),
      draw: (nodes, points) => {
        set(nodes[0], { x: points.hand2[0] - 2, y: points.hand2[1] - 0.5, width: 4, height: 5, rx: 1 });
        set(nodes[1], { x: points.hand1[0] - 2, y: points.hand1[1] - 0.5, width: 4, height: 5, rx: 1 });
      },
    },
    ball: {
      make: (group) => group.append(svgEl('circle', 'ball')),
      draw: (nodes, points, moment) => {
        const { from, to, share } = moment;
        const held = !Array.isArray(from.pose.ball) && !Array.isArray(to.pose.ball);
        const at = held ? ballAt({ pose: {}, points }) : mixPair(ballAt(from), ballAt(to), share);
        set(nodes[0], { cx: at[0], cy: at[1], r: 3.3 });
      },
    },
    bag: {
      make: (group) => group.append(svgEl('ellipse', 'bag')),
      draw: (nodes, points) => set(nodes[0], { cx: points.neck[0] - 2.2, cy: points.neck[1] + 0.4, rx: 4.2, ry: 2.4 }),
    },
    sled: {
      make: (group) => group.append(svgEl('rect', 'sled'), svgEl('line', 'grip')),
      draw: (nodes, points) => {
        const hand = points.hand1;
        set(nodes[0], { x: hand[0] - 1, y: GROUND - 5, width: 14, height: 5, rx: 1 });
        set(nodes[1], { x1: hand[0], y1: GROUND - 5, x2: hand[0], y2: hand[1] });
      },
    },
    pull: {
      make: (group) => group.append(svgEl('polyline', 'rope'), svgEl('rect', 'sled')),
      draw: (nodes, points, moment, definition) => {
        const sled = definition.sled || 66;
        const [front, back] = points.hand1[0] >= points.hand2[0] ? [points.hand1, points.hand2] : [points.hand2, points.hand1];
        set(nodes[0], { points: pointsOf([sled, GROUND - 3], front, back, [back[0] - 3, GROUND]) });
        set(nodes[1], { x: sled, y: GROUND - 6, width: 11, height: 6, rx: 1 });
      },
    },
    rope: {
      make: (group) => group.append(svgEl('path', 'rope')),
      // A turning rope seen as a loop round the athlete: over the head, in front, under the feet, behind.
      draw: (nodes, points, moment, definition) => {
        const angle = 2 * Math.PI * ((definition.turns || 1) * moment.phase - (definition.under || 0));
        const top = points.head[1] - 4;
        const bottom = Math.max(points.foot1[1], points.foot2[1]) + 1;
        const hands = [(points.hand1[0] + points.hand2[0]) / 2, (points.hand1[1] + points.hand2[1]) / 2];
        const far = [points.pelvis[0] + 8 * Math.sin(angle), (top + bottom) / 2 + ((bottom - top) / 2) * Math.cos(angle)];
        const spread = 6 + 11 * Math.abs(Math.cos(angle));
        const level = (8 * far[1] - 2 * hands[1]) / 6;
        const reach = (8 * far[0] - 2 * hands[0]) / 6;
        set(nodes[0], { d: `M${pointsOf(points.hand2)} C${pointsOf([reach - spread, level], [reach + spread, level], points.hand1)}` });
      },
    },
  };

  const SCENERY = {
    rect: (shape) => { const node = svgEl('rect', shape.class); set(node, { x: shape.rect[0], y: shape.rect[1], width: shape.rect[2], height: shape.rect[3], rx: 0.8 }); return node; },
    line: (shape) => { const node = svgEl('line', shape.class); set(node, { x1: shape.line[0], y1: shape.line[1], x2: shape.line[2], y2: shape.line[3] }); return node; },
  };

  function figure(code) {
    const definition = prepared(code);
    if (!definition) return null;
    const svg = svgEl('svg', `figure figure-pose move-${code}`);
    set(svg, { viewBox: '0 0 80 40', 'aria-hidden': 'true' });
    (definition.scene || []).forEach((shape) => {
      const make = SCENERY[shape.rect ? 'rect' : 'line'];
      svg.append(make(shape));
    });

    const back = svgEl('g', 'far');
    const leg2 = svgEl('polyline', 'bone');
    const arm2 = svgEl('polyline', 'bone');
    back.append(leg2, arm2);
    const kits = (definition.kit || []).filter((name) => KITS[name]).map((name) => {
      const group = svgEl('g', `kit kit-${name}`);
      KITS[name].make(group);
      return { name, nodes: [...group.childNodes], group };
    });
    // A bar's near plate would hide the head in the rack: the bar, the bag on the back and the sleds go behind the body.
    const behind = kits.filter((kit) => ['bar', 'bag', 'sled', 'pull'].includes(kit.name));
    const before = kits.filter((kit) => !behind.includes(kit));
    const torso = svgEl('line', 'bone');
    const leg1 = svgEl('polyline', 'bone');
    const arm1 = svgEl('polyline', 'bone');
    const head = svgEl('circle', 'head');
    svg.append(...behind.map((kit) => kit.group), back, torso, leg1, head, arm1, ...before.map((kit) => kit.group));

    const scale = definition.scale || 1;
    function paint(phase) {
      const moment = { ...poseAt(definition, ((phase % 1) + 1) % 1), phase };
      const points = place(moment.pose, definition);
      set(leg2, { points: pointsOf(points.pelvis, points.knee2, points.foot2) });
      set(arm2, { points: pointsOf(points.neck, points.elbow2, points.hand2) });
      set(torso, { x1: points.pelvis[0], y1: points.pelvis[1], x2: points.neck[0], y2: points.neck[1] });
      set(leg1, { points: pointsOf(points.pelvis, points.knee1, points.foot1) });
      set(arm1, { points: pointsOf(points.neck, points.elbow1, points.hand1) });
      set(head, { cx: points.head[0], cy: points.head[1], r: BONES.head * scale });
      kits.forEach((kit) => KITS[kit.name].draw(kit.nodes, points, moment, definition));
    }

    paint(definition.rest || 0);
    return { svg, beat: (definition.beat || 2) * 1000, rest: definition.rest || 0, paint };
  }

  window.SplitboxMoves = {
    // The poses of moves.json: the movements by their catalogue code, and the codes drawn as another one.
    load(data) {
      definitions = (data && data.moves) || {};
      aliases = (data && data.aliases) || {};
    },
    // The figure of a movement: its own, the one it is drawn as, or a figure that just works.
    of(movement) {
      if (movement && definitions[movement]) return movement;
      if (movement && aliases[movement] && definitions[aliases[movement]]) return aliases[movement];
      return definitions.generic ? 'generic' : null;
    },
    figure,
  };
})();
