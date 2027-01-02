#!/usr/bin/env python3
"""Tries the released mod on a test server when a new Kiln is out: updates Kiln, runs the mod's tests in the game.

    night_check.py --root <folder of the test server> [--rehearse]

All good: the server keeps the new Kiln, its world is put back as it was. A problem: the whole server is put back as it was and
one issue is opened. Nothing happens while somebody plays. Made for cron; needs Python and docker, nothing else.
"""
import argparse
import fcntl
import hashlib
import json
import os
import re
import shutil
import subprocess
import sys
import time
import urllib.request
from datetime import datetime
from pathlib import Path

MOD = "kiln-chest-sorter"
SERVER = "kiln-enshrouded-test"  # the folder and the container; no other server is ever touched
REPO = "https://api.github.com/repos/lokidata/kiln-chest-sorter"
NEWEST_KILN = "https://frostdev.io/kiln/updates/{}/latest.json"  # the channel: dev or beta
TRIES = 3
STUCK = "The night check does not finish"

ASK_PLAYERS = r"""
import socket, sys
ask = b"\xff\xff\xff\xffTSource Engine Query\0"
s = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
s.settimeout(5)
to = ("127.0.0.1", int(sys.argv[1]))
s.sendto(ask, to)
got = s.recv(4096)
if got[4:5] == b"A":
    s.sendto(ask + got[5:9], to)
    got = s.recv(4096)
print(got.hex())
"""


class Problem(Exception):
    """The mod does not work with this Kiln. Anything else that goes wrong is not the mod's fault."""

    def __init__(self, what, lines=()):
        super().__init__(what)
        self.lines = list(lines)


def plain(version):
    """A version of Kiln as its downloads are named. A beta is published as 1.0.6+beta.2 and installed as 1.0.6+<build>.beta.2: both are 1.0.6-beta.2."""
    core, _, build = version.partition("+")
    beta = re.search(r"(?:^|\.)beta\.(\d+)$", build)
    return f"{core}-beta.{beta[1]}" if beta else core


def parts(version):
    if not isinstance(version, str) or not re.fullmatch(r"\d+\.\d+\.\d+(-[a-z]+(\.\d+)*)?", version):
        raise ValueError("not a Kiln version")
    core, _, pre = version.partition("-")
    # A release comes after its own previews.
    return [int(n) for n in core.split(".")], not pre, [int(n) for n in pre.split(".")[1:]]


def is_newer(version, than):
    return parts(version) > parts(than)


def players_in(reply):
    """The number of players in a server's answer (A2S_INFO), None when it says nothing of the sort."""
    if reply[:5] != b"\xff\xff\xff\xffI": return None
    at = 6
    for _ in range(4):  # name, map, folder, game
        at = reply.find(b"\0", at) + 1
        if not at: return None
    return reply[at + 2] if len(reply) > at + 2 else None


def public(text):
    """What an open issue may show."""
    text = re.sub(r"\b\d{1,3}(\.\d{1,3}){3}\b", "<address>", str(text))
    text = re.sub(r"\b\d{17}\b", "<player>", text)
    text = re.sub(r"/(home|root|data)/\S*", "<path>", text)
    return text.replace("`", "'").replace("\n", " ")[:300]


def run(args, timeout, cwd=None):
    done = subprocess.run(args, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, timeout=timeout, cwd=cwd, text=True, errors="replace")
    if done.returncode:
        raise RuntimeError(f"{' '.join(args[:3])} ended with {done.returncode}: {done.stdout[-500:]}")
    return done.stdout


class Store:
    """What is remembered from one night to the next."""

    def __init__(self, file):
        self.file = file
        self.values = json.loads(file.read_text()) if file.exists() else {}

    def get(self, key, default=None): return self.values.get(key, default)

    def set(self, key, value):
        self.values[key] = value
        new = self.file.with_suffix(".tmp")
        new.write_text(json.dumps(self.values, indent=1))
        new.replace(self.file)


