"""python -m unittest            – gyors tesztek, modell nélkül
LUMI_LIVE=1 python -m unittest – a helyi Ollamával is, HTTP-n keresztül"""
import json
import os
import tempfile
import threading
import time
import unittest
import urllib.error
import urllib.request
from unittest import mock
from http.server import ThreadingHTTPServer

import base64
import hang
import idojaras
import kepkereso
import memoria
import lumi_server as rs
import targyak

rs.memory = memoria.Memory(os.path.join(tempfile.mkdtemp(), "m.json"))      # a valódi emlékekhez nem nyúl

rs.toys = targyak.Toys(os.path.join(tempfile.mkdtemp(), "t.json"))

OBJ = ["asztal", "kanapé", "ablak"]


class Sanitize(unittest.TestCase):
    def test_valid(self):
        a = {"intent": "go_to", "target": "asztal", "speech": "Megyek!"}
        self.assertEqual(rs.think({"said": "x", "objects": OBJ}, lambda b: a), a)

    def test_unknown_target(self):
        r = rs.sanitize({"intent": "go_to", "target": "hűtő", "speech": "?"}, OBJ)
        self.assertEqual((r["intent"], r["target"]), ("look_at_user", ""))

    def test_missing_object_is_not_replaced(self):
        r = rs.sanitize({"asked_object": "hűtő", "intent": "go_to", "target": "asztal"}, OBJ)
        self.assertEqual((r["intent"], r["target"]), ("look_at_user", ""))
        self.assertIn("hűtő", r["speech"])

    def test_garbage(self):
        for bad in (None, [], {}, {"intent": "rm -rf"}):
            self.assertEqual(rs.sanitize(bad, OBJ)["intent"], "look_at_user")

    def test_autonomous_variety(self):
        seen = set()
        for _ in range(60):
            enum = rs.build_request({"objects": OBJ})[0]["format"]["properties"]["intent"]["enum"]
            self.assertEqual(len(enum), 3)
            seen.update(enum)
        self.assertEqual(seen, set(rs.INTENTS) - rs.ONLY_ASKED)
        self.assertEqual(rs.build_request({"said": "x"})[0]["format"]["properties"]["intent"]["enum"], rs.INTENTS)

    def test_stop_is_instant(self):
        def never(_):
            self.fail("nem kellett volna az agy")
        for said in ("Állj!", "Lumi, állj meg!", "Maradj ott, ahol vagy!", "Várj egy kicsit"):
            self.assertEqual(rs.think({"said": said}, never)["intent"], "stay")
        a = {"intent": "go_to", "target": "asztal", "speech": ""}
        self.assertEqual(rs.think({"said": "Állj az asztal mellé!", "objects": OBJ}, lambda b: a), a)

    def test_claude_answers_only_the_user(self):
        good = {"asked_object": "asztal", "intent": "go_to", "target": "asztal", "speech": "Megyek!"}
        with mock.patch.object(rs.claude, "ask", return_value=good) as c, mock.patch.object(rs, "BRAIN", "claude"), \
                mock.patch.object(rs, "_claude_rest_until", 0.0):
            self.assertEqual(rs.think({"said": "Menj az asztalhoz!", "objects": OBJ}, rs.ask_ollama)["target"], "asztal")
            self.assertIn("Menj az asztalhoz!", c.call_args[0][0])
            c.reset_mock()
            with mock.patch.object(rs.urllib.request, "urlopen", side_effect=OSError):
                with self.assertRaises(OSError):
                    rs.think({"objects": OBJ}, rs.ask_ollama)      # magától: helyi modell
            c.assert_not_called()

    def test_claude_failure_rests(self):
        with mock.patch.object(rs.claude, "ask", side_effect=RuntimeError("keret")) as c, \
                mock.patch.object(rs, "_claude_rest_until", 0.0):
            self.assertIsNone(rs.ask_claude("Szia", OBJ))
            self.assertIsNone(rs.ask_claude("Szia", OBJ))
            self.assertEqual(c.call_count, 1)

    def test_emoji_removed(self):
        self.assertEqual(rs.sanitize({"intent": "wave", "speech": "Szia! \U0001F60A"}, OBJ)["speech"], "Szia!")

    def test_target_dropped_when_not_needed(self):
        self.assertEqual(rs.sanitize({"intent": "wave", "target": "asztal"}, OBJ)["target"], "")


