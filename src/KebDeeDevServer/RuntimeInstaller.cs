using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;

namespace KebDeeDevServer;

internal sealed record RuntimePackage(string Name, string Folder, string FileName, string Url,
    string Algorithm, string Digest, string Sentinel, bool BinLayout, string[] Required);
internal sealed record InstallProgress(string Text, double? Percent);

/// <summary>Pinned official packages. No third-party executable is bundled with the launcher.</summary>
internal sealed class RuntimeInstaller
{
    // Catalog checked 22 Dec 2026. Review publishers before any new public release.
    internal static readonly RuntimePackage Apache = new("Apache 2.4.72", "bin/apache",
        "httpd-2.4.72-261209-Win64-VS18.zip",
        "https://www.apachelounge.com/download/VS18/binaries/httpd-2.4.72-261209-Win64-VS18.zip",
        "SHA256","12940BA85884332B3CBF6C0E3B03DD74819087DF6BC42032B4105B7D847C61A2",
        "httpd.exe",true,["bin/httpd.exe","modules/mod_dir.so","conf/mime.types"]);
    internal static readonly RuntimePackage Php83 = new("PHP 8.3.38 TS x64","bin/php/php-8.3.38",
        "php-8.3.38-Win32-vs16-x64.zip",
        "https://downloads.php.net/~windows/releases/archives/php-8.3.38-Win32-vs16-x64.zip",
        "SHA256","302f54e27d56df546f88ed684263d0197a5c2aa091fa09499125058a06d047a7",
        "php.exe",false,["php.exe","php8apache2_4.dll","php8ts.dll","ext/php_mysqli.dll","ext/php_pdo_mysql.dll"]);
    internal static readonly RuntimePackage Php84 = new("PHP 8.4.29 TS x64","bin/php/php-8.4.29",
        "php-8.4.29-Win32-vs17-x64.zip",
        "https://downloads.php.net/~windows/releases/archives/php-8.4.29-Win32-vs17-x64.zip",
        "SHA256","d330ec78316846eb34635bd4f84f0faac78245127e07fab78448478a7ee2b1d6",
        "php.exe",false,["php.exe","php8apache2_4.dll","php8ts.dll","ext/php_mysqli.dll","ext/php_pdo_mysql.dll"]);
    internal static readonly RuntimePackage MySql = new("MySQL 8.4.13.1 LTS","bin/mysql",
        "mysql-8.4.13.1-winx64.zip",
        "https://cdn.mysql.com/Downloads/MySQL-8.4/mysql-8.4.13.1-winx64.zip",
        "MD5","d05e97a33b1bb0f49d88f09447bc3f9c","mysqld.exe",true,
        ["bin/mysqld.exe","bin/mysql.exe","bin/mysqladmin.exe","bin/mysqldump.exe"]);
    internal static readonly RuntimePackage PhpMyAdmin = new("phpMyAdmin 5.2.3","tools/phpmyadmin",
        "phpMyAdmin-5.2.3-all-languages.zip",
        "https://files.phpmyadmin.net/phpMyAdmin/5.2.3/phpMyAdmin-5.2.3-all-languages.zip",
        "SHA256","2d2e13c735366d318425c78e4ee2cc8fc648d77faba3ddea2cd516e43885733f",
        "config.sample.inc.php",false,["index.php","config.sample.inc.php"]);
    private readonly string root;
    private readonly string cache;
    private readonly IProgress<InstallProgress> progress;

    internal RuntimeInstaller(string root, IProgress<InstallProgress> progress)
    {
        this.root = Path.GetFullPath(root);
        this.progress = progress;
        cache = Path.Combine(root,"runtime-cache");
    }

    private string Target(RuntimePackage p) => Path.Combine(root,p.Folder);
    private static bool Complete(string folder, RuntimePackage p) =>
        p.Required.All(x => File.Exists(Path.Combine(folder,x)));