class Web:
    def __init__(self, key_file, fetch=None):
        self.key_file, self.fetch = key_file, fetch or self._fetch

    @staticmethod
    def _fetch(url, token=None, data=None, method=None):
        headers = {"User-Agent": MOD, "Accept": "application/json" if "api." in url else "*/*"}
        if token: headers["Authorization"] = f"Bearer {token}"
        body = json.dumps(data).encode() if data else None
        with urllib.request.urlopen(urllib.request.Request(url, body, headers, method=method), timeout=60) as answer: return answer.read()

    def newest_kiln(self, channel): return plain(json.loads(self.fetch(NEWEST_KILN.format(channel)))["version"])

    def released_mod(self, folder):
        release = json.loads(self.fetch(f"{REPO}/releases/latest"))
        version = release["tag_name"].removeprefix("v")
        asset = next(a for a in release["assets"] if a["name"] == f"{MOD}-{version}.kiln")
        content = self.fetch(asset["browser_download_url"])
        if asset["digest"] != "sha256:" + hashlib.sha256(content).hexdigest(): raise RuntimeError("the download is not the released file")
        file = Path(folder) / asset["name"]
        file.write_bytes(content)
        return version, file

    def report(self, title, body):
        if not self.key_file.exists(): raise RuntimeError("no GitHub key")
        key = self.key_file.read_text().strip()
        known = json.loads(self.fetch(f"{REPO}/issues?state=all&per_page=100", key))
        same = next((i for i in known if i["title"] == title), None)
        if not same:
            self.fetch(f"{REPO}/issues", key, {"title": title, "body": body})
            return
        self.fetch(f"{REPO}/issues/{same['number']}/comments", key, {"body": body})
        if same["state"] == "closed": self.fetch(f"{REPO}/issues/{same['number']}", key, {"state": "open"}, "PATCH")


