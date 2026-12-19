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
      if (job.TryGetProperty("attach", out var at) && at.ValueKind == JsonValueKind.Object) {
        Attach(job.GetProperty("ydd").GetString(), job.GetProperty("out").GetString(), at);
      } else if (job.TryGetProperty("ydd", out var yd)) {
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

  // ---- Modelado 3D: pega un objeto rígido (OBJ) a un hueso dentro de la prenda ----
  static string F(float v) => v.ToString("0.#######", IC);
  static int Argmax4(int[] w){ int b=0; for(int i=1;i<4;i++) if(w[i]>w[b]) b=i; return b; }

  static void Attach(string inp, string outp, JsonElement at) {
    string objp = at.GetProperty("obj").GetString();
    bool standalone = at.TryGetProperty("standalone", out var stj) && stj.ValueKind==JsonValueKind.True;
    string texp = at.TryGetProperty("tex", out var txj) ? txj.GetString() : null;
    int? forceBone = at.TryGetProperty("bone", out var bj) && bj.ValueKind==JsonValueKind.Number ? bj.GetInt32() : (int?)null;
    float scale = at.TryGetProperty("scale", out var sj) ? (float)sj.GetDouble() : 1f;
    float rotDeg = at.TryGetProperty("rot", out var rj) ? (float)rj.GetDouble() : 0f;
    float rr = rotDeg * (float)Math.PI / 180f, rc = (float)Math.Cos(rr), rs = (float)Math.Sin(rr);
    float ox=0,oy=0,oz=0;
    if (at.TryGetProperty("offset", out var oj) && oj.ValueKind==JsonValueKind.Array) { ox=(float)oj[0].GetDouble(); oy=(float)oj[1].GetDouble(); oz=(float)oj[2].GetDouble(); }

    // 1) leer el OBJ
    var V=new List<float[]>(); var N=new List<float[]>(); var T=new List<float[]>();
    var faces=new List<int[]>(); // cada cara = v0,t0,n0, v1,t1,n1, v2,t2,n2 (base 1)
    foreach (var raw in File.ReadAllLines(objp)) {
      var l=raw.Trim(); if(l.Length<2) continue;
      if(l[0]=='v'&&l[1]==' '){ var p=l.Substring(2).Split(' ',StringSplitOptions.RemoveEmptyEntries); V.Add(new[]{float.Parse(p[0],IC),float.Parse(p[1],IC),float.Parse(p[2],IC)}); }
      else if(l.StartsWith("vn ")){ var p=l.Substring(3).Split(' ',StringSplitOptions.RemoveEmptyEntries); N.Add(new[]{float.Parse(p[0],IC),float.Parse(p[1],IC),float.Parse(p[2],IC)}); }
      else if(l.StartsWith("vt ")){ var p=l.Substring(3).Split(' ',StringSplitOptions.RemoveEmptyEntries); T.Add(new[]{float.Parse(p[0],IC),float.Parse(p[1],IC)}); }
      else if(l[0]=='f'&&l[1]==' '){
        var p=l.Substring(2).Split(' ',StringSplitOptions.RemoveEmptyEntries);
        var idx=new List<int[]>();
        foreach(var tok in p){ var s=tok.Split('/'); int vi=int.Parse(s[0]); int ti=s.Length>1&&s[1]!=""?int.Parse(s[1]):0; int ni=s.Length>2&&s[2]!=""?int.Parse(s[2]):0; idx.Add(new[]{vi,ti,ni}); }
        for(int k=1;k+1<idx.Count;k++){ // fan -> triángulos
          faces.Add(new[]{ idx[0][0],idx[0][1],idx[0][2], idx[k][0],idx[k][1],idx[k][2], idx[k+1][0],idx[k+1][1],idx[k+1][2] });
        }
      }
    }
    // ejes Blender(Y arriba) -> GTA(Z arriba): (x,y,z)->(x,-z,y)
    float[] cv(float[] p)=>new[]{ p[0], -p[2], p[1] };
    // transformar un punto: convertir ejes -> girar (eje vertical Z) -> escala -> desplazamiento
    float[] tf(float[] p){ var g=cv(p); float gx=g[0]*rc-g[1]*rs, gy=g[0]*rs+g[1]*rc; return new[]{ gx*scale+ox, gy*scale+oy, g[2]*scale+oz }; }
    float[] tnorm(float[] p){ var g=cv(p); return new[]{ g[0]*rc-g[1]*rs, g[0]*rs+g[1]*rc, g[2] }; }
    // centro del objeto ya colocado (para elegir hueso)
    float cx=0,cy=0,cz=0; foreach(var p in V){ var g=tf(p); cx+=g[0]; cy+=g[1]; cz+=g[2]; } cx/=V.Count; cy/=V.Count; cz/=V.Count;

    // 2) abrir la prenda
    var data=File.ReadAllBytes(inp); var fe=RpfFile.CreateResourceFileEntry(ref data,165); fe.Name=Path.GetFileName(inp); data=ResourceBuilder.Decompress(data);
    var y=new YddFile(); y.Load(data,fe);
    var dir=Path.Combine(Path.GetTempPath(),"vzfx_"+Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir);
    try{
      var doc=new XmlDocument(); doc.LoadXml(YddXml.GetXml(y,dir));
      var draw=(XmlElement)doc.SelectSingleNode("/DrawableDictionary/Item");
      var high=(XmlElement)draw.SelectSingleNode("DrawableModelsHigh/Item/Geometries");
      XmlElement tmpl=null;
      foreach(XmlElement g in high.SelectNodes("Item")){ if(g.SelectSingleNode("ShaderIndex").Attributes["value"].Value=="0"){ tmpl=g; break; } }
      if(tmpl==null) foreach(XmlElement g in high.SelectNodes("Item")){ tmpl=g; break; }

      // textura propia del objeto: la embebo en la prenda y le creo un shader aparte
      int shaderIdx=0;
      if(texp!=null){
        byte[] ddsBytes; string tn;
        if (texp.ToLowerInvariant().EndsWith(".dds")) {
          ddsBytes = File.ReadAllBytes(texp);
          tn = at.TryGetProperty("texName", out var tnj) && tnj.GetString()!="" ? tnj.GetString() : "vz_obj";
        } else {
          var tb=File.ReadAllBytes(texp); var tfe=RpfFile.CreateResourceFileEntry(ref tb,165); tfe.Name=Path.GetFileName(texp); tb=ResourceBuilder.Decompress(tb);
          var ytd=new YtdFile(); ytd.Load(tb,tfe); var t0=ytd.TextureDict.Textures.data_items[0]; tn=t0.Name; ddsBytes=DDSIO.GetDDSFile(t0);
        }
        tn = System.Text.RegularExpressions.Regex.Replace(tn, "[^A-Za-z0-9_]", "_"); if (tn.Length==0) tn="vz_obj";
        var tex = DDSIO.GetTexture(ddsBytes);
        File.WriteAllBytes(Path.Combine(dir,tn+".dds"), ddsBytes);
        var tdx=(XmlElement)draw.SelectSingleNode("ShaderGroup/TextureDictionary");
        if(tdx==null){ tdx=doc.CreateElement("TextureDictionary"); var sg=draw.SelectSingleNode("ShaderGroup"); sg.InsertBefore(tdx,sg.FirstChild); }
        var ti=doc.CreateElement("Item");
        ti.InnerXml="<Name>"+tn+"</Name><Unk32 value=\"128\" /><Usage>DIFFUSE</Usage><UsageFlags>NOT_HALF, X2, X4, Y4, X8, X16, X32, X64, X128, X256, X512, EMBEDDEDSCRIPTRT, UNK19, FLAG_FULL, MAPS_HALF, UNK24</UsageFlags><ExtraFlags value=\"0\" /><Width value=\""+tex.Width+"\" /><Height value=\""+tex.Height+"\" /><MipLevels value=\""+tex.Levels+"\" /><Format>"+tex.Format+"</Format><FileName>"+tn+".dds</FileName>";
        tdx.AppendChild(ti);
        var shaders=(XmlElement)draw.SelectSingleNode("ShaderGroup/Shaders");
        var sh0=(XmlElement)shaders.SelectSingleNode("Item");
        var ns=(XmlElement)sh0.CloneNode(true);
        var dsamp=ns.SelectSingleNode("Parameters/Item[@name='DiffuseSampler']/Name"); if(dsamp!=null) dsamp.InnerText=tn;
        if (standalone) {
          // El objeto es la ÚNICA malla, así que va en el SHADER 0. El reflejo y el brillo de noche (que trabajan sobre el shader 0
          // y sus geometrías) le afectan entonces a él, igual que a una prenda normal.
          shaders.ReplaceChild(ns, sh0); shaderIdx=0;
        } else { shaderIdx=shaders.SelectNodes("Item").Count; shaders.AppendChild(ns); }
      }

      // 3) elegir hueso: el más usado por los vértices de la prenda cercanos al objeto
      int bone;
      if(forceBone.HasValue) bone=forceBone.Value;
      else {
        var td=Data(tmpl); var best=new SortedList<float,int>();
        foreach(var line in td.InnerText.Split('\n')){ var ln=line.Trim(); if(ln.Length==0) continue;
          var fs=ln.Split("   "); var pos=fs[0].Split(' '); float px=float.Parse(pos[0],IC),py=float.Parse(pos[1],IC),pz=float.Parse(pos[2],IC);
          float d=(px-cx)*(px-cx)+(py-cy)*(py-cy)+(pz-cz)*(pz-cz);
          var bw=fs[1].Split(' '); var bi=fs[2].Split(' ');
          int bmain=int.Parse(bi[Argmax4(new[]{int.Parse(bw[0]),int.Parse(bw[1]),int.Parse(bw[2]),int.Parse(bw[3])})]);
          while(best.ContainsKey(d)) d+=1e-6f; best.Add(d,bmain); if(best.Count>24) best.RemoveAt(best.Count-1);
        }
        var cnt=new Dictionary<int,int>(); foreach(var kv in best){ cnt.TryGetValue(kv.Value,out var c); cnt[kv.Value]=c+1; }
        bone=0; int mx=-1; foreach(var kv in cnt) if(kv.Value>mx){ mx=kv.Value; bone=kv.Key; }
      }

      // 4) construir los vértices únicos del objeto (clave v/t/n)
      var map=new Dictionary<string,int>(); var outV=new List<string>(); var outI=new List<int>();
      float mnx=1e9f,mny=1e9f,mnz=1e9f,mxx=-1e9f,mxy=-1e9f,mxz=-1e9f;
      foreach(var f3 in faces){
        for(int c=0;c<3;c++){
          int vi=f3[c*3], ti=f3[c*3+1], ni=f3[c*3+2];
          string key=vi+"/"+ti+"/"+ni;
          if(!map.TryGetValue(key,out var id)){
            var g=tf(V[vi-1]); float X=g[0], Y=g[1], Z=g[2];
            var nn= ni>0 ? tnorm(N[ni-1]) : new[]{0f,0f,1f};
            float u= ti>0?T[ti-1][0]:0f, v2= ti>0?(1f-T[ti-1][1]):0f; // GTA invierte V
            mnx=Math.Min(mnx,X);mny=Math.Min(mny,Y);mnz=Math.Min(mnz,Z);mxx=Math.Max(mxx,X);mxy=Math.Max(mxy,Y);mxz=Math.Max(mxz,Z);
            string line= F(X)+" "+F(Y)+" "+F(Z)+"   255 0 0 0   "+bone+" 0 0 0   "+F(nn[0])+" "+F(nn[1])+" "+F(nn[2])+"   255 255 255 255   0 0 0 0   "+F(u)+" "+F(v2)+"   "+F(u)+" "+F(v2)+"   1 0 0 1";
            id=outV.Count; map[key]=id; outV.Add(line);
          }
          outI.Add(id);
        }
      }

      // 5) clonar la geometría plantilla y meterle el objeto
      var geo=(XmlElement)tmpl.CloneNode(true);
      geo.SelectSingleNode("ShaderIndex").Attributes["value"].Value=shaderIdx.ToString();
      void SetBB(string n,float x,float y,float z){ var e=(XmlElement)geo.SelectSingleNode(n); e.Attributes["x"].Value=F(x); e.Attributes["y"].Value=F(y); e.Attributes["z"].Value=F(z); e.Attributes["w"].Value=F(x); }
      SetBB("BoundingBoxMin",mnx,mny,mnz); SetBB("BoundingBoxMax",mxx,mxy,mxz);
      var vb=new System.Text.StringBuilder("\n"); foreach(var s in outV) vb.Append("        ").Append(s).Append('\n');
      Data(geo).InnerText=vb.ToString();
      var ib=new System.Text.StringBuilder("\n        "); for(int i=0;i<outI.Count;i++){ ib.Append(outI[i]); ib.Append((i%45==44)?"\n        ":" "); }
      ((XmlElement)geo.SelectSingleNode("IndexBuffer/Data")).InnerText=ib.ToString()+"\n";
      // Modo standalone: la prenda queda SOLO con el objeto (se vacían las geometrías originales y el objeto va en cada nivel de detalle)
      if (standalone) {
        foreach (var lod in new[]{"DrawableModelsHigh","DrawableModelsMed","DrawableModelsLow","DrawableModelsVLow"}) {
          var gs=(XmlElement)draw.SelectSingleNode(lod+"/Item/Geometries"); if (gs==null) continue;
          while (gs.FirstChild != null) gs.RemoveChild(gs.FirstChild);
          gs.AppendChild(gs==high ? geo : (XmlElement)geo.CloneNode(true));
        }
      } else high.AppendChild(geo);

      var y2=XmlYdd.GetYdd(doc,dir); File.WriteAllBytes(outp,y2.Save());
      Console.Error.WriteLine("hueso="+bone+" verts="+outV.Count+" tris="+(outI.Count/3));
    } finally { try{ Directory.Delete(dir,true);}catch{} }
  }
}
