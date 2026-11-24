#!/usr/bin/env bash
set -uo pipefail

apk="$1"
out="$2"
package="com.companyname.ergapp.app"
mkdir -p "$out"

dismiss_system_dialogs() { python3 .github/scripts/tap_text.py "Wait" >/dev/null 2>&1 || true; }
shot() { sleep 2; dismiss_system_dialogs; adb exec-out screencap -p > "$out/$1.png"; }
tap() { dismiss_system_dialogs; python3 .github/scripts/tap_text.py "$1" || adb exec-out uiautomator dump /dev/tty > "$out/ui-missing-$(echo "$1" | tr -c 'A-Za-z0-9' '_').xml"; sleep 1; }
scroll_down() { adb shell input swipe 540 1900 540 700 400; }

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
shot 01-entreno

add_segment() { tap "+ Tramo"; tap "$1"; tap "$2"; tap "Añadir"; }
tap "+ Tramo"
shot 01b-nuevo-tramo
tap "Ski"
tap "Añadir"
add_segment "Remo" "Metros"
tap "+"
tap "+ Añadir bloque"
tap "Remo"
tap "Añadir"
scroll_down
tap "+ Añadir bloque"
tap "Bici"
tap "Calorías"
tap "Añadir"
shot 02-entreno-con-tramos

scroll_down
shot 03-entreno-abajo
scroll_down
shot 04-entreno-final

tap "Prueba PM5"
shot 05-prueba-pm5
tap "Buscar"
shot 06-permiso-bluetooth

tap "Ajustes"
shot 07-ajustes
tap "Claro"
shot 08-ajustes-claro
tap "Entreno"
shot 09-entreno-claro
tap "Prueba PM5"
shot 10-prueba-pm5-claro
