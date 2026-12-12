using System.IO;
using System.Xml;
using UnityEditor.Android;

/// A Termux indításához és a fényképezéshez szükséges engedélyek a Quest-alkalmazás leírójában.
public class LumiManifest : IPostGenerateGradleAndroidProject
{
    const string Ns = "http://schemas.android.com/apk/res/android";
    public int callbackOrder => 1000;

    public void OnPostGenerateGradleAndroidProject(string path)
    {
        string file = Path.Combine(path, "src/main/AndroidManifest.xml");
        var doc = new XmlDocument();
        doc.Load(file);
        var root = doc.DocumentElement;
        foreach (var p in new[] { "com.termux.permission.RUN_COMMAND", "horizonos.permission.HEADSET_CAMERA" })
        {
            if (root.OuterXml.Contains(p)) continue;
            var perm = doc.CreateElement("uses-permission");
            perm.SetAttribute("name", Ns, p);
            root.AppendChild(perm);
        }
        if (root.OuterXml.Contains("<queries><package")) return;
        var queries = doc.CreateElement("queries");
        var pkg = doc.CreateElement("package");
        pkg.SetAttribute("name", Ns, "com.termux");
        queries.AppendChild(pkg);
        root.AppendChild(queries);
        doc.Save(file);
    }
}
