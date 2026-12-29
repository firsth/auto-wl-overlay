"""
Weekend League Win/Loss Overlay - sunucu + otomatik sonuc algilama
------------------------------------------------------------------
- http://localhost:8765/overlay  -> OBS Browser Source (overlay)
- http://localhost:8765/panel    -> Kontrol paneli (OBS Custom Browser Dock olarak ekle)
- OBS WebSocket (OBS 28+ icinde hazir) uzerinden oyun kaynaginin goruntusunu alir.
  1) Champions ekranindaki Performans panelini (Galibiyetler / Yenilgiler / Kalan) OCR ile okur
     ve skoru oyunla birebir esitler (onerilen yontem).
  2) Istege bagli: ogretilen WIN / LOSS mac sonu ekranlariyla karsilastirip skoru arttirir.
"""
import base64
import io
import json
import os
import threading
import time
from datetime import datetime
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from urllib.parse import parse_qs, urlparse

try:
    from PIL import Image
except ImportError:  # pragma: no cover
    raise SystemExit("Pillow eksik. WLOverlay.exe ile calistir ya da: pip install -r requirements.txt")

try:
    import obsws_python as obsws
except ImportError:  # pragma: no cover
    obsws = None

BASE = os.path.dirname(os.path.abspath(__file__))
WEB = os.path.join(BASE, "web")
DATA = os.path.join(BASE, "data")
TPL_DIR = os.path.join(DATA, "templates")
STATE_FILE = os.path.join(DATA, "state.json")
CONFIG_FILE = os.path.join(BASE, "config.json")
MAX_MATCHES = 15
TPL_SIZE = (96, 54)  # karsilastirma cozunurlugu

DEFAULT_CONFIG = {
    "http_port": 8765,
    "obs_host": "localhost",
    "obs_port": 4455,
    "obs_password": "",
    "source_name": "",
    "auto_detect": True,
    # Ilgi alani (ROI): kaynak goruntusunun yuzde olarak bolgesi (0-1)
    "roi": {"x": 0.0, "y": 0.0, "w": 1.0, "h": 1.0},
    "match_threshold": 0.90,   # benzerlik bu degerin ustundeyse eslesme
    "margin": 0.05,           # WIN ile LOSS arasindaki minimum fark
    "confirm_frames": 3,       # ust uste kac karede eslesmeli
    "rearm_threshold": 0.70,   # ekran kaybolunca (benzerlik bunun altina dusunce) yeniden kurulur
    "cooldown_seconds": 90,    # iki sayim arasindaki minimum sure
    "poll_interval": 0.5,
    # Champions ekrani OCR
    "ocr_enabled": True,
    "ocr_interval": 2.0,        # konum biliniyorsa kac saniyede bir bakilsin
    "ocr_search_interval": 5.0, # konum bilinmiyorsa tam ekran arama araligi
    "ocr_anchor": None,         # bulunan etiket satiri (otomatik doldurulur)
}

lock = threading.RLock()


def load_json(path, default):
    try:
        with open(path, "r", encoding="utf-8") as f:
            return json.load(f)
    except Exception:
        return default


def save_json(path, obj):
    tmp = path + ".tmp"
    with open(tmp, "w", encoding="utf-8") as f:
        json.dump(obj, f, ensure_ascii=False, indent=2)
    os.replace(tmp, path)


os.makedirs(TPL_DIR, exist_ok=True)
config = {**DEFAULT_CONFIG, **load_json(CONFIG_FILE, {})}
if not os.path.exists(CONFIG_FILE):
    save_json(CONFIG_FILE, config)
state = load_json(STATE_FILE, None) or {"wins": 0, "losses": 0, "history": [], "updated": None}

# ------------------------------------------------------------------ state ops
def _commit():
    state["updated"] = datetime.now().isoformat(timespec="seconds")
    save_json(STATE_FILE, state)


REASONS = ("dc", "cheat")  # yenilgi sebepleri: baglanti kopmasi, hile


def _entry(kind, source, reason=None):
    e = {"r": kind, "t": datetime.now().isoformat(timespec="seconds"), "src": source}
    if kind == "loss" and reason in REASONS:
        e["reason"] = reason
    return e


def add_result(kind, source="manual", reason=None):
    with lock:
        if state["wins"] + state["losses"] >= MAX_MATCHES:
            return False
        state["wins" if kind == "win" else "losses"] += 1
        state["history"].append(_entry(kind, source, reason))
        _commit()
        print(f"[{datetime.now():%H:%M:%S}] {kind.upper()} ({source}) -> {state['wins']}-{state['losses']}")
        return True