    internal async Task InstallAsync(IEnumerable<RuntimePackage> packages, CancellationToken token)
    {
        Directory.CreateDirectory(cache);
        using var handler = new HttpClientHandler { AllowAutoRedirect = false };
        using var http = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("KebDeeDevServer/0.5");
        foreach (var p in packages)
        {
            token.ThrowIfCancellationRequested();
            string dest = Target(p);
            if (Directory.Exists(dest))
            {
                if (!Complete(dest,p)) throw new IOException($"Incomplete existing runtime: {dest}. It was not overwritten.");
                progress.Report(new($"Already installed: {p.Name}",100));
                continue;
            }
            var archive = await DownloadAsync(http,p,token).ConfigureAwait(false);
            progress.Report(new($"Extracting {p.Name} …",null));
            await Task.Run(() => Extract(p,archive,dest,token),token).ConfigureAwait(false);
            progress.Report(new($"Installed {p.Name}",100));
        }
    }

    private static async Task<bool> HashMatches(string path, RuntimePackage p, CancellationToken token)
    {
        if (!File.Exists(path)) return false;
        await using var stream = File.OpenRead(path);
        using HashAlgorithm algorithm = p.Algorithm == "SHA256" ? SHA256.Create() : MD5.Create();
        return Convert.ToHexString(await algorithm.ComputeHashAsync(stream,token).ConfigureAwait(false))
            .Equals(p.Digest,StringComparison.OrdinalIgnoreCase);
    }
    private async Task<string> DownloadAsync(HttpClient http, RuntimePackage p, CancellationToken token)
    {
        string file = Path.Combine(cache,p.FileName);
        progress.Report(new($"Checking cache for {p.Name} …",null));
        if (await HashMatches(file,p,token).ConfigureAwait(false)) return file;
        if (File.Exists(file)) throw new IOException($"Cached ZIP failed checksum. Move it out of runtime-cache and retry: {p.FileName}");
        string partial = file + "." + Guid.NewGuid().ToString("N") + ".partial";
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromMinutes(45));
        var ct = timeout.Token;
        try
        {
            progress.Report(new($"Downloading {p.Name} …",0));
            using var response = await GetHttpsAsync(http,new Uri(p.Url),ct).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            long? total = response.Content.Headers.ContentLength;
            const long cap = 2L*1024*1024*1024;
            if (total > cap) throw new IOException("Package download exceeds the 2 GB safety limit.");
            await using (var input = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
            await using (var output = new FileStream(partial,FileMode.CreateNew,FileAccess.Write,FileShare.None,131072,true))
            {
                byte[] buffer = new byte[131072]; long bytes = 0;
                var timer = System.Diagnostics.Stopwatch.StartNew();
                while (true)
                {
                    int n = await input.ReadAsync(buffer.AsMemory(),ct).ConfigureAwait(false);
                    if (n == 0) break;
                    bytes += n;
                    if (bytes > cap) throw new IOException("Package download exceeded the safety limit.");
                    await output.WriteAsync(buffer.AsMemory(0,n),ct).ConfigureAwait(false);
                    if (timer.ElapsedMilliseconds >= 150)
                    {
                        progress.Report(new($"Downloading {p.Name} · {bytes/1048576.0:F1} MB",total > 0 ? Math.Min(100,100.0*bytes/total.Value) : null));
                        timer.Restart();
                    }
                }
            }
            progress.Report(new($"Verifying {p.Algorithm} · {p.Name} …",null));
            if (!await HashMatches(partial,p,ct).ConfigureAwait(false)) throw new IOException($"Checksum mismatch: {p.Name}. The ZIP was not installed.");
            File.Move(partial,file);
            return file;
        }
        finally { if (File.Exists(partial)) File.Delete(partial); }
    }

