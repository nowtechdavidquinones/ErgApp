#!/usr/bin/env bash
set -uo pipefail

apk="$1"
out="$2"
package="com.codetersolutions.splitbox"
mkdir -p "$out"

dismiss_system_dialogs() { python3 .github/scripts/tap_text.py "Wait" >/dev/null 2>&1 || true; }
shot() { sleep 2; dismiss_system_dialogs; adb exec-out screencap -p > "$out/$1.png"; }
tap() { dismiss_system_dialogs; python3 .github/scripts/tap_text.py "$1" >> "$out/taps.txt" 2>&1 || adb exec-out uiautomator dump /dev/tty > "$out/ui-missing-$(echo "$1" | tr -c 'A-Za-z0-9' '_').xml"; sleep 1; }
scroll_down() { adb shell input swipe 540 1900 540 700 400; sleep 1; }
scroll_to_top() { for _ in 1 2 3 4; do adb shell input swipe 540 700 540 2000 300; done; sleep 1; }
hide_keyboard() { if adb shell dumpsys input_method | grep -q "mInputShown=true"; then adb shell input keyevent KEYCODE_BACK; sleep 1; fi; }
type_amount() { tap "$1"; adb shell input keyevent KEYCODE_MOVE_END; for _ in 1 2 3 4 5; do adb shell input keyevent KEYCODE_DEL; done; adb shell input text "$2"; hide_keyboard; }
tap_or_scroll() { dismiss_system_dialogs; python3 .github/scripts/tap_text.py "$1" >> "$out/taps.txt" 2>&1 || { scroll_down; tap "$1"; }; sleep 1; }
choose_language() { tap "$1"; tap_or_scroll "$2"; sleep 3; }
add_segment() { tap "+ Tramo"; tap "$1"; type_amount "500" "$2"; tap_or_scroll "Añadir"; scroll_to_top; }

adb shell cmd uimode night yes
adb install -r "$apk"
adb shell input keyevent KEYCODE_HOME
sleep 3
adb shell input swipe 540 2000 540 500 300
shot 00-icono-en-el-movil

adb shell monkey -p "$package" -c android.intent.category.LAUNCHER 1
sleep 1
adb exec-out screencap -p > "$out/00-pantalla-de-inicio.png"
sleep 20
shot 01-home-en-ingles
choose_language "Settings" "Castellano"
shot 01a-ajustes-idioma
tap "Inicio"
shot 01-inicio
scroll_down
shot 01b-inicio-plantillas

tap "Tres máquinas"
shot 02-entrenar-plantilla
tap "+ Tramo"
shot 03-nuevo-tramo
tap_or_scroll "Cancelar"

tap "Ajustes"
shot 04-ajustes
tap "class:android.widget.Switch"
tap "Probar un PM5"
shot 05-prueba-pm5
adb shell input keyevent KEYCODE_BACK
sleep 1

tap "Entrenar"
for _ in 1 2 3; do scroll_down; done
tap "Empezar de cero"
scroll_to_top
add_segment "Ski" "100"
add_segment "Remo" "100"
tap "Siguiente: máquinas"
tap "Buscar PM5"
sleep 3
tap "Elige un PM5"
tap "SIM-SKI"
tap "Elige un PM5"
tap "SIM-ROW"
shot 06-maquinas
tap "Empezar"
sleep 12
shot 07-en-directo-ski
sleep 30
shot 08-en-directo-remo
sleep 30
shot 09-resumen
tap "Hecho"
shot 10-inicio-con-entreno
tap "Historial"
shot 11-historial

tap "Ajustes"
tap "Claro"
shot 12-ajustes-claro
tap_or_scroll "Registro de diagnóstico"
shot 12b-registro-diagnostico
adb shell input keyevent KEYCODE_BACK
sleep 1
tap "Inicio"
shot 13-inicio-claro
tap "Entrenar"
shot 14-entrenar-claro

choose_language "Ajustes" "Català"
shot 15-inici-en-catala
choose_language "Ajustos" "Français"
shot 16-accueil-en-francais
tap "Réglages"
shot 17-reglages-en-francais

adb logcat -d -b crash > "$out/crash-log.txt" || true
