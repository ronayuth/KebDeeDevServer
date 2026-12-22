using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace KebDeeDevServer;

public sealed record LocalProjectDomain(string Name,string Host,string Directory);

/// <summary>Only manages an explicit, per-installation block of local .test mappings.</summary>
internal static class DomainHosts
{
    private static readonly Regex Label = new(@"^[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\z",RegexOptions.CultureInvariant);
    private static readonly Regex Host = new(@"^[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.test\z",RegexOptions.CultureInvariant);
    internal static string Id(string root) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
        Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar).ToUpperInvariant())))[..16];
    internal static LocalProjectDomain[] Projects(string www) => Directory.EnumerateDirectories(www)
        .Select(dir => new LocalProjectDomain(Path.GetFileName(dir),Path.GetFileName(dir).ToLowerInvariant()+".test",dir))
        .Where(p => Label.IsMatch(p.Name.ToLowerInvariant()) && !p.Name.Equals("phpmyadmin",StringComparison.OrdinalIgnoreCase))
        .OrderBy(p => p.Host,StringComparer.Ordinal).ToArray();
    private static string HostsPath => Path.Combine(Environment.SystemDirectory,"drivers","etc","hosts");
    private static string[] SplitLines(string value) => Regex.Matches(value,@"[^\r\n]*(?:\r\n|\n|\r|$)")
        .Select(x=>x.Value).Where(x=>x.Length>0).ToArray();
    private static Encoding DetectEncoding(byte[] bytes)
    {
        // Latin1 round-trips all bytes for ASCII/UTF-8/legacy encodings, including a UTF-8 BOM.
        if (bytes.AsSpan().StartsWith(new byte[]{0xFF,0xFE,0,0}) ||
            bytes.AsSpan().StartsWith(new byte[]{0,0,0xFE,0xFF}))
            throw new IOException("UTF-32 hosts files are not supported; edit them manually.");
        if (bytes.AsSpan().StartsWith(new byte[]{0xFF,0xFE})) return Encoding.Unicode;
        if (bytes.AsSpan().StartsWith(new byte[]{0xFE,0xFF})) return Encoding.BigEndianUnicode;
        return Encoding.Latin1;
    }
    private static string Unbom(string s) => s.TrimStart('\uFEFF','\u00EF','\u00BB','\u00BF');
    private static IEnumerable<(string Host,string Address)> Mappings(string content)
    {
        foreach (string line in SplitLines(content))
        {
            string plain=Unbom(line.Split('#',2)[0]).Trim();
            string[] tokens=Regex.Split(plain,@"\s+");
            if (tokens.Length < 2) continue;
            foreach (string h in tokens.Skip(1)) yield return(h,tokens[0]);
        }
    }
    internal static bool IsLoopbackMapped(string name)
    {
        byte[] data=File.ReadAllBytes(HostsPath);
        var matches=Mappings(DetectEncoding(data).GetString(data))
            .Where(x=>x.Host.Equals(name,StringComparison.OrdinalIgnoreCase)).ToArray();
        return matches.Length>0 && matches.All(x=>x.Address=="127.0.0.1");
    }

    internal static string Sync(string id,IEnumerable<string> requested)
    {
        if (!Regex.IsMatch(id,@"^[A-F0-9]{16}\z",RegexOptions.CultureInvariant))
            throw new ArgumentException("Invalid installation ID.");
        var names=requested.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x=>x,StringComparer.Ordinal).ToArray();
        if (names.Length>200 || names.Any(h=>!Host.IsMatch(h)))
            throw new ArgumentException("Only up to 200 valid single-label .test domains are supported.");
        string path=HostsPath;
        byte[] original=File.ReadAllBytes(path);
        var encoding=DetectEncoding(original);
        string contents=encoding.GetString(original);
        string bom=contents.StartsWith("\uFEFF")?"\uFEFF":contents.StartsWith("\u00EF\u00BB\u00BF")?"\u00EF\u00BB\u00BF":"";
        contents=contents[bom.Length..];
        string begin="# BEGIN KebDee DevServer " + id, end="# END KebDee DevServer " + id;
        var retained=new StringBuilder();
        bool inside=false, seen=false;
        foreach (string line in SplitLines(contents))
        {
            string value=Unbom(line.TrimEnd('\r','\n'));
            if (value==begin)
            {
                if (inside || seen) throw new IOException("Duplicate KebDee hosts marker; review the hosts file manually.");
                inside=true;seen=true;continue;
            }
            if (value==end)
            {
                if (!inside) throw new IOException("Unmatched KebDee hosts marker; review the hosts file manually.");
                inside=false;continue;
            }
            if (!inside) retained.Append(line);
        }
        if (inside) throw new IOException("Unclosed KebDee hosts marker; review the hosts file manually.");
        var external=Mappings(retained.ToString()).ToLookup(x=>x.Host,StringComparer.OrdinalIgnoreCase);
        var add=new List<string>();
        foreach (string name in names)
        {
            var matches=external[name].ToArray();
            if(matches.Any(x=>x.Address!="127.0.0.1"))
                throw new IOException("Existing non-loopback hosts mapping conflicts with " + name + ". No changes made.");
            if(matches.Length==0) add.Add(name);
        }
        string newline=contents.Contains("\r\n")?"\r\n":contents.Contains('\n')?"\n":contents.Contains('\r')?"\r":"\r\n";
        if(add.Count>0)
        {
            if(retained.Length>0 && retained[^1]!='\n' && retained[^1]!='\r') retained.Append(newline);
            retained.Append(begin).Append(newline);
            foreach(string name in add) retained.Append("127.0.0.1 ").Append(name).Append(newline);
            retained.Append(end).Append(newline);
        }
        byte[] next=encoding.GetBytes(bom+retained.ToString());
        if(original.AsSpan().SequenceEqual(next)) return "Hosts mappings already up to date.";
        string folder=Path.GetDirectoryName(path)!;
        string stamp=DateTime.UtcNow.ToString("yyyyMMddHHmmss")+"-"+Guid.NewGuid().ToString("N")[..8];
        string temp=Path.Combine(folder,"hosts.kebdee-"+stamp+".tmp");
        string backup=Path.Combine(folder,"hosts.kebdee-"+stamp+".bak");
        try
        {
            using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            { output.Write(next); output.Flush(true); }
            if(!original.AsSpan().SequenceEqual(File.ReadAllBytes(path)))
                throw new IOException("Hosts file changed during setup. Try again; no changes made.");
            File.Replace(temp,path,backup,false);
            return "Updated local .test mappings. Original hosts backup:\n"+backup;
        }
        finally { try { if(File.Exists(temp)) File.Delete(temp); } catch { } }
    }
}