class Weather(unittest.TestCase):
    def test_summary(self):
        def fetch(url, params):
            if "geocoding" in url:
                return {"results": [{"name": "Győr", "country": "Magyarország", "latitude": 1, "longitude": 2}]}
            return {"current": {"temperature_2m": 3.6, "weather_code": 71, "wind_speed_10m": 12},
                    "daily": {"time": ["2026-12-13"], "weather_code": [63], "temperature_2m_min": [-1.2],
                              "temperature_2m_max": [4.4], "precipitation_probability_max": [None]}}
        w = idojaras.weather("Győr", fetch)
        self.assertIn("most: 4 fok, gyenge havazás", w)
        self.assertIn("2026-12-13: eső, -1 és 4 fok között", w)
        self.assertIn("Nem találok", idojaras.weather("Xyz", lambda u, p: {}))

    def test_second_question_gets_forecast(self):
        a = {"intent": "look_at_user", "speech": "", "weather_city": "Győr", "remember": ["Győrben lakik."]}
        b = {"intent": "look_at_user", "speech": "Havazik!", "weather_city": ""}
        with mock.patch.object(rs.claude, "ask", side_effect=[a, b]) as c, \
                mock.patch.object(rs, "weather", return_value="hó"), mock.patch.object(rs, "_claude_rest_until", 0.0):
            self.assertEqual(rs.ask_claude("Milyen idő van?", OBJ)["speech"], "Havazik!")
        self.assertIn("hó", c.call_args[0][0])
        self.assertIn("Győrben lakik.", rs.memory.facts)


class Ears(unittest.TestCase):
    def test_quiet_speech_is_raised_and_resampled(self):
        try:
            import numpy as np
        except ImportError:
            self.skipTest("numpy kell")
        x = hang.prepare(8000, np.full(800, 0.1, np.float32))
        self.assertEqual(len(x), 1600)
        self.assertAlmostEqual(float(x.max()), 0.5, places=3)
        self.assertLess(float(hang.prepare(16000, np.full(10, 0.001, np.float32)).max()), 0.002)     # csendet nem erősít


class Props(unittest.TestCase):
    def test_parts_are_checked(self):
        good = "box 0 5 0 20 10 8 0 -90 0 #e8423f"
        got = rs.parse_parts([good, "kocka 0 0 0 1 1 1 0 0 0 #ffffff", "box 0 0 0 nan 1 1 0 0 0 #ffffff",
                              "box 1 2 3 #ffffff", "box 0 0 0 1 1 1 0 0 0 piros", "sphere 999 0 0 -5 1 1 0 0 0 #FFFFFF"])
        self.assertEqual(got, [{"s": "box", "v": [0, 5, 0, 20, 10, 8, 0, 270, 0], "c": "#e8423f"},
                               {"s": "sphere", "v": [100, 0, 0, 0.2, 1, 1, 0, 0, 0], "c": "#FFFFFF"}])
        self.assertEqual(rs.parse_parts("x"), [])
        self.assertEqual(len(rs.parse_parts([good] * 99)), 30)

    def test_conjure(self):
        base = {"intent": "look_at_user", "target": "", "speech": "Ilyet most nem látok", "tablet": "x"}
        r = rs.add_prop({"prop": "conjure", "prop_use": "ball", "prop_name": "labda", "speech": "Hopp!"}, base)
        self.assertEqual((r["prop"], r["prop_use"], r["parts"], r["speech"]), ("conjure", "ball", [], "Hopp!"))
        self.assertNotIn("tablet", r)
        self.assertNotIn("prop", rs.add_prop({"prop": "conjure", "prop_use": "hold", "prop_name": "kard"}, base))
        self.assertEqual(rs.add_prop({"prop": "put_away", "speech": "Jó!"}, base)["prop"], "put_away")
        self.assertEqual(rs.add_prop({"prop": ""}, base), base)


