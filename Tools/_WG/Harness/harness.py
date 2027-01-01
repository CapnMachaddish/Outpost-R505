#!/usr/bin/env python3
"""Runs a local Wolfgate server and clients that an agent drives with text. Guide: Docs/_WG/Harness/README.md.

    python Tools/_WG/Harness/harness.py up one                    build if needed, start a server and client "one", join the game
    python Tools/_WG/Harness/harness.py up one --lobby            the same, but stay in the lobby
    python Tools/_WG/Harness/harness.py send one "ui :Button"     run a harness command and print its answer
    python Tools/_WG/Harness/harness.py script one scene.txt      run a file of commands, one a line
    python Tools/_WG/Harness/harness.py clip one burst out.mp4    turn a recording into a clip with ffmpeg
    python Tools/_WG/Harness/harness.py down                      stop everything this driver started

Also: build, server start|stop, client start|stop <id>, status, sandbox. Needs only Python 3.10 or later.
"""
from __future__ import annotations

import argparse
import contextlib
import json
import os
import re
import shutil
import signal
import socket
import subprocess
import sys
import time
import urllib.request
from pathlib import Path

REPO = Path(__file__).resolve().parents[3]
BIN = REPO / "bin"
WORK = BIN / "harness"
STATE = WORK / "state.json"
CLIENT_BIN = BIN / "Content.Client"
CHANNELS = CLIENT_BIN / "user_data" / "harness"
MOUNT = BIN / "Content.Client.Harness"
MODULE = MOUNT / "Assemblies" / "Content.Client.Harness.dll"
PROJECT = REPO / "Tools/_WG/Harness/Content.Client.Harness/Content.Client.Harness.csproj"
WINDOWS = os.name == "nt"
EXE = ".exe" if WINDOWS else ""
NAME = re.compile(r"[A-Za-z0-9_-]{1,32}")


class HarnessError(Exception):
    """A reason to stop, printed without a traceback."""


# --- processes ------------------------------------------------------------------------------------------------------

if WINDOWS:
    import ctypes
    from ctypes import wintypes

    _kernel = ctypes.WinDLL("kernel32", use_last_error=True)
    _user = ctypes.WinDLL("user32", use_last_error=True)
    _kernel.OpenProcess.restype = wintypes.HANDLE
    _kernel.OpenProcess.argtypes = [wintypes.DWORD, wintypes.BOOL, wintypes.DWORD]
    _kernel.CloseHandle.argtypes = [wintypes.HANDLE]
    _kernel.TerminateProcess.argtypes = [wintypes.HANDLE, wintypes.UINT]
    _kernel.WaitForSingleObject.argtypes = [wintypes.HANDLE, wintypes.DWORD]
    _kernel.GetProcessTimes.argtypes = [wintypes.HANDLE] + [ctypes.POINTER(wintypes.FILETIME)] * 4
    _user.SetWindowPos.argtypes = [wintypes.HWND, wintypes.HWND] + [ctypes.c_int] * 4 + [wintypes.UINT]
    _enum_proc = ctypes.WINFUNCTYPE(wintypes.BOOL, wintypes.HWND, wintypes.LPARAM)

    @contextlib.contextmanager
    def _opened(pid: int, access: int):
        handle = _kernel.OpenProcess(access, False, pid)
        try:
            yield handle
        finally:
            if handle:
                _kernel.CloseHandle(handle)

    def started_at(pid: int) -> int | None:
        """When a live process began. With the pid it names one process for good, since pids are used again."""
        with _opened(pid, 0x1000 | 0x100000) as handle:  # query limited information, synchronize
            if not handle or _kernel.WaitForSingleObject(handle, 0) == 0:
                return None
            times = [wintypes.FILETIME() for _ in range(4)]
            if not _kernel.GetProcessTimes(handle, *(ctypes.byref(t) for t in times)):
                return None
            return (times[0].dwHighDateTime << 32) | times[0].dwLowDateTime

    def kill(pid: int) -> None:
        with _opened(pid, 0x0001) as handle:
            if handle:
                _kernel.TerminateProcess(handle, 1)

    def move_offscreen(pid: int) -> None:
        """Puts a process's windows beyond the last monitor, without giving them the focus."""
        found = []

        def visit(window, _):
            owner = wintypes.DWORD()
            _user.GetWindowThreadProcessId(window, ctypes.byref(owner))
            if owner.value == pid and _user.IsWindowVisible(window):
                found.append(window)
            return True

        _user.EnumWindows(_enum_proc(visit), 0)
        right = _user.GetSystemMetrics(76) + _user.GetSystemMetrics(78) + 200  # the virtual screen's left and width
        for window in found:
            rect = wintypes.RECT()
            _user.GetWindowRect(window, ctypes.byref(rect))
            if rect.left < right:
                _user.SetWindowPos(window, None, right, 0, 0, 0, 0x0001 | 0x0004 | 0x0010)  # no size, order or focus
