import hashlib
import json
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).parents[2] / "tools"))
import night_check as nc  # noqa: E402

NEW, OLD = "0.2.0-dev.33.42", "0.2.0-dev.33.38"
GOOD = {"version": "0.9.0", "started": "b", "ok": True, "passed": 9, "failed": 0, "skipped": 0, "results": []}
BAD = {**GOOD, "ok": False, "passed": 8, "failed": 1, "results": [
    {"name": "Full", "outcome": "fail", "message": "expected 3 at 192.168.1.5 for 76561190000000001 in /home/somebody/x"}, {"name": "Fine", "outcome": "pass", "message": None}]}


class FakeServer:
    def __init__(self, **over):
        self.did, self.version = [], OLD
        self.running, self.playing, self.report, self.fail = True, 0, GOOD, {}
        self.__dict__.update(over)

    def kiln(self): return self.version
    def is_running(self): return self.running
    def players(self): return self.playing
    def channel(self): return "beta"

    def __getattr__(self, name):
        def call(*args):
            self.did.append(name)
            if name in self.fail: raise self.fail[name]
            return self.report if name == "test" else None
        return call


class FakeWeb:
    def __init__(self, newest=NEW, broken=False): self.newest, self.broken, self.issues = newest, broken, []
    def newest_kiln(self, channel): self.channel = channel; return self.newest
    def released_mod(self, folder): return "0.9.0", Path("mod.kiln")

    def report(self, title, body):
        if self.broken: raise OSError("no network")
        self.issues.append((title, body))


class NightTests(unittest.TestCase):
    def setUp(self):
        self.folder = tempfile.TemporaryDirectory()
        self.addCleanup(self.folder.cleanup)
        self.lines = []

    def night(self, server, web=None, **options):
        self.web = web or FakeWeb()
        store = nc.Store(Path(self.folder.name) / "state.json")
        return nc.night(server, self.web, store, self.lines.append, **options)

    def test_a_good_kiln_stays_and_the_world_is_as_before(self):
        server = FakeServer()
        self.assertTrue(self.night(server))
        self.assertEqual(server.did, ["stop", "save_all", "install", "test", "put_back"])
        self.assertEqual(self.web.issues, [])
        self.assertEqual(self.web.channel, "beta")

    def test_nothing_happens_without_a_newer_kiln(self):
        for version in (NEW, "0.2.0-dev.33.100"):
            server = FakeServer(version=version)
            self.assertTrue(self.night(server))
            self.assertEqual(server.did, [])

    def test_nothing_happens_when_somebody_may_play_or_the_server_is_stopped(self):
        for server, fine in ((FakeServer(playing=1), True), (FakeServer(playing=None), False), (FakeServer(running=False), True)):
            self.assertEqual(self.night(server), fine)
            self.assertEqual(server.did, [])

    def test_a_failed_test_brings_the_server_back_and_opens_one_issue(self):
        server = FakeServer(report=BAD)
        self.assertTrue(self.night(server))
        self.assertEqual(server.did, ["stop", "save_all", "install", "test", "restore_all"])
        [(title, body)] = self.web.issues
        self.assertEqual(title, f"Kiln {NEW}: the mod needs a look")
        self.assertIn("Full: expected 3", body)
        self.assertNotIn("Fine", body)
        for secret in ("192.168.1.5", "76561190000000001", "/home/somebody"): self.assertNotIn(secret, body)
        again = FakeServer(report=BAD)
        self.assertTrue(self.night(again))
        self.assertEqual((again.did, self.web.issues), ([], []))

    def test_a_mod_that_does_not_start_is_a_problem_too(self):
        server = FakeServer(fail={"install": nc.Problem("The mod does not start.", ["[E] mod"])})
        self.night(server)
        self.assertEqual(server.did[-1], "restore_all")
        self.assertIn("The mod does not start.", self.web.issues[0][1])

    def test_a_run_of_another_version_or_without_tests_says_nothing_good(self):
        for report in ({**GOOD, "passed": 0}, {**GOOD, "version": "0.8.0"}, None):
            self.setUp()
            server = FakeServer(report=report)
            self.night(server)
            self.assertEqual(server.did[-1], "restore_all")

    STUCK = "The night check does not finish"

    def test_trouble_that_is_not_the_mods_is_told_once_on_the_third_night(self):
        for night in range(1, 6):
            server = FakeServer(fail={"install": OSError("download broke")})
            # Kiln has a new version nearly every day: the nights count, not the version.
            self.assertFalse(self.night(server, FakeWeb(newest=f"0.2.0-dev.33.{50 + night}")))
            self.assertEqual(server.did[-1], "restore_all")
            self.assertEqual([title for title, _ in self.web.issues], [self.STUCK] if night == 3 else [])

    def test_a_check_that_never_starts_is_told_too(self):
        broken = FakeWeb()
        broken.released_mod = lambda folder: 1 / 0
        for night, web in enumerate((None, broken, None), 1):
            server = FakeServer(playing=0 if web else None)
            self.assertFalse(self.night(server, web))
            self.assertEqual(server.did, [])
            self.assertEqual([title for title, _ in self.web.issues], [self.STUCK] if night == 3 else [])

    def test_a_night_that_finishes_starts_the_count_again(self):
        for _ in range(3): self.night(FakeServer(playing=None))
        self.night(FakeServer())
        for night in (1, 2, 3):
            self.night(FakeServer(playing=None), FakeWeb(newest="0.2.0-dev.33.43"))
            self.assertEqual(len(self.web.issues), 1 if night == 3 else 0)

    def test_a_failed_copy_changes_nothing(self):
        server = FakeServer(fail={"save_all": OSError("disk full")})
        self.assertFalse(self.night(server))
        self.assertEqual(server.did, ["stop", "save_all", "start"])

    def test_a_server_that_does_not_come_back_is_told_at_once(self):
        server = FakeServer(report=BAD, fail={"restore_all": OSError("broken")})
        self.assertFalse(self.night(server))
        self.assertIn("did not come back", self.web.issues[-1][1])
        again = FakeServer()
        self.assertFalse(self.night(again))
        self.assertEqual((again.did, self.web.issues), ([], []))

    def test_a_night_cut_short_is_told_and_nothing_more_is_tried(self):
        nc.Store(Path(self.folder.name) / "state.json").set("busy", NEW)
        server = FakeServer(running=False)
        self.assertFalse(self.night(server))
        self.assertEqual((server.did, len(self.web.issues)), ([], 1))

    def test_an_issue_that_could_not_be_opened_is_opened_the_next_night(self):
        self.night(FakeServer(report=BAD), FakeWeb(broken=True))
        server = FakeServer(report=BAD)
        self.night(server)
        self.assertEqual((server.did, len(self.web.issues)), ([], 1))

    def test_a_rehearsal_brings_the_server_back_and_tells_nobody(self):
        server = FakeServer()
        self.assertTrue(self.night(server, rehearse=True))
        self.assertEqual(server.did[-1], "restore_all")
        self.assertEqual(self.web.issues, [])
        again = FakeServer()
        self.night(again)
        self.assertIn("put_back", again.did)


