"""A tour of the app on an emulator, signed in to a local server with a seeded box, taking a screenshot of each screen.

Every step is tried on its own: a step that cannot find what it taps is written to tour.txt and the tour goes on, so
one moved button costs one screenshot, not the rest. Run: python3 android_tour.py <apk> <output folder> <password>.
"""

import re
import subprocess
import sys
import time
import xml.etree.ElementTree as ElementTree
from pathlib import Path

PACKAGE = "com.codetersolutions.splitbox"
APK, OUT, PASSWORD = sys.argv[1], Path(sys.argv[2]), sys.argv[3]
OUT.mkdir(parents=True, exist_ok=True)
LOG = (OUT / "tour.txt").open("w", encoding="utf-8")


def note(text):
    print(text, flush=True)
    LOG.write(text + "\n")
    LOG.flush()


def adb(*arguments, check=True):
    return subprocess.run(["adb", *arguments], check=check, capture_output=True).stdout


WIDTH, HEIGHT = map(int, re.findall(r"(\d+)x(\d+)", adb("shell", "wm", "size").decode())[-1])


class Node:
    def __init__(self, element):
        self.text = (element.get("text") or "").strip()
        self.desc = (element.get("content-desc") or "").strip()
        self.cls = element.get("class") or ""
        self.checked = element.get("checked") == "true"
        self.clickable = element.get("clickable") == "true"
        self.package = element.get("package") or ""
        left, top, right, bottom = map(int, re.findall(r"\d+", element.get("bounds") or "[0,0][0,0]"))
        self.left, self.top, self.right, self.bottom = left, top, right, bottom

    @property
    def visible(self):
        return self.right > self.left and self.bottom > self.top and self.top >= 0 and self.bottom <= HEIGHT

    @property
    def middle(self):
        return (self.left + self.right) // 2, (self.top + self.bottom) // 2

    def says(self, words, exact):
        labels = [self.text.lower(), self.desc.lower()]
        words = words.lower()
        return words in labels if exact else any(words in label for label in labels)


def screen():
    """The views on screen, from uiautomator. It sometimes answers nothing (an app still settling): it is asked again."""
    problem = ""
    for _ in range(6):
        dump = adb("exec-out", "uiautomator", "dump", "/dev/tty", check=False)
        end = dump.rfind(b"</hierarchy>")
        if end > 0:
            try:
                root = ElementTree.fromstring(dump[dump.find(b"<?xml"):end + len(b"</hierarchy>")])
                return [node for node in map(Node, root.iter("node")) if node.visible]
            except ElementTree.ParseError as error:
                problem = str(error)
        else:
            problem = dump[-200:].decode(errors="replace").strip()
        time.sleep(2)
    note(f"uiautomator gave no screen: {problem}")
    return []


def find(words, nodes=None):
    """What says these words: something tappable first (a button over a label in capitals that says the same), exact
    words before a part of a longer text."""
    nodes = screen() if nodes is None else nodes
    exact = [n for n in nodes if n.says(words, exact=True)]
    partial = [n for n in nodes if n.says(words, exact=False)]
    for group in (exact, partial):
        if group:
            return next((n for n in group if n.clickable), group[0])
    return None


