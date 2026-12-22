using System.Diagnostics;
using System.Text;

namespace KebDeeDevServer;

public sealed partial class DevStack
{
    private Process? nginxProcess;
    private readonly List<Process> phpWorkers=new();
    private bool nginxReady;
    public bool IsNginx=>Settings.WebServer=="Nginx";
    public string WebServerName=>Settings.WebServer;
    public string Nginx=>At("bin","nginx");
    public bool NginxInstalled=>File.Exists(Path.Combine(Nginx,"nginx.exe")) &&
        File.Exists(Path.Combine(Nginx,"conf","mime.types"));
    private bool NginxOwned=>Alive(nginxProcess)||phpWorkers.Any(Alive);
    private bool NginxReady=>nginxReady&&Alive(nginxProcess)&&phpWorkers.Count>0&&phpWorkers.All(Alive);
    private string NginxConfig=>At("etc","nginx.conf");
    private string NginxPid=>At("tmp","nginx.pid");
    public bool ComposerInstalled=>File.Exists(At("tools","composer","composer.phar"))&&File.Exists(At("tools","composer","composer.bat"));
    public bool NodeInstalled=>File.Exists(At("bin","node","node.exe"))&&File.Exists(At("bin","node","npm.cmd"));

    public void ChangeWebServer(string server)
    {
        if(ApacheOwned)throw new InvalidOperationException("Stop the web server before switching.");
        if(server is not ("Apache" or "Nginx"))throw new ArgumentException("Invalid web server.");
        string old=Settings.WebServer;
        Settings.WebServer=server;
        try{SaveSettings();}catch{Settings.WebServer=old;throw;}
    }
    public string ProjectPhpVersion(string? host)
    {
        return IsNginx && Settings.EnableVirtualHosts && host is not null &&
            Settings.ProjectPhp.TryGetValue(host,out string? version) ? version : Settings.PhpVersion;
    }
    public void SetProjectPhp(string host,string? version)
    {
        if(ApacheOwned)throw new InvalidOperationException("Stop the web server before changing PHP.");
        if(!IsNginx||!Settings.EnableVirtualHosts||!ProjectDomains().Any(p=>p.Host.Equals(host,StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Enable Nginx and local domains and select a valid .test project.");
        if(version is not null && (!PhpVersions().Contains(version,StringComparer.OrdinalIgnoreCase)||!File.Exists(At("bin","php",version,"php-cgi.exe"))))
            throw new InvalidOperationException("Select an installed Thread Safe PHP with php-cgi.exe.");
        var old=new Dictionary<string,string>(Settings.ProjectPhp,StringComparer.OrdinalIgnoreCase);
        if(version is null)Settings.ProjectPhp.Remove(host);else Settings.ProjectPhp[host]=version;
        try{SaveSettings();}catch{Settings.ProjectPhp=old;throw;}
    }
    public void PrepareTerminal(ProcessStartInfo info,string version)
    {
        if(!PhpVersions().Contains(version,StringComparer.OrdinalIgnoreCase))
            throw new InvalidOperationException("Install and select PHP first.");
        string php=At("bin","php",version);
        if(!ApacheOwned||!File.Exists(Path.Combine(php,"php.ini")))PreparePhpIni(php);
        info.Environment["KEBDEE_PHP"]=Path.Combine(php,"php.exe");
        info.Environment["PHPRC"]=php;
        info.Environment["PATH"]=string.Join(";",new[]{php,Path.Combine(Mysql,"bin"),At("tools","composer"),At("bin","node"),info.Environment["PATH"]??""});
    }
    private static string NginxQuote(string path)
    {
        // Nginx interprets dollars in some path directives. Do not allow config interpolation.
        if(path.Contains('$')||path.Contains('"')||path.Contains('\n')||path.Contains('\r'))
            throw new InvalidOperationException("Use a normal installation folder without $ or quotes for Nginx.");
        return Quote(path);
    }
    private void GenerateNginx(LocalProjectDomain[] domains,Dictionary<string,int> ports)
    {
        var cfg=new StringBuilder();
        cfg.AppendLine("worker_processes 1;");
        cfg.AppendLine("pid "+NginxQuote(NginxPid)+";");
        cfg.AppendLine("error_log "+NginxQuote(At("logs","nginx-error.log"))+";");
        cfg.AppendLine("events { worker_connections 256; }");
        cfg.AppendLine("http {");
        cfg.AppendLine("include "+NginxQuote(Path.Combine(Nginx,"conf","mime.types"))+";");
        cfg.AppendLine("default_type application/octet-stream; server_tokens off; index index.php index.html; client_max_body_size 80m;");
        cfg.AppendLine("access_log "+NginxQuote(At("logs","nginx-access.log"))+";");
        // Keep all nginx temp files inside the installation.
        foreach(string type in new[]{"client_body","proxy","fastcgi","uwsgi","scgi"})
        {
            string folder=At("tmp","nginx-"+type);Directory.CreateDirectory(folder);
            cfg.AppendLine(type+"_temp_path "+NginxQuote(folder)+";");
        }
        if(Settings.EnableHttps)
        {
            LocalTls.Validate(this);
            cfg.AppendLine("ssl_protocols TLSv1.2 TLSv1.3;");
            cfg.AppendLine("ssl_certificate "+NginxQuote(Path.Combine(LocalTls.Folder(this),LocalTls.Certificate))+";");
            cfg.AppendLine("ssl_certificate_key "+NginxQuote(Path.Combine(LocalTls.Folder(this),LocalTls.PrivateKey))+";");
        }
        if(PmaInstalled)GeneratePma();

        void Listen(int port,bool tls,bool fallback)
            =>cfg.AppendLine($"listen 127.0.0.1:{port}"+(tls?" ssl":"")+(fallback?" default_server":"")+";");
        void PhpLocation(string pattern,int upstream,string? rootOverride)
        {
            cfg.AppendLine("location ~* "+pattern+" {");
            if(rootOverride is not null)cfg.AppendLine("root "+NginxQuote(rootOverride)+";");
            cfg.AppendLine("try_files $uri =404;");
            // Explicit CGI params avoid duplicate or vendor-specific SCRIPT_FILENAME defaults.
            cfg.AppendLine("fastcgi_param SCRIPT_FILENAME $document_root$fastcgi_script_name;");
            cfg.AppendLine("fastcgi_param SCRIPT_NAME $fastcgi_script_name;");
            cfg.AppendLine("fastcgi_param QUERY_STRING $query_string;");
            cfg.AppendLine("fastcgi_param REQUEST_METHOD $request_method;");
            cfg.AppendLine("fastcgi_param CONTENT_TYPE $content_type;");
            cfg.AppendLine("fastcgi_param CONTENT_LENGTH $content_length;");
            cfg.AppendLine("fastcgi_param REQUEST_URI $request_uri;");
            cfg.AppendLine("fastcgi_param DOCUMENT_URI $document_uri;");
            cfg.AppendLine("fastcgi_param DOCUMENT_ROOT $document_root;");
            cfg.AppendLine("fastcgi_param SERVER_PROTOCOL $server_protocol;");
            cfg.AppendLine("fastcgi_param REQUEST_SCHEME $scheme;");
            cfg.AppendLine("fastcgi_param HTTPS $https if_not_empty;");
            cfg.AppendLine("fastcgi_param GATEWAY_INTERFACE CGI/1.1;");
            cfg.AppendLine("fastcgi_param SERVER_SOFTWARE nginx;");
            cfg.AppendLine("fastcgi_param REMOTE_ADDR $remote_addr;");
            cfg.AppendLine("fastcgi_param REMOTE_PORT $remote_port;");
            cfg.AppendLine("fastcgi_param SERVER_ADDR $server_addr;");
            cfg.AppendLine("fastcgi_param SERVER_PORT $server_port;");
            cfg.AppendLine("fastcgi_param SERVER_NAME $server_name;");
            cfg.AppendLine("fastcgi_param REDIRECT_STATUS 200;");
            cfg.AppendLine("fastcgi_param HTTP_PROXY \"\";");
            cfg.AppendLine("fastcgi_pass 127.0.0.1:"+upstream+"; }");
        }
        void Site(int port,bool tls,string names,string dir,string version,bool home)
        {
            cfg.AppendLine("server {");Listen(port,tls,false);
            cfg.AppendLine("server_name "+names+";");
            cfg.AppendLine("root "+NginxQuote(dir)+";");
            // Windows is case-insensitive. Never serve dotfiles, SQL dumps or alternate executable PHP source.
            cfg.AppendLine(@"location ~* (^|/)\. { return 403; }");
            cfg.AppendLine("location ~* \"[. ](/|$)\" { return 403; }");
            cfg.AppendLine(@"location ~* (~[0-9]+|:) { return 403; }");
            cfg.AppendLine(@"location ~* \.(sql|bak|ini|log|phtml|pht|phps|phar|inc|php[0-9]+)(/|$) { return 403; }");
            cfg.AppendLine(@"location ~* \.php/ { return 404; }");
            if(home&&PmaInstalled)
            {
                cfg.AppendLine("location = /phpmyadmin { return 302 /phpmyadmin/; }");
                cfg.AppendLine("location /phpmyadmin/ { root "+NginxQuote(At("tools"))+"; try_files $uri $uri/ =404; }");
                PhpLocation(@"^/phpmyadmin/.*\.php$",ports[Settings.PhpVersion],At("tools"));
            }
            PhpLocation(@"\.php$",ports[version],null);
            cfg.AppendLine("location / { try_files $uri $uri/ /index.php?$query_string; }");
            cfg.AppendLine("}");
        }
        foreach(bool tls in Settings.EnableHttps?new[]{false,true}:new[]{false})
        {
            int port=tls?Settings.HttpsPort:Settings.HttpPort;
            cfg.AppendLine("server {");Listen(port,tls,true);
            cfg.AppendLine("server_name _; return 403; }");
            Site(port,tls,"localhost 127.0.0.1",Www,Settings.PhpVersion,true);
            foreach(var domain in domains)
                Site(port,tls,domain.Host,domain.Directory,ProjectPhpVersion(domain.Host),false);
        }
        cfg.AppendLine("}");
        Write(NginxConfig,cfg.ToString());
    }

    private string[] NginxArgs(params string[] extra)=>new[]{"-p",Slash(Nginx)+"/","-c",Slash(NginxConfig)}.Concat(extra).ToArray();
    private async Task StartNginx()
    {
        if(ApacheOwned)throw new InvalidOperationException("Stop the existing web processes first.");
        nginxProcess?.Dispose();nginxProcess=null;
        foreach(var old in phpWorkers)old.Dispose();
        phpWorkers.Clear();nginxReady=false;
        if(!NginxInstalled||!PhpInstalled)throw new InvalidOperationException("Import the Nginx Windows ZIP and install PHP first.");
        CheckPort(Settings.HttpPort);
        if(Settings.EnableHttps)CheckPort(Settings.HttpsPort);
        // A remaining PID file may indicate an orphan from a crashed launcher. Never signal it.
        if(File.Exists(NginxPid))throw new InvalidOperationException("A previous nginx.pid remains. See the recovery guide; do not start a duplicate Nginx.");
        var domains=Settings.EnableVirtualHosts?ProjectDomains():Array.Empty<LocalProjectDomain>();
        if(domains.Length>200)throw new InvalidOperationException("At most 200 .test domains.");
        var versions=new[]{Settings.PhpVersion}.Concat(domains.Select(d=>ProjectPhpVersion(d.Host))).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if(versions.Length>12)throw new InvalidOperationException("At most 12 active PHP versions in this preview.");
        var installed=PhpVersions();
        var ports=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
        int next=19000;
        foreach(string v in versions)
        {
            if(!installed.Contains(v,StringComparer.OrdinalIgnoreCase)||!File.Exists(At("bin","php",v,"php-cgi.exe")))
                throw new InvalidOperationException("PHP CGI runtime missing: "+v+". Update the project PHP assignment.");
            while(next<20000 && (next==Settings.HttpPort||next==Settings.DbPort||next==Settings.HttpsPort||!PortAvailable(next)))next++;
            if(next==20000)throw new InvalidOperationException("No free local FastCGI ports.");
            ports.Add(v,next++);
            PreparePhpIni(At("bin","php",v));
        }
        GenerateNginx(domains,ports);
        var check=await Run(Path.Combine(Nginx,"nginx.exe"),Nginx,NginxArgs("-t"),20);
        if(check.Code!=0)throw new InvalidOperationException("Nginx configuration failed: "+check.Output);
        try
        {
            foreach(var entry in ports)
            {
                CheckPort(entry.Value);
                string php=At("bin","php",entry.Key);
                var psi=Info(Path.Combine(php,"php-cgi.exe"),php,
                    ["-c",Path.Combine(php,"php.ini"),"-d","cgi.fix_pathinfo=0","-d","expose_php=0","-b","127.0.0.1:"+entry.Value]);
                psi.Environment["PATH"]=php+";"+psi.Environment["PATH"];
                psi.Environment["PHP_FCGI_MAX_REQUESTS"]="0";
                var worker=Process.Start(psi)??throw new InvalidOperationException("Could not launch php-cgi.");
                phpWorkers.Add(worker);
                worker.OutputDataReceived+=(_,_)=>{};
                worker.ErrorDataReceived+=(_,_)=>{};
                worker.BeginOutputReadLine();worker.BeginErrorReadLine();
                bool listening=false;
                for(int i=0;i<40&&Alive(worker);i++)
                {
                    if(await CanConnect(entry.Value)){listening=true;break;}
                    await Task.Delay(250);
                }
                if(!listening||!Alive(worker))throw new InvalidOperationException("PHP FastCGI did not start: "+entry.Key);
            }
            nginxProcess=Launch(Path.Combine(Nginx,"nginx.exe"),Nginx,NginxArgs(),false);
            for(int i=0;i<40&&Alive(nginxProcess)&&phpWorkers.All(Alive);i++)
            {
                if(await CanConnect(Settings.HttpPort)&&(!Settings.EnableHttps||await CanConnect(Settings.HttpsPort)))
                {
                    nginxReady=true;configuredDomains.Clear();
                    foreach(var p in domains)configuredDomains.Add(p.Host);
                    log("Nginx and "+ports.Count+" PHP FastCGI runtime(s) started on loopback.");
                    return;
                }
                await Task.Delay(250);
            }
            throw new InvalidOperationException("Nginx did not become ready. See logs/nginx-error.log.");
        }
        catch
        {
            await StopNginx();
            throw;
        }
    }
    private async Task StopNginx()
    {
        nginxReady=false;configuredDomains.Clear();
        if(Alive(nginxProcess))
        {
            var p=nginxProcess!;
            bool sent=false;
            // Only signal the master process started by this launcher.
            if(File.Exists(NginxPid)&&int.TryParse(File.ReadAllText(NginxPid).Trim(),out int pid)&&pid==p.Id)
            {
                try{var r=await Run(Path.Combine(Nginx,"nginx.exe"),Nginx,NginxArgs("-s","quit"),10);sent=r.Code==0;}catch{}
            }
            if(sent)
            {
                using var grace=new CancellationTokenSource(TimeSpan.FromSeconds(10));
                try{await p.WaitForExitAsync(grace.Token);}catch(OperationCanceledException){}
            }
            if(Alive(p))
            {
                p.Kill(true);
                using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(10));
                await p.WaitForExitAsync(timeout.Token);
            }
            // Delete the PID marker only when it belongs to this stopped process.
            if(File.Exists(NginxPid)&&int.TryParse(File.ReadAllText(NginxPid).Trim(),out int old)&&old==p.Id)
                File.Delete(NginxPid);
        }
        nginxProcess?.Dispose();nginxProcess=null;
        foreach(var worker in phpWorkers.ToArray())
        {
            if(Alive(worker))
            {
                worker.Kill(true);
                using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(10));
                await worker.WaitForExitAsync(timeout.Token);
            }
            worker.Dispose();phpWorkers.Remove(worker);
        }
        log("Nginx and PHP FastCGI stopped.");
    }
}