class Server:
    def __init__(self, root, run=run, sleep=time.sleep, clock=time.monotonic):
        self.root = Path(root)
        if self.root.name != SERVER: raise ValueError(f"only {SERVER}")
        self.run, self.sleep, self.clock = run, sleep, clock
        self.game = self.root / "data/server"
        self.mods = self.game / "kiln"
        self.night = self.root / "night"
        self.copy = self.night / "copy"

    def compose(self, *args): return self.run(["docker", "compose", *args], 300, self.root)

    def kiln(self):
        return plain(json.loads((self.mods / ".install.json").read_text())["runtime"]["version"])

    def channel(self):
        """Kiln's channel in the server's own settings, as its container reads them."""
        found = re.search(r"(?m)^KILN_CHANNEL=(.*)$", (self.root / ".env").read_text())
        channel = found[1].split("#")[0].strip().strip("'\"") if found else ""
        if not re.fullmatch("[a-z]*", channel): raise RuntimeError("no channel of Kiln in .env")
        return channel or "dev"

    def is_running(self): return self.run(["docker", "inspect", "-f", "{{.State.Running}}", SERVER], 30).strip() == "true"

    def players(self):
        """How many play; None when that is not certain."""
        try:
            port = json.loads((self.game / "enshrouded_server.json").read_text())["queryPort"]
            count = players_in(bytes.fromhex(self.run(["docker", "exec", SERVER, "python3", "-c", ASK_PLAYERS, str(port)], 30).strip()))
            return None if count == 0 and self._playing((self.mods / "logs/kiln.log").read_text(errors="replace")) else count
        except Exception:
            return None

    @staticmethod
    def _playing(log):
        """The slots of the players that joined and did not leave, by Kiln's log, which begins again at each start."""
        slots = set()
        for what, slot in re.findall(r"(?m)^\[I [^\]]*\] \[service:[^\]]*\] players: (joined|left) slot (\d+) ", log):
            (slots.add if what == "joined" else slots.discard)(slot)
        return slots

    def _log(self):
        file = self.mods / "logs/kiln.log"
        return file.read_text(errors="replace").splitlines() if file.exists() else []

    def _wait(self, seconds, check):
        end = self.clock() + seconds
        while not (found := check()):
            if self.clock() > end: return None
            self.sleep(3)
        return found

    def _started(self, before):
        def check():
            log = self._log()
            return log[:1] != before and any("lifecycle: server started" in line for line in log)
        return self._wait(300, check)

    def stop(self): self.compose("stop")

    def up(self):
        before = self._log()[:1]
        self.compose("up", "-d")
        if not self._started(before): raise RuntimeError("the server does not start")

    start = up

    def _cp(self, source, target): self.run(["cp", "-a", "--reflink=auto", str(source), str(target)], 1800)

    def save_all(self):
        new = self.night / "copy.new"
        if new.exists(): shutil.rmtree(new)
        size = sum(os.lstat(os.path.join(folder, f)).st_size for folder, _, files in os.walk(self.root / "data") for f in files)
        if shutil.disk_usage(self.root).free < size * 1.2: raise RuntimeError("not enough room for a copy")
        new.mkdir(parents=True)
        for name in ("data", ".env", "compose.yml"): self._cp(self.root / name, new / name)
        if self.copy.exists(): shutil.rmtree(self.copy)
        new.rename(self.copy)

    def _mod_files(self, kiln):
        return [f for pattern in (f"mods/{MOD}*", f"data/{MOD}*", f"config/{MOD}*") for f in kiln.glob(pattern)]

    @staticmethod
    def _delete(path): shutil.rmtree(path) if path.is_dir() and not path.is_symlink() else path.unlink()

    def install(self, version, mod):
        parts(version)
        for old in self.mods.glob(f"mods/{MOD}*"): self._delete(old)
        shutil.copyfile(mod, self.mods / "mods" / mod.name)
        env = self.root / ".env"
        text, changed = re.subn(r"(?m)^KILN_VERSION=.*$", f"KILN_VERSION={version}", env.read_text())
        if changed != 1: raise RuntimeError("no KILN_VERSION in .env")
        env.write_text(text)
        self.up()
        before, failure = self._log()[:1], None
        try: self.run(["docker", "exec", SERVER, "kiln-update"], 1200)
        except Exception as e: failure = e
        if self.kiln() != version: raise RuntimeError(f"Kiln {version} was not installed: {failure}")
        if not self._started(before): raise Problem("The server does not start with this Kiln.")
        if not self._wait(60, lambda: any(f"[mod:{MOD}] active" in line for line in self._log())):
            errors = [m[1] for line in self._log() if (m := re.match(rf"\[[EW][^\]]*\] (.*\b{MOD}\b.*)", line))]
            raise Problem("The mod does not start.", errors[:10])

    def test(self):
        """The report of the mod's tests, None when there is none in time."""
        file = self.mods / f"logs/tests/{MOD}.json"
        read = lambda: json.loads(file.read_text()) if file.exists() else None
        before = (read() or {}).get("started")
        new = self.mods / "control/night.tmp"
        new.write_text(f"test {MOD}\n")
        new.rename(new.with_suffix(".cmd"))
        return self._wait(180, lambda: (r := read()) and r["started"] != before and r)

    def put_back(self):
        """The world and the mod as they were; the new Kiln stays."""
        self.stop()
        saved = self.copy / "data/server"
        for old in [self.game / "savegame", *self._mod_files(self.mods)]: self._delete(old)
        for file in [saved / "savegame", *self._mod_files(saved / "kiln")]: self._cp(file, self.game / file.relative_to(saved))
        self.up()

    def restore_all(self):
        self.stop()
        logs, failed = self.night / "failed-logs", self.night / "failed"
        for old in (logs, failed):
            if old.exists(): shutil.rmtree(old)
        if (self.mods / "logs").exists(): self._cp(self.mods / "logs", logs)
        failed.mkdir()
        (self.root / "data").rename(failed / "data")
        for name in ("data", ".env", "compose.yml"): (self.copy / name).replace(self.root / name)
        self.up()
        shutil.rmtree(failed)


