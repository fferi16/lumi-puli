import unittest

import kapcsolat as k

W = "10.0.0.5:5555"


class Fake:
    def __init__(self, dev, port="5555", model="Quest 3S", online=True):
        self.dev, self.port, self.model, self.online, self.calls, self.rev = dict(dev), port, model, online, [], set()

    def __call__(self, *a):
        self.calls.append(a)
        if a == ("devices",):
            return "List of devices attached\n" + "".join(f"{d}\t{s}\n" for d, s in self.dev.items())
        if a[0] == "connect" and self.online:
            self.dev[a[1]] = "device"
        if a[0] == "disconnect":
            self.dev.pop(a[1], None)
        if a[0] != "-s":
            return ""
        if a[-1] == "ro.product.model":
            return self.model
        if a[-1] == "wlan0":
            return "    inet 10.0.0.5/24 scope global"
        if a[-1] == "service.adb.tcp.port":
            return self.port
        if a[-1] == "--list":
            return "x tcp:8790 tcp:8790" if a[1] in self.rev else ""
        if a[2] == "reverse":
            self.rev.add(a[1])
        return ""


class Link(unittest.TestCase):
    def run_step(self, f, ip=""):
        self.saved = [ip]
        return k.step(f, lambda: self.saved[-1], self.saved.append)

    def test_cable_enables_wifi(self):
        f = Fake({"ABC": "device"}, port="")
        self.assertEqual(self.run_step(f), "kábel")
        self.assertIn(("-s", "ABC", "tcpip", "5555"), f.calls)
        self.assertEqual(self.saved[-1], "10.0.0.5")

    def test_wifi_reconnects_and_tunnels_once(self):
        f = Fake({W: "offline"})
        self.assertEqual(self.run_step(f, "10.0.0.5"), "Wi-Fi")
        self.assertIn(("disconnect", W), f.calls)
        self.assertEqual(f.rev, {W})
        f.calls.clear()
        self.run_step(f, "10.0.0.5")
        self.assertNotIn(("-s", W, "reverse", "tcp:8790", "tcp:8790"), f.calls)

    def test_phone_is_left_alone(self):
        f = Fake({"PHONE": "device"}, model="Pixel 9")
        self.assertEqual(self.run_step(f), "")
        self.assertFalse([c for c in f.calls if "tcpip" in c or "reverse" in c])

    def test_asleep(self):
        self.assertEqual(self.run_step(Fake({}, online=False), "10.0.0.5"), "")


if __name__ == "__main__":
    unittest.main()
