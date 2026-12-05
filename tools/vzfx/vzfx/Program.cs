// VZ Studio · vzfx: modifica las prendas (.ydd) para que brillen de noche o reflejen solo el dibujo.
// Usa CodeWalker.Core (MIT, dexyfex). Uso: vzfx trabajo.json  → escribe los archivos indicados y "ok" en la salida.
using System;
using System.IO;
using System.Text.Json;
using System.Globalization;
using System.Xml;
using System.Collections.Generic;
using CodeWalker.GameFiles;
using CodeWalker.Utils;

static class P {
  static readonly CultureInfo IC = CultureInfo.InvariantCulture;
  static int Main(string[] a) {
    try {
      var job = JsonDocument.Parse(File.ReadAllText(a[0])).RootElement;
      if (job.TryGetProperty("ytd", out var yt)) MakeYtd(yt.GetProperty("dds").GetString(), yt.GetProperty("name").GetString(), yt.GetProperty("out").GetString(),
        yt.TryGetProperty("mask", out var ym) ? ym.GetString() : null, yt.TryGetProperty("maskName", out var yn) ? yn.GetString() : null);
      if (job.TryGetProperty("ydd", out var yd)) {
        float em = job.TryGetProperty("emissive", out var e) ? (float)e.GetDouble() : 0;
        float rp = 0; string env = null, mask = null, tag = "x", mname = null;
        if (job.TryGetProperty("reflect", out var r) && r.ValueKind == JsonValueKind.Object) {
          rp = (float)r.GetProperty("power").GetDouble(); env = r.GetProperty("env").GetString();
          if (r.TryGetProperty("mask", out var m) && m.ValueKind == JsonValueKind.String) mask = m.GetString();
          if (r.TryGetProperty("tag", out var tg) && tg.ValueKind == JsonValueKind.String) tag = tg.GetString();
          if (r.TryGetProperty("maskName", out var mn) && mn.ValueKind == JsonValueKind.String) mname = mn.GetString();
        }
        Ydd(yd.GetString(), job.GetProperty("out").GetString(), em, rp, env, mask, tag, mname);
      }
      Console.WriteLine("ok"); return 0;
    } catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
  }

  // el .ytd de la prenda: la textura normal y, si hay reflejo, la máscara del reflejo como segunda textura
  // (en el .ytd, igual que la textura normal: es lo que el juego seguro que encuentra)
  static void MakeYtd(string dds, string name, string outp, string mask = null, string maskName = null) {
    var tex = DDSIO.GetTexture(File.ReadAllBytes(dds)); tex.Name = name; tex.NameHash = JenkHash.GenHash(name.ToLowerInvariant());
    var list = new List<Texture> { tex };
    if (mask != null && maskName != null && File.Exists(mask)) { var mt = DDSIO.GetTexture(File.ReadAllBytes(mask)); mt.Name = maskName; mt.NameHash = JenkHash.GenHash(maskName.ToLowerInvariant()); list.Add(mt); }
    var td = new TextureDictionary(); td.BuildFromTextureList(list);
    var y = new YtdFile { TextureDict = td }; File.WriteAllBytes(outp, y.Save());
  }

  static string V(string n, float x, float y = 0, float z = 0, float w = 0) => "<Item name=\"" + n + "\" type=\"Vector\" x=\"" + x.ToString(IC) + "\" y=\"" + y.ToString(IC) + "\" z=\"" + z.ToString(IC) + "\" w=\"" + w.ToString(IC) + "\" />";
  static string T(string n, string v) => "<Item name=\"" + n + "\" type=\"Texture\"><Name>" + v + "</Name></Item>";
  static XmlNode Data(XmlNode g) => g.SelectSingleNode("VertexBuffer/Data") ?? g.SelectSingleNode("VertexBuffer/Data1") ?? g.SelectSingleNode("VertexBuffer/Data2");