def night(server, web, store, log, rehearse=False):
    """One night. False when something needs a look on the server itself."""

    def send():
        for title, body in list(store.get("unsent", {}).items()):
            try: web.report(title, body)
            except Exception as e: return log(f"The issue is not open yet: {e}")
            store.set("unsent", {t: b for t, b in store.get("unsent").items() if t != title})
            log(f"Issue: {title}")

    def tell(title, lines):
        log("\n".join([title, *lines]))
        if rehearse or title in store.get("told", []): return
        store.set("told", store.get("told", []) + [title])
        store.set("unsent", {**store.get("unsent", {}), title: "\n".join([*lines, "", "_Opened by the night check on the test server._"])})
        send()

    def stuck(why):
        """A night that could not finish, for a reason that is not the mod's."""
        log(f"Not finished: {why}")
        if rehearse: return False
        store.set("nights", store.get("nights", 0) + 1)
        if store.get("nights") >= TRIES:
            tell(STUCK, [f"{TRIES} nights in a row, for a reason that is not the mod's. The log on the test server says more."])
        return False

    send()
    if busy := store.get("busy"):
        tell(f"Kiln {busy}: the test server needs a look", ["The night check was cut short. It does nothing until somebody has looked at the test server."])
        return False
    try:
        if not server.is_running(): return log("The test server is stopped.") or True
        old, new = server.kiln(), web.newest_kiln(server.channel())
        if not is_newer(new, old): return log(f"No newer Kiln than {old}.") or True
        if new in store.get("tried", []) and not rehearse: return log(f"Kiln {new} was already tried.") or True
        players = server.players()
        if players is None: return stuck("it is not certain that nobody plays")
        if players: return log("Somebody plays.") or True
        version, mod = web.released_mod(store.file.parent)
    except Exception as e: return stuck(f"{type(e).__name__}: {e}")

    log(f"Kiln {old} -> {new}, mod {version}")
    store.set("busy", new)
    problem = trouble = None
    saved = False
    try:
        server.stop()
        server.save_all()
        saved = True
        server.install(new, mod)
        check(server.test(), version)
        log("All tests passed.")
        if not rehearse: server.put_back()
    except Problem as e: problem = e
    except Exception as e: trouble = e

    if problem or trouble or rehearse:
        log(f"Going back to Kiln {old}: {problem or trouble or 'rehearsal'}")
        try: server.restore_all() if saved else server.start()
        except Exception as e:
            log(f"The way back failed: {e}")
            tell(f"Kiln {new}: the test server needs a look", ["The test server did not come back after the night check. It does nothing until somebody has looked at it."])
            return False
    store.set("busy", None)

    if problem:
        tell(f"Kiln {new}: the mod needs a look", [f"The mod {version} was tried in the game with Kiln {new}. Kiln {old} was fine.", "", public(problem),
                                                   *[f"- `{public(line)}`" for line in problem.lines]])
    if trouble: return stuck(trouble)
    if not rehearse:
        store.set("tried", store.get("tried", []) + [new])
        store.set("nights", 0)
        store.set("told", [title for title in store.get("told", []) if title != STUCK])
    return True


def check(report, version):
    if not report: raise Problem("The tests in the game gave no answer.")
    if report["version"] != version: raise RuntimeError("the tests ran with another version of the mod")
    if report["ok"] and report["passed"] and not report["failed"] and not report["skipped"]: return
    raise Problem(f"Tests in the game: {report['passed']} passed, {report['failed']} failed, {report['skipped']} skipped.",
                  [f"{r['name']}: {r.get('message') or r['outcome']}" for r in report["results"] if r["outcome"] != "pass"][:10])


def main():
    options = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    options.add_argument("--root", type=Path, required=True, help="the folder of the test server")
    options.add_argument("--key", type=Path, default=Path.home() / ".config/kiln-night/github-token", help="the file with the GitHub key")
    options.add_argument("--rehearse", action="store_true", help="try the newest Kiln, then the way back; opens no issue")
    options = options.parse_args()
    server = Server(options.root.resolve())
    server.night.mkdir(mode=0o700, exist_ok=True)

    def log(text):
        line = f"{datetime.now():%Y-%m-%d %H:%M:%S} {text}"
        print(line, flush=True)
        with (server.night / "night.log").open("a") as file: file.write(line + "\n")

    with (server.night / "lock").open("w") as lock:
        try: fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except BlockingIOError: return 1
        try: return 0 if night(server, Web(options.key), Store(server.night / "state.json"), log, options.rehearse) else 1
        except Exception as e:
            log(f"Nothing done: {type(e).__name__}: {e}")
            return 1


if __name__ == "__main__":
    sys.exit(main())
