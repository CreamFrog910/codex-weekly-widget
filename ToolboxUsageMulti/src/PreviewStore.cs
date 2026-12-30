using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace CodexWeeklyWidget
{
    // Identity belongs to the displayed bar. Identical selections may share a
    // provider slot but are always independently movable and removable.
    internal sealed class BarSpec
    {
        internal Guid Id=Guid.NewGuid();
        internal bool Google,Weekly,Other;
        internal string Model="";
        internal BarSpec Copy() => (BarSpec)MemberwiseClone();
        internal bool Valid => Id!=Guid.Empty && Model!=null &&
            (Google ? Model=="" || (GoogleUsage.ValidModel(Model) && Other==GoogleUsage.ListedInOther(Model))
                    : Model=="" && !Other);
    }

    internal sealed class Prefs
    {
        internal const int Limit=10;
        internal static readonly Color[] Palette=Array.ConvertAll(
            new[]{0x0f1526,0,0x13423d,0x422f55,0xf1f4fa,0x595959,0x777777,0xafafaf,0xffffff},
            rgb=>Color.FromArgb(255,Color.FromArgb(rgb)));
        internal bool English;
        internal Color Background=Palette[0];
        internal List<BarSpec> Bars=new List<BarSpec>{
            new BarSpec{Weekly=true},new BarSpec{Google=true}};
        internal Prefs Copy()
        {
            var copy=(Prefs)MemberwiseClone();
            copy.Bars=Bars.ConvertAll(b=>b.Copy());
            return copy;
        }
        internal bool Valid()
        {
            if(Bars==null || Bars.Count<1 || Bars.Count>Limit || Background.A!=255)return false;
            var ids=new HashSet<Guid>();
            foreach(var bar in Bars)if(bar==null || !bar.Valid || !ids.Add(bar.Id))return false;
            return true;
        }
    }

    internal sealed class PreviewStore
    {
        const int MaxBytes=8192;
        readonly string folder,primary,backup;
        internal PreviewStore(string directory)
        {
            folder=Path.GetFullPath(directory);
            primary=Path.Combine(folder,"settings.json");
            backup=Path.Combine(folder,"settings.bak");
        }

        static bool FileError(Exception e) => e is IOException || e is UnauthorizedAccessException ||
            e is System.Security.SecurityException || e is NotSupportedException;

        static bool Linked(string path) =>
            (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;

        static Prefs Read(string path)
        {
            try
            {
                if (Linked(path)) return null;
                var bytes = new byte[MaxBytes + 1];
                int n = 0, count;
                using (var f = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    while (n < bytes.Length && (count = f.Read(bytes, n, bytes.Length - n)) > 0)
                        n += count;
                }
                if (n == 0 || n > MaxBytes) return null;
                string json = new UTF8Encoding(false, true).GetString(bytes, 0, n).TrimStart('\uFEFF');
                var parser = new JavaScriptSerializer { MaxJsonLength = MaxBytes, RecursionLimit = 8 };
                var map = parser.DeserializeObject(json) as Dictionary<string, object>;
                if (map == null) return null;
                var p = new Prefs();
                object value;
                var lang = map.TryGetValue("language", out value) ? value as string : null;
                if (lang != "en" && lang != "ko") return null;
                p.English = lang == "en";
                var hex = map.TryGetValue("background", out value) ? value as string : null;
                int rgb;
                if (hex != null && hex.Length == 7 && hex[0] == '#' &&
                    Int32.TryParse(hex.Substring(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out rgb)
                    && hex.Substring(1).Equals(rgb.ToString("X6", CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase))
                    p.Background = Color.FromArgb(rgb >> 16, (rgb >> 8) & 255, rgb & 255);
                else return null;


                if(!Object.Equals(Protocol.Value(map,"schema"),2))return null;
                var bars=Protocol.Value(map,"bars") as object[];
                if(bars==null || bars.Length<1 || bars.Length>Prefs.Limit)return null;
                p.Bars.Clear();
                foreach(var raw in bars)
                {
                    var item=raw as Dictionary<string,object>;
                    string provider=Protocol.Value(item,"provider") as string;
                    string group=Protocol.Value(item,"group") as string;
                    int? minutes=Protocol.Value(item,"minutes") as int?;
                    Guid id;
                    if(!Guid.TryParseExact(Protocol.Value(item,"id") as string,"N",out id) ||
                        (minutes!=300 && minutes!=10080) ||
                        (provider!="OpenAI" && provider!="Google") ||
                        (provider=="OpenAI" ? group!="codex" : group!="gemini" && group!="shared"))return null;
                    p.Bars.Add(new BarSpec{ Id=id,Google=provider=="Google",Weekly=minutes==10080,
                        Other=group=="shared",Model=Protocol.Value(item,"model") as string });
                }
                return p.Valid()?p:null;
            }
            catch (Exception e) when (FileError(e) || e is ArgumentException || e is InvalidOperationException ||
                e is FormatException || e is OverflowException) { return null; }
        }

        internal Prefs Load()
        {
            try
            {
                if(Directory.Exists(folder) && Linked(folder))return new Prefs();
                var restored=Read(primary) ?? Read(backup);
                if(restored!=null)return restored;
                var defaults=new Prefs();
                if(!File.Exists(primary) && !File.Exists(backup))Save(defaults);
                return defaults;
            }
            catch(Exception e) when(FileError(e)){return new Prefs();}
        }

        static bool Commit(string path, string json)
        {
            var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            bool created = false;
            try
            {
                if (File.Exists(path) && Linked(path)) return false;
                using (var stream = File.Open(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    created = true;
                    var bytes = Encoding.UTF8.GetBytes(json);
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
                return true;
            }
            catch (Exception e) when (FileError(e))
            {
                if (created)
                {
                    try { File.Delete(temp); }
                    catch (Exception cleanup) when (FileError(cleanup)) { }
                }
                return false;
            }
        }

        internal bool Save(Prefs p)
        {
            if(p==null || !p.Valid())return false;
            try
            {
                Directory.CreateDirectory(folder);
                if(Linked(folder))return false;
                // Persist only explicit preferences. Readings, account state and
                // unrecognised input fields never cross this boundary.
                var json=new JavaScriptSerializer().Serialize(new {
                    schema=2,language=p.English?"en":"ko",
                    background="#"+(p.Background.ToArgb()&0xffffff).ToString("X6",CultureInfo.InvariantCulture),
                    bars=p.Bars.ConvertAll(b=>new {
                        id=b.Id.ToString("N"),provider=b.Google?"Google":"OpenAI",
                        group=!b.Google?"codex":b.Other?"shared":"gemini",
                        model=b.Model,minutes=b.Weekly?10080:300
                    })
                });
                if(!Commit(primary,json))return false;
                Commit(backup,json);
                return true;
            }
            catch(Exception e) when(FileError(e)){return false;}
        }
    }
}
