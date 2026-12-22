using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace KebDeeDevServer;

public sealed class DevSettings
{
    public int HttpPort { get; set; } = 8080;
    public int DbPort { get; set; } = 3307;
    public string PhpVersion { get; set; } = "";
    public bool AutoStartServices { get; set; } = false;
    public bool EnableVirtualHosts { get; set; } = false;
    public bool DarkMode { get; set; } = false;
    public bool MinimizeToTray { get; set; } = false;
    public string DatabaseEngine { get; set; } = "MySQL";
    public bool EnableHttps { get; set; } = false;
    public int HttpsPort { get; set; } = 8443;
    public bool ThaiUi { get; set; } = false;
    public bool CheckUpdatesOnOpen { get; set; } = false;
    public string WebServer { get; set; } = "Apache";
    public Dictionary<string,string> ProjectPhp { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed partial class DevStack
{
    public string Root { get; }
    public string Www => At("www");
    public string Etc => At("etc");
    public string Logs => At("logs");
    public string Apache => At("bin", "apache");
    public bool IsMariaDb => Settings.DatabaseEngine == "MariaDB";
    public string DatabaseName => IsMariaDb ? "MariaDB" : "MySQL";
    private string DbFolder => IsMariaDb ? "mariadb" : "mysql";
    public string Mysql => At("bin", DbFolder);
    private string DaemonFile => IsMariaDb ? "mariadbd.exe" : "mysqld.exe";
    private string ClientFile => IsMariaDb ? "mariadb.exe" : "mysql.exe";
    private string AdminFile => IsMariaDb ? "mariadb-admin.exe" : "mysqladmin.exe";
    private string DumpFile => IsMariaDb ? "mariadb-dump.exe" : "mysqldump.exe";
    public string Pma => At("tools", "phpmyadmin");
    public string Data => At("data", DbFolder);
    public string Php => At("bin", "php", Settings.PhpVersion);
    private string SettingsPath => At("etc", "settings.json");
    private string DbOptions => At("etc", DbFolder+"-client.cnf");
    private string DbInit => At("etc", DbFolder+"-first-run.sql");
    private string DbConfig => At("etc", IsMariaDb ? "mariadb.ini" : "my.ini");
    private string ApacheConfig => At("etc", "httpd.conf");
    private Process? apacheProcess, mysqlProcess;
    public DevSettings Settings { get; private set; }
    private readonly Action<string> log;
    private bool apacheReady, mysqlReady;
    public bool ApacheOwned => Alive(apacheProcess) || NginxOwned;
    public bool MysqlOwned => Alive(mysqlProcess);
    public bool ApacheRunning => IsNginx ? NginxReady : Alive(apacheProcess) && apacheReady;
    public bool MysqlRunning => MysqlOwned && mysqlReady;
    public bool ApacheRuntimeInstalled => File.Exists(At("bin","apache","bin","httpd.exe"));
    public bool ApacheInstalled => IsNginx ? NginxInstalled : ApacheRuntimeInstalled;
    public bool MysqlInstalled => new[] {DaemonFile,ClientFile,AdminFile,DumpFile}
        .All(f=>File.Exists(Path.Combine(Mysql,"bin",f))) &&
        (!IsMariaDb || File.Exists(Path.Combine(Mysql,"bin","mariadb-install-db.exe")));
    public bool PmaInstalled => File.Exists(Path.Combine(Pma,"index.php"));
    public bool PhpInstalled => PhpVersions().Contains(Settings.PhpVersion, StringComparer.OrdinalIgnoreCase);
    private static readonly UTF8Encoding Utf8 = new(false);

    public DevStack(string root, Action<string> logger)
    {
        Root = Path.GetFullPath(root);
        if (Root.Contains('"') || Root.Contains('\n') || Root.Contains('\r') || Root.Contains('%') || Root.Contains("${"))
            throw new InvalidOperationException("Please use a normal local folder path (for example C:\\Dev\\KebDeeDevServer).");
        log = logger;
        foreach (string dir in new[] { Www, Etc, Logs, At("bin","php"), At("tools"), At("tmp") })
            Directory.CreateDirectory(dir);
        Settings = File.Exists(SettingsPath)
            ? JsonSerializer.Deserialize<DevSettings>(File.ReadAllText(SettingsPath)) ?? throw new InvalidOperationException("Invalid settings.json")
            : new DevSettings();
        if(Settings.WebServer is not ("Apache" or "Nginx")) throw new InvalidOperationException("Invalid web server setting.");
        Settings.ProjectPhp = new Dictionary<string,string>(Settings.ProjectPhp ?? new(),StringComparer.OrdinalIgnoreCase);
        if(Settings.DatabaseEngine is not ("MySQL" or "MariaDB")) throw new InvalidOperationException("Invalid database engine setting.");
        Directory.CreateDirectory(Data);
        Directory.CreateDirectory(At("data",DbFolder+"-files"));
        ValidatePorts(Settings.HttpPort, Settings.DbPort);
        if (Settings.EnableHttps) ValidateHttpsPort(Settings.HttpsPort,Settings.HttpPort,Settings.DbPort);
        if (!PhpInstalled) Settings.PhpVersion = PhpVersions().FirstOrDefault() ?? "";
        SaveSettings();
        string custom = At("etc","apache-extra.conf");
        if (!File.Exists(custom)) Write(custom, "# Optional local Apache directives. Restart Apache after editing.\r\n");
        string home = Path.Combine(Www,"index.php");
        if (!File.Exists(home) && !File.Exists(Path.Combine(Www,"index.html")) && !Directory.EnumerateFileSystemEntries(Www).Any())
            Write(home, """
                <!doctype html><html lang="en"><meta charset="utf-8"><title>KebDee DevServer</title>
                <style>body{font:18px system-ui;background:#edf5f3;color:#153b3e;max-width:620px;margin:12vh auto;padding:24px}
                main{background:white;padding:32px;border-radius:16px}a{color:#087f73}</style><main>
                <h1>KebDee DevServer</h1><p>Apache and PHP are ready.</p>
                <p>PHP <?= htmlspecialchars(PHP_VERSION) ?></p><p>Place projects in the www folder.</p>
                <p><a href="/phpmyadmin/">Open phpMyAdmin</a></p></main></html>
                """);
    }

    public string At(params string[] parts) => Path.Combine(new[] { Root }.Concat(parts).ToArray());
    private static void Write(string file, string contents) => File.WriteAllText(file, contents, Utf8);
    private static string Slash(string path) => path.Replace('\\', '/');
    private static string Quote(string path) => "\"" + Slash(path) + "\"";
    private static bool Alive(Process? p) { try { return p is not null && !p.HasExited; } catch { return false; } }
    public string[] PhpVersions() => Directory.Exists(At("bin","php"))
        ? Directory.EnumerateDirectories(At("bin","php"))
            .Where(x => File.Exists(Path.Combine(x,"php.exe")) && File.Exists(Path.Combine(x,"php8apache2_4.dll")))
            .Select(x => Path.GetFileName(x)!).Where(x => Regex.IsMatch(x, @"^[a-zA-Z0-9._-]+$"))
            .OrderByDescending(x => x, StringComparer.OrdinalIgnoreCase).ToArray()
        : [];
    public void SelectInstalledPhpIfNeeded()
    {
        if (!PhpInstalled && !ApacheOwned) { Settings.PhpVersion = PhpVersions().FirstOrDefault() ?? ""; SaveSettings(); }
    }
    public void SaveSettings()
    {
        string tmp = SettingsPath + ".tmp";
        Write(tmp, JsonSerializer.Serialize(Settings, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(tmp, SettingsPath, true);
    }
    public static void ValidatePorts(int http, int db)
    {
        if (http < 1 || http > 65535 || db < 1 || db > 65535 || http == db)
            throw new ArgumentException("Choose two different ports between 1 and 65535.");
    }
    public void ChangePorts(int http, int db)
    {
        if (ApacheOwned || MysqlOwned) throw new InvalidOperationException("Stop both services before changing ports.");
        ValidatePorts(http,db);
        if(Settings.EnableHttps) ValidateHttpsPort(Settings.HttpsPort,http,db);
        Settings.HttpPort = http; Settings.DbPort = db; SaveSettings();
    }
    public void ChangeEngine(string engine)
    {
        if(ApacheOwned || MysqlOwned) throw new InvalidOperationException("Stop both services before switching database engines.");
        if(engine is not ("MySQL" or "MariaDB")) throw new ArgumentException("Invalid engine.");
        string old=Settings.DatabaseEngine;
        Settings.DatabaseEngine=engine;
        try { Directory.CreateDirectory(Data); Directory.CreateDirectory(At("data",DbFolder+"-files")); SaveSettings(); }
        catch { Settings.DatabaseEngine=old; throw; }
    }
    public static void ValidateHttpsPort(int https,int http,int db)
    {
        if(https<1 || https>65535 || https==http || https==db)
            throw new ArgumentException("Choose a different HTTPS port between 1 and 65535.");
    }
    public void ChangeHttps(bool enabled,int port)
    {
        if(ApacheOwned) throw new InvalidOperationException("Stop Apache before changing HTTPS.");
        ValidateHttpsPort(port,Settings.HttpPort,Settings.DbPort);
        bool old=Settings.EnableHttps; int oldPort=Settings.HttpsPort;
        Settings.EnableHttps=enabled; Settings.HttpsPort=port;
        try { if(enabled) LocalTls.Validate(this); SaveSettings(); }
        catch { Settings.EnableHttps=old; Settings.HttpsPort=oldPort; throw; }
    }
    public string HttpsUrl(string host) => $"https://{host}{(Settings.HttpsPort==443?"":":"+Settings.HttpsPort)}/";
    public void ChangePhp(string version)
    {
        if (ApacheOwned) throw new InvalidOperationException("Stop Apache before switching PHP.");
        if (!PhpVersions().Contains(version)) throw new InvalidOperationException("Unsupported PHP folder.");
        Settings.PhpVersion = version; SaveSettings();
    }
    public static bool PortAvailable(int port)
    {
        TcpListener? listener = null;
        try { listener = new TcpListener(IPAddress.Loopback, port); listener.Server.ExclusiveAddressUse = true; listener.Start(); return true; }
        catch (SocketException) { return false; }
        finally { listener?.Stop(); }
    }
    private static async Task<bool> CanConnect(int port)
    {
        using var client = new TcpClient();
        using var timeout = new CancellationTokenSource(500);
        try { await client.ConnectAsync(IPAddress.Loopback, port, timeout.Token); return true; }
        catch { return false; }
    }
    private static void CheckPort(int port)
    {
        if (!PortAvailable(port)) throw new InvalidOperationException($"Port {port} is already occupied. Stop the other server or change the port.");
    }
    private ProcessStartInfo Info(string file, string cwd, IEnumerable<string> args, bool redirect = true)
    {
        var s = new ProcessStartInfo(file) { WorkingDirectory = cwd, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = redirect, RedirectStandardError = redirect };
        foreach (string arg in args) s.ArgumentList.Add(arg);
        return s;
    }
    private async Task<(int Code, string Output)> Run(string file, string cwd, string[] args, int seconds, bool withPhp = false)
    {
        var psi = Info(file,cwd,args);
        if (withPhp) psi.Environment["PATH"] = Php + ";" + psi.Environment["PATH"];
        using var p = Process.Start(psi) ?? throw new InvalidOperationException("Unable to launch " + Path.GetFileName(file));
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEndAsync();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(seconds));
        try { await p.WaitForExitAsync(cts.Token); }
        catch (OperationCanceledException)
        {
            try { if (!p.HasExited) p.Kill(true); } catch { }
            throw new TimeoutException(Path.GetFileName(file) + " timed out. Inspect the logs.");
        }
        return (p.ExitCode, (await stdout + "\n" + await stderr).Trim());
    }
    private Process Launch(string file, string cwd, string[] args, bool withPhp)
    {
        var psi = Info(file,cwd,args);
        if (withPhp) psi.Environment["PATH"] = Php + ";" + psi.Environment["PATH"];
        var p = Process.Start(psi) ?? throw new InvalidOperationException("Failed to launch " + Path.GetFileName(file));
        // Daemon errors also go to dedicated files; drain pipes to prevent deadlocks.
        p.OutputDataReceived += (_, _) => { };
        p.ErrorDataReceived += (_, _) => { };
        p.BeginOutputReadLine(); p.BeginErrorReadLine();
        return p;
    }

    public LocalProjectDomain[] ProjectDomains() => DomainHosts.Projects(Www);
    public string DomainUrl(string host) => $"http://{host}{(Settings.HttpPort == 80 ? "" : ":" + Settings.HttpPort)}/";
    private HashSet<string> configuredDomains = new(StringComparer.OrdinalIgnoreCase);
    public bool HasConfiguredDomain(string host) => ApacheRunning && configuredDomains.Contains(host);
    private void WriteVirtualHosts(StringBuilder conf)
    {
        configuredDomains.Clear();
        var domains=Settings.EnableVirtualHosts ? ProjectDomains() : Array.Empty<LocalProjectDomain>();
        if(domains.Length>200) throw new InvalidOperationException("At most 200 .test domains are supported.");
        void Site(int port,string host,string dir,bool tls,bool home)
        {
            conf.AppendLine($"<VirtualHost 127.0.0.1:{port}>");
            conf.AppendLine($"ServerName {host}");
            if(home) conf.AppendLine("ServerAlias localhost");
            conf.AppendLine($"DocumentRoot {Quote(dir)}");
            if(tls)
            {
                conf.AppendLine("SSLEngine on\nSSLProtocol -all +TLSv1.2 +TLSv1.3");
                conf.AppendLine($"SSLCertificateFile {Quote(Path.Combine(LocalTls.Folder(this),LocalTls.Certificate))}");
                conf.AppendLine($"SSLCertificateKeyFile {Quote(Path.Combine(LocalTls.Folder(this),LocalTls.PrivateKey))}");
            }
            string allowed=home?@"(127\.0\.0\.1|localhost)":Regex.Escape(host);
            conf.AppendLine("RewriteEngine On");
            conf.AppendLine($"RewriteCond %{{HTTP_HOST}} !^{allowed}(:[0-9]+)?$ [NC]");
            conf.AppendLine("RewriteRule ^ - [F]\n</VirtualHost>");
        }
        foreach(bool tls in Settings.EnableHttps ? new[]{false,true}:new[]{false})
        {
            if(!tls && !Settings.EnableVirtualHosts && !Settings.EnableHttps) continue;
            int port=tls?Settings.HttpsPort:Settings.HttpPort;
            Site(port,"127.0.0.1",Www,tls,true);
            foreach(var domain in domains)
            {
                Site(port,domain.Host,domain.Directory,tls,false);
                configuredDomains.Add(domain.Host);
            }
        }
    }
    private void PreparePhpIni(string php)
    {
        string phpIni = Path.Combine(php,"php.ini");
        if (!File.Exists(phpIni))
        {
            var extensions = new[] { "mysqli", "pdo_mysql", "mbstring", "openssl", "curl", "zip", "gd", "fileinfo", "intl" }
                .Where(x => File.Exists(Path.Combine(php,"ext","php_" + x + ".dll")));
            Write(phpIni, $"""
                ; KebDee DevServer: editable PHP configuration for local development.
                extension_dir = {Quote(Path.Combine(php,"ext"))}
                display_errors = On
                log_errors = On
                error_log = {Quote(At("logs","php-error.log"))}
                upload_tmp_dir = {Quote(At("tmp"))}
                session.save_path = {Quote(At("tmp"))}
                date.timezone = Asia/Bangkok
                memory_limit = 256M
                upload_max_filesize = 64M
                post_max_size = 80M
                """ + "\n" + string.Join("\n",extensions.Select(x => "extension=" + x)) + "\n");
        }
        // Update only the managed absolute path settings when a stopped installation is moved.
        string ini = File.ReadAllText(phpIni);
        if (ini.StartsWith("; KebDee DevServer:"))
        {
            foreach (var pair in new Dictionary<string,string> {
                ["extension_dir"] = Path.Combine(php,"ext"), ["error_log"] = At("logs","php-error.log"),
                ["upload_tmp_dir"] = At("tmp"), ["session.save_path"] = At("tmp") })
                ini = Regex.Replace(ini, @"(?m)^" + Regex.Escape(pair.Key) + @"\s*=.*$", _ => pair.Key + " = " + Quote(pair.Value));
            Write(phpIni,ini);
        }
    }
    private void GenerateApache()
    {
        PreparePhpIni(Php);
        string[] mods = ["authz_core","authz_host","dir","mime","alias","log_config","rewrite"];
        foreach (string m in mods)
            if (!File.Exists(Path.Combine(Apache,"modules","mod_" + m + ".so")))
                throw new FileNotFoundException("Missing Apache module: mod_" + m + ".so");
        var conf = new StringBuilder();
        conf.AppendLine($"ServerRoot {Quote(Apache)}");
        conf.AppendLine($"Listen 127.0.0.1:{Settings.HttpPort}");
        conf.AppendLine($"ServerName 127.0.0.1:{Settings.HttpPort}");
        if(Settings.EnableHttps)
        {
            LocalTls.Validate(this);
            if(!File.Exists(Path.Combine(Apache,"modules","mod_ssl.so"))) throw new FileNotFoundException("Apache mod_ssl is missing.");
            conf.AppendLine($"Listen 127.0.0.1:{Settings.HttpsPort} https");
            conf.AppendLine("LoadModule ssl_module modules/mod_ssl.so");
        }
        foreach (string m in mods) conf.AppendLine($"LoadModule {m}_module modules/mod_{m}.so");
        foreach (string m in new[] { "headers","env","setenvif","autoindex","negotiation","filter","deflate" })
            if (File.Exists(Path.Combine(Apache,"modules","mod_" + m + ".so")))
                conf.AppendLine($"LoadModule {m}_module modules/mod_{m}.so");
        conf.AppendLine($"LoadModule php_module {Quote(Path.Combine(Php,"php8apache2_4.dll"))}");
        conf.AppendLine($"PHPIniDir {Quote(Php)}");
        conf.AppendLine("<FilesMatch \"\\.php$\">\nSetHandler application/x-httpd-php\n</FilesMatch>");
        conf.AppendLine($"DocumentRoot {Quote(Www)}");
        conf.AppendLine("<Directory />\nAllowOverride None\nRequire all denied\n</Directory>");
        conf.AppendLine($"<Directory {Quote(Www)}>\nOptions FollowSymLinks\nAllowOverride All\nRequire local\n</Directory>");
        conf.AppendLine("DirectoryIndex index.php index.html");
        conf.AppendLine("ServerTokens Prod\nServerSignature Off\nTraceEnable Off");
        if (!Settings.EnableVirtualHosts && !Settings.EnableHttps)
            conf.AppendLine("RewriteEngine On\nRewriteCond %{HTTP_HOST} !^(127\\.0\\.0\\.1|localhost)(:[0-9]+)?$ [NC]\nRewriteRule ^ - [F]");
        conf.AppendLine("<FilesMatch \"(?i)^(\\.ht|\\.env|\\.git)\">\nRequire all denied\n</FilesMatch>");
        conf.AppendLine($"TypesConfig {Quote(Path.Combine(Apache,"conf","mime.types"))}");
        conf.AppendLine($"PidFile {Quote(At("tmp","httpd.pid"))}");
        conf.AppendLine($"ErrorLog {Quote(At("logs","apache-error.log"))}");
        conf.AppendLine("LogFormat \"%h %l %u %t \\\"%r\\\" %>s %b\" combined");
        conf.AppendLine($"CustomLog {Quote(At("logs","apache-access.log"))} combined");
        if (PmaInstalled)
        {
            GeneratePma();
            conf.AppendLine($"Alias /phpmyadmin {Quote(Pma)}\n<Directory {Quote(Pma)}>\nOptions FollowSymLinks\nAllowOverride None\nRequire local\n</Directory>");
        }
        WriteVirtualHosts(conf);
        conf.AppendLine($"IncludeOptional {Quote(At("etc","apache-extra.conf"))}");
        Write(ApacheConfig,conf.ToString());
    }
    private void GeneratePma()
    {
        string cfg = Path.Combine(Pma,"config.inc.php");
        if (File.Exists(cfg) && !File.ReadAllText(cfg).StartsWith("<?php // KebDee managed"))
            throw new InvalidOperationException("Existing custom phpMyAdmin config.inc.php was not overwritten. Move it to a backup, then restart Apache.");
        string secretPath = At("etc","phpmyadmin-secret.txt");
        if (!File.Exists(secretPath)) Write(secretPath, Convert.ToHexString(RandomNumberGenerator.GetBytes(16)));
        string secret = File.ReadAllText(secretPath).Trim();
        if (!Regex.IsMatch(secret, "^[A-Fa-f0-9]{32}$")) throw new InvalidOperationException("Invalid phpMyAdmin secret.");
        Write(cfg, $$"""
            <?php // KebDee managed
            $cfg['blowfish_secret'] = '{{secret}}';
            $i = 1;
            $cfg['Servers'][$i]['auth_type'] = 'cookie';
            $cfg['Servers'][$i]['host'] = '127.0.0.1';
            $cfg['Servers'][$i]['port'] = '{{Settings.DbPort}}';
            $cfg['Servers'][$i]['AllowNoPassword'] = false;
            $cfg['AllowArbitraryServer'] = false;
            """);
    }

    public async Task StartApache()
    {
        if (ApacheRunning) return;
        if(IsNginx) { await StartNginx(); return; }
        if (ApacheOwned) throw new InvalidOperationException("Apache process exists but was not confirmed ready. Stop it first.");
        if (!ApacheInstalled || !PhpInstalled) throw new InvalidOperationException("Install Apache and a PHP Thread Safe x64 package first.");
        CheckPort(Settings.HttpPort);
        if(Settings.EnableHttps) CheckPort(Settings.HttpsPort);
        GenerateApache();
        string httpd = Path.Combine(Apache,"bin","httpd.exe");
        var check = await Run(httpd,Apache,["-d",Apache,"-f",ApacheConfig,"-t"],20,true);
        if (check.Code != 0) throw new InvalidOperationException("Apache config test failed:\n" + check.Output);
        log("Apache configuration test passed.");
        apacheProcess = Launch(httpd,Apache,["-d",Apache,"-f",ApacheConfig],true);
        for (int i=0; i<40; i++)
        {
            await Task.Delay(250);
            if (!ApacheOwned) break;
            if (await CanConnect(Settings.HttpPort) && (!Settings.EnableHttps || await CanConnect(Settings.HttpsPort))) { apacheReady = true; log($"Apache listening on 127.0.0.1:{Settings.HttpPort}."); return; }
        }
        throw new InvalidOperationException("Apache did not become ready. Check logs/apache-error.log; stop it before retrying.");
    }
    public async Task StopApache()
    {
        if(IsNginx || NginxOwned) { await StopNginx(); return; }
        if (!ApacheOwned) { apacheReady = false; return; }
        var p = apacheProcess!;
        // Windows console Apache has a controller + workers. Terminate only our process tree.
        p.Kill(entireProcessTree:true);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await p.WaitForExitAsync(cts.Token);
        apacheReady = false; p.Dispose(); apacheProcess = null;
        log("Apache stopped.");
    }

    private void GenerateMysql()
    {
        Write(DbConfig, $$"""
            # Generated by KebDee DevServer. Database files are never removed by the launcher.
            [mysqld]
            basedir={{Quote(Mysql)}}
            datadir={{Quote(Data)}}
            port={{Settings.DbPort}}
            bind-address=127.0.0.1
            {{(IsMariaDb ? "" : "mysqlx=OFF")}}
            local-infile=OFF
            secure-file-priv={{Quote(At("data",DbFolder+"-files"))}}
            log-error={{Quote(At("logs",DbFolder+"-error.log"))}}
            """);
    }
    private string MakeCredentials()
    {
        string password = "Kd!" + Convert.ToHexString(RandomNumberGenerator.GetBytes(20)) + "a9";
        Write(DbOptions, $"[client]\nuser=root\npassword=\"{password}\"\nhost=127.0.0.1\nprotocol=TCP\n");
        if(!IsMariaDb) Write(DbInit, $"ALTER USER 'root'@'localhost' IDENTIFIED BY '{password}';\n");
        return password;
    }
    public string GetPassword()
    {
        if (!File.Exists(DbOptions)) throw new InvalidOperationException("Start MySQL for the first time before copying the password.");
        var match = Regex.Match(File.ReadAllText(DbOptions), "^password=\"([^\"]+)\"\\s*$", RegexOptions.Multiline);
        if (!match.Success) throw new InvalidOperationException("Cannot read managed password. Check etc/mysql-client.cnf.");
        return match.Groups[1].Value;
    }
    private string[] DbArgs(params string[] extra) =>
        new[] { "--defaults-file=" + DbOptions, "--port=" + Settings.DbPort, "--connect-timeout=2" }.Concat(extra).ToArray();

    public async Task StartMysql()
    {
        if (MysqlRunning) return;
        if (MysqlOwned) throw new InvalidOperationException("MySQL process exists but was not confirmed ready. Stop it first.");
        if (!MysqlInstalled) throw new InvalidOperationException("Install the selected "+DatabaseName+" Windows x64 ZIP first.");
        CheckPort(Settings.DbPort);
        GenerateMysql();
        string daemon = Path.Combine(Mysql,"bin",DaemonFile);
        if (!Directory.EnumerateFileSystemEntries(Data).Any())
        {
            if (File.Exists(DbOptions) || File.Exists(DbInit))
                throw new InvalidOperationException("Credential files exist but data/mysql is empty. To protect existing data, see the recovery guide.");
            string password=MakeCredentials();
            log("Creating a new MySQL database directory. This may take a minute.");
            var init = IsMariaDb
                ? await Run(Path.Combine(Mysql,"bin","mariadb-install-db.exe"),Mysql,
                    ["--datadir="+Data,"--password="+password,"--port="+Settings.DbPort,"--silent"],180)
                : await Run(daemon,Mysql,["--no-defaults","--initialize-insecure","--basedir="+Mysql,"--datadir="+Data,"--console"],180);
            Write(At("logs",DbFolder+"-initialize.log"),init.Output.Replace(password,"[redacted]"));
            if (init.Code != 0)
                throw new InvalidOperationException("Database initialization failed. Do not delete data files. Check logs/mysql-initialize.log.");
        }
        if (!Directory.Exists(Path.Combine(Data,"mysql")))
            throw new InvalidOperationException("MySQL data directory is incomplete. See the recovery guide.");
        if (!File.Exists(DbOptions))
            throw new InvalidOperationException("Missing etc/mysql-client.cnf. Restore the credentials for this data directory before starting.");
        var args = new List<string> { "--defaults-file=" + DbConfig };
        if (File.Exists(DbInit)) args.Add("--init-file=" + DbInit);
        mysqlProcess = Launch(daemon,Mysql,args.ToArray(),false);
        string client = Path.Combine(Mysql,"bin",ClientFile);
        for (int i=0; i<90 && MysqlOwned; i++)
        {
            await Task.Delay(500);
            if (!await CanConnect(Settings.DbPort)) continue;
            var check = await Run(client,Mysql,DbArgs("--batch","--skip-column-names","--execute=SELECT 1"),8);
            if (check.Code == 0 && check.Output.Split('\n').Any(x => x.Trim() == "1"))
            {
                mysqlReady = true;
                if (File.Exists(DbInit)) File.Delete(DbInit);
                log($"{DatabaseName} authenticated on 127.0.0.1:{Settings.DbPort}.");
                return;
            }
        }
        throw new InvalidOperationException("MySQL did not pass its authenticated readiness check. Inspect logs/mysql-error.log. No database files were deleted.");
    }
    public async Task<string> BackupDatabase()
    {
        if (!MysqlRunning) throw new InvalidOperationException("Start MySQL first.");
        string executable=Path.Combine(Mysql,"bin",DumpFile);
        if (!File.Exists(executable)) throw new FileNotFoundException("mysqldump.exe is not installed.");
        string folder=At("backup");
        Directory.CreateDirectory(folder);
        string file=Path.Combine(folder,DbFolder+"-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N")[..6]+".sql");
        string partial=file+".partial";
        try
        {
            var args = DbArgs(
    "--all-databases",
    "--single-transaction",
    "--quick",
    "--routines",
    "--events",
    "--triggers",
    "--no-tablespaces",
    "--result-file=" + partial
)
.Where(x => !x.StartsWith("--connect-timeout="))
.ToArray();

var result = await Run(executable, Mysql, args, 600);
            if (result.Code!=0 || !File.Exists(partial) || new FileInfo(partial).Length==0)
                throw new InvalidOperationException("mysqldump failed. " + result.Output);
            File.Move(partial,file);
            return file;
        }
        finally { if (File.Exists(partial)) File.Delete(partial); }
    }
    public async Task StopMysql()
    {
        if (!MysqlOwned) { mysqlReady = false; return; }
        var p = mysqlProcess!;
        var stop = await Run(Path.Combine(Mysql,"bin",AdminFile),Mysql,DbArgs("shutdown"),30);
        if (stop.Code != 0 && MysqlOwned)
            throw new InvalidOperationException("MySQL rejected shutdown. Check the database credentials and logs; it has NOT been force-killed.");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await p.WaitForExitAsync(timeout.Token);
        mysqlReady = false; p.Dispose(); mysqlProcess = null;
        log(DatabaseName+" shut down gracefully.");
    }
}