class PartsTests(unittest.TestCase):
    def test_versions(self):
        self.assertTrue(nc.is_newer("0.2.0-dev.33.42", "0.2.0-dev.33.9"))
        self.assertTrue(nc.is_newer("0.2.0", "0.2.0-dev.99"))
        self.assertTrue(nc.is_newer("1.0.6-beta.2", "0.2.0-dev.33.47"))
        self.assertFalse(nc.is_newer("0.2.0-dev.33.38", "0.2.0-dev.33.38"))
        for bad in ("latest", "1.0; rm -rf /", "", None):
            with self.assertRaises(ValueError): nc.parts(bad)

    def test_the_ways_kiln_writes_a_version(self):
        for written, plain in {"1.0.6+beta.2": "1.0.6-beta.2", "1.0.6+20270102.f8fe39b.beta.2": "1.0.6-beta.2", "1.0.6-beta.2": "1.0.6-beta.2",
                               "0.2.0-dev.33.47+20261231.9f6fa2b": "0.2.0-dev.33.47", "1.0.6+20270102.f8fe39b": "1.0.6", "1.0.6": "1.0.6"}.items():
            self.assertEqual(nc.plain(written), plain, written)

    def test_players_in_the_answer_of_a_server(self):
        reply = b"\xff\xff\xff\xffI\x11Name\0Map\0Folder\0Game\0\x00\x00\x02\x10\x00dl"
        self.assertEqual(nc.players_in(reply), 2)
        for bad in (b"", b"\xff\xff\xff\xffA1234", reply[:20]): self.assertIsNone(nc.players_in(bad))


