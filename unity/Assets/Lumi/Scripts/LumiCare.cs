using System;
using UnityEngine;

namespace Lumi
{
    /// Lumi jóllakottsága és szomjúsága: idővel fogy, etetésre, itatásra feltelik. Két indítás között is megmarad.
    public class LumiCare : MonoBehaviour
    {
        public float foodHours = 6, waterHours = 3;       // ennyi idő alatt ürül ki teljesen
        public Func<double> Clock = () => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        public string prefix = "lumi_";

        public float Food => Level("etel", foodHours);
        public float Water => Level("viz", waterHours);

        float Level(string key, float hours)
        {
            if (!PlayerPrefs.HasKey(prefix + key)) Set(key, 0.6f);
            double at = double.Parse(PlayerPrefs.GetString(prefix + key + "_ido", "0"), System.Globalization.CultureInfo.InvariantCulture);
            return Mathf.Clamp01(PlayerPrefs.GetFloat(prefix + key) - (float)((Clock() - at) / (hours * 3600)));
        }

        public void Set(string key, float level)
        {
            PlayerPrefs.SetFloat(prefix + key, level);
            PlayerPrefs.SetString(prefix + key + "_ido", Clock().ToString(System.Globalization.CultureInfo.InvariantCulture));
            PlayerPrefs.Save();
        }

        public void Fed(bool water) => Set(water ? "viz" : "etel", 1);

        /// Amit Lumi agya tud a saját állapotáról.
        public string Mood
        {
            get
            {
                bool hungry = Food < 0.3f, thirsty = Water < 0.3f;
                return hungry && thirsty ? "éhes és szomjas vagy" : hungry ? "éhes vagy" : thirsty ? "szomjas vagy" : "";
            }
        }
    }
}