  static string TexItem(string name, Texture t) => "<Name>" + name + "</Name><Unk32 value=\"128\" /><Usage>UNKNOWN</Usage><UsageFlags>X32, X64, X128, UNK24</UsageFlags><ExtraFlags value=\"0\" /><Width value=\"" + t.Width + "\" /><Height value=\"" + t.Height + "\" /><MipLevels value=\"" + t.Levels + "\" /><Format>" + t.Format + "</Format><FileName>" + name + ".dds</FileName>";
  static void Ydd(string inp, string outp, float emissive, float reflect, string env, string mask = null, string tag = "x", string mname = null) {
    var data = File.ReadAllBytes(inp); var fe = RpfFile.CreateResourceFileEntry(ref data, 165); fe.Name = Path.GetFileName(inp); data = ResourceBuilder.Decompress(data);
    var y = new YddFile(); y.Load(data, fe);
    var dir = Path.Combine(Path.GetTempPath(), "vzfx_" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir);
    try {
      var doc = new XmlDocument(); doc.LoadXml(YddXml.GetXml(y, dir));
      foreach (XmlElement d in doc.SelectNodes("/DrawableDictionary/Item")) {
        var sh = (XmlElement)d.SelectSingleNode("ShaderGroup/Shaders/Item"); if (sh == null) continue;   // sombreador 0 = modelo de alta calidad
        string Tex(string n) { var x = sh.SelectSingleNode("Parameters/Item[@name='" + n + "']/Name"); return x == null || x.InnerText == "" ? "None" : x.InnerText; }
        string diff = Tex("DiffuseSampler"), bump = Tex("BumpSampler"), spec = Tex("SpecSampler");
        // primero el reflejo: la copia de la malla se hace con los colores de vértice originales.
        // (si se copiara después del brillo de noche, llevaría su marca de brillo y en el juego reflejaba la prenda entera)
        if (reflect > 0) {
          // como el chaleco reflectante: encima va una copia de la malla que solo refleja donde la textura no es transparente
          var td = (XmlElement)d.SelectSingleNode("ShaderGroup/TextureDictionary");
          if (td == null) { td = doc.CreateElement("TextureDictionary"); var sg = d.SelectSingleNode("ShaderGroup"); sg.InsertBefore(td, sg.FirstChild); }
          // el entorno que se refleja va dentro de la prenda, con un nombre por estilo (dos prendas con estilos distintos no se pisan)
          string en = "vz_env_" + Path.GetFileNameWithoutExtension(env).Replace("env_", "");
          var et = DDSIO.GetTexture(File.ReadAllBytes(env)); File.Copy(env, Path.Combine(dir, en + ".dds"), true);
          var ti = doc.CreateElement("Item"); ti.InnerXml = TexItem(en, et); td.AppendChild(ti);
          // máscara del reflejo en su propia textura, dentro de la prenda: así no se pierde cuando la textura normal se anima
          // (la animación de FiveM cambia la textura entera) y la textura normal se queda tal cual, con toda su calidad
          string rd = mname ?? diff;   // máscara en el .ytd (lo normal); si no, dentro de la prenda
          if (mname == null && mask != null && File.Exists(mask)) {
            rd = "vz_rm_" + tag; var mt = DDSIO.GetTexture(File.ReadAllBytes(mask)); File.Copy(mask, Path.Combine(dir, rd + ".dds"), true);
            var mi = doc.CreateElement("Item"); mi.InnerXml = TexItem(rd, mt); td.AppendChild(mi);
          }
          var shaders = (XmlElement)d.SelectSingleNode("ShaderGroup/Shaders"); int idx = shaders.SelectNodes("Item").Count;
          var ns = doc.CreateElement("Item");
          ns.InnerXml = "<Name>reflect</Name><FileName>reflect_alpha.sps</FileName><RenderBucket value=\"2\" /><Parameters>" + T("DiffuseSampler", rd) + T("EnvironmentSampler", en) + V("useTessellation", 0) + V("reflectivePower", reflect) + "</Parameters>";
          shaders.AppendChild(ns);
          var keep = new HashSet<string> { "Position", "BlendWeights", "BlendIndices", "Normal", "Colour0", "TexCoord0" };
          foreach (XmlElement geoms in d.SelectNodes("DrawableModelsHigh/Item/Geometries")) {
            var src = new List<XmlElement>();
            foreach (XmlElement g in geoms.SelectNodes("Item")) if (g.SelectSingleNode("ShaderIndex").Attributes["value"].Value == "0") src.Add(g);
            foreach (var g0 in src) {
              var g = (XmlElement)g0.CloneNode(true); g.SelectSingleNode("ShaderIndex").Attributes["value"].Value = idx.ToString();
              var lay = (XmlElement)g.SelectSingleNode("VertexBuffer/Layout"); var dat = Data(g);
              var names = new List<string>(); foreach (XmlElement x in lay.ChildNodes) names.Add(x.Name);
              var sb = new System.Text.StringBuilder("\n");
              foreach (var line in dat.InnerText.Split('\n')) {
                var ln = line.Trim(); if (ln.Length == 0) continue;
                var parts = ln.Split("   "); var o = new List<string>();
                for (int i = 0; i < names.Count && i < parts.Length; i++) if (keep.Contains(names[i])) o.Add(parts[i].Trim());
                sb.Append("        ").Append(string.Join("   ", o)).Append('\n');
              }
              dat.InnerText = sb.ToString();
              foreach (var n in names) if (!keep.Contains(n)) lay.RemoveChild(lay.SelectSingleNode(n));
              geoms.AppendChild(g);
            }
          }
        }
        if (emissive > 0) {
          sh.SelectSingleNode("Name").InnerText = "ped_emissive"; sh.SelectSingleNode("FileName").InnerText = "ped_emissive.sps";
          sh.SelectSingleNode("Parameters").InnerXml = T("DiffuseSampler", diff) + T("VolumeSampler", "givemechecker") + T("BumpSampler", bump) + T("SpecSampler", spec) + V("umGlobalParams", 0.0025f, 0.0025f, 7, 7) + V("envEffFatThickness", 25, 25) + V("specularIntensityMult", 1) + V("specularFalloffMult", 100) + V("specularFresnel", 0.97f) + V("bumpiness", 1) + V("emissiveMultiplier", emissive) + V("detailSettings", 0, 0, 24) + V("StubbleControl", 2, 0.6f);
          // en la ropa de GTA el canal azul del color de vértice es lo que deja brillar (el chaleco emisivo lo tiene a 240)
          foreach (XmlElement g in d.SelectNodes("DrawableModelsHigh/Item/Geometries/Item")) {
            if (g.SelectSingleNode("ShaderIndex").Attributes["value"].Value != "0") continue;
            var lay = (XmlElement)g.SelectSingleNode("VertexBuffer/Layout"); var dat = Data(g);
            int ci = -1, k = 0; foreach (XmlElement x in lay.ChildNodes) { if (x.Name == "Colour0") ci = k; k++; }
            if (ci < 0 || dat == null) continue;
            var sb = new System.Text.StringBuilder("\n");
            foreach (var line in dat.InnerText.Split('\n')) {
              var ln = line.Trim(); if (ln.Length == 0) continue;
              var parts = ln.Split("   "); var c = parts[ci].Trim().Split(' '); c[2] = "240"; parts[ci] = string.Join(" ", c);
              sb.Append("        ").Append(string.Join("   ", parts)).Append('\n');
            }
            dat.InnerText = sb.ToString();
          }
        }
        // Brillo de noche + reflejo: la copia del reflejo va encima y tapaba el brillo. Encima de todo va otra copia de la prenda
        // con el brillo (en el grupo de transparencias, como el reflejo), que solo se ve donde la textura no es transparente.
        // Probado en el juego (prueba 6, forma A): brilla de noche y se ve el reflejo de día.
        if (emissive > 0 && reflect > 0) {
          var shs = (XmlElement)d.SelectSingleNode("ShaderGroup/Shaders"); int ti2 = shs.SelectNodes("Item").Count;
          var cp = (XmlElement)shs.SelectNodes("Item")[0].CloneNode(true); cp.SelectSingleNode("RenderBucket").Attributes["value"].Value = "2"; shs.AppendChild(cp);
          foreach (XmlElement geoms in d.SelectNodes("DrawableModelsHigh/Item/Geometries")) {
            var src = new List<XmlElement>(); foreach (XmlElement g in geoms.SelectNodes("Item")) if (g.SelectSingleNode("ShaderIndex").Attributes["value"].Value == "0") src.Add(g);
            foreach (var g0 in src) { var g = (XmlElement)g0.CloneNode(true); g.SelectSingleNode("ShaderIndex").Attributes["value"].Value = ti2.ToString(); geoms.AppendChild(g); }
          }
        }
      }
      var y2 = XmlYdd.GetYdd(doc, dir); File.WriteAllBytes(outp, y2.Save());
    } finally { try { Directory.Delete(dir, true); } catch { } }
  }
}
