using System.Diagnostics;
using Omnex.Core;
namespace Omnex.Host;

/// <summary>Chooses which Windows applications bring a page to the phone. Picks from open windows; typing a name is the fallback.</summary>
internal static class AutoSwitchEditor
{
    private sealed record Choice(string Exe,string Title,string? OtherPage) {
        public override string ToString() {
            var text=Title.Length==0?Exe:$"{Title}  ·  {Exe}";
            return OtherPage is null?text:$"{text}  (şu an “{OtherPage}” sayfasında)";
        }
    }
    /// <summary>Returns the new list, or null when cancelled. Does not change the page.</summary>
    public static List<string>? Edit(IWin32Window owner,ProfileDefinition profile,PageDefinition page) {
        var others=new Dictionary<string,string>(StringComparer.Ordinal);
        foreach(var other in profile.Pages.Where(p=>p!=page)) foreach(var app in other.AutoApps) others[app]=other.Name;
        var running=RunningApps();
        var list=new CheckedListBox { CheckOnClick=true,BorderStyle=BorderStyle.None,BackColor=StudioUi.Raised,ForeColor=StudioUi.Text,Font=StudioUi.Body,
            IntegralHeight=false,Height=250,Width=480,Margin=new Padding(0,0,0,8),AccessibleName="Otomatik geçiş uygulamaları" };
        foreach(var exe in page.AutoApps) list.Items.Add(new Choice(exe,running.GetValueOrDefault(exe,""),null),true);
        foreach(var (exe,title) in running.OrderBy(x=>x.Value,StringComparer.CurrentCultureIgnoreCase))
            if(!page.AutoApps.Contains(exe)) list.Items.Add(new Choice(exe,title,others.GetValueOrDefault(exe)),false);
        var input=StudioUi.Input("Listede yoksa uygulama adı: ör. code.exe"); input.Width=360; input.Margin=new Padding(0,4,10,0); input.MaxLength=68;
        var error=StudioUi.Label("",StudioUi.Small,HostTheme.Coral); error.MaximumSize=new Size(480,0);
        void Add() {
            var exe=AutoSwitchRules.Normalize(input.Text);
            if(exe is null) { error.Text="Geçerli bir program adı yazın (ör. spotify.exe)."; return; }
            if(AutoSwitchRules.Transient.Contains(exe)&&exe!="explorer.exe") { error.Text="Bu bir Windows kabuk bileşeni; sayfa değiştirmek için kullanılamaz."; return; }
            error.Text=""; input.Clear();
            for(int i=0;i<list.Items.Count;i++) if(((Choice)list.Items[i]).Exe==exe) { list.SetItemChecked(i,true); list.SelectedIndex=i; return; }
            list.Items.Insert(0,new Choice(exe,"",others.GetValueOrDefault(exe))); list.SetItemChecked(0,true);
        }
        input.KeyDown+=(_,e)=>{ if(e.KeyCode==Keys.Enter) { e.SuppressKeyPress=true; Add(); } };
        var row=new FlowLayoutPanel { AutoSize=true,WrapContents=false,Margin=Padding.Empty };
        row.Controls.Add(input); row.Controls.Add(StudioUi.Button("Ekle",Add,Tone.Neutral,"plus"));
        var panel=new FlowLayoutPanel { FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoSize=true,Margin=Padding.Empty };
        panel.Controls.Add(list); panel.Controls.Add(row); panel.Controls.Add(error);
        if(running.Count==0&&page.AutoApps.Count==0) error.Text="Şu an pencereli açık uygulama bulunamadı; adını elle ekleyebilirsiniz.";
        List<string>? result=null;
        var chosen=StudioUi.Dialog(owner,$"Otomatik geçiş · {page.Name}",
            "İşaretlediğiniz uygulamalardan biri Windows'ta öne geldiğinde telefon bu sayfayı açar. Başka bir uygulamaya geçince önceki sayfaya döner. Başka sayfadaki bir uygulamayı seçerseniz bu sayfaya taşınır.",
            panel,"Vazgeç",_=>{
                var exes=list.CheckedItems.Cast<Choice>().Select(c=>c.Exe).Distinct().ToList();
                if(exes.Count>AutoSwitchRules.MaxAppsPerPage) { error.Text=$"Bir sayfaya en fazla {AutoSwitchRules.MaxAppsPerPage} uygulama bağlanabilir."; return false; }
                result=exes; return true;
            },("Kaydet",Tone.Primary));
        return chosen==1?result:null;
    }
    /// <summary>Open applications with a visible titled window, keyed by lower-case process name. Shell surfaces are left out.</summary>
    private static Dictionary<string,string> RunningApps() {
        var apps=new Dictionary<string,string>(StringComparer.Ordinal);
        foreach(var process in Process.GetProcesses()) {
            try {
                if(process.MainWindowHandle==IntPtr.Zero||string.IsNullOrWhiteSpace(process.MainWindowTitle)) continue;
                var exe=AutoSwitchRules.Normalize(ForegroundApp.ProcessName((uint)process.Id));
                if(exe is null||(AutoSwitchRules.Transient.Contains(exe)&&exe!="explorer.exe")||apps.ContainsKey(exe)) continue;
                var title=process.MainWindowTitle.Trim(); apps[exe]=title.Length>60?title[..57]+"…":title;
            } catch(Exception ex) when(ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            finally { process.Dispose(); }
        }
        return apps;
    }
}
