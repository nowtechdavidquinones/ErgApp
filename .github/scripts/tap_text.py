import re
import subprocess
import sys
import xml.etree.ElementTree as ElementTree


def adb(*arguments):
    return subprocess.run(["adb", *arguments], check=True, capture_output=True).stdout


def labels(node):
    return [(node.get("text") or "").strip(), (node.get("content-desc") or "").strip()]


def bounds(node):
    return tuple(map(int, re.findall(r"\d+", node.get("bounds") or "[0,0][0,0]")))


def visible(node):
    left, top, right, bottom = bounds(node)
    return right > left and bottom > top and left >= 0 and top >= 0 and right <= width and bottom <= height


width, height = map(int, re.findall(r"(\d+)x(\d+)", adb("shell", "wm", "size").decode())[-1])
target = sys.argv[1]
by_class = target.startswith("class:")
adb("shell", "uiautomator", "dump", "/sdcard/ui.xml")
nodes = [node for node in ElementTree.fromstring(adb("exec-out", "cat", "/sdcard/ui.xml")).iter("node") if visible(node)]
if by_class:
    exact = [node for node in nodes if node.get("class") == target.removeprefix("class:")]
else:
    exact = [node for node in nodes if target.lower() in (label.lower() for label in labels(node))]
partial = [] if by_class else [node for node in nodes if any(target.lower() in label.lower() for label in labels(node))]
found = exact or partial
if not found:
    print(f"Not on screen: {target}")
    sys.exit(1)

left, top, right, bottom = bounds(found[0])
print(f"Tapping {target} at {found[0].get('class')} {found[0].get('bounds')} text={found[0].get('text')!r} desc={found[0].get('content-desc')!r}")
adb("shell", "input", "tap", str((left + right) // 2), str((top + bottom) // 2))