def undo():
    with lock:
        if not state["history"]:
            return False
        last = state["history"].pop()
        key = "wins" if last["r"] == "win" else "losses"
        state[key] = max(0, state[key] - 1)
        _commit()
        return True


def reset():
    with lock:
        state.update({"wins": 0, "losses": 0, "history": []})
        _commit()
    detector.rearm(force=True)


def set_counts(w, l, src="set"):
    with lock:
        w, l = max(0, int(w)), max(0, int(l))
        if w + l > MAX_MATCHES:
            l = MAX_MATCHES - w if w <= MAX_MATCHES else 0
            w = min(w, MAX_MATCHES)
        # mevcut gecmisi (ve yenilgi sebeplerini) koruyarak farki uygula
        hist = list(state["history"])
        for kind, target in (("win", w), ("loss", l)):
            have = sum(1 for h in hist if h["r"] == kind)
            while have > target:  # sondan sil
                for i in range(len(hist) - 1, -1, -1):
                    if hist[i]["r"] == kind:
                        del hist[i]
                        break
                have -= 1
            for _ in range(target - have):
                hist.append(_entry(kind, src))
        state.update({"wins": w, "losses": l, "history": hist})
        _commit()


def tag_loss(index, reason):
    """index: gecmisteki sira (0'dan), -1 = son yenilgi. reason: dc / cheat / None (normal)."""
    with lock:
        hist = state["history"]
        if index == -1:
            idxs = [i for i, h in enumerate(hist) if h["r"] == "loss"]
            if not idxs:
                return False
            index = idxs[-1]
        if not (0 <= index < len(hist)) or hist[index]["r"] != "loss":
            return False
        if reason in REASONS:
            hist[index]["reason"] = reason
        else:
            hist[index].pop("reason", None)
        _commit()
        return True


def public_state():
    with lock:
        return {"wins": state["wins"], "losses": state["losses"], "max": MAX_MATCHES,
                "played": state["wins"] + state["losses"],
                "seq": [h["r"] for h in state["history"]],
                "reasons": [h.get("reason") for h in state["history"]],
                "times": [(h.get("t") or "")[11:16] for h in state["history"]],
                "sources": [h.get("src") or "" for h in state["history"]],
                "dc": sum(1 for h in state["history"] if h.get("reason") == "dc"),
                "cheat": sum(1 for h in state["history"] if h.get("reason") == "cheat"),
                "updated": state["updated"]}


# ------------------------------------------------------------------ detector
def to_small(img):
    return img.convert("RGB").resize(TPL_SIZE, Image.BILINEAR)


def similarity(a, b):
    """Iki olcutun kucugu:
    - normalize capraz korelasyon (desen/yazi ayni mi?)
    - ortalama renk farki (renkler ayni mi?)
    1.0 = birebir ayni, 0 ve alti = alakasiz."""
    da, db = a.tobytes(), b.tobytes()
    n = len(da)
    ma, mb = sum(da) / n, sum(db) / n
    sab = saa = sbb = 0.0
    mad = 0
    for x, y in zip(da, db):
        mad += abs(x - y)
        x -= ma
        y -= mb
        sab += x * y
        saa += x * x
        sbb += y * y
    color_sim = 1.0 - 2.0 * mad / (255.0 * n)
    if saa < 1e-6 or sbb < 1e-6:  # duz renk bolge
        ncc = 1.0 if saa < 1e-6 and sbb < 1e-6 else 0.0
    else:
        ncc = sab / (saa * sbb) ** 0.5
    return min(ncc, color_sim)