    private static async Task<HttpResponseMessage> GetHttpsAsync(HttpClient http, Uri uri, CancellationToken token)
    {
        // Restrict redirects to HTTPS and the vendor/CDN allowed origins.
        string[] hosts = ["www.apachelounge.com","apachelounge.com","downloads.php.net","windows.php.net",
            "dev.mysql.com","cdn.mysql.com","downloads.mysql.com","files.phpmyadmin.net","www.phpmyadmin.net","nodejs.org","getcomposer.org"];
        for (int i=0; i<8; i++)
        {
            if (uri.Scheme != Uri.UriSchemeHttps || !uri.IsDefaultPort || !hosts.Contains(uri.Host,StringComparer.OrdinalIgnoreCase) || uri.UserInfo.Length!=0)
                throw new IOException("Blocked a download redirect to an unexpected location.");
            var response = await http.GetAsync(uri,HttpCompletionOption.ResponseHeadersRead,token).ConfigureAwait(false);
            if ((int)response.StatusCode is >= 300 and < 400)
            {
                var location = response.Headers.Location;
                response.Dispose();
                if (location is null) throw new IOException("Download redirect has no location.");
                uri = new Uri(uri,location);
                continue;
            }
            return response;
        }
        throw new IOException("Too many download redirects.");
    }