class WebTests(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.folder, self.sent, self.methods = Path(folder.name), [], []
        self.answers = {"updates/dev/latest.json": {"version": NEW}, "updates/beta/latest.json": {"version": "1.0.6+beta.2"}, "issues?": [], "issues": {}, "comments": {}, "releases/latest": {
            "tag_name": "v0.9.0", "assets": [{"name": "x.zip"}, {"name": "kiln-chest-sorter-0.9.0.kiln", "digest": "sha256:" + hashlib.sha256(b"mod").hexdigest(),
                                                "browser_download_url": "https://github.com/file"}]}}
        self.key = self.folder / "key"
        self.key.write_text("secret\n")
        self.web = nc.Web(self.key, self.fetch)

    def fetch(self, url, token=None, data=None, method=None):
        self.sent.append((url, token, data))
        self.methods.append(method)
        if url.endswith("/file"): return b"mod"
        return json.dumps(next(v for k, v in self.answers.items() if k in url)).encode()

    def test_the_newest_kiln_and_the_released_mod(self):
        self.assertEqual(self.web.newest_kiln("dev"), NEW)
        self.assertEqual(self.web.newest_kiln("beta"), "1.0.6-beta.2")
        version, file = self.web.released_mod(self.folder)
        self.assertEqual((version, file.name, file.read_bytes()), ("0.9.0", "kiln-chest-sorter-0.9.0.kiln", b"mod"))
        self.assertTrue(all(token is None for _, token, _ in self.sent))

    def test_another_file_than_the_released_one_is_refused(self):
        self.answers["releases/latest"]["assets"][1]["digest"] = "sha256:00"
        with self.assertRaises(RuntimeError): self.web.released_mod(self.folder)

    def test_a_new_issue(self):
        self.web.report("title", "body")
        url, token, data = self.sent[-1]
        self.assertTrue(url.endswith("/kiln-chest-sorter/issues"))
        self.assertEqual((token, data), ("secret", {"title": "title", "body": "body"}))

    def test_one_issue_for_a_kiln_also_when_the_daily_check_opened_it(self):
        self.answers["issues?"] = [{"number": 7, "title": "title", "state": "open"}]
        self.web.report("title", "body")
        url, _, data = self.sent[-1]
        self.assertTrue(url.endswith("/issues/7/comments"))
        self.assertEqual(data, {"body": "body"})

    def test_a_closed_issue_opens_again(self):
        self.answers["issues?"] = [{"number": 7, "title": "title", "state": "closed"}]
        self.answers["issues/7"] = {}
        self.web.report("title", "body")
        self.assertEqual([url.split("/issues")[1] for url, *_ in self.sent[1:]], ["/7/comments", "/7"])
        self.assertEqual((self.methods[-1], self.sent[-1][1:]), ("PATCH", ("secret", {"state": "open"})))

    def test_no_key_no_issue(self):
        self.key.unlink()
        with self.assertRaises(RuntimeError): self.web.report("title", "body")
        self.assertEqual(self.sent, [])


class ServerTests(unittest.TestCase):
    """The real steps on a folder, with docker replaced."""

    JOIN = "[I 17:07:01.100] [service:kiln-players.dll] players: joined slot 0 entity 1 'x' (steam 1, admin 0, perms 0x0) [event 1]\n"
    LEAVE = JOIN.replace("joined", "left")

    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.root = Path(folder.name) / "kiln-enshrouded-test"
        self.kiln = self.root / "data/server/kiln"
        for path, text in {"compose.yml": "x", ".env": f"SECRET=1\nKILN_VERSION={OLD}\nOTHER=2\n", "data/server/savegame/world": "before",
                           "data/server/enshrouded_server.json": '{"queryPort": 15647}', "data/server/kiln/.install.json": json.dumps({"runtime": {"version": OLD}}),
                           "data/server/kiln/mods/kiln-chest-sorter-trial.kiln": "trial", "data/server/kiln/mods/other.kiln": "other",
                           "data/server/kiln/data/kiln-chest-sorter/categories.json": "mine", "data/server/kiln/config/kiln-chest-sorter.json": "set",
                           "data/server/kiln/control/x": "", "data/server/kiln/logs/tests/x": ""}.items():
            file = self.root / path
            file.parent.mkdir(parents=True, exist_ok=True)
            file.write_text(text)
        self.mod = Path(folder.name) / "kiln-chest-sorter-0.9.0.kiln"
        self.mod.write_text("release")
        self.calls, self.starts, self.asked = [], 0, 0
        (self.kiln / "logs/kiln.log").write_text(self.JOIN + self.LEAVE)
        self.updates_to, self.report, self.is_active = NEW, GOOD, True
        self.server = nc.Server(self.root, self.run_fake, lambda s: self.tick(), self.clock)
        self.time = 0

    def clock(self): return self.time

    def tick(self):
        self.time += 5
        command = self.kiln / "control/night.cmd"
        if command.exists():
            self.assertEqual(command.read_text(), "test kiln-chest-sorter\n")
            command.unlink()
            if self.report: (self.kiln / "logs/tests/kiln-chest-sorter.json").write_text(json.dumps(self.report))

    def boot(self):
        self.starts += 1
        active = "[mod:kiln-chest-sorter] active" if self.is_active else "[E 1] [host] mod kiln-chest-sorter failed: no such method\n[E 1] [mod:other] a secret"
        (self.kiln / "logs/kiln.log").write_text(f"start {self.starts}\nlifecycle: server started\n{active}\n")

    def run_fake(self, args, timeout, cwd=None):
        self.calls.append(args)
        text = " ".join(args)
        if args[0] == "cp": return nc.run(args, timeout, cwd)
        if text.startswith(("docker compose up", "docker compose start")): self.boot()
        if "kiln-update" in text:
            (self.kiln / ".install.json").write_text(json.dumps({"runtime": {"version": self.updates_to + "+20261229.abc"}}))
            self.boot()
        if "inspect" in text: return "true\n"
        if "python3" in text: return (b"\xff\xff\xff\xffI\x11N\0M\0F\0G\0\x00\x00" + bytes([self.asked]) + b"\x10").hex()
        return ""

    def test_the_channel_is_the_one_of_the_server(self):
        self.assertEqual(self.server.channel(), "dev")
        for line, channel in {"KILN_CHANNEL=beta": "beta", "KILN_CHANNEL='beta'  # as in the launcher": "beta", "KILN_CHANNEL=": "dev"}.items():
            (self.root / ".env").write_text(f"SECRET=1\n{line}\nKILN_VERSION=latest\n")
            self.assertEqual(self.server.channel(), channel, line)
        (self.root / ".env").write_text("KILN_CHANNEL=../x\n")
        with self.assertRaises(RuntimeError): self.server.channel()

    def test_the_installed_beta(self):
        (self.kiln / ".install.json").write_text(json.dumps({"runtime": {"version": "1.0.6+20270102.f8fe39b.beta.2"}}))
        self.assertEqual(self.server.kiln(), "1.0.6-beta.2")

    def test_only_the_test_server(self):
        with self.assertRaises(ValueError): nc.Server(self.root.parent / "kiln-enshrouded", self.run_fake)

    def test_nobody_plays_when_the_server_and_its_log_say_so(self):
        log = self.kiln / "logs/kiln.log"
        for text, asked, players in (("", 0, 0), (self.JOIN + self.LEAVE, 0, 0), ((self.JOIN + self.LEAVE) * 3, 0, 0), (self.JOIN, 1, 1),
                                     (self.JOIN + self.LEAVE, 1, 1), (self.JOIN, 0, None),
                                     (self.JOIN + self.JOIN.replace("slot 0", "slot 1") + self.LEAVE, 0, None)):
            log.write_text("start\n" + text)
            self.asked = asked
            self.assertEqual(self.server.players(), players)
        log.unlink()
        self.assertIsNone(self.server.players())

    def test_a_kiln_that_works(self):
        self.server.stop()
        self.server.save_all()
        self.server.install(NEW, self.mod)
        self.assertEqual((self.root / ".env").read_text(), f"SECRET=1\nKILN_VERSION={NEW}\nOTHER=2\n")
        self.assertEqual(sorted(p.name for p in (self.kiln / "mods").iterdir()), ["kiln-chest-sorter-0.9.0.kiln", "other.kiln"])
        self.assertEqual(self.server.test(), GOOD)
        (self.root / "data/server/savegame/world").write_text("chests of the tests")
        self.server.put_back()
        self.assertEqual((self.root / "data/server/savegame/world").read_text(), "before")
        self.assertEqual(sorted(p.name for p in (self.kiln / "mods").iterdir()), ["kiln-chest-sorter-trial.kiln", "other.kiln"])
        self.assertIn(NEW, (self.kiln / ".install.json").read_text())
        self.assertEqual(self.server.kiln(), NEW)

    def test_the_way_back(self):
        self.server.stop()
        self.server.save_all()
        self.server.install(NEW, self.mod)
        (self.root / "data/server/savegame/world").write_text("new")
        self.server.restore_all()
        self.assertEqual(self.server.kiln(), OLD)
        self.assertIn(OLD, (self.kiln / ".install.json").read_text())
        self.assertEqual((self.root / "data/server/savegame/world").read_text(), "before")
        self.assertTrue((self.root / "night/failed-logs/kiln.log").exists())
        self.assertFalse((self.root / "night/failed").exists())

    def test_a_mod_that_does_not_start(self):
        self.server.stop()
        self.server.save_all()
        self.server.up = lambda: None
        self.is_active = False
        with self.assertRaises(nc.Problem) as caught: self.server.install(NEW, self.mod)
        self.assertEqual(caught.exception.lines, ["[host] mod kiln-chest-sorter failed: no such method"])

    def test_an_update_that_did_not_come_is_not_the_mods_fault(self):
        self.updates_to = OLD
        self.server.stop()
        self.server.save_all()
        with self.assertRaises(RuntimeError): self.server.install(NEW, self.mod)

    def test_an_old_report_is_no_answer(self):
        (self.kiln / "logs/tests/kiln-chest-sorter.json").write_text(json.dumps(GOOD))
        self.report = None
        self.assertIsNone(self.server.test())


if __name__ == "__main__":
    unittest.main()