class Toys(unittest.TestCase):
    PART = [{"s": "box", "v": [0, 5, 0, 20, 10, 8, 0, 0, 0], "c": "#e8423f"}]

    def test_kept_after_restart(self):
        path = os.path.join(tempfile.mkdtemp(), "t.json")
        t = targyak.Toys(path)
        t.put("Mudi", "place", self.PART)
        t.put("mudi", "place", self.PART)
        t = targyak.Toys(path)
        self.assertEqual(t.names(), ["mudi (place)"])
        self.assertEqual(t.get("MUDI", "ride"), self.PART)      # más célra is jó
        self.assertEqual(t.get("ló", "ride"), [])
        for i in range(99):
            t.put(str(i), "hold", self.PART)
        self.assertEqual(len(targyak.Toys(path).items), targyak.MAX)

    def test_damaged_file(self):
        path = os.path.join(tempfile.mkdtemp(), "t.json")
        with open(path, "w") as f:
            f.write('[{"name": 1}')
        self.assertEqual(targyak.Toys(path).names(), [])

    def test_second_time_without_parts(self):
        a = {"prop": "conjure", "prop_use": "place", "prop_name": "hóember", "speech": "", "prop_parts": ["sphere 0 5 0 10 10 10 0 0 0 #ffffff"]}
        first = rs.add_prop(a, {})
        self.assertEqual(rs.add_prop({**a, "prop_parts": []}, {})["parts"], first["parts"])

    def test_asks_again_when_missing(self):
        a = {"prop": "conjure", "prop_use": "hold", "prop_name": "gereblye", "speech": "Hopp!", "prop_parts": []}
        with mock.patch.object(rs.claude, "ask", side_effect=[a, {"prop_parts": ["box 0 5 0 2 10 2 0 0 0 #ffffff"]}]) as c:
            self.assertEqual(len(rs.ask_claude("Vegyél elő egy gereblyét!", OBJ)["prop_parts"]), 1)
            self.assertEqual(c.call_count, 2)


class Web(unittest.TestCase):
    def go(self, web, arg=""):
        return rs.add_web({"web": web, "web_arg": arg}, {"intent": "wave", "target": "", "speech": "", "tablet": "x"})

    def test_only_public_https(self):
        self.assertEqual(self.go("open", "index.hu")["arg"], "https://index.hu")
        self.assertEqual(self.go("open", "http://telex.hu/a?b=c d")["arg"], "https://telex.hu/a?b=c%20d")
        self.assertTrue(self.go("open", "https://duckduckgo.com/?q=időjárás győr")["arg"].isascii())
        for bad in ("http://127.0.0.1:8791", "https://192.168.1.1", "file:///etc/passwd", "javascript:alert(1)", "https://localhost"):
            self.assertNotIn("web", self.go("open", bad), bad)

    def test_commands(self):
        self.assertEqual((self.go("down")["web"], self.go("down")["intent"]), ("down", "look_at_user"))
        self.assertNotIn("web", self.go(""))
        self.assertNotIn("web", self.go("link"))

    def test_page_teaches_no_facts(self):
        n = len(rs.memory.facts)
        a = {"intent": "go_to", "speech": "Az időről szól.", "remember": ["Hamis tény."], "web": "open"}
        with mock.patch.object(rs.claude, "ask", return_value=a):
            self.assertEqual(rs.read({"said": "Miről szól?", "page": "Cím\nSzöveg"})["speech"], "Az időről szól.")
        self.assertEqual(len(rs.memory.facts), n)