    internal async Task ImportNginxAsync(string archive,string digest,CancellationToken token)
    {
        var pkg=new RuntimePackage("Nginx Windows ZIP","bin/nginx",Path.GetFileName(archive),"","SHA256",digest,
            "nginx.exe",false,["nginx.exe","conf/mime.types","conf/fastcgi_params"]);
        await ImportVerifiedZip(pkg,archive,token);
    }
    internal async Task ImportPhpAsync(string archive,string digest,string folder,CancellationToken token)
    {
        if(!System.Text.RegularExpressions.Regex.IsMatch(folder,@"^php-8\.[0-9]+\.[0-9]+(?:-[A-Za-z0-9]+)?\z"))
            throw new ArgumentException("Use a folder label such as php-8.4.29 (match the ZIP version).");
        var pkg=new RuntimePackage("PHP "+folder,"bin/php/"+folder,Path.GetFileName(archive),"","SHA256",digest,
            "php.exe",false,["php.exe","php-cgi.exe","php8apache2_4.dll","php8ts.dll","ext/php_mysqli.dll","ext/php_pdo_mysql.dll"]);
        await ImportVerifiedZip(pkg,archive,token);
    }
    private async Task ImportVerifiedZip(RuntimePackage pkg,string archive,CancellationToken token)
    {
        if(!System.Text.RegularExpressions.Regex.IsMatch(pkg.Digest,@"^[a-fA-F0-9]{64}\z"))
            throw new ArgumentException("Enter a trusted SHA256 digest for this package.");
        if(Directory.Exists(Target(pkg)))throw new IOException("Runtime already exists. It was not overwritten.");
        Directory.CreateDirectory(cache);
        string copy=Path.Combine(cache,"import-"+Guid.NewGuid().ToString("N")+".zip");
        try
        {
            progress.Report(new("Verifying ZIP…",null));
            await using(var input=File.OpenRead(archive))
            await using(var output=new FileStream(copy,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                await input.CopyToAsync(output,token);
            if(!await HashMatches(copy,pkg,token))throw new IOException("SHA256 does not match.");
            progress.Report(new("Extracting "+pkg.Name+"…",null));
            await Task.Run(()=>Extract(pkg,copy,Target(pkg),token),token);
            progress.Report(new(pkg.Name+" installed.",100));
        }
        finally{if(File.Exists(copy))File.Delete(copy);}
    }
    internal async Task InstallComposerAsync(CancellationToken token)
    {
        // Pinned digest from the publisher's Composer 2.11.4 version history.
        var pkg=new RuntimePackage("Composer 2.11.4","tools/composer","composer-2.11.4.phar",
            "https://getcomposer.org/download/2.11.4/composer.phar","SHA256",
            "564e8ef1c09f08d3e3244b652e61379ee5153a8ea014debce0490ac9f81ec8de","",false,[]);
        string dest=Target(pkg);
        if(Directory.Exists(dest))throw new IOException("Composer already exists. It was not overwritten.");
        Directory.CreateDirectory(cache);
        using var http=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false}) {Timeout=Timeout.InfiniteTimeSpan};
        http.DefaultRequestHeaders.UserAgent.ParseAdd("KebDeeDevServer/0.5");
        string phar=await DownloadAsync(http,pkg,token);
        string stage=Path.Combine(root,"tools",".composer-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stage);
        try
        {
            File.Copy(phar,Path.Combine(stage,"composer.phar"),false);
            File.WriteAllText(Path.Combine(stage,"composer.bat"),
                "@echo off\r\nif not defined KEBDEE_PHP (echo Open the KebDee terminal first. & exit /b 1)\r\n\"%KEBDEE_PHP%\" \"%~dp0composer.phar\" %*\r\n");
            if(Directory.Exists(dest))throw new IOException("Composer already exists.");
            Directory.Move(stage,dest);
            progress.Report(new("Composer installed.",100));
        }
        finally{if(Directory.Exists(stage))Directory.Delete(stage,true);}
    }
    internal async Task InstallNodeAsync(CancellationToken token)
    {
        const string version="v24.24.0";
        string filename="node-"+version+"-win-x64.zip";
        if(Directory.Exists(Path.Combine(root,"bin","node")))throw new IOException("Node.js already exists. It was not overwritten.");
        // Obtain the exact pinned version's SHA256 manifest over the official HTTPS origin.
        // Independent verification of its detached signature is not automated.
        using var http=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false}) {Timeout=TimeSpan.FromSeconds(25)};
        http.DefaultRequestHeaders.UserAgent.ParseAdd("KebDeeDevServer/0.5");
        using var response=await http.GetAsync("https://nodejs.org/dist/"+version+"/SHASUMS256.txt",HttpCompletionOption.ResponseHeadersRead,token);
        response.EnsureSuccessStatusCode();
        await using var input=await response.Content.ReadAsStreamAsync(token);
        using var buffer=new MemoryStream();
        byte[] bytes=new byte[4096];int n;
        while((n=await input.ReadAsync(bytes.AsMemory(),token))>0)
        {
            if(buffer.Length+n>65536)throw new IOException("Invalid Node.js checksum manifest size.");
            buffer.Write(bytes,0,n);
        }
        var entries=System.Text.Encoding.UTF8.GetString(buffer.ToArray()).Split('\n')
            .Select(line=>System.Text.RegularExpressions.Regex.Split(line.Trim(),@"\s+"))
            .Where(a=>a.Length==2&&a[1].TrimStart('*')==filename&&System.Text.RegularExpressions.Regex.IsMatch(a[0],@"^[a-fA-F0-9]{64}\z")).ToArray();
        if(entries.Length!=1)throw new IOException("Expected checksum is missing from the official manifest.");
        var pkg=new RuntimePackage("Node.js "+version+" LTS","bin/node",filename,"https://nodejs.org/dist/"+version+"/"+filename,
            "SHA256",entries[0][0],"node.exe",false,["node.exe","npm.cmd","node_modules/npm/bin/npm-cli.js"]);
        await InstallAsync([pkg],token);
    }

    internal async Task ImportMariaDbAsync(string archive,string digest,CancellationToken token)
    {
        if(!System.Text.RegularExpressions.Regex.IsMatch(digest,@"^[a-fA-F0-9]{64}\z"))
            throw new ArgumentException("Enter the SHA256 published by the MariaDB distributor.");
        var package = new RuntimePackage("MariaDB x64 ZIP","bin/mariadb",Path.GetFileName(archive),"","SHA256",digest,
            "mariadbd.exe",true,["bin/mariadbd.exe","bin/mariadb.exe","bin/mariadb-admin.exe","bin/mariadb-dump.exe","bin/mariadb-install-db.exe"]);
        if(Directory.Exists(Target(package))) throw new IOException("MariaDB runtime already exists. It was not overwritten.");
        Directory.CreateDirectory(cache);
        string copy=Path.Combine(cache,"mariadb-import-"+Guid.NewGuid().ToString("N")+".zip");
        try
        {
            progress.Report(new("Verifying MariaDB ZIP…",null));
            await using(var input=File.OpenRead(archive))
            await using(var output=new FileStream(copy,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                await input.CopyToAsync(output,token);
            if(!await HashMatches(copy,package,token)) throw new IOException("SHA256 does not match the published digest.");
            progress.Report(new("Extracting MariaDB ZIP…",null));
            await Task.Run(()=>Extract(package,copy,Target(package),token),token);
            progress.Report(new("MariaDB installed.",100));
        }
        finally { if(File.Exists(copy)) File.Delete(copy); }
    }

    private static void Extract(RuntimePackage p,string archive,string dest,CancellationToken token)
    {
        string parent = Path.GetDirectoryName(dest)!;
        Directory.CreateDirectory(parent);
        string stage = Path.Combine(parent,".kd-stage-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stage);
        try
        {
            // Pinned digest checked first; also validate archive entries before writing.
            using (var zip = ZipFile.OpenRead(archive))
            {
                long expanded = 0;
                string stagePrefix = Path.GetFullPath(stage).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
                foreach (var entry in zip.Entries)
                {
                    token.ThrowIfCancellationRequested();
                    string full = Path.GetFullPath(Path.Combine(stage,entry.FullName.Replace('/',Path.DirectorySeparatorChar)));
                    if (!full.StartsWith(stagePrefix,StringComparison.OrdinalIgnoreCase) ||
                        entry.FullName.Contains(':') || ((entry.ExternalAttributes >> 16)&0xF000)==0xA000)
                        throw new IOException("Unsafe entry in ZIP.");
                    expanded += entry.Length;
                    if (expanded > 8L*1024*1024*1024) throw new IOException("Expanded archive is too large.");
                }
                foreach (var entry in zip.Entries)
                {
                    token.ThrowIfCancellationRequested();
                    string full = Path.Combine(stage,entry.FullName.Replace('/',Path.DirectorySeparatorChar));
                    if (string.IsNullOrEmpty(entry.Name)) { Directory.CreateDirectory(full); continue; }
                    Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                    entry.ExtractToFile(full,false);
                }
            }
            string[] hits = Directory.GetFiles(stage,p.Sentinel,SearchOption.AllDirectories);
            if (hits.Length != 1) throw new IOException("Unexpected archive layout.");
            string runtime = Path.GetDirectoryName(hits[0])!;
            if (p.BinLayout)
            {
                if (!Path.GetFileName(runtime).Equals("bin",StringComparison.OrdinalIgnoreCase)) throw new IOException("Expected bin folder.");
                runtime = Path.GetDirectoryName(runtime)!;
            }
            if (!Complete(runtime,p)) throw new IOException("Required runtime files missing.");
            if (p != PhpMyAdmin)
            {
                using var reader = new BinaryReader(File.OpenRead(hits[0]));
                if (reader.ReadUInt16()!=0x5A4D) throw new IOException("Invalid executable.");
                reader.BaseStream.Position=0x3C;
                reader.BaseStream.Position=reader.ReadInt32();
                if(reader.ReadUInt32()!=0x4550)throw new IOException("Invalid PE executable.");
                ushort machine=reader.ReadUInt16();
                if(machine!=0x8664 && !(p.Folder=="bin/nginx"&&machine==0x014C))
                    throw new IOException("Expected Windows AMD64 executable (x86 also accepted for standalone Nginx).");
            }
            token.ThrowIfCancellationRequested();
            if (Directory.Exists(dest) || File.Exists(dest)) throw new IOException("Destination already exists.");
            // Copy rather than rename across sync-filtered directories (OneDrive may lock renames).
            Directory.CreateDirectory(dest);
            try
            {
                foreach (string d in Directory.EnumerateDirectories(runtime,"*",SearchOption.AllDirectories))
                {
                    token.ThrowIfCancellationRequested();
                    Directory.CreateDirectory(Path.Combine(dest,Path.GetRelativePath(runtime,d)));
                }
                foreach (string f in Directory.EnumerateFiles(runtime,"*",SearchOption.AllDirectories))
                {
                    token.ThrowIfCancellationRequested();
                    string target = Path.Combine(dest,Path.GetRelativePath(runtime,f));
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    File.Copy(f,target,false);
                }
                if (!Complete(dest,p)) throw new IOException("Installation validation failed.");
            }
            catch { try { Directory.Delete(dest,true); } catch { } throw; }
        }
        finally { try { Directory.Delete(stage,true); } catch { /* retain only staged package files if locked */ } }
    }
}