def swipe_up():
    adb("shell", "input", "swipe", str(WIDTH // 2), str(HEIGHT * 3 // 4), str(WIDTH // 2), str(HEIGHT // 3), "350")
    time.sleep(1)


def to_top():
    for _ in range(5):
        adb("shell", "input", "swipe", str(WIDTH // 2), str(HEIGHT // 3), str(WIDTH // 2), str(HEIGHT * 5 // 6), "250")
    time.sleep(1)


def dismiss_system_dialogs():
    nodes = screen()
    # "Pixel Launcher isn't responding" (the emulator's own home screen, slow on CI): it covers everything until answered.
    stuck = next((n for n in nodes if "isn't responding" in n.text), None)
    if stuck:
        answer = "Wait" if PACKAGE in stuck.text or "Splitbox" in stuck.text else "Close app"
        node = find(answer, nodes)
        if node:
            note(f"system dialog: {stuck.text} -> {answer}")
            adb("shell", "input", "tap", *map(str, node.middle))
            time.sleep(2)
            return True
    for words in ("Allow", "While using the app", "Only this time", "Wait"):
        node = next((n for n in nodes if n.says(words, exact=True) and "Button" in n.cls), None)
        if node:
            adb("shell", "input", "tap", *map(str, node.middle))
            time.sleep(1)
            return True
    return False


def tap(words, scrolls=6, settle=1.5):
    """Taps it where it is; if it is not on screen, looks for it from the top of the page down."""
    for attempt in range(scrolls + 1):
        node = find(words)
        if node:
            adb("shell", "input", "tap", *map(str, node.middle))
            time.sleep(settle)
            dismiss_system_dialogs()
            return True
        if dismiss_system_dialogs():
            continue
        if attempt == 0 and scrolls > 0:
            to_top()
        elif attempt < scrolls:
            swipe_up()
    raise LookupError(f"Not on screen: {words}")


def tap_tab(*names):
    """A tab by any of its names (the app may still be in English); the tab bar is always at the bottom."""
    for name in names:
        node = find(name)
        if node:
            adb("shell", "input", "tap", *map(str, node.middle))
            time.sleep(1.5)
            return True
    raise LookupError(f"No tab called {' or '.join(names)}")


def wait_for(words, seconds):
    deadline = time.time() + seconds
    while time.time() < deadline:
        if find(words):
            return True
        dismiss_system_dialogs()
        time.sleep(3)
    raise TimeoutError(f"Still not on screen after {seconds} s: {words}")


def type_into(index, text):
    fields = [n for n in screen() if n.cls.endswith("EditText")]
    if len(fields) <= index:
        raise LookupError(f"Only {len(fields)} text fields; wanted number {index + 1}")
    adb("shell", "input", "tap", *map(str, fields[index].middle))
    time.sleep(0.5)
    adb("shell", "input", "keyevent", "KEYCODE_MOVE_END")
    for _ in range(40):
        adb("shell", "input", "keyevent", "KEYCODE_DEL")
    adb("shell", "input", "text", text.replace(" ", "%s"))
    time.sleep(0.5)


def switch_beside(words):
    nodes = screen()
    label = find(words, nodes)
    if not label:
        raise LookupError(f"Not on screen: {words}")
    switches = [n for n in nodes if n.cls.endswith("Switch")]
    switch = min(switches, key=lambda n: abs(n.middle[1] - label.middle[1]), default=None)
    if switch is None or abs(switch.middle[1] - label.middle[1]) > 200:
        raise LookupError(f"No switch beside {words}")
    if not switch.checked:
        adb("shell", "input", "tap", *map(str, switch.middle))
        time.sleep(1)


def hide_keyboard():
    if b"mInputShown=true" in adb("shell", "dumpsys", "input_method"):
        adb("shell", "input", "keyevent", "KEYCODE_BACK")
        time.sleep(1)


def back():
    hide_keyboard()
    adb("shell", "input", "keyevent", "KEYCODE_BACK")
    time.sleep(1.5)


def shot(name):
    time.sleep(1.5)
    dismiss_system_dialogs()
    adb("shell", "cmd", "statusbar", "collapse", check=False)
    (OUT / f"{name}.png").write_bytes(adb("exec-out", "screencap", "-p"))
    note(f"shot {name}")


def shots_down(name, pages=3):
    """The screen from the top, then as far down as it goes, one screenshot per screenful."""
    to_top()
    shot(f"{name}-1")
    previous = adb("exec-out", "screencap", "-p")
    for page in range(2, pages + 1):
        swipe_up()
        current = adb("exec-out", "screencap", "-p")
        if current == previous:
            break
        shot(f"{name}-{page}")
        previous = current
    to_top()


def ensure_app():
    """Back in the app if a step left it (a back too many, the notification shade pulled down)."""
    adb("shell", "cmd", "statusbar", "collapse", check=False)
    for _ in range(3):
        if not dismiss_system_dialogs():
            break
    if not any(node.package == PACKAGE for node in screen()):
        note("the app was not in front: opening it again")
        adb("shell", "monkey", "-p", PACKAGE, "-c", "android.intent.category.LAUNCHER", "1", check=False)
        time.sleep(6)
    # Back to the tabs if a step stopped on a pushed screen (no tab bar there).
    for _ in range(4):
        nodes = screen()
        if any(n.says(name, exact=True) for n in nodes for name in ("Inicio", "Home", "Perfil", "Profile")):
            return
        if not any(node.package == PACKAGE for node in nodes):
            return
        back()


def step(title, action):
    ensure_app()
    try:
        action()
    except Exception as problem:  # noqa: BLE001 - one failed step must not stop the tour
        note(f"FAILED {title}: {problem}")
        name = re.sub(r"[^A-Za-z0-9]+", "-", title)
        (OUT / f"failed-{name}.xml").write_bytes(adb("exec-out", "uiautomator", "dump", "/dev/tty", check=False))
        (OUT / f"failed-{re.sub(r'[^A-Za-z0-9]+', '-', title)}.png").write_bytes(adb("exec-out", "screencap", "-p"))


def start_app():
    adb("shell", "cmd", "uimode", "night", "yes")
    # A slow app in the background (the launcher, on CI) must not cover the app being photographed.
    adb("shell", "settings", "put", "global", "anr_show_background", "0", check=False)
    adb("install", "-r", APK)
    for permission in ("BLUETOOTH_SCAN", "BLUETOOTH_CONNECT", "POST_NOTIFICATIONS", "CAMERA"):
        adb("shell", "pm", "grant", PACKAGE, f"android.permission.{permission}", check=False)
    adb("reverse", "tcp:5000", "tcp:5000")
    adb("shell", "monkey", "-p", PACKAGE, "-c", "android.intent.category.LAUNCHER", "1")
    # A cold start on the emulator can take a while: wait for the tab bar rather than a fixed time.
    deadline = time.time() + 120
    while time.time() < deadline and not (find("Home") or find("Inicio")):
        dismiss_system_dialogs()
        time.sleep(3)
    time.sleep(3)


def in_spanish_with_simulated_machines():
    tap_tab("Profile", "Perfil")
    tap("Language", scrolls=10)
    tap("Castellano", scrolls=0)
    time.sleep(4)
    tap_tab("Perfil", "Profile")
    to_top()
    for _ in range(10):
        label = find("Máquinas simuladas")
        # Its switch must be on screen too: the label alone can show at the very bottom edge.
        if label and label.middle[1] < HEIGHT * 3 // 4:
            break
        swipe_up()
    switch_beside("Máquinas simuladas")


def sign_in():
    tap_tab("Perfil", "Profile")
    to_top()
    tap("Entrar")
    type_into(0, "http://localhost:5000")
    type_into(1, "coach@prueba.com")
    type_into(2, PASSWORD)
    hide_keyboard()
    tap("Entrar")
    time.sleep(8)
    # Signed in, the app goes back to Home by itself.
    shots_down("20-inicio-recien-entrado", pages=1)
    tap_tab("Perfil", "Profile")
    shots_down("21-perfil-con-cuenta", pages=3)
    step("your data", lambda: (tap("Tus datos"), shot("22-tus-datos"), back()))
    step("monitor", lambda: (tap("Pulsómetro o reloj"), shot("23-pulsometro"), back()))


def do_the_wod():
    tap_tab("Inicio", "Home")
    to_top()
    tap("Intervalos 2×100")
    shots_down("31-wod", pages=2)
    tap("Empezar")
    time.sleep(3)
    shot("32-maquinas")
    tap("Buscar PM5", scrolls=1)
    time.sleep(4)
    tap("Elige un PM5", scrolls=2)
    tap("SIM-ROW", scrolls=0)
    shot("33-maquinas-elegidas")
    tap("Empezar")
    time.sleep(10)
    shot("34-directo-tramo")
    try:
        tap("Ritmo", scrolls=0)
        time.sleep(8)
        shot("34b-directo-ritmo")
        tap("Tarjetas", scrolls=0)
    except LookupError as problem:
        note(f"no pace view: {problem}")
    time.sleep(15)
    shot("35-directo-descanso-o-segundo")
    wait_for("Hecho", 240)
    shots_down("36-resumen", pages=5)
    tap("Hecho")
    time.sleep(3)


def admin_screens():
    tap_tab("Gestión", "Manage")
    shots_down("50-gestion", pages=2)
    for words, name in (
        ("Planificar WODs", "51-planificar"),
        ("Directo", "52-directo-control"),
        ("Revisar resultados", "53-revisar"),
        ("Resultados del box", "54-resultados"),
        ("Retos", "55-retos"),
        ("Anuncios", "55b-anuncios"),
        ("Estadísticas del box", "55c-estadisticas"),
        ("Miembros", "56-miembros"),
        ("Datos del box", "57-datos-del-box"),
    ):
        step(name, lambda w=words, n=name: (tap(w), shots_down(n, pages=2), back()))


def plans():
    tap_tab("Inicio", "Home")
    to_top()
    tap("Planes de entrenamiento")
    shots_down("38-planes", pages=1)
    tap("Base aeróbica 4 semanas", scrolls=1)
    shots_down("39-plan", pages=3)
    back()
    back()


def plan_workout():
    """Today's plan session (two long rowing pieces): long enough to photograph the workout screen while it runs."""
    tap_tab("Inicio", "Home")
    to_top()
    tap("Empezar", scrolls=2)
    time.sleep(2)
    tap("Empezar", scrolls=3)
    time.sleep(3)
    tap("Buscar PM5", scrolls=1)
    time.sleep(4)
    tap("Elige un PM5", scrolls=2)
    tap("SIM-ROW", scrolls=0)
    tap("Empezar", scrolls=1)
    time.sleep(8)
    shots_down("34c-directo-tarjetas", pages=2)
    to_top()
    for view, name in (("Tabla", "34d-directo-tabla"), ("Ritmo", "34e-directo-ritmo"), ("Técnica", "34f-directo-tecnica")):
        try:
            tap(view, scrolls=0)
            time.sleep(4)
            shot(name)
        except LookupError as problem:
            note(f"no {view} view: {problem}")
    tap("Tarjetas", scrolls=0)
    tap("Cancelar entreno", scrolls=8)
    time.sleep(3)
    back()


def figures():
    tap_tab("Perfil", "Profile")
    tap("Cifras en pantalla", scrolls=8)
    shots_down("24-cifras", pages=2)
    back()


def editor():
    tap_tab("Entrenar", "Train")
    shots_down("40-entrenar", pages=3)
    to_top()
    tap("Crear entreno", scrolls=2)
    shots_down("41-editor", pages=3)
    back()


def history():
    tap_tab("Historial", "History")
    shots_down("60-historial", pages=2)
    tap("Progreso y marcas", scrolls=1)
    shot("61-marcas")
    back()


def light_theme():
    tap_tab("Perfil", "Profile")
    tap("Apariencia", scrolls=10)
    tap("Claro", scrolls=0)
    to_top()
    shot("80-perfil-claro")
    for tab, name in (("Inicio", "81-inicio-claro"), ("Gestión", "82-gestion-claro"), ("Historial", "83-historial-claro")):
        step(name, lambda t=tab, n=name: (tap_tab(t), to_top(), shot(n)))


step("start", start_app)
step("first screen", lambda: shot("00-primera-pantalla"))
step("spanish and simulated machines", in_spanish_with_simulated_machines)
step("profile", lambda: shots_down("10-perfil", pages=4))
step("home signed out", lambda: (tap_tab("Inicio", "Home"), shots_down("11-inicio-sin-cuenta", pages=2)))
step("sign in", sign_in)
step("home signed in", lambda: (tap_tab("Inicio", "Home"), shots_down("30-inicio", pages=3)))
step("wod", do_the_wod)
step("wod after", lambda: (tap_tab("Inicio", "Home"), to_top(), tap("Intervalos 2×100"), shots_down("37-wod-con-resultado", pages=3), back()))
step("plans", plans)
step("plan workout", plan_workout)
step("figures on screen", figures)
step("workouts and editor", editor)
step("admin", admin_screens)
step("history", history)
step("notices", lambda: (tap_tab("Inicio", "Home"), to_top(), tap("Avisos", scrolls=0), shot("70-avisos"), back()))
step("light theme", light_theme)
(OUT / "crash-log.txt").write_bytes(adb("logcat", "-d", "-b", "crash", check=False))
note("done")