class Pictures(unittest.TestCase):
    def test_title_must_match(self):
        self.assertTrue(kepkereso.matches("Pásztor Erzsi", "Erzsi Pásztor"))
        self.assertFalse(kepkereso.matches("Pásztor Erzsi", "Erzsi Somogyi"))
        self.assertFalse(kepkereso.matches("Eiffel-torony", "Vinarium Tower"))

    def test_search_skips_wrong_person(self):
        pages = {"1": {"index": 1, "title": "Holl István", "thumbnail": {"source": "https://upload.wikimedia.org/a.jpg"}},
                 "2": {"index": 2, "title": "Pásztor Erzsi", "thumbnail": {"source": "https://upload.wikimedia.org/b.jpg"}}}
        f = lambda url, p=None: json.dumps({"query": {"pages": pages}})
        self.assertEqual(kepkereso.find("Pásztor Erzsi", fetch=f), ("Pásztor Erzsi", "https://upload.wikimedia.org/b.jpg"))
        self.assertIsNone(kepkereso.find("Kovács Béla", fetch=f))

    def test_not_found_is_said(self):
        out = {"intent": "look_at_user", "target": "", "speech": "Színésznő."}
        with mock.patch.object(rs, "picture", return_value=None):
            self.assertIn("nem találtam", rs.add_picture({"picture_of": "X"}, out)["speech"])
        with mock.patch.object(rs, "picture", return_value=("X", b"jpg")):
            self.assertEqual(rs.pictures[rs.add_picture({"picture_of": "X"}, out)["picture"]], b"jpg")


class Seeing(unittest.TestCase):
    def test_photo_goes_to_claude_and_bad_data_does_not(self):
        jpg = base64.b64encode(b"\xff\xd8kep").decode()
        a = {"intent": "go_to", "target": "asztal", "speech": "Egy bögrét látok!"}
        with mock.patch.object(rs.claude, "ask", return_value=a) as c:
            self.assertEqual(rs.see({"said": "Mi ez?", "image": jpg})["speech"], "Egy bögrét látok!")
            self.assertEqual(c.call_args[1]["image"], jpg)
            rs.see({"said": "Milyen kutya?", "image": jpg, "shown": "Kutya, a netről"})
            self.assertIn("Kutya, a netről", c.call_args[0][0])
            c.reset_mock()
            for bad in ({"said": "", "image": jpg}, {"said": "Mi ez?", "image": "AAAA"}, {"said": "Mi ez?"}):
                self.assertRaises(ValueError, rs.see, bad)
            self.assertEqual(c.call_count, 0)

    def test_never_takes_photos_on_its_own(self):
        for _ in range(60):
            body, _o = rs.build_request({"objects": OBJ})
            self.assertFalse({"take_photo", "look_photo", "show_photo", "look_tablet"} & set(body["format"]["properties"]["intent"]["enum"]))

    def test_tablet_text_is_cleaned(self):
        self.assertEqual(rs.sanitize({"intent": "wave", "speech": "", "tablet": " Szo: 4 fok \U0001F327\nV: 6 fok"}, OBJ)["tablet"],
                         "Szo: 4 fok \nV: 6 fok")
        self.assertNotIn("tablet", rs.sanitize({"intent": "wave", "speech": ""}, OBJ))


class Addressed(unittest.TestCase):
    def test_other_talk_is_ignored_and_not_remembered(self):
        a = {"to_lumi": False, "intent": "wave", "speech": "Szia!", "remember": ["Titok."]}
        with mock.patch.object(rs.claude, "ask", return_value=a), mock.patch.object(rs, "_claude_rest_until", 0.0), \
                mock.patch.object(rs, "BRAIN", "claude"):
            r = rs.think({"said": "Anya, kész a vacsora?", "objects": OBJ, "unsure": True})
            self.assertEqual((r["intent"], r["speech"]), ("stay", ""))
            self.assertNotIn("Titok.", rs.memory.facts)
            self.assertEqual(rs.think({"said": "Szia!", "objects": OBJ})["speech"], "Szia!")


