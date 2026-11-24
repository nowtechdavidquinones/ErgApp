#!/usr/bin/env bash
set -uo pipefail

apk="$1"
out="$2"
package="com.companyname.ergapp.app"
mkdir -p "$out"

shot() { sleep 2; adb exec-out screencap -p > "$out/$1.png"; }
tap() { python3 .github/scripts/tap_text.py "$1" || adb exec-out uiautomator dump /dev/tty > "$out/ui-missing-$(echo "$1" | tr -c 'A-Za-z0-9' '_').xml"; sleep 1; }
scroll_down() { adb shell input swipe 540 1900 540 700 400; }
choose_activity() { tap "$1"; tap "$2"; }

adb install -r "$apk"
adb shell monkey -p "$package" -c android.intent.category.LAUNCHER 1
sleep 20
shot 01-entreno

tap "Añadir metros"
choose_activity "RowErg" "SkiErg"
tap "Añadir calorías"
choose_activity "SkiErg" "Manual"
tap "Añadir metros"
choose_activity "Manual" "BikeErg"
tap "Añadir metros"
shot 02-entreno-con-tramos

scroll_down
shot 03-entreno-abajo
scroll_down
shot 04-entreno-final

tap "Prueba PM5"
shot 05-prueba-pm5
tap "Buscar"
shot 06-permiso-bluetooth
