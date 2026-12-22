using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows;

namespace KebDeeDevServer;

public partial class App : Application
{
    private Mutex? instance;
    private Mutex? setupGuard;
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // An elevated child invocation can only update the managed .test mappings, never start the servers.
        if (e.Args.Length > 0 && e.Args[0] == "--sync-hosts")
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            try
            {
                if (e.Args.Length < 2) throw new ArgumentException("Installation ID is required.");
                string result = DomainHosts.Sync(e.Args[1],e.Args.Skip(2));
                MessageBox.Show(result,"KebDee DevServer",MessageBoxButton.OK,MessageBoxImage.Information);
                Shutdown(0);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message,"Hosts sync failed",MessageBoxButton.OK,MessageBoxImage.Warning);
                Shutdown(1);
            }
            return;
        }
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(AppContext.BaseDirectory).ToUpperInvariant())));
        instance = new Mutex(true, @"Local\KebDeeDevServer-" + key, out var first);
        if (!first)
        {
            MessageBox.Show("KebDee DevServer is already open in this folder.", "KebDee DevServer");
            instance.Dispose(); instance = null; Shutdown(); return;
        }
        try { setupGuard=new Mutex(false,@"Local\KebDeeDevServer-SetupGuard"); MainWindow = new MainWindow(); MainWindow.Show(); }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Cannot start", MessageBoxButton.OK, MessageBoxImage.Error); Shutdown(1); }
    }
    protected override void OnExit(ExitEventArgs e)
    {
        setupGuard?.Dispose();
        instance?.ReleaseMutex(); instance?.Dispose();
        base.OnExit(e);
    }
}
