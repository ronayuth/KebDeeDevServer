using System.ComponentModel;
using Forms = System.Windows.Forms;
using Microsoft.Win32;
using System.Security.Cryptography;
using System.Text;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace KebDeeDevServer;

public partial class MainWindow : Window
{
    private readonly DevStack stack;
    private readonly DispatcherTimer refreshTimer;
    private bool busy, ready, canClose;
    private bool initialStartupHandled;
    private CancellationTokenSource? downloadCancellation;
    private string LocalUrl => $"http://127.0.0.1:{stack.Settings.HttpPort}/";
    private record Project(string Name, string Url, string? DomainHost, string? DomainUrl,string PhpLabel);
    private Forms.NotifyIcon? trayIcon;
    private Forms.ToolStripMenuItem? trayStart, trayStop;

    public MainWindow()
    {
        InitializeComponent();
        stack = new DevStack(AppContext.BaseDirectory, Log);
        RootLabel.Text = stack.Root;
        HttpInput.Text = stack.Settings.HttpPort.ToString();
        DbInput.Text = stack.Settings.DbPort.ToString();
        EngineSelector.SelectedIndex=stack.IsMariaDb?1:0;
        WebServerSelector.SelectedIndex=stack.IsNginx?1:0;
        HttpsCheck.IsChecked=stack.Settings.EnableHttps;
        HttpsPortInput.Text=stack.Settings.HttpsPort.ToString();
        ThaiUiCheck.IsChecked=stack.Settings.ThaiUi;
        UpdateAutoCheck.IsChecked=stack.Settings.CheckUpdatesOnOpen;
        UiText.Apply(stack.Settings.ThaiUi);
        ReloadPhp();
        RefreshProjectList();
        ready = true;
        LoadStartupSettings();
        VirtualHostsCheck.IsChecked = stack.Settings.EnableVirtualHosts;
        DarkModeCheck.IsChecked = stack.Settings.DarkMode;
        MinimizeToTrayCheck.IsChecked = stack.Settings.MinimizeToTray;
        ApplyTheme();
        ApplyTrayPreference();
        StateChanged += (_,_) => { if (WindowState == WindowState.Minimized && trayIcon is not null) Hide(); };
        Closed += (_,_) => DisposeTray();
        ContentRendered += OnInitialContentRendered;
        UpdateStatus();
        refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        refreshTimer.Tick += (_,_) => { if (!busy) UpdateStatus(); };
        refreshTimer.Start();
        Log("Ready. Use Download missing components to provision this installation.");
    }
    private void Log(string message)
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.InvokeAsync(() => Log(message)); return; }
        string line = $"[{DateTime.Now:HH:mm:ss}] {message}\r\n";
        LogBox.AppendText(line);
        if (LogBox.Text.Length > 30000) LogBox.Text = LogBox.Text[^20000..];
        LogBox.ScrollToEnd();
    }
    private void UpdateStatus()
    {
        EngineTitle.Text=stack.DatabaseName;
        WebServerTitle.Text=stack.WebServerName;
        DeveloperToolsStatus.Text="Composer: "+UiText.T(stack.ComposerInstalled?"Installed":"Not installed")+"  •  Node.js: "+UiText.T(stack.NodeInstalled?"Installed":"Not installed");
        WebServerActions.IsEnabled=!busy&&!stack.ApacheOwned;
        DeveloperToolActions.IsEnabled=!busy&&!stack.ApacheOwned&&!stack.MysqlOwned;
        ProjectPhpButton.IsEnabled=!busy&&!stack.ApacheOwned&&stack.IsNginx&&stack.Settings.EnableVirtualHosts;
        SetStatus(ApacheStatus, stack.ApacheRunning, stack.ApacheOwned, stack.ApacheInstalled);
        SetStatus(MysqlStatus, stack.MysqlRunning, stack.MysqlOwned, stack.MysqlInstalled);
        PhpStatus.Text = UiText.T(stack.PhpInstalled ? "● Ready" : "● Not installed");
        PhpStatus.SetResourceReference(TextBlock.ForegroundProperty, stack.PhpInstalled ? "StatusOk" : "StatusWarn");
        ApachePort.Text = $"127.0.0.1 : {stack.Settings.HttpPort}"+(stack.Settings.EnableHttps?$" / HTTPS {stack.Settings.HttpsPort}":"");
        MysqlPort.Text = $"127.0.0.1 : {stack.Settings.DbPort}";
        Overview.Text = $"{(stack.ApacheRunning ? 1 : 0) + (stack.MysqlRunning ? 1 : 0)}"+UiText.T(" of 2 services running • ") +
            (stack.ApacheInstalled && stack.MysqlInstalled && stack.PhpInstalled ? UiText.T("Core components found") : UiText.T("Setup required"));
        GlobalActions.IsEnabled = ApacheActions.IsEnabled = MysqlActions.IsEnabled = !busy;
        SettingsActions.IsEnabled = !busy && !stack.ApacheOwned && !stack.MysqlOwned;
        PhpVersions.IsEnabled = !busy && !stack.ApacheOwned;
        DownloadActions.IsEnabled = !busy && !stack.ApacheOwned && !stack.MysqlOwned;
        CancelDownloadButton.IsEnabled = downloadCancellation is not null;
        StartupActions.IsEnabled = !busy;
        DomainActions.IsEnabled = !busy && !stack.ApacheOwned;
        AppearanceActions.IsEnabled = !busy;
        EngineActions.IsEnabled = !busy && !stack.ApacheOwned && !stack.MysqlOwned;
        HttpsActions.IsEnabled = !busy && !stack.ApacheOwned;
        RestoreActions.IsEnabled = !busy && stack.MysqlRunning;
        LanguageActions.IsEnabled = !busy;
        if (trayStart is not null) trayStart.Enabled = !busy;
        if (trayStop is not null) trayStop.Enabled = !busy;
    }
    private static Brush BrushFor(string hex) => (Brush)new BrushConverter().ConvertFromString(hex)!;
    private static void SetStatus(TextBlock block, bool running, bool owned, bool installed)
    {
        block.Text = UiText.T(running ? "● Running" : owned ? "● Check logs" : installed ? "● Stopped" : "● Not installed");
        block.SetResourceReference(TextBlock.ForegroundProperty, running ? "StatusOk" : owned || !installed ? "StatusWarn" : "StatusIdle");
    }
    private async Task Perform(Func<Task> action)
    {
        if (busy) return;
        busy = true; UpdateStatus();
        try { await action(); }
        catch (Exception ex) { Log("ERROR: " + ex.Message); MessageBox.Show(ex.Message,"KebDee DevServer",MessageBoxButton.OK,MessageBoxImage.Warning); }
        finally { busy = false; UpdateStatus(); }
    }
    private async Task DownloadPackages(RuntimePackage[] packages)
    {
        if (busy) return;
        if (stack.ApacheOwned || stack.MysqlOwned)
        {
            MessageBox.Show("Stop services before installing components.","KebDee DevServer"); return;
        }
        if (packages.Contains(RuntimeInstaller.MySql) && !stack.MysqlInstalled &&
            MessageBox.Show("MySQL will be downloaded from Oracle over HTTPS and its published MD5 checked. Independent PGP signature verification is not automated. Continue?",
                "Install runtime",MessageBoxButton.YesNo,MessageBoxImage.Information) != MessageBoxResult.Yes) return;
        downloadCancellation = new CancellationTokenSource();
        var token = downloadCancellation.Token;
        var progress = new Progress<InstallProgress>(p =>
        {
            DownloadMessage.Text = p.Text;
            DownloadProgressBar.IsIndeterminate = p.Percent is null;
            DownloadProgressBar.Value = p.Percent ?? 0;
        });
        await Perform(async () =>
        {
            try
            {
                await new RuntimeInstaller(stack.Root,progress).InstallAsync(packages,token);
                DownloadMessage.Text = "Components ready.";
                DownloadProgressBar.IsIndeterminate = false; DownloadProgressBar.Value = 100;
                Log("Component installation completed.");
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                DownloadMessage.Text = "Download cancelled. Completed packages were retained.";
                DownloadProgressBar.IsIndeterminate = false; DownloadProgressBar.Value = 0;
                Log("Download cancelled.");
            }
            catch
            {
                DownloadMessage.Text = "Installation failed. Check the activity log.";
                DownloadProgressBar.IsIndeterminate = false; DownloadProgressBar.Value = 0;
                throw;
            }
            finally
            {
                downloadCancellation?.Dispose(); downloadCancellation = null;
                stack.SelectInstalledPhpIfNeeded();
                ReloadPhp(); RefreshProjectList();
            }
        });
    }
    private async void DownloadCore(object sender,RoutedEventArgs e)
    {
        var packages = new List<RuntimePackage>();
        if (!stack.ApacheInstalled)
        {
            if(stack.IsNginx){MessageBox.Show("Import the official Nginx Windows ZIP first.");return;}
            packages.Add(RuntimeInstaller.Apache);
        }
        if (!stack.PhpInstalled) packages.Add(RuntimeInstaller.Php83);
        if (!stack.MysqlInstalled)
        {
            if(stack.IsMariaDb) { MessageBox.Show("Import the verified MariaDB Windows x64 ZIP first."); return; }
            packages.Add(RuntimeInstaller.MySql);
        }
        if (!stack.PmaInstalled) packages.Add(RuntimeInstaller.PhpMyAdmin);
        if (packages.Count==0) { DownloadMessage.Text="All core components are installed."; return; }
        await DownloadPackages(packages.ToArray());
    }
    private string? AskText(string title,string prompt,string initial="")
    {
        var field=new TextBox{Text=initial,Padding=new Thickness(8),Margin=new Thickness(0,10,0,12)};
        var button=new Button{Content=UiText.T("OK"),IsDefault=true,HorizontalAlignment=HorizontalAlignment.Right};
        var panel=new StackPanel{Margin=new Thickness(20)};
        panel.Children.Add(new TextBlock{Text=prompt});
        panel.Children.Add(field); panel.Children.Add(button);
        var dialog=new Window{Owner=this,Title=title,Width=470,SizeToContent=SizeToContent.Height,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,ResizeMode=ResizeMode.NoResize,
            Background=(Brush)Application.Current.Resources["Page"],Content=panel};
        button.Click+=(_,_)=>dialog.DialogResult=true;
        field.Loaded+=(_,_)=>{field.Focus();field.SelectAll();};
        return dialog.ShowDialog()==true?field.Text.Trim():null;
    }
    private void OpenMariaDbDownloads(object sender,RoutedEventArgs e)=>Guard(()=>Process.Start(
        new ProcessStartInfo("https://mariadb.org/download/"){UseShellExecute=true}));
    private async void ImportMariaDb(object sender,RoutedEventArgs e)
    {
        if(busy||stack.ApacheOwned||stack.MysqlOwned)return;
        var picker=new Microsoft.Win32.OpenFileDialog{Filter="MariaDB ZIP (*.zip)|*.zip",CheckFileExists=true};
        if(picker.ShowDialog(this)!=true)return;
        var digest=AskText("Verify MariaDB","Paste the SHA256 published for this official MariaDB Windows x64 ZIP. Do not use a hash calculated from the unverified file.");
        if(digest is null)return;
        await Perform(async()=>
        {
            using var cts=new CancellationTokenSource();
            downloadCancellation=cts; CancelDownloadButton.IsEnabled=true;
            try
            {
                var progress=new Progress<InstallProgress>(p=>{DownloadMessage.Text=p.Text;DownloadProgressBar.IsIndeterminate=p.Percent is null;DownloadProgressBar.Value=p.Percent??0;});
                await new RuntimeInstaller(stack.Root,progress).ImportMariaDbAsync(picker.FileName,digest,cts.Token);
                Log("MariaDB installed. Choose it in Database engine.");
            }
            catch(OperationCanceledException) { Log("MariaDB import cancelled."); DownloadMessage.Text="Import cancelled."; }
            finally { downloadCancellation=null; DownloadProgressBar.IsIndeterminate=false; }
        });
    }
    private async Task RunOptionalInstall(Func<RuntimeInstaller,CancellationToken,Task> action)
    {
        if(busy||stack.ApacheOwned||stack.MysqlOwned)return;
        await Perform(async()=>
        {
            using var cts=new CancellationTokenSource();
            downloadCancellation=cts;CancelDownloadButton.IsEnabled=true;
            try
            {
                var progress=new Progress<InstallProgress>(p=>{DownloadMessage.Text=p.Text;DownloadProgressBar.IsIndeterminate=p.Percent is null;DownloadProgressBar.Value=p.Percent??0;});
                await action(new RuntimeInstaller(stack.Root,progress),cts.Token);
                stack.SelectInstalledPhpIfNeeded();ReloadPhp();RefreshProjectList();
                Log("Optional component installation complete.");
            }
            catch(OperationCanceledException){Log("Installation cancelled.");DownloadMessage.Text="Installation cancelled.";}
            catch{DownloadMessage.Text="Installation failed. See activity log.";throw;}
            finally{downloadCancellation=null;DownloadProgressBar.IsIndeterminate=false;}
        });
    }
    private void OpenPhpDownloads(object sender,RoutedEventArgs e)=>Guard(()=>Process.Start(
        new ProcessStartInfo("https://windows.php.net/download/"){UseShellExecute=true}));
    private void OpenNginxDownloads(object sender,RoutedEventArgs e)=>Guard(()=>Process.Start(
        new ProcessStartInfo("https://nginx.org/en/download.html"){UseShellExecute=true}));
    private async void ImportPhp(object sender,RoutedEventArgs e)
    {
        if(busy||stack.ApacheOwned||stack.MysqlOwned)return;
        var picker=new Microsoft.Win32.OpenFileDialog{Filter="PHP Thread Safe x64 ZIP (*.zip)|*.zip",CheckFileExists=true};
        if(picker.ShowDialog(this)!=true)return;
        string? folder=AskText("PHP version","Enter the matching version folder, for example php-8.4.29.");
        if(folder is null)return;
        string? digest=AskText("Verify PHP","Paste the SHA256 published for the official Windows Thread Safe x64 ZIP.");
        if(digest is null)return;
        await RunOptionalInstall((installer,token)=>installer.ImportPhpAsync(picker.FileName,digest,folder,token));
    }
    private async void ImportNginx(object sender,RoutedEventArgs e)
    {
        if(busy||stack.ApacheOwned||stack.MysqlOwned)return;
        var picker=new Microsoft.Win32.OpenFileDialog{Filter="Official Nginx Windows ZIP (*.zip)|*.zip",CheckFileExists=true};
        if(picker.ShowDialog(this)!=true)return;
        string? digest=AskText("Verify Nginx","Verify the official Nginx PGP signature independently first, then enter the SHA256 of that verified Windows ZIP. Do not hash an unverified download.");
        if(digest is null)return;
        await RunOptionalInstall((installer,token)=>installer.ImportNginxAsync(picker.FileName,digest,token));
    }
    private async void DownloadComposer(object sender,RoutedEventArgs e)
    {
        if(stack.ComposerInstalled){MessageBox.Show("Composer is already installed.");return;}
        await RunOptionalInstall((installer,token)=>installer.InstallComposerAsync(token));
    }
    private async void DownloadNode(object sender,RoutedEventArgs e)
    {
        if(stack.NodeInstalled){MessageBox.Show("Node.js is already installed.");return;}
        if(MessageBox.Show("Download Node.js 24 LTS over HTTPS and verify its official SHA256 manifest? PGP signature verification is not automated.",
            "Install Node.js",MessageBoxButton.YesNo,MessageBoxImage.Information)!=MessageBoxResult.Yes)return;
        await RunOptionalInstall((installer,token)=>installer.InstallNodeAsync(token));
    }
    private async void SaveWebServer(object sender,RoutedEventArgs e)=>await Perform(()=>
    {
        try
        {
            stack.ChangeWebServer(WebServerSelector.SelectedIndex==1?"Nginx":"Apache");
            RefreshProjectList();
            Log("Selected "+stack.WebServerName+". Start the web server to apply.");
        }
        finally{WebServerSelector.SelectedIndex=stack.IsNginx?1:0;}
        return Task.CompletedTask;
    });
    private async void AssignProjectPhp(object sender,RoutedEventArgs e)
    {
        if(busy||stack.ApacheOwned||!stack.IsNginx||!stack.Settings.EnableVirtualHosts)return;
        if(Projects.SelectedItem is not Project project||project.DomainHost is null)
        {MessageBox.Show("Select a valid .test project first.");return;}
        var choices=new[]{"(default)"}.Concat(stack.PhpVersions().Where(v=>File.Exists(stack.At("bin","php",v,"php-cgi.exe")))).ToArray();
        var combo=new ComboBox{ItemsSource=choices,Margin=new Thickness(0,10,0,12)};
        combo.SelectedItem=stack.Settings.ProjectPhp.TryGetValue(project.DomainHost,out string? version)&&choices.Contains(version)?version:choices[0];
        var ok=new Button{Content=UiText.T("OK"),IsDefault=true,HorizontalAlignment=HorizontalAlignment.Right};
        var panel=new StackPanel{Margin=new Thickness(20)};
        panel.Children.Add(new TextBlock{Text=project.DomainHost});panel.Children.Add(combo);panel.Children.Add(ok);
        var dialog=new Window{Owner=this,Title=UiText.T("Project PHP version"),Width=420,SizeToContent=SizeToContent.Height,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,ResizeMode=ResizeMode.NoResize,
            Background=(Brush)Application.Current.Resources["Page"],Content=panel};
        ok.Click+=(_,_)=>dialog.DialogResult=true;
        if(dialog.ShowDialog()!=true||combo.SelectedItem is not string chosen)return;
        await Perform(()=>
        {
            stack.SetProjectPhp(project.DomainHost,chosen=="(default)"?null:chosen);
            RefreshProjectList();Log("Project PHP assignment saved.");return Task.CompletedTask;
        });
    }
    private async void SaveEngine(object sender,RoutedEventArgs e)=>await Perform(()=>
    {
        string engine=EngineSelector.SelectedIndex==1?"MariaDB":"MySQL";
        try { stack.ChangeEngine(engine); Log("Selected "+engine+". Start services to use it."); }
        finally { EngineSelector.SelectedIndex=stack.IsMariaDb?1:0; }
        return Task.CompletedTask;
    });
    private async void SaveHttps(object sender,RoutedEventArgs e)=>await Perform(()=>
    {
        try
        {
            if(!int.TryParse(HttpsPortInput.Text,out int port)) throw new ArgumentException("Enter a numeric HTTPS port.");
            stack.ChangeHttps(HttpsCheck.IsChecked==true,port);
            Log("HTTPS settings saved. Start the web server to apply.");
        }
        finally { HttpsCheck.IsChecked=stack.Settings.EnableHttps; HttpsPortInput.Text=stack.Settings.HttpsPort.ToString(); }
        return Task.CompletedTask;
    });
    private async void GenerateCertificate(object sender,RoutedEventArgs e)
    {
        if(busy||stack.ApacheOwned)return;
        if(MessageBox.Show("Generate a new local self-signed certificate? This replaces the previous KebDee certificate and key. No Windows trust settings will be changed.",
            "Local HTTPS",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
        await Perform(async()=>
        {
            var hash=await Task.Run(()=>LocalTls.Generate(stack));
            Log("Certificate generated. SHA256 fingerprint: "+hash);
            MessageBox.Show("Certificate created in etc/tls. It is not automatically trusted by browsers. Keep the private key secret. SHA256: "+hash,"Local HTTPS");
        });
    }
    private void OpenCertificates(object sender,RoutedEventArgs e)=>Guard(()=>
    {
        Directory.CreateDirectory(LocalTls.Folder(stack));OpenFolder(LocalTls.Folder(stack));
    });
    private void OpenHttpsHome(object sender,RoutedEventArgs e)=>Guard(()=>
    {
        if(!stack.Settings.EnableHttps)throw new InvalidOperationException("Enable HTTPS and start Apache first.");
        OpenUrl(stack.HttpsUrl("localhost"));
    });
    private void OpenHttpsProject(object sender,RoutedEventArgs e)=>Guard(()=>
    {
        if(!stack.Settings.EnableHttps || Projects.SelectedItem is not Project project || project.DomainHost is null ||
            !stack.HasConfiguredDomain(project.DomainHost) || !DomainHosts.IsLoopbackMapped(project.DomainHost))
            throw new InvalidOperationException("Enable HTTPS, sync local domains, start Apache and select a .test project.");
        OpenUrl(stack.HttpsUrl(project.DomainHost));
    });
    private async void BackupProject(object sender,RoutedEventArgs e)
    {
        if(busy||!stack.MysqlRunning)return;
        string? name=AskText("Backup one database","Database name (ASCII letters/numbers/underscores). Exports tables and rows; triggers, events and routines are not included.");
        if(name is null)return;
        await Perform(async()=>{string file=await stack.BackupProjectDatabase(name);Log("Backup created: "+Path.GetFileName(file));MessageBox.Show(file,"SQL backup");});
    }
    private async void RestoreProject(object sender,RoutedEventArgs e)
    {
        if(busy||!stack.MysqlRunning)return;
        var picker=new Microsoft.Win32.OpenFileDialog{Filter="SQL backup (*.sql)|*.sql",CheckFileExists=true};
        if(picker.ShowDialog(this)!=true)return;
        string? name=AskText("Restore into new database","Enter an unused database name (letters/numbers only). Use a trusted single-database table/row dump, not an all-databases backup.");
        if(name is null)return;
        if(MessageBox.Show($"Import {Path.GetFileName(picker.FileName)} into NEW database '{name}'? An incomplete new database may remain if import fails.", "Restore SQL",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes)return;
        await Perform(async()=>{await stack.RestoreNewDatabase(picker.FileName,name);Log("Restore completed: "+name);MessageBox.Show("Restore completed: "+name);});
    }
    private async void SaveLanguage(object sender,RoutedEventArgs e)=>await Perform(()=>
    {
        bool oldThai=stack.Settings.ThaiUi,oldUpdates=stack.Settings.CheckUpdatesOnOpen;
        stack.Settings.ThaiUi=ThaiUiCheck.IsChecked==true;
        stack.Settings.CheckUpdatesOnOpen=UpdateAutoCheck.IsChecked==true;
        try { stack.SaveSettings(); }
        catch { stack.Settings.ThaiUi=oldThai;stack.Settings.CheckUpdatesOnOpen=oldUpdates;ThaiUiCheck.IsChecked=oldThai;UpdateAutoCheck.IsChecked=oldUpdates;throw; }
        UiText.Apply(stack.Settings.ThaiUi);
        RefreshProjectList();
        return Task.CompletedTask;
    });
    private bool releaseCheckBusy;
    private async Task CheckReleaseAsync(bool manual)
    {
        if(releaseCheckBusy)return;
        releaseCheckBusy=true;
        try
        {
            ReleaseStatus.Text=UiText.T("Checking for releases…");
            var result=await ReleaseCheck.Check();
            ReleaseStatus.Text=result.Latest is null?UiText.T("No published stable GitHub release found."):
                result.Available?UiText.T("New release: ")+result.Latest:UiText.T("Current version is up to date.");
            if(manual&&result.Available&&MessageBox.Show(ReleaseStatus.Text+"\nOpen GitHub Releases?","KebDee DevServer",MessageBoxButton.YesNo)==MessageBoxResult.Yes)
                Process.Start(new ProcessStartInfo(ReleaseCheck.ReleasesUrl){UseShellExecute=true});
        }
        catch(Exception ex){ReleaseStatus.Text=UiText.T("Update check failed. ")+ex.Message;}
        finally{releaseCheckBusy=false;}
    }
    private async void CheckUpdates(object sender,RoutedEventArgs e)=>await CheckReleaseAsync(true);
    private void OpenReleases(object sender,RoutedEventArgs e)=>Guard(()=>Process.Start(new ProcessStartInfo(ReleaseCheck.ReleasesUrl){UseShellExecute=true}));
    private async void DownloadPhp84(object sender,RoutedEventArgs e) => await DownloadPackages([RuntimeInstaller.Php84]);
    private void CancelDownload(object sender,RoutedEventArgs e) => downloadCancellation?.Cancel();
    private void OpenRuntimeCache(object sender,RoutedEventArgs e) => Guard(() =>
    {
        var path=stack.At("runtime-cache"); Directory.CreateDirectory(path); OpenFolder(path);
    });
    private void OpenVcRuntime(object sender,RoutedEventArgs e) => Guard(() => Process.Start(new ProcessStartInfo(
        "https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist") { UseShellExecute=true }));
    private async void BackupDatabase(object sender,RoutedEventArgs e)
    {
        if (busy) return;
        if (!stack.MysqlRunning) { MessageBox.Show("Start "+stack.DatabaseName+" first."); return; }
        if (MessageBox.Show("Create an SQL dump of all databases in the private backup folder? Keep it out of shared and synced folders.",
            "Database backup",MessageBoxButton.YesNo,MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        await Perform(async () =>
        {
            string file = await stack.BackupDatabase();
            Log("Backup created: " + Path.GetFileName(file));
            MessageBox.Show("SQL backup created:\n" + file,"KebDee DevServer");
        });
    }
    private void OpenBackups(object sender,RoutedEventArgs e) => Guard(() =>
    {
        var path=stack.At("backup"); Directory.CreateDirectory(path); OpenFolder(path);
    });
    // A unique per-installation name avoids changing other portable copies.
    private const string WindowsRunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private string WindowsRunName => "KebDeeDevServer-" + Convert.ToHexString(SHA256.HashData(
        Encoding.UTF8.GetBytes(Path.GetFullPath(stack.Root).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar)
            .ToUpperInvariant())))[..16];
    private string WindowsRunCommand => "\"" + stack.At("KebDeeDevServer.exe") + "\"";
    private bool IsWindowsStartupEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(WindowsRunKey,false);
        var value = key?.GetValue(WindowsRunName,null,RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
        if (value is null) return false;
        if (!string.Equals(value,WindowsRunCommand,StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The startup entry is not owned by this copy. Review it in Windows Settings.");
        return true;
    }
    private void SetWindowsStartup(bool enabled)
    {
        if (IsWindowsStartupEnabled() == enabled) return;
        if (enabled)
        {
            if (!File.Exists(stack.At("KebDeeDevServer.exe"))) throw new FileNotFoundException("Cannot find the portable launcher.");
            using var key = Registry.CurrentUser.CreateSubKey(WindowsRunKey,true)
                ?? throw new InvalidOperationException("Could not open the current-user startup registry key.");
            key.SetValue(WindowsRunName,WindowsRunCommand,RegistryValueKind.String);
        }
        else
        {
            using var key = Registry.CurrentUser.OpenSubKey(WindowsRunKey,true);
            key?.DeleteValue(WindowsRunName,false);
        }
    }
    private void LoadStartupSettings()
    {
        AutoStartServicesCheck.IsChecked = stack.Settings.AutoStartServices;
        try
        {
            StartWithWindowsCheck.IsChecked = IsWindowsStartupEnabled();
            StartWithWindowsCheck.IsEnabled = true;
        }
        catch (Exception ex)
        {
            StartWithWindowsCheck.IsChecked = false;
            StartWithWindowsCheck.IsEnabled = false;
            Log("Windows startup setting unavailable: " + ex.Message);
        }
    }
    private async void SaveStartup(object sender,RoutedEventArgs e)
    {
        bool canChangeWindows = StartWithWindowsCheck.IsEnabled;
        await Perform(() =>
        {
            bool old = stack.Settings.AutoStartServices;
            bool services = AutoStartServicesCheck.IsChecked == true;
            bool windows = StartWithWindowsCheck.IsChecked == true;
            try
            {
                stack.Settings.AutoStartServices = services;
                try { stack.SaveSettings(); }
                catch { stack.Settings.AutoStartServices = old; throw; }
                if (canChangeWindows) SetWindowsStartup(windows);
                Log("Startup preferences saved.");
            }
            finally { LoadStartupSettings(); }
            return Task.CompletedTask;
        });
    }
    private async void OnInitialContentRendered(object? sender,EventArgs e)
    {
        if (initialStartupHandled) return;
        initialStartupHandled = true;
        ContentRendered -= OnInitialContentRendered;
        if(stack.Settings.CheckUpdatesOnOpen) _ = CheckReleaseAsync(false);
        if (!stack.Settings.AutoStartServices) return;
        if (!stack.ApacheInstalled || !stack.MysqlInstalled || !stack.PhpInstalled)
        {
            Log("Auto Start skipped: install required components first.");
            return;
        }
        Log("Auto Start enabled. Starting local services.");
        await Perform(StartBoth);
    }
    private async Task StartBoth()
    {
        // Preflight both components before launching either.
        if (!stack.ApacheInstalled || !stack.MysqlInstalled || !stack.PhpInstalled)
            throw new InvalidOperationException("Install the selected web server, database and PHP first.");
        if (!stack.ApacheOwned && !DevStack.PortAvailable(stack.Settings.HttpPort))
            throw new InvalidOperationException("HTTP port is occupied. Choose a different port.");
        if(!stack.ApacheOwned && stack.Settings.EnableHttps && !DevStack.PortAvailable(stack.Settings.HttpsPort))
            throw new InvalidOperationException("HTTPS port is occupied. Choose a different port.");
        if (!stack.MysqlOwned && !DevStack.PortAvailable(stack.Settings.DbPort))
            throw new InvalidOperationException("MySQL port is occupied. Choose a different port.");
        await stack.StartMysql();
        await stack.StartApache();
    }
    private async Task StopBoth()
    {
        // Close Apache first to reduce database activity during graceful shutdown.
        Exception? error = null;
        try { await stack.StopApache(); } catch (Exception ex) { error = ex; }
        try { await stack.StopMysql(); } catch (Exception ex) { error = error is null ? ex : new Exception(error.Message + "\n" + ex.Message); }
        if (error is not null) throw error;
    }
    private async void StartAll(object sender,RoutedEventArgs e) => await Perform(StartBoth);
    private async void StopAll(object sender,RoutedEventArgs e) => await Perform(StopBoth);
    private async void RestartAll(object sender,RoutedEventArgs e) => await Perform(async () => { await StopBoth(); await StartBoth(); });
    private async void StartApache(object sender,RoutedEventArgs e) => await Perform(stack.StartApache);
    private async void StopApache(object sender,RoutedEventArgs e) => await Perform(stack.StopApache);
    private async void StartMysql(object sender,RoutedEventArgs e) => await Perform(stack.StartMysql);
    private async void StopMysql(object sender,RoutedEventArgs e) => await Perform(stack.StopMysql);
    private async void SavePorts(object sender,RoutedEventArgs e) => await Perform(() =>
    {
        if (!int.TryParse(HttpInput.Text,out int http) || !int.TryParse(DbInput.Text,out int db))
            throw new ArgumentException("Enter numeric port values.");
        stack.ChangePorts(http,db);
        RefreshProjectList(); Log("Ports saved.");
        return Task.CompletedTask;
    });
    private void ReloadPhp()
    {
        bool wasReady = ready; ready = false;
        PhpVersions.ItemsSource = stack.PhpVersions();
        PhpVersions.SelectedItem = stack.Settings.PhpVersion;
        ready = wasReady;
    }
    private async void PhpChanged(object sender,SelectionChangedEventArgs e)
    {
        if (!ready || PhpVersions.SelectedItem is not string version) return;
        await Perform(() => { stack.ChangePhp(version); RefreshProjectList(); Log("Selected " + version + ". Start web server to apply."); return Task.CompletedTask; });
        ReloadPhp();
    }
    private void RefreshProjectList()
    {
        var domains = stack.Settings.EnableVirtualHosts
            ? stack.ProjectDomains().ToDictionary(x => x.Name, x => x.Host, StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        Projects.ItemsSource = Directory.EnumerateDirectories(stack.Www)
            .Select(Path.GetFileName).OfType<string>()
            .Where(x => !x.Equals("phpmyadmin",StringComparison.OrdinalIgnoreCase) && !x.StartsWith('.'))
            .OrderBy(x => x)
            .Select(x => {
                domains.TryGetValue(x, out string? host);
                return new Project(x, LocalUrl + Uri.EscapeDataString(x) + "/", host,
                    host is null ? null : stack.DomainUrl(host), "PHP: "+stack.ProjectPhpVersion(host));
            }).ToArray();
    }
    private void OpenProjectDomain(object sender,RoutedEventArgs e) => Guard(() =>
    {
        if (Projects.SelectedItem is not Project project || project.DomainHost is null)
            throw new InvalidOperationException("Select a project with an enabled .test domain. Use letters, numbers and hyphens.");
        if (!stack.HasConfiguredDomain(project.DomainHost) || !DomainHosts.IsLoopbackMapped(project.DomainHost))
            throw new InvalidOperationException("Stop the web server, save and sync local domains, then start Apache.");
        OpenUrl(project.DomainUrl!);
    });
    private async void SyncDomains(object sender,RoutedEventArgs e)
    {
        bool desired = VirtualHostsCheck.IsChecked == true;
        await Perform(async () =>
        {
            try
            {
                if (stack.ApacheOwned) throw new InvalidOperationException("Stop the web server first.");
                var names = desired ? stack.ProjectDomains().Select(x=>x.Host).ToArray() : Array.Empty<string>();
                if (names.Length > 200) throw new InvalidOperationException("At most 200 local .test domains are supported.");
                if (MessageBox.Show($"Update the Windows hosts file for {names.Length} local .test domains? Only KebDee's managed block will be changed. Windows will request administrator approval.",
                        "Sync local domains",MessageBoxButton.YesNo,MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                var psi = new ProcessStartInfo(stack.At("KebDeeDevServer.exe"))
                {
                    UseShellExecute = true, Verb = "runas", WorkingDirectory = stack.Root
                };
                psi.ArgumentList.Add("--sync-hosts");
                psi.ArgumentList.Add(DomainHosts.Id(stack.Root));
                foreach (string name in names) psi.ArgumentList.Add(name);
                using var process = Process.Start(psi) ?? throw new InvalidOperationException("Could not start the hosts helper.");
                await process.WaitForExitAsync();
                if (process.ExitCode != 0) throw new InvalidOperationException("Hosts sync was not completed.");
                bool old = stack.Settings.EnableVirtualHosts;
                stack.Settings.EnableVirtualHosts = desired;
                try { stack.SaveSettings(); }
                catch { stack.Settings.EnableVirtualHosts = old; throw new IOException("Hosts were updated but settings could not be saved. Repeat the sync after fixing the settings file."); }
                RefreshProjectList();
                Log("Local domains synchronized. Start the web server to apply.");
            }
            finally { VirtualHostsCheck.IsChecked = stack.Settings.EnableVirtualHosts; }
        });
    }
    private void ApplyTheme()
    {
        string[] keys = ["Page","Surface","Outline","Input","Ink","Muted","Link","StatusOk","StatusWarn","StatusIdle"];
        string[] light = ["#F0F5F4","#FFFFFF","#DCE6E4","#FFFFFF","#132C32","#597076","#087F73","#087F73","#9A6116","#64797D"];
        string[] dark = ["#111C21","#1A292E","#354B4E","#14272B","#E4F2EF","#9EB6B3","#6CDAC7","#79D9AA","#F2C177","#9EB6B3"];
        string[] colors = stack.Settings.DarkMode ? dark : light;
        for (int i=0;i<keys.Length;i++) Application.Current.Resources[keys[i]]=BrushFor(colors[i]);
    }
    private async void SaveAppearance(object sender,RoutedEventArgs e) => await Perform(() =>
    {
        bool oldDark = stack.Settings.DarkMode, oldTray = stack.Settings.MinimizeToTray;
        try
        {
            stack.Settings.DarkMode = DarkModeCheck.IsChecked == true;
            stack.Settings.MinimizeToTray = MinimizeToTrayCheck.IsChecked == true;
            try { stack.SaveSettings(); }
            catch { stack.Settings.DarkMode = oldDark; stack.Settings.MinimizeToTray = oldTray; throw; }
            ApplyTheme();
            ApplyTrayPreference();
            Log("Appearance preferences saved.");
        }
        finally
        {
            DarkModeCheck.IsChecked = stack.Settings.DarkMode;
            MinimizeToTrayCheck.IsChecked = stack.Settings.MinimizeToTray;
        }
        return Task.CompletedTask;
    });
    private void ApplyTrayPreference()
    {
        if (!stack.Settings.MinimizeToTray) { DisposeTray(); return; }
        if (trayIcon is not null) return;
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Open dashboard",null,(_,_) => Dispatcher.InvokeAsync(ShowFromTray));
        trayStart = new Forms.ToolStripMenuItem("Start all");
        trayStop = new Forms.ToolStripMenuItem("Stop all");
        trayStart.Click += (_,_) => Dispatcher.InvokeAsync(async () => { ShowFromTray(); await Perform(StartBoth); });
        trayStop.Click += (_,_) => Dispatcher.InvokeAsync(async () => { ShowFromTray(); await Perform(StopBoth); });
        menu.Items.Add(trayStart); menu.Items.Add(trayStop);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Exit",null,(_,_) => Dispatcher.InvokeAsync(() => { ShowFromTray(); Close(); }));
        trayIcon = new Forms.NotifyIcon { Icon = System.Drawing.SystemIcons.Application, Text = "KebDee DevServer", ContextMenuStrip = menu, Visible = true };
        trayIcon.DoubleClick += (_,_) => Dispatcher.InvokeAsync(ShowFromTray);
    }
    private void ShowFromTray()
    {
        Show();
        WindowState = WindowState.Normal;
        Activate();
    }
    private void DisposeTray()
    {
        if (trayIcon is null) return;
        trayIcon.Visible = false;
        trayIcon.ContextMenuStrip?.Dispose();
        trayIcon.Dispose();
        trayIcon = null; trayStart = null; trayStop = null;
    }
    private void RefreshProjects(object sender,RoutedEventArgs e) => Guard(() =>
    {
        ReloadPhp(); RefreshProjectList(); UpdateStatus();
    });
    private void OpenProject(object sender,MouseButtonEventArgs e) => Guard(() =>
    {
        if (Projects.SelectedItem is Project project) OpenUrl(project.Url);
    });
    private void NewProject(object sender,RoutedEventArgs e) => Guard(() =>
    {
        var field = new TextBox { Padding = new Thickness(7), Margin = new Thickness(0,8,0,12) };
        var create = new Button { Content = "Create", IsDefault = true, HorizontalAlignment = HorizontalAlignment.Right };
        var panel = new StackPanel { Margin = new Thickness(20) };
        panel.Children.Add(new TextBlock { Text = "Project folder name (letters, numbers, hyphens)" });
        panel.Children.Add(field); panel.Children.Add(create);
        var dialog = new Window { Title = "New project", Owner = this, Width = 420, SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize, Background = (Brush)Application.Current.Resources["Page"], Content = panel };
        create.Click += (_,_) =>
        {
            string name = field.Text.Trim();
            if (!Regex.IsMatch(name,"^[a-zA-Z0-9][a-zA-Z0-9_-]{0,62}$") ||
                Regex.IsMatch(name,"^(phpmyadmin|con|prn|aux|nul|com[1-9]|lpt[1-9])$",RegexOptions.IgnoreCase))
            { MessageBox.Show(dialog,"Use a valid folder name (1–63 characters)."); return; }
            string dir = Path.Combine(stack.Www,name);
            if (Directory.Exists(dir) || File.Exists(dir)) { MessageBox.Show(dialog,"This path already exists."); return; }
            try
            {
                Directory.CreateDirectory(dir);
                File.WriteAllText(Path.Combine(dir,"index.php"),"<?php echo 'Hello from KebDee DevServer';");
                dialog.DialogResult = true;
            }
            catch (Exception ex) { MessageBox.Show(dialog,ex.Message); }
        };
        field.Loaded += (_,_) => field.Focus();
        if (dialog.ShowDialog() == true) { RefreshProjectList(); Log("Project created."); }
    });
    private void Guard(Action action)
    {
        try { action(); }
        catch (Exception ex) { MessageBox.Show(ex.Message,"KebDee DevServer",MessageBoxButton.OK,MessageBoxImage.Warning); }
    }
    private void OpenUrl(string url)
    {
        if (!stack.ApacheRunning) throw new InvalidOperationException("Start the web server first.");
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }
    private static void OpenFolder(string path) => Process.Start(new ProcessStartInfo("explorer.exe") { UseShellExecute = false, ArgumentList = { path } });
    private void OpenLocalhost(object sender,RoutedEventArgs e) => Guard(() => OpenUrl(LocalUrl));
    private void OpenPma(object sender,RoutedEventArgs e) => Guard(() =>
    {
        if (!stack.PmaInstalled) throw new InvalidOperationException("Install phpMyAdmin first.");
        if (!stack.MysqlRunning) throw new InvalidOperationException("Start "+stack.DatabaseName+" first.");
        OpenUrl(LocalUrl + "phpmyadmin/");
    });
    private void OpenWww(object sender,RoutedEventArgs e) => Guard(() => OpenFolder(stack.Www));
    private void OpenConfig(object sender,RoutedEventArgs e) => Guard(() => OpenFolder(stack.Etc));
    private void OpenLogs(object sender,RoutedEventArgs e) => Guard(() => OpenFolder(stack.Logs));
    private void LaunchTerminal(string path,string version)
    {
        var psi=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"cmd.exe")){UseShellExecute=false,WorkingDirectory=path};
        psi.ArgumentList.Add("/d");
        stack.PrepareTerminal(psi,version);
        Process.Start(psi);
    }
    private void OpenTerminal(object sender,RoutedEventArgs e)=>Guard(()=>LaunchTerminal(stack.Www,stack.Settings.PhpVersion));
    private void OpenProjectTerminal(object sender,RoutedEventArgs e)=>Guard(()=>
    {
        if(Projects.SelectedItem is not Project project)throw new InvalidOperationException("Select a project first.");
        LaunchTerminal(Path.Combine(stack.Www,project.Name),stack.ProjectPhpVersion(project.DomainHost));
    });
    private void CopyPassword(object sender,RoutedEventArgs e) => Guard(() =>
    {
        if (!stack.MysqlRunning) throw new InvalidOperationException("Start "+stack.DatabaseName+" successfully first.");
        Clipboard.SetText(stack.GetPassword());
        Log("Root password copied to clipboard. Clear it after use.");
    });
    private async void OnClosing(object? sender,CancelEventArgs e)
    {
        if (canClose) return;
        if (busy) { e.Cancel = true; Log("Wait for the current operation before closing."); return; }
        if (!stack.ApacheOwned && !stack.MysqlOwned) { refreshTimer.Stop(); return; }
        e.Cancel = true;
        await Perform(StopBoth);
        if (!stack.ApacheOwned && !stack.MysqlOwned) { canClose = true; refreshTimer.Stop(); Close(); }
    }
}