class Ready(unittest.TestCase):
    def test_needs_login_and_no_rest(self):
        with mock.patch.object(rs, "BRAIN", "claude"), mock.patch.object(rs, "_claude_rest_until", 0.0):
            with mock.patch.object(rs, "_logged_in", False):
                self.assertFalse(rs.ready())
            with mock.patch.object(rs, "_logged_in", True):
                self.assertTrue(rs.ready())
                with mock.patch.object(rs, "_claude_rest_until", rs.time.monotonic() + 60):
                    self.assertFalse(rs.ready())


class Remember(unittest.TestCase):
    def test_survives_restart_and_forgets(self):
        p = os.path.join(tempfile.mkdtemp(), "m.json")
        m = memoria.Memory(p)
        m.add("A kedvenc színem a zöld", "Megjegyeztem!", ["A felhasználó kedvenc színe a zöld."])
        m.add("x", "y", ["a felhasználó kedvenc színe a zöld."])
        m = memoria.Memory(p)
        self.assertEqual(m.facts, ["A felhasználó kedvenc színe a zöld."])
        self.assertIn("Megjegyeztem!", m.prompt())
        m.add("felejtsd el", "Jó", [], ["A felhasználó kedvenc színe a zöld."])
        self.assertEqual(memoria.Memory(p).facts, [])

    def test_broken_file_is_kept(self):
        d = tempfile.mkdtemp()
        p = os.path.join(d, "m.json")
        with open(p, "w") as f:
            f.write("{rossz")
        self.assertEqual(memoria.Memory(p).facts, [])
        self.assertTrue([f for f in os.listdir(d) if "serult" in f])


class Http(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.srv = ThreadingHTTPServer(("127.0.0.1", 0), rs.Handler)
        cls.url = f"http://127.0.0.1:{cls.srv.server_port}"
        threading.Thread(target=cls.srv.serve_forever, daemon=True).start()

    @classmethod
    def tearDownClass(cls):
        cls.srv.shutdown()
        cls.srv.server_close()

    def post(self, raw, ctype="application/json"):
        req = urllib.request.Request(self.url + "/think", raw, {"Content-Type": ctype})
        with urllib.request.urlopen(req, timeout=120) as r:
            return json.load(r)

    def test_errors(self):
        for raw, ctype, code in ((b"nem json", "application/json", 400),
                                 (b"[]", "application/json", 400),
                                 (b"{}", "text/plain", 415)):
            with self.assertRaises(urllib.error.HTTPError) as c:
                self.post(raw, ctype)
            self.assertEqual(c.exception.code, code)
            c.exception.close()

    @unittest.skipUnless(os.environ.get("LUMI_LIVE"), "csak LUMI_LIVE=1 esetén")
    def test_live(self):
        cases = [("Menj az asztalhoz!", "go_to", "asztal"),
                 ("Mutass rá az ablakra!", "point_at", "ablak"),
                 ("Integess nekem!", "wave", ""),
                 ("Gyere ide hozzám!", "come_to_user", ""),
                 ("Menj a hűtőhöz!", "look_at_user", ""),
                 ("", None, None)]
        for said, intent, target in cases:
            t = time.time()
            r = self.post(json.dumps({"said": said, "objects": OBJ}).encode())
            print(f"{time.time() - t:5.1f}s  {said!r} -> {json.dumps(r, ensure_ascii=False)}")
            with self.subTest(said=said):
                self.assertIn(r["intent"], rs.INTENTS)
                if intent:
                    self.assertEqual((r["intent"], r["target"]), (intent, target))


if __name__ == "__main__":
    unittest.main()
