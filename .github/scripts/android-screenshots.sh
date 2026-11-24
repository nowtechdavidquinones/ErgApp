#!/usr/bin/env bash
set -uo pipefail

apk="$1"
out="$2"
package="com.companyname.ergapp.app"
mkdir -p "$out"

dismiss_system_dialogs() { python3 .github/scripts/tap_text.py "Wait" >/dev/null 2>&1 || true; }
shot() { sleep 2; dismiss_system_dialogs; adb exec-out screencap -p > "$out/$1.png"; echo "$1 pid=$(adb shell pidof "$package")" >> "$out/steps.txt"; }
tap() { echo "tap $1 pid=$(adb shell pidof "$package")" >> "$out/steps.txt"; dismiss_system_dialogs; python3 .github/scripts/tap_text.py "$1" || adb exec-out uiautomator dump /dev/tty > "$out/ui-missing-$(echo "$1" | tr -c 'A-Za-z0-9' '_').xml"; sleep 1; }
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

type_amount() { tap "$1"; adb shell input keyevent KEYCODE_MOVE_END; for _ in 1 2 3 4 5; do adb shell input keyevent KEYCODE_DEL; done; adb shell input text "$2"; adb shell input keyevent KEYCODE_BACK; }

tap "Entreno"
shot 06b-vuelta-a-entreno-sin-simular
tap "Ajustes"
shot 07-ajustes
tap "class:android.widget.Switch"
shot 07b-simuladas-activadas
sleep 5
shot 07c-cinco-segundos-despues
adb exec-out uiautomator dump /dev/tty > "$out/before-entreno.xml"
python3 .github/scripts/tap_text.py "Entreno" > "$out/tap-entreno.txt" 2>&1
shot 07d-tras-pulsar-entreno
adb logcat -d -t 600 > "$out/after-entreno.txt" || true
tap "Empezar de cero"
adb shell input swipe 540 700 540 2000 300
tap "+ Tramo"
tap "Ski"
type_amount "500" "100"
tap "Añadir"
tap "+ Tramo"
tap "Remo"
type_amount "500" "100"
tap "Añadir"
scroll_down
tap "Buscar PM5"
sleep 3
tap "Elige un PM5"
tap "SIM-SKI"
tap "Elige un PM5"
tap "SIM-ROW"
shot 11-listo-para-empezar
tap "Empezar"
sleep 12
shot 12-entrenando-ski
sleep 30
shot 13-entrenando-remo
sleep 30
shot 14-resumen
tap "Historial"
shot 15-historial

tap "Ajustes"
tap "Claro"
shot 08-ajustes-claro
tap "Entreno"
shot 09-entreno-claro
tap "Prueba PM5"
shot 10-prueba-pm5-claro

adb logcat -d -b crash > "$out/crash-log.txt" || true
adb logcat -d -s AndroidRuntime:E DOTNET:E mono-rt:E monodroid:E > "$out/error-log.txt" || true