class Detector(threading.Thread):
    def __init__(self):
        super().__init__(daemon=True)
        self.client = None
        self.connected = False
        self.error = "Baslatiliyor"
        self.last_frame = None      # PIL RGB
        self.last_frame_jpg = None
        self.scores = {"win": 0.0, "loss": 0.0}
        self.armed = True
        self.streak_kind, self.streak = None, 0
        self.last_count_time = 0.0
        self.templates = {"win": [], "loss": []}
        self.ws_lock = threading.Lock()
        self.load_templates()

    # templates
    def load_templates(self):
        t = {"win": [], "loss": []}
        for fn in sorted(os.listdir(TPL_DIR)):
            for k in t:
                if fn.startswith(k + "_") and fn.endswith(".png"):
                    try:
                        t[k].append((fn, to_small(Image.open(os.path.join(TPL_DIR, fn)))))
                    except Exception:
                        pass
        self.templates = t

    def teach(self, kind):
        if self.last_frame is None:
            return None
        fn = f"{kind}_{datetime.now():%Y%m%d_%H%M%S}.png"
        self.crop_roi(self.last_frame).save(os.path.join(TPL_DIR, fn))
        self.load_templates()
        self.rearm(force=False)  # ogretilen ekran halen gorunuyor; saymasin
        return fn

    def rearm(self, force):
        self.armed = force
        self.streak_kind, self.streak = None, 0
        if not force:
            self.last_count_time = time.time()

    @staticmethod
    def crop_roi(img):
        r = config["roi"]
        W, H = img.size
        box = (int(r["x"] * W), int(r["y"] * H), int((r["x"] + r["w"]) * W), int((r["y"] + r["h"]) * H))
        if box[2] - box[0] < 4 or box[3] - box[1] < 4:
            box = (0, 0, W, H)
        return img.crop(box)

    # connection
    def connect(self):
        if obsws is None:
            self.error = "obsws-python kurulu degil"
            return False
        try:
            self.client = obsws.ReqClient(host=config["obs_host"], port=int(config["obs_port"]),
                                          password=config["obs_password"], timeout=3)
            self.connected, self.error = True, ""
            print("OBS WebSocket'e baglanildi.")
            return True
        except Exception as e:
            self.client, self.connected = None, False
            self.error = f"OBS'e baglanilamadi: {type(e).__name__} {e}"
            return False

    def reconnect(self):
        try:
            if self.client:
                self.client.disconnect()
        except Exception:
            pass
        self.client, self.connected = None, False

    def list_sources(self):
        if not self.connected:
            return []
        try:
            with self.ws_lock:
                return sorted(i["inputName"] for i in self.client.get_input_list().inputs)
        except Exception:
            self.reconnect()
            return []

    def screenshot(self, w, h, q):
        with self.ws_lock:
            client = self.client
            if client is None:
                raise ConnectionError("OBS bagli degil")
            return client.get_source_screenshot(config["source_name"], "jpg", w, h, q)

    def grab(self):
        resp = self.screenshot(640, 360, 80)
        data = resp.image_data.split(",", 1)[1]
        raw = base64.b64decode(data)
        self.last_frame_jpg = raw
        self.last_frame = Image.open(io.BytesIO(raw)).convert("RGB")
        return self.last_frame

    def step(self):
        frame = self.grab()
        roi = to_small(self.crop_roi(frame))
        scores = {}
        for k, tpls in self.templates.items():
            scores[k] = max((similarity(roi, t) for _, t in tpls), default=0.0)
        self.scores = scores
        if not config.get("auto_detect", True) or not (self.templates["win"] or self.templates["loss"]):
            return
        best = max(scores, key=scores.get)
        other = "loss" if best == "win" else "win"
        top = scores[best]
        if not self.armed:
            # ekran kayboldu mu ve cooldown bitti mi?
            if top < config["rearm_threshold"] and time.time() - self.last_count_time > config["cooldown_seconds"]:
                self.armed = True
                print("Algilayici yeniden hazir.")
            return
        hit = top >= config["match_threshold"] and top - scores[other] >= config["margin"]
        if hit:
            self.streak = self.streak + 1 if self.streak_kind == best else 1
            self.streak_kind = best
            if self.streak >= int(config["confirm_frames"]):
                add_result(best, "auto")
                self.armed = False
                self.last_count_time = time.time()
                self.streak_kind, self.streak = None, 0
        else:
            self.streak_kind, self.streak = None, 0

    def run(self):
        while True:
            try:
                if not self.connected:
                    if not self.connect():
                        time.sleep(3)
                        continue
                if not config.get("source_name"):
                    self.error = "Panelden oyun kaynagini sec"
                    time.sleep(1)
                    continue
                self.step()
                self.error = ""
            except Exception as e:
                msg = str(e)
                self.error = f"{type(e).__name__}: {msg}"
                # baglanti koptuysa yeniden baglan
                if "source" not in msg.lower() and "604" not in msg and "600" not in msg:
                    self.reconnect()
                time.sleep(2)
            time.sleep(float(config.get("poll_interval", 0.5)))

    def status(self):
        return {"connected": self.connected, "error": self.error, "armed": self.armed,
                "scores": {k: round(v, 4) for k, v in self.scores.items()},
                "streak": self.streak, "streak_kind": self.streak_kind,
                "cooldown_left": max(0, int(config["cooldown_seconds"] - (time.time() - self.last_count_time))),
                "templates": {k: [fn for fn, _ in v] for k, v in self.templates.items()}}


detector = Detector()