else:
    def started_at(pid: int) -> int | None:
        try:
            with open(f"/proc/{pid}/stat", encoding="utf-8") as stat:
                fields = stat.read().rpartition(")")[2].split()
            return None if fields[0] == "Z" else int(fields[19])
        except (OSError, IndexError, ValueError):
            return None

    def kill(pid: int) -> None:
        with contextlib.suppress(ProcessLookupError):
            os.kill(pid, signal.SIGKILL)

    def move_offscreen(pid: int) -> None:
        """Windows only: elsewhere run the client under xvfb-run to keep it off the screen."""


def launch(command: list[str], log: Path, env: dict[str, str]) -> dict:
    """Starts a program that outlives this one, and returns what is needed to find it again."""
    log.parent.mkdir(parents=True, exist_ok=True)
    options = {}
    if WINDOWS:
        options["creationflags"] = subprocess.CREATE_NO_WINDOW | subprocess.CREATE_NEW_PROCESS_GROUP \
            | subprocess.BELOW_NORMAL_PRIORITY_CLASS
    else:
        options["start_new_session"] = True
    with open(log, "wb") as out:
        process = subprocess.Popen(command, stdin=subprocess.DEVNULL, stdout=out, stderr=subprocess.STDOUT,
                                   env={**os.environ, **env}, cwd=REPO, **options)
    return {"pid": process.pid, "started": started_at(process.pid), "log": str(log)}


def alive(entry: dict | None) -> bool:
    return bool(entry) and entry["started"] is not None and started_at(entry["pid"]) == entry["started"]


def end(entry: dict) -> None:
    if alive(entry):
        kill(entry["pid"])
        wait_until(lambda: not alive(entry), 15)


def wait_until(check, seconds: float, step: float = 0.1):
    deadline = time.monotonic() + seconds
    while True:
        if value := check():
            return value
        if time.monotonic() > deadline:
            return None
        time.sleep(step)


# --- state ----------------------------------------------------------------------------------------------------------

def load() -> dict:
    try:
        state = json.loads(STATE.read_text(encoding="utf-8"))
    except (OSError, ValueError):
        state = {}
    state.setdefault("server", None)
    state.setdefault("clients", {})
    return state


def save(state: dict) -> None:
    WORK.mkdir(parents=True, exist_ok=True)
    temp = STATE.with_suffix(".tmp")
    temp.write_text(json.dumps(state, indent=1), encoding="utf-8")
    os.replace(temp, STATE)


def tail(log: str | Path, lines: int = 15) -> str:
    try:
        text = Path(log).read_text(encoding="utf-8", errors="replace")
    except OSError:
        return "(no log)"
    return "\n".join(text.splitlines()[-lines:])


# --- build ----------------------------------------------------------------------------------------------------------

def build(config: str) -> None:
    for project in (REPO / "Content.Server/Content.Server.csproj", PROJECT):
        print(f"building {project.stem} ({config})", flush=True)
        done = subprocess.run(["dotnet", "build", str(project), "-c", config, "-m:3", "-nr:false", "-v", "q",
                               "-clp:ErrorsOnly", "--nologo"], cwd=REPO, check=False)
        if done.returncode:
            raise HarnessError(f"{project.stem} did not build")


def need_build(server: bool) -> None:
    exe = BIN / ("Content.Server/Content.Server" if server else "Content.Client/Content.Client")
    if not exe.with_name(exe.name + EXE).exists() or not server and not MODULE.exists():
        raise HarnessError("not built yet; run: python Tools/_WG/Harness/harness.py build")


# --- server ---------------------------------------------------------------------------------------------------------

