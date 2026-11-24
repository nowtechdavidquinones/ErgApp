import re
import subprocess
import sys
import xml.etree.ElementTree as ElementTree


def adb(*arguments):
    return subprocess.run(["adb", *arguments], check=True, capture_output=True).stdout


def labels(node):
    return [(node.get("text") or "").strip(), (node.get("content-desc") or "").strip()]


target = sys.argv[1]
adb("shell", "uiautomator", "dump", "/sdcard/ui.xml")
nodes = list(ElementTree.fromstring(adb("exec-out", "cat", "/sdcard/ui.xml")).iter("node"))
exact = [node for node in nodes if target.lower() in (label.lower() for label in labels(node))]
partial = [node for node in nodes if any(target.lower() in label.lower() for label in labels(node))]
found = exact or partial
if not found:
    print(f"Not on screen: {target}")
    sys.exit(1)

left, top, right, bottom = map(int, re.findall(r"\d+", found[0].get("bounds")))
adb("shell", "input", "tap", str((left + right) // 2), str((top + bottom) // 2))