class OcrReader(threading.Thread):
    """Champions ekranindaki Galibiyetler / Yenilgiler / Kalan sayilarini okur."""

    def __init__(self):
        super().__init__(daemon=True)
        self.available = True
        self.error = ""
        self.last = None          # (w, l, k)
        self.last_time = None
        self.pending = None
        self.last_search = 0.0
        self.searching = False
        try:
            import champions_ocr  # noqa: F401
            import rapidocr  # noqa: F401
        except Exception as e:  # pragma: no cover
            self.available = False
            self.error = f"OCR kutuphanesi yok ({e}). WLOverlay uygulamasini yeniden ac."

    def run(self):
        if not self.available:
            return
        import champions_ocr as co
        try:
            co.engine()
        except Exception as e:
            self.available = False
            self.error = f"OCR baslatilamadi: {e}"
            return
        while True:
            try:
                time.sleep(float(config.get("ocr_interval", 2.0)))
                if not config.get("ocr_enabled", True) or not detector.connected or not config.get("source_name"):
                    continue
                resp = detector.screenshot(1280, 720, 90)
                img = Image.open(io.BytesIO(base64.b64decode(resp.image_data.split(",", 1)[1]))).convert("RGB")
                anchor = config.get("ocr_anchor")
                found_now = False
                if anchor and co.labels_present(img, anchor):
                    pass
                else:
                    # konum bilinmiyorsa sik, biliniyorsa seyrek (konum degistiyse diye) tam ekran ara
                    gap = float(config.get("ocr_search_interval", 5.0)) * (1 if not anchor else 12)
                    if time.time() - self.last_search < gap:
                        self.pending = None
                        continue
                    self.last_search = time.time()
                    self.searching = True
                    a = co.find_anchor(img)
                    self.searching = False
                    if not a:
                        self.pending = None
                        continue
                    anchor, found_now = [round(float(v), 4) for v in a], True
                nums = co.read_numbers(img, anchor)
                if not nums:
                    continue
                if found_now and anchor != config.get("ocr_anchor"):
                    with lock:
                        config["ocr_anchor"] = anchor
                        save_json(CONFIG_FILE, config)
                    print("Champions paneli bulundu, konum kaydedildi.")
                self.last, self.last_time = nums, datetime.now().strftime("%H:%M:%S")
                self.error = ""
                # ayni sonucu iki kez ust uste gorunce uygula
                if self.pending != nums:
                    self.pending = nums
                    continue
                w, l, _ = nums
                with lock:
                    same = state["wins"] == w and state["losses"] == l
                if not same:
                    set_counts(w, l, "ocr")
                    detector.rearm(force=False)
                    print(f"[{datetime.now():%H:%M:%S}] Champions ekranindan okundu -> {w}-{l}")
            except Exception as e:
                self.searching = False
                self.error = f"{type(e).__name__}: {e}"
                time.sleep(2)

    def status(self):
        return {"available": self.available, "enabled": bool(config.get("ocr_enabled", True)),
                "anchor": bool(config.get("ocr_anchor")), "searching": self.searching,
                "last": list(self.last) if self.last else None, "last_time": self.last_time,
                "error": self.error}


ocr = OcrReader()

# ------------------------------------------------------------------ http
STATIC = {"/overlay": "overlay.html", "/panel": "panel.html", "/": "panel.html"}