def free_port() -> int:
    """A port free for both TCP (the status page) and UDP (the game)."""
    for _ in range(50):
        with socket.socket(socket.AF_INET, socket.SOCK_STREAM) as tcp, \
                socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as udp:
            tcp.bind(("127.0.0.1", 0))
            port = tcp.getsockname()[1]
            with contextlib.suppress(OSError):
                udp.bind(("127.0.0.1", port))
                return port
    raise HarnessError("no free port")


def cvar_args(cvars: dict[str, object], extra: list[str]) -> list[str]:
    pairs = [f"{key}={value}" for key, value in cvars.items()] + extra
    return [arg for pair in pairs for arg in ("--cvar", pair)]


def server_start(args) -> None:
    state = load()
    if alive(state["server"]):
        print(f"server already running on port {state['server']['port']}, pid {state['server']['pid']}")
        return
    need_build(True)

    home = WORK / "server"
    if args.fresh:
        shutil.rmtree(home, ignore_errors=True)
    (home / "data").mkdir(parents=True, exist_ok=True)
    config = home / "server_config.toml"
    config.touch()
    port = args.port or free_port()
    cvars = {
        "net.port": port,
        "net.bindto": "127.0.0.1",
        "status.bind": f"127.0.0.1:{port}",
        "hub.advertise": "false",
        "game.hostname": "Harness",
        "game.lobbyenabled": "true" if args.lobby else "false",
        "game.lobbyduration": 86400,
        # Worlds take minutes to form and most scenes need none: --cvar wg.planet_networks=true brings them back.
        "wg.planet_networks": "false",
    }
    if args.map:
        cvars["game.map"] = args.map
    entry = launch([str(BIN / f"Content.Server/Content.Server{EXE}"), "--config-file", str(config), "--data-dir",
                    str(home / "data"), *cvar_args(cvars, args.cvar)], WORK / "server.log", {})
    entry["port"] = port
    state["server"] = entry
    save(state)

    def ready():
        if not alive(entry):
            raise HarnessError(f"the server stopped while starting:\n{tail(entry['log'])}")
        try:
            with urllib.request.urlopen(f"http://127.0.0.1:{port}/status", timeout=2) as answer:
                return answer.status == 200
        except OSError:
            return False

    if not wait_until(ready, args.timeout, 0.5):
        raise HarnessError(f"the server did not answer in {args.timeout} s; its log is {entry['log']}")
    print(f"server ready on port {port}, pid {entry['pid']}, log {entry['log']}")


def server_stop(_args) -> None:
    state = load()
    if state["server"]:
        end(state["server"])
        print(f"server {state['server']['pid']} stopped")
    state["server"] = None
    save(state)


# --- clients --------------------------------------------------------------------------------------------------------

def client_start(args) -> None:
    if not NAME.fullmatch(args.id):
        raise HarnessError("a client id is made of letters, digits, - and _")
    state = load()
    if alive(state["clients"].get(args.id)):
        print(f"client {args.id} already running, pid {state['clients'][args.id]['pid']}")
        return
    if not alive(state["server"]):
        raise HarnessError("no server is running; run: server start")
    need_build(False)

    channel = CHANNELS / args.id
    for part in ("inbox", "outbox"):
        shutil.rmtree(channel / part, ignore_errors=True)
    width, _, height = args.size.partition("x")
    cvars = {
        "wg.harness.name": args.id,
        "display.width": width,
        "display.height": height,
        "display.windowmode": 0,
        "display.vsync": "false",
        "display.max_fps": 60,
        "audio.mastervolume": 0.5 if args.sound else 0,
    }
    # The harness reaches into the engine, so it can't run in the sandbox: "sandbox" checks that on its own.
    env = {"ROBUST_DISABLE_SANDBOX": "1", "SDL_WINDOW_ACTIVATE_WHEN_SHOWN": "0"}
    entry = launch([str(CLIENT_BIN / f"Content.Client{EXE}"), "--self-contained", "--mount-dir", str(MOUNT),
                    "--username", args.user or args.id, "--connect", "--connect-address",
                    f"127.0.0.1:{state['server']['port']}", *cvar_args(cvars, args.cvar)],
                   WORK / f"client-{args.id}.log", env)
    state["clients"][args.id] = entry
    save(state)

    ready_file = channel / "outbox" / "ready.json"

    def ready():
        if not alive(entry):
            raise HarnessError(f"client {args.id} stopped while starting:\n{tail(entry['log'])}")
        if not args.show:
            move_offscreen(entry["pid"])
        return ready_file.exists()

    if not wait_until(ready, args.timeout, 0.05):
        raise HarnessError(f"client {args.id} was not ready in {args.timeout} s; its log is {entry['log']}")
    if not args.show:
        move_offscreen(entry["pid"])
    print(f"client {args.id} listening, pid {entry['pid']}, log {entry['log']}")

    screen = "lobby" if getattr(args, "lobby", False) else None
    if args.wait:
        for candidate in [screen] if screen else ["game"]:
            result = ask(args.id, f"waitfor screen {candidate} --timeout {args.timeout}", args.timeout + 10)
            if not result["ok"]:
                raise HarnessError(f"client {args.id} did not reach the {candidate}: {result['error']}\n{tail(entry['log'])}")
            print(f"client {args.id} is in the {candidate}")


