using System.Text.Json;

namespace Omnex.Host;
internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        try {
            if(args.Length==3 && args[0]=="--sensor-worker" && int.TryParse(args[2],out var parentId)) {
                // The elevated reader never writes logs or user-selected files, even on pipe shutdown.
                try { SensorBroker.RunWorkerAsync(args[1],parentId).GetAwaiter().GetResult(); } catch { Environment.ExitCode=1; }
                return;
            }
            if(args.Length==2 && args[0]=="--sensor-probe") { StudioProbe.SensorAsync(Path.GetFullPath(args[1])).GetAwaiter().GetResult(); return; }
            if(args.Length==2 && args[0]=="--studio-probe") { StudioProbe.RunAsync(Path.GetFullPath(args[1])).GetAwaiter().GetResult(); return; }
            if(args.Length>=2 && args[0]=="--probe") {
                using var sensors=new Sensors(); sensors.Start(); Thread.Sleep(7000);
                File.WriteAllText(args[1],JsonSerializer.Serialize(sensors.Latest,new JsonSerializerOptions { WriteIndented=true })); return;
            }
            // Isolated test instance: no media keys are sent unless an authenticated caller explicitly invokes one.
            if(args.Length>=3 && args[0]=="--integration") {
                var identity=new Identity(Path.GetFullPath(args[1]));
                using var sensors=new Sensors(); sensors.Start();
                var legacy=new Actions(identity.Folder); using var studio=new StudioServices(identity.Folder,sensors,legacy);
                var server=new DeckServer(identity,sensors,legacy,studio); server.Start(47832).GetAwaiter().GetResult();
                File.WriteAllText(args[2],JsonSerializer.Serialize(new { code=server.Gate.Open(),fingerprint=identity.Fingerprint }));
                Thread.Sleep(90000); server.Stop().GetAwaiter().GetResult(); return;
            }
            using var mutex=new Mutex(true,"Local\\OmnexDeckHost",out bool created);
            if(!created) { MessageBox.Show("Omnex Deck zaten çalışıyor. Sistem tepsisindeki simgeyi açın."); return; }
            var userIdentity=new Identity(PersistentDataFolder());
            var userSensors=new Sensors();
            var userActions=new Actions(userIdentity.Folder);
            var userStudio=new StudioServices(userIdentity.Folder,userSensors,userActions);
            var userServer=new DeckServer(userIdentity,userSensors,userActions,userStudio);
            Application.Run(new StudioForm(userIdentity,userSensors,userActions,userStudio,userServer,new UsbBridge()));
        } catch(Exception ex) { File.WriteAllText(Path.Combine(Path.GetTempPath(),"OmnexDeck-error.txt"),ex.ToString()); if(args.Length==0) MessageBox.Show("Omnex Deck açılamadı: "+ex.Message); Environment.ExitCode=1; }
    }
    private static string PersistentDataFolder() {
        using var user=System.Security.Principal.WindowsIdentity.GetCurrent();
        using var profile=Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList\"+user.User?.Value);
        var home=profile?.GetValue("ProfileImagePath") as string??Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        using var folders=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders");
        var local=folders?.GetValue("Local AppData",null,Microsoft.Win32.RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
        return Omnex.Core.UserDataPath.Resolve(home,local);
    }
}