class Handler(BaseHTTPRequestHandler):
    def log_message(self, *a):
        pass

    def send(self, code, body, ctype="application/json; charset=utf-8"):
        if isinstance(body, (dict, list)):
            body = json.dumps(body, ensure_ascii=False).encode("utf-8")
        elif isinstance(body, str):
            body = body.encode("utf-8")
        self.send_response(code)
        self.send_header("Content-Type", ctype)
        self.send_header("Cache-Control", "no-store")
        self.send_header("Access-Control-Allow-Origin", "*")
        self.end_headers()
        self.wfile.write(body)

    def body_json(self):
        n = int(self.headers.get("Content-Length") or 0)
        if not n:
            return {}
        try:
            return json.loads(self.rfile.read(n).decode("utf-8"))
        except Exception:
            return {}

    def do_GET(self):
        self.route("GET")

    def do_POST(self):
        self.route("POST")

    def route(self, method):
        u = urlparse(self.path)
        p, q = u.path.rstrip("/") or "/", parse_qs(u.query)
        if p in STATIC:
            with open(os.path.join(WEB, STATIC[p]), "rb") as f:
                return self.send(200, f.read(), "text/html; charset=utf-8")
        if p == "/logo.png":
            path = os.path.join(WEB, "logo.png")
            if not os.path.exists(path):
                return self.send(404, {"error": "logo yok"})
            with open(path, "rb") as f:
                return self.send(200, f.read(), "image/png")
        # Basit aksiyonlar GET ile de calisir (Stream Deck "Website" butonu icin)
        if p == "/api/state":
            return self.send(200, public_state())
        if p == "/api/win":
            add_result("win"); detector.rearm(force=False)
            return self.send(200, public_state())
        if p == "/api/loss":
            add_result("loss", reason=(q.get("reason") or [None])[0]); detector.rearm(force=False)
            return self.send(200, public_state())
        if p == "/api/tag":
            # GET /api/tag?reason=dc (son yenilgi)  |  POST {"index": 3, "reason": "cheat"|null}
            if method == "POST":
                b = self.body_json()
                ok = tag_loss(int(b.get("index", -1)), b.get("reason"))
            else:
                ok = tag_loss(int((q.get("index") or ["-1"])[0]), (q.get("reason") or [None])[0])
            return self.send(200 if ok else 409, public_state())
        if p == "/api/undo":
            undo()
            return self.send(200, public_state())
        if p == "/api/reset":
            reset()
            return self.send(200, public_state())
        if p == "/api/set" and method == "POST":
            b = self.body_json()
            set_counts(b.get("wins", 0), b.get("losses", 0))
            return self.send(200, public_state())
        if p == "/api/status":
            return self.send(200, {**detector.status(), "ocr": ocr.status()})
        if p == "/api/ocr/research" and method == "POST":
            with lock:
                config["ocr_anchor"] = None
                save_json(CONFIG_FILE, config)
            ocr.last_search = 0
            return self.send(200, ocr.status())
        if p == "/api/sources":
            return self.send(200, detector.list_sources())
        if p == "/api/frame.jpg":
            if detector.last_frame_jpg is None:
                return self.send(404, {"error": "goruntu yok"})
            return self.send(200, detector.last_frame_jpg, "image/jpeg")
        if p == "/api/roi.png":
            if detector.last_frame is None:
                return self.send(404, {"error": "goruntu yok"})
            buf = io.BytesIO()
            detector.crop_roi(detector.last_frame).save(buf, "PNG")
            return self.send(200, buf.getvalue(), "image/png")
        if p == "/api/template.png":
            fn = os.path.basename((q.get("f") or [""])[0])
            path = os.path.join(TPL_DIR, fn)
            if not fn or not os.path.exists(path):
                return self.send(404, {"error": "yok"})
            with open(path, "rb") as f:
                return self.send(200, f.read(), "image/png")
        if p == "/api/teach" and method == "POST":
            kind = self.body_json().get("kind")
            if kind not in ("win", "loss"):
                return self.send(400, {"error": "kind win/loss olmali"})
            fn = detector.teach(kind)
            return self.send(200 if fn else 409, {"file": fn} if fn else {"error": "Henuz goruntu alinmadi"})
        if p == "/api/template/delete" and method == "POST":
            fn = os.path.basename(self.body_json().get("file", ""))
            path = os.path.join(TPL_DIR, fn)
            if fn and os.path.exists(path):
                os.remove(path)
            detector.load_templates()
            return self.send(200, detector.status())
        if p == "/api/config":
            if method == "POST":
                b = self.body_json()
                with lock:
                    reconnect = any(k in b and b[k] != config.get(k) for k in ("obs_host", "obs_port", "obs_password"))
                    for k, v in b.items():
                        if k in DEFAULT_CONFIG and k != "http_port":
                            config[k] = v
                    save_json(CONFIG_FILE, config)
                if reconnect:
                    detector.reconnect()
            safe = {k: v for k, v in config.items() if k != "obs_password"}
            safe["has_password"] = bool(config.get("obs_password"))
            return self.send(200, safe)
        return self.send(404, {"error": "bulunamadi"})


def main():
    port = int(config.get("http_port", 8765))
    detector.start()
    ocr.start()
    srv = ThreadingHTTPServer(("127.0.0.1", port), Handler)
    print("=" * 60)
    print(" Weekend League Overlay calisiyor")
    print(f"  Overlay (Browser Source): http://localhost:{port}/overlay")
    print(f"  Kontrol paneli (Dock)   : http://localhost:{port}/panel")
    print("  Kapatmak icin bu pencereyi kapat (Ctrl+C)")
    print("=" * 60)
    try:
        srv.serve_forever()
    except KeyboardInterrupt:
        pass


if __name__ == "__main__":
    main()
