using System.Text.Json;
using Omnex.Core;

namespace Omnex.Host;
internal static class StudioProbe
{
    internal static async Task SensorAsync(string directory)
    {
        Directory.CreateDirectory(directory); using var sensors=new Sensors(); sensors.Start();
        await sensors.EnableElevatedAsync(); await Task.Delay(5000);
        var report=new { hostElevated=SensorBroker.IsAdministrator,sensorElevated=sensors.ElevatedReader,snapshot=sensors.Latest };
        File.WriteAllText(Path.Combine(directory,"sensor-probe.json"),JsonSerializer.Serialize(report,WorkspaceJson.Options));
    }
    internal static async Task RunAsync(string directory)
    {
        Directory.CreateDirectory(directory);
        using var catalog=new ApplicationCatalog(Path.Combine(directory,"catalog-cache"));
        await catalog.RefreshAsync();
        using var audio=new AudioService();using var media=new MediaSessions();
        var sound=audio.Read();var playing=await media.ReadAsync();
        var apps=catalog.Items.Select(a=>new{a.Id,a.Name,a.Kind,hasIcon=catalog.IconFile(a.Id)!=null}).ToArray();
        var report=new{createdAt=DateTimeOffset.UtcNow,elevated=SensorBroker.IsAdministrator,applicationCount=apps.Length,iconCount=apps.Count(a=>a.hasIcon),kinds=apps.GroupBy(a=>a.Kind).ToDictionary(g=>g.Key,g=>g.Count()),audio=sound,media=playing,applications=apps};
        File.WriteAllText(Path.Combine(directory,"probe.json"),JsonSerializer.Serialize(report,WorkspaceJson.Options));
    }
}