def client_stop(args) -> None:
    state = load()
    entry = state["clients"].pop(args.id, None)
    if entry is None:
        raise HarnessError(f"this driver started no client {args.id}")
    stop_client(args.id, entry)
    save(state)


def stop_client(name: str, entry: dict) -> None:
    if alive(entry):
        with contextlib.suppress(HarnessError, OSError):
            ask(name, "quit", 10)
        wait_until(lambda: not alive(entry), 10)
        end(entry)
    print(f"client {name} ({entry['pid']}) stopped")


# --- commands -------------------------------------------------------------------------------------------------------

def ask(name: str, command: str, timeout: float) -> dict:
    """Hands a client one command and waits for its answer."""
    entry = load()["clients"].get(name)
    if not alive(entry):
        raise HarnessError(f"client {name} is not running" + (f"; its log is {entry['log']}" if entry else ""))
    inbox, outbox = CHANNELS / name / "inbox", CHANNELS / name / "outbox"
    if not wait_until(lambda: (outbox / "ready.json").exists() or not alive(entry), timeout):
        raise HarnessError(f"client {name} is still starting; its log is {entry['log']}")
    taken = [int(p.stem) for folder in (inbox, outbox) for p in folder.iterdir() if p.stem.isdigit()]
    seq = max(taken, default=0) + 1
    temp = inbox / f"{os.getpid()}.tmp"
    temp.write_text(command, encoding="utf-8")
    while True:
        try:
            # Fails if another shell took the number first: on Windows a rename never replaces, elsewhere a link doesn't.
            if WINDOWS:
                os.rename(temp, inbox / f"{seq}.cmd")
            else:
                os.link(temp, inbox / f"{seq}.cmd")
                temp.unlink()
            break
        except FileExistsError:
            seq += 1

    answer = outbox / f"{seq}.json"

    def ready():
        if answer.exists():
            return True
        if not alive(entry):
            if answer.exists():
                return True
            raise HarnessError(f"client {name} stopped:\n{tail(entry['log'])}")
        return False

    if not wait_until(ready, timeout, 0.03):
        raise HarnessError(f"no answer to '{command}' in {timeout} s; the client may be frozen: {entry['log']}")
    return json.loads(answer.read_text(encoding="utf-8"))


def show_nodes(nodes: list[dict]) -> list[str]:
    """One short line a control, set in under the control that holds it."""
    lines, holders = [], []
    for node in nodes:
        while holders and not node["path"].startswith(holders[-1] + "."):
            holders.pop()
        lines.append(" " * len(holders) + show_node(node))
        holders.append(node["path"])
    return lines


def show_node(node: dict) -> str:
    parts = [f"@{node['id']}", node["type"]]
    if "name" in node:
        parts.append(f"#{node['name']}")
    if node.get("text"):
        text = node["text"].strip().replace("\n", " / ")
        parts.append(f'"{text[:300]}{"..." if len(text) > 300 else ""}"')
    parts.append("[" + ",".join(str(n) for n in node["rect"]) + "]")
    if "is" in node:
        parts.append(f"({node['is']})")
    return " ".join(parts)


def show_item(item) -> str:
    """A part of an answer: an entity, a popup or a chat line in short, and anything else as JSON."""
    if isinstance(item, dict) and "local" in item:
        return (f"{item['id']} {item.get('proto', '-')} \"{item['name']}\" at {item['pos'][0]},{item['pos'][1]}"
                f" on map {item['map']}" + (f", grid {item['grid']}" if "grid" in item else ""))
    if isinstance(item, dict) and item.keys() == {"ago", "kind", "text"}:
        return f"{item['ago']} s ago, {item['kind']}: {item['text'].strip()}"
    return item if isinstance(item, str) else json.dumps(item, ensure_ascii=False)


