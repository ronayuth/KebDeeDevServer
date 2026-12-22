using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace KebDeeDevServer;

public sealed partial class DevStack
{
    public static string ValidateDatabaseName(string value)
    {
        // Avoid wildcard schema grants; names for this preview are ASCII alphanumeric only.
        if(!Regex.IsMatch(value,@"^[a-zA-Z][a-zA-Z0-9]{0,47}\z") ||
            new[]{"mysql","sys","information_schema","performance_schema"}.Contains(value,StringComparer.OrdinalIgnoreCase))
            throw new ArgumentException("Use a non-system database name (1–48 ASCII letters/numbers, starting with a letter; no underscores).");
        return value;
    }

    public async Task<string> BackupProjectDatabase(string name)
    {
        if(!MysqlRunning) throw new InvalidOperationException("Start the database first.");
        if(!Regex.IsMatch(name,@"^[a-zA-Z][a-zA-Z0-9_]{0,63}\z") ||
            new[]{"mysql","sys","information_schema","performance_schema"}.Contains(name,StringComparer.OrdinalIgnoreCase))
            throw new ArgumentException("Use a non-system database name containing letters, numbers or underscores.");
        string folder=At("backup"); Directory.CreateDirectory(folder);
        string file=Path.Combine(folder,DbFolder+"-"+name+"-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N")[..6]+".sql");
        string partial=file+".partial";
        try
        {
            var args=new List<string>{"--defaults-file="+DbOptions,"--port="+Settings.DbPort,"--single-transaction","--quick",
                "--skip-triggers","--no-tablespaces","--result-file="+partial};
            if(!IsMariaDb) args.Add("--set-gtid-purged=OFF");
            args.Add(name);
            var result=await Run(Path.Combine(Mysql,"bin",DumpFile),Mysql,args.ToArray(),600);
            if(result.Code!=0||!File.Exists(partial)||new FileInfo(partial).Length==0)
                throw new InvalidOperationException("Project SQL export failed. "+result.Output);
            File.Move(partial,file);
            return file;
        }
        finally { if(File.Exists(partial)) File.Delete(partial); }
    }

    private async Task RunAdminSql(string sql)
    {
        // Only generated SQL goes to root; never pass a user's dump to root.
        var info=Info(Path.Combine(Mysql,"bin",ClientFile),Mysql,DbArgs("--batch","--binary-mode=1","--local-infile=0"));
        info.RedirectStandardInput=true;
        using var data=new MemoryStream(Encoding.UTF8.GetBytes(sql+"\n"));
        await RunSqlStream(info,data,30);
    }
    private static async Task RunSqlStream(ProcessStartInfo info,Stream data,int seconds)
    {
        using var p=Process.Start(info)??throw new InvalidOperationException("Unable to launch SQL client.");
        var stdout=p.StandardOutput.ReadToEndAsync();
        var stderr=p.StandardError.ReadToEndAsync();
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(seconds));
        try
        {
            try { await data.CopyToAsync(p.StandardInput.BaseStream,timeout.Token); }
            catch(IOException) when(p.HasExited) {}
            finally { try {p.StandardInput.Close();}catch(IOException){} }
            await p.WaitForExitAsync(timeout.Token);
            _=await stdout; _=await stderr;
            if(p.ExitCode!=0) throw new InvalidOperationException("SQL client rejected the operation (exit "+p.ExitCode+"). Inspect the dump and database logs; no existing schema was overwritten.");
        }
        catch(OperationCanceledException)
        {
            try { if(!p.HasExited) p.Kill(true); }catch{}
            throw new TimeoutException("SQL operation timed out. The new schema may be incomplete.");
        }
        finally
        {
            // Do not let a client keep executing after an input or process exception.
            try { if(!p.HasExited) p.Kill(true); } catch{}
        }
    }
    public async Task RestoreNewDatabase(string file,string name)
    {
        if(!MysqlRunning) throw new InvalidOperationException("Start the database first.");
        name=ValidateDatabaseName(name);
        if(!Path.GetExtension(file).Equals(".sql",StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Select a trusted single-database .sql dump.");
        await using var input=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read);
        if(input.Length==0) throw new ArgumentException("SQL file is empty.");
        string account="kdrestore"+Guid.NewGuid().ToString("N")[..16];
        string secret="Kd!"+Convert.ToHexString(RandomNumberGenerator.GetBytes(24))+"9a";
        string opt=At("etc",account+".cnf");
        // CREATE (without IF NOT EXISTS) must succeed before any dump is executed.
        await RunAdminSql($"CREATE DATABASE `{name}` CHARACTER SET utf8mb4;");
        try
        {
            foreach(string host in new[]{"localhost","127.0.0.1"})
            {
                await RunAdminSql($"CREATE USER '{account}'@'{host}' IDENTIFIED BY '{secret}'; GRANT SELECT,INSERT,UPDATE,DELETE,CREATE,DROP,INDEX,ALTER,LOCK TABLES,CREATE TEMPORARY TABLES ON `{name}`.* TO '{account}'@'{host}';");
            }
            // No FILE, administrative, procedure, event, trigger, view, grant or global privileges.
            Write(opt,$"[client]\nuser={account}\npassword=\"{secret}\"\nhost=127.0.0.1\nprotocol=TCP\n");
            var info=Info(Path.Combine(Mysql,"bin",ClientFile),Mysql,["--defaults-file="+opt,"--port="+Settings.DbPort,
                "--database="+name,"--batch","--binary-mode=1","--local-infile=0"]);
            info.RedirectStandardInput=true;
            await RunSqlStream(info,input,600);
        }
        catch(Exception ex)
        {
            throw new InvalidOperationException($"Restore stopped. New database '{name}' was retained for inspection. Existing databases were not selected. "+ex.Message,ex);
        }
        finally
        {
            try
            {
                await RunAdminSql($"DROP USER IF EXISTS '{account}'@'localhost', '{account}'@'127.0.0.1';");
            }
            catch
            {
                throw new InvalidOperationException("Could not remove temporary restore user "+account+". Remove it manually in phpMyAdmin. The new database is retained.");
            }
            finally { if(File.Exists(opt)) File.Delete(opt); }
        }
    }
}
