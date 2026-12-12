"""Időjárás az Open-Meteo ingyenes, kulcs nélküli szolgáltatásából. Csak a város neve megy ki."""
import json
import urllib.parse
import urllib.request

CODES = {0: "derült", 1: "többnyire derült", 2: "változóan felhős", 3: "borult", 45: "köd", 48: "zúzmarás köd",
         51: "gyenge szitálás", 53: "szitálás", 55: "erős szitálás", 56: "ónos szitálás", 57: "ónos szitálás",
         61: "gyenge eső", 63: "eső", 65: "erős eső", 66: "ónos eső", 67: "ónos eső", 71: "gyenge havazás",
         73: "havazás", 75: "erős havazás", 77: "szemcsés hó", 80: "zápor", 81: "zápor", 82: "heves zápor",
         85: "hózápor", 86: "heves hózápor", 95: "zivatar", 96: "jégeső zivatarral", 99: "jégeső zivatarral"}


def get(url, params):
    with urllib.request.urlopen(url + "?" + urllib.parse.urlencode(params), timeout=8) as r:
        return json.load(r)


def weather(city, fetch=get):
    """Rövid magyar összefoglaló mára és a következő hat napra; ismeretlen városnál ezt írja."""
    found = fetch("https://geocoding-api.open-meteo.com/v1/search",
                  {"name": str(city)[:80], "count": 1, "language": "hu"}).get("results")
    if not found:
        return f"Nem találok ilyen várost: {city}"
    p = found[0]
    d = fetch("https://api.open-meteo.com/v1/forecast", {
        "latitude": p["latitude"], "longitude": p["longitude"], "timezone": "auto", "forecast_days": 7,
        "current": "temperature_2m,weather_code,wind_speed_10m",
        "daily": "weather_code,temperature_2m_min,temperature_2m_max,precipitation_probability_max"})
    c, y = d["current"], d["daily"]
    lines = [f"{p['name']} ({p.get('country', '')}), most: {c['temperature_2m']:.0f} fok, "
             f"{CODES.get(c['weather_code'], 'ismeretlen')}, szél {c['wind_speed_10m']:.0f} km/óra"]
    for i, day in enumerate(y["time"]):
        lines.append(f"{day}: {CODES.get(y['weather_code'][i], 'ismeretlen')}, {y['temperature_2m_min'][i]:.0f} és "
                     f"{y['temperature_2m_max'][i]:.0f} fok között, csapadék esélye "
                     f"{y['precipitation_probability_max'][i] or 0}%")
    return "\n".join(lines)
