"""Kép keresése a Wikipédián és a Wikimedia Commonsban, kulcs nélkül. Csak a keresett szöveg megy ki.
Csak olyan találatot fogad el, amelynek a címe egyezik a kérdéssel, hogy ne mutasson más embert vagy dolgot."""
import io
import json
import re
import time
import unicodedata
import urllib.error
import urllib.parse
import urllib.request

AGENT = {"User-Agent": "Lumi/1.0"}
SIZE = (1024, 768)
WIDTH = 960          # a Wikimedia szabványos bélyegképmérete; a szokatlan méreteket korlátozza (429)


def words(s):
    s = unicodedata.normalize("NFKD", str(s).casefold())
    return [w for w in re.findall(r"[a-z0-9]+", "".join(c for c in s if not unicodedata.combining(c))) if len(w) > 1]


def matches(query, title):
    """A kérdés minden szavának (toldalék nélkül) szerepelnie kell a címben."""
    q, t = words(query), words(title)
    return bool(q) and all(any(a[:max(3, len(a) - 2)] == b[:max(3, len(a) - 2)] for b in t) for a in q)


def get(url, params=None, limit=12_000_000):
    if params:
        url += "?" + urllib.parse.urlencode(params)
    for last in (False, True):
        try:
            with urllib.request.urlopen(urllib.request.Request(url, headers=AGENT), timeout=8) as r:
                data = r.read(limit + 1)
            break
        except urllib.error.HTTPError as e:
            if last or e.code not in (429, 503):
                raise
            wait = e.headers.get("Retry-After") or "2"
            time.sleep(min(int(wait) if wait.isdigit() else 2, 4))
    if len(data) > limit:
        raise ValueError("túl nagy")
    return data


def find(query, query_en="", fetch=get):
    """(cím, képcím) vagy None."""
    for host, q in (("hu.wikipedia.org", query), ("en.wikipedia.org", query), ("en.wikipedia.org", query_en),
                    ("commons.wikimedia.org", query_en), ("commons.wikimedia.org", query)):
        if not q:
            continue
        commons = host.startswith("commons")
        p = {"action": "query", "format": "json", "generator": "search", "gsrsearch": q[:120], "gsrlimit": 8 if commons else 3}
        p.update({"gsrnamespace": 6, "prop": "imageinfo", "iiprop": "url|mime", "iiurlwidth": WIDTH} if commons else
                 {"prop": "pageimages", "piprop": "thumbnail", "pithumbsize": WIDTH, "pilicense": "any"})
        pages = json.loads(fetch(f"https://{host}/w/api.php", p)).get("query", {}).get("pages", {})
        for page in sorted(pages.values(), key=lambda x: x.get("index", 99)):
            info = (page.get("imageinfo") or [{}])[0] if commons else page.get("thumbnail", {})
            url = info.get("thumburl") if commons else info.get("source")
            if commons and not str(info.get("mime", "")).startswith("image/"):
                continue
            if url and matches(q, page["title"]) and urllib.parse.urlsplit(url).hostname.endswith(".wikimedia.org"):
                return re.sub(r"^\w+:|\.\w{3,4}$", "", page["title"]) if commons else page["title"], url
    return None


def fit(data):
    """A tablet 4:3-as kijelzőjére illesztett JPEG, sötét kerettel."""
    from PIL import Image, ImageOps
    im = ImageOps.exif_transpose(Image.open(io.BytesIO(data))).convert("RGBA")
    im.thumbnail(SIZE)
    if im.width < SIZE[0] and im.height < SIZE[1]:
        k = min(SIZE[0] / im.width, SIZE[1] / im.height, 3)
        im = im.resize((int(im.width * k), int(im.height * k)))
    out = Image.new("RGB", SIZE, (16, 22, 30))
    out.paste(im, ((SIZE[0] - im.width) // 2, (SIZE[1] - im.height) // 2), im)
    b = io.BytesIO()
    out.save(b, "JPEG", quality=85)
    return b.getvalue()


def picture(query, query_en="", fetch=get):
    """(cím, JPEG) vagy None."""
    hit = find(str(query).strip(), str(query_en or "").strip(), fetch)
    return (hit[0], fit(fetch(hit[1]))) if hit else None