def show(name: str, result: dict, raw: bool) -> str:
    """The answer as text. The UI becomes one short line a control, which costs far fewer tokens than its JSON."""
    if raw:
        return json.dumps(result, ensure_ascii=False)
    if not result["ok"]:
        return f"FAILED: {result['error']}"
    data = result.get("data")
    if isinstance(data, dict) and "nodes" in data:
        return "\n".join([f"window {data['size'][0]}x{data['size'][1]}, {len(data['nodes'])} controls"
                          + (f", {data['hidden']} more scrolled away or covered (--hidden)" if data["hidden"] else ""),
                          *show_nodes(data["nodes"])])
    if isinstance(data, dict):
        for key in ("file", "folder"):
            if key in data:
                data[key] = str(CHANNELS / name / data[key])
        lines = []
        for key, value in data.items():
            if isinstance(value, list) and value and isinstance(value[0], dict):
                lines += [f"{key}:", *(f"  {show_item(item)}" for item in value)]
            else:
                lines.append(f"{key}: {show_item(value)}")
        return "\n".join(lines)
    if isinstance(data, list):
        return "\n".join(map(show_item, data))
    return str(data) if data is not None else "ok"


def send(args) -> int:
    result = ask(args.id, " ".join(args.command), args.timeout)
    print(show(args.id, result, args.json))
    return 0 if result["ok"] else 1


def script(args) -> int:
    """Runs a file of commands. "#" starts a comment, and "-" before a command lets it fail."""
    lines = sys.stdin.read() if args.file == "-" else Path(args.file).read_text(encoding="utf-8")
    for line in lines.splitlines():
        command = line.strip()
        if not command or command.startswith("#"):
            continue
        may_fail = command.startswith("-")
        command = command.removeprefix("-").strip()
        result = ask(args.id, command, args.timeout)
        print(f"> {command}\n{show(args.id, result, args.json)}", flush=True)
        if not result["ok"] and not may_fail:
            return 1
    return 0


def clip(args) -> None:
    """Joins a recording's frames, each shown until the next one, so dropped frames don't speed it up."""
    folder = CHANNELS / args.id / "shots" / args.name
    frames = sorted(folder.glob("*.png"))
    if not frames:
        raise HarnessError(f"no frames in {folder}")
    if not shutil.which("ffmpeg"):
        raise HarnessError(f"ffmpeg is not installed; the frames are in {folder}")
    lines = []
    for frame, after in zip(frames, [*frames[1:], None]):
        slots = int(after.stem) - int(frame.stem) if after else 1
        lines += [f"file '{frame.as_posix()}'", f"duration {slots / args.fps:.4f}"]
    listing = WORK / f"clip-{args.id}.txt"
    listing.write_text("\n".join(lines) + "\n", encoding="utf-8")
    out = Path(args.out).resolve()
    out.parent.mkdir(parents=True, exist_ok=True)
    done = subprocess.run(["ffmpeg", "-y", "-loglevel", "error", "-f", "concat", "-safe", "0", "-i", str(listing),
                           "-vf", f"fps={args.fps:g},pad=ceil(iw/2)*2:ceil(ih/2)*2", "-c:v", "libx264", "-crf", "20",
                           "-pix_fmt", "yuv420p", "-movflags", "+faststart", str(out)], check=False)
    if done.returncode:
        raise HarnessError("ffmpeg failed")
    print(f"{out}, {len(frames)} frames")


# --- the rest -------------------------------------------------------------------------------------------------------

def up(args) -> None:
    if args.build or not MODULE.exists() or not (BIN / f"Content.Server/Content.Server{EXE}").exists():
        build(args.config)
    server_start(args)
    args.cvar = args.client_cvar
    client_start(args)


def down(_args) -> None:
    state = load()
    for name, entry in state["clients"].items():
        stop_client(name, entry)
    if state["server"]:
        end(state["server"])
        print(f"server {state['server']['pid']} stopped")
    save({})


def status(_args) -> None:
    state = load()
    server = state["server"]
    print("server: " + (f"running, port {server['port']}, pid {server['pid']}" if alive(server) else "not running"))
    for name, entry in state["clients"].items():
        print(f"client {name}: " + (f"running, pid {entry['pid']}" if alive(entry) else f"stopped, log {entry['log']}"))


def sandbox(args) -> None:
    """Loads the game with the sandbox on and without the harness, as a player's client does."""
    need_build(False)
    log = WORK / "sandbox.log"
    entry = launch([str(CLIENT_BIN / f"Content.Client{EXE}"), "--self-contained", "--headless", "--loglevel",
                    "res.mod=Debug"], log, {"ROBUST_DISABLE_SANDBOX": "0"})

    def text():
        return log.read_text(encoding="utf-8", errors="replace")

    try:
        wait_until(lambda: "DONE loading modules" in text() or "loading content assemblies" in text() or not alive(entry),
                   args.timeout, 0.5)
    finally:
        end(entry)
    lines = text().splitlines()
    wrong = [line for line in lines if "Sandbox violation" in line or "failed type checks" in line]
    if wrong:
        raise HarnessError("the sandbox refuses this client:\n" + "\n".join(wrong[:20]))
    if not any("Verified assemblies" in line for line in lines) or not any("DONE loading modules" in line for line in lines):
        raise HarnessError(f"the client did not get as far as the check:\n{tail(log)}")
    print("the sandbox accepts this client")


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    commands = parser.add_subparsers(dest="verb", required=True)

    def add(name, run, parent=commands, **extra):
        sub = parent.add_parser(name, **extra)
        sub.set_defaults(run=run)
        return sub

    def server_options(sub):
        sub.add_argument("--lobby", action="store_true", help="wait in the lobby instead of starting the round")
        sub.add_argument("--map", help="the station prototype to load; the development map otherwise")
        sub.add_argument("--port", type=int)
        sub.add_argument("--fresh", action="store_true", help="forget the characters and records of earlier runs")
        sub.add_argument("--cvar", action="append", default=[], metavar="NAME=VALUE", help="a server setting")
        sub.add_argument("--timeout", type=float, default=300)

    def client_options(sub):
        sub.add_argument("id")
        sub.add_argument("--user", help="the user name; the id otherwise")
        sub.add_argument("--size", default="1280x720")
        sub.add_argument("--show", action="store_true", help="leave the window on the screen")
        sub.add_argument("--sound", action="store_true", help="play sound")

    sub = add("build", lambda a: build(a.config), help="build the server, the client and the harness")
    sub.add_argument("--config", default="DebugOpt")

    sub = add("up", up, help="from nothing to a client in the game")
    client_options(sub)
    server_options(sub)
    sub.add_argument("--client-cvar", action="append", default=[], metavar="NAME=VALUE")
    sub.add_argument("--build", action="store_true", help="build first even if there is a build")
    sub.add_argument("--config", default="DebugOpt")
    sub.set_defaults(wait=True)

    add("down", down, help="stop everything this driver started")
    add("status", status, help="what is running")

    server = commands.add_parser("server").add_subparsers(required=True)
    server_options(add("start", server_start, server))
    add("stop", server_stop, server)

    client = commands.add_parser("client").add_subparsers(required=True)
    sub = add("start", client_start, client)
    client_options(sub)
    sub.add_argument("--cvar", action="append", default=[], metavar="NAME=VALUE", help="a client setting")
    sub.add_argument("--timeout", type=float, default=300)
    sub.set_defaults(wait=False)
    add("stop", client_stop, client).add_argument("id")

    for name, run in (("send", send), ("script", script)):
        sub = add(name, run)
        sub.add_argument("--json", action="store_true", help="print the raw answer")
        sub.add_argument("--timeout", type=float, default=150)
        sub.add_argument("id")
        if name == "send":
            sub.add_argument("command", nargs=argparse.REMAINDER)
        else:
            sub.add_argument("file", help="a file of commands, or - for standard input")

    sub = add("clip", clip, help="turn a recording into an mp4")
    sub.add_argument("id")
    sub.add_argument("name")
    sub.add_argument("out")
    sub.add_argument("--fps", type=float, default=20, help="the rate it was recorded at")

    sub = add("sandbox", sandbox, help="check that the client passes the sandbox players run it in")
    sub.add_argument("--timeout", type=float, default=180)

    if hasattr(sys.stdout, "reconfigure"):
        sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    args = parser.parse_args()
    try:
        return args.run(args) or 0
    except HarnessError as problem:
        print(f"harness: {problem}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    sys.exit(main())
