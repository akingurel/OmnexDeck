using System.Text.Json;
using Omnex.Core;

namespace Omnex.Host;

/// <summary>
/// Omnex Deck Studio main window. Owns the running lifecycle (sensors, studio services, server, USB) and an
/// in-memory workspace draft that is persisted only by the single global Apply (studio.Save with the base revision).
/// </summary>
public sealed class StudioForm : Form
{
    private static readonly string Version=typeof(StudioForm).Assembly.GetName().Version?.ToString(3)??"";
    private sealed record Entry(string Id,string Name,string Detail) { public override string ToString()=>Name; }
    private readonly Identity identity; private readonly Sensors sensors; private readonly Actions legacy; private readonly StudioServices studio; private readonly DeckServer server; private readonly UsbBridge usb;
    private readonly bool elevated=SensorBroker.IsAdministrator;
    private readonly IconCache icons=new();
    private readonly ToolTip tips=new();
    private readonly NotifyIcon tray; private readonly ContextMenuStrip trayMenu=new();
    private readonly System.Windows.Forms.Timer clock=new() { Interval=1000 };
    private readonly List<(WorkspaceDocument Doc,string? Page,string? Tile)> undo=[];
    private readonly List<(StudioButton Button,Control Page)> sections=[];
    private readonly List<Control> actionControls=[]; // disabled when the host itself is elevated
    private WorkspaceDocument draft=WorkspaceDocument.CreateDefault();
    private long baseRevision, lastExternalRevision; private string savedJson=""; private bool unsavedDefault; private string? pageId, tileId;
    private bool refreshing, started, quitting, closing, stopped, trayHinted, audioBusy, audioBinding, sliderHeld, cleaning, enablingElevated;
    private int ticks; private DateTimeOffset pairingEnds, audioHoldUntil, lastClean=DateTimeOffset.MinValue; private DateTimeOffset? lastExternal;
    private string outputIds="", railText="";
    // chrome
    private readonly MetricPill cpuPill=new("CPU",StudioUi.Sky), gpuPill=new("GPU",HostTheme.Mint), ramPill=new("RAM",HostTheme.Coral);
    private readonly Label linkState=StudioUi.Label("● USB bekleniyor",StudioUi.Strong), status=StudioUi.Label("",StudioUi.Body), draftState=StudioUi.Label("",StudioUi.Strong), bannerText=StudioUi.Label("",StudioUi.Body,Color.White);
    private readonly Panel banner=new() { Dock=DockStyle.Fill,BackColor=Color.FromArgb(66,42,18),Padding=new Padding(18,8,18,8),Margin=Padding.Empty,Visible=false };
    private readonly FlowLayoutPanel nav=new() { FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoSize=true,Margin=Padding.Empty };
    private RowStyle bannerRow=null!;
    private StudioButton applyButton=null!, undoButton=null!, broomButton=null!;
    // editor
    private readonly ListBox profileList, pageList;
    private readonly DeckCanvas canvas=new() { Dock=DockStyle.Fill };
    private readonly TileInspector inspector;
    private readonly Label canvasTitle=StudioUi.Label("",StudioUi.Title,Color.White);
    // system
    private readonly HistoryChart chart=new() { Dock=DockStyle.Fill,Margin=new Padding(0,6,0,12) };
    private readonly ListView sensorView=new() { Dock=DockStyle.Fill,View=View.Details,FullRowSelect=true,HideSelection=false,BorderStyle=BorderStyle.None,BackColor=StudioUi.Surface,ForeColor=StudioUi.Text,HeaderStyle=ColumnHeaderStyle.Nonclickable,OwnerDraw=true,ShowGroups=true,AccessibleName="Sensörler" };
    private readonly ComboBox sensorFilter=StudioUi.Combo();
    private readonly TextBox sensorSearch=StudioUi.Input("Sensör ara…");
    private readonly Label sensorStatus=StudioUi.Label("",StudioUi.Body);
    private StudioButton ramButton=null!, elevatedButton=null!;
    // audio
    private readonly TrackBar volume=new() { Minimum=0,Maximum=100,TickStyle=TickStyle.None,SmallChange=2,LargeChange=10,Width=330,BackColor=StudioUi.Surface,AccessibleName="Çıkış ses seviyesi" };
    private readonly Label volumeValue=StudioUi.Label("—",StudioUi.Heading,Color.White), audioStatus=StudioUi.Label("",StudioUi.Small), mediaTitle=StudioUi.Label("",StudioUi.Title,Color.White), mediaArtist=StudioUi.Label("",StudioUi.Body), mediaState=StudioUi.Label("",StudioUi.Small);
    private readonly CheckBox muteBox=Toggle("Sessiz"), micBox=Toggle("Mikrofonu sustur");
    private readonly ComboBox outputBox=StudioUi.Combo();
    private StudioButton outputApply=null!, playButton=null!;
    // connection
    private readonly ComboBox deviceBox=StudioUi.Combo();
    private readonly Label usbStatus=StudioUi.Label("USB cihazları kontrol edilecek…",StudioUi.Body), phoneEvidence=StudioUi.Label("",StudioUi.Small), codeLabel=StudioUi.Label("Kapalı",StudioUi.Display,HostTheme.Mint), pairStatus=StudioUi.Label("",StudioUi.Body);
    private StudioButton connectButton=null!, pairButton=null!, autoButton=null!;
    private readonly SemaphoreSlim usbGate=new(1,1);
    private readonly CancellationTokenSource usbWatch=new();
    private readonly UsbMemory usbMemory;
    private string? rememberedSerial, linkedSerial, lastAutoError;

    public StudioForm(Identity identity,Sensors sensors,Actions legacy,StudioServices studio,DeckServer server,UsbBridge usb) {
        this.identity=identity; this.sensors=sensors; this.legacy=legacy; this.studio=studio; this.server=server; this.usb=usb;
        usbMemory=new UsbMemory(identity.Folder); rememberedSerial=usbMemory.Load();
        SuspendLayout();
        Text="Omnex Deck Studio"; Font=StudioUi.Body; AutoScaleDimensions=new SizeF(96f,96f); AutoScaleMode=AutoScaleMode.Dpi;
        BackColor=StudioUi.Bg; ForeColor=StudioUi.Text; ClientSize=new Size(1280,820); MinimumSize=SizeFromClientSize(new Size(1100,720)); StartPosition=FormStartPosition.CenterScreen; KeyPreview=true;
        Icon? appIcon=null; try { appIcon=Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch(Exception ex) when(ex is ArgumentException or IOException) { }
        if(appIcon is not null) Icon=appIcon;
        inspector=new TileInspector(studio) { Dock=DockStyle.Fill };
        profileList=StyledList("Profiller"); pageList=StyledList("Sayfalar");

        var root=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=1,RowCount=4,Margin=Padding.Empty,Padding=Padding.Empty };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute,68)); root.RowStyles.Add(bannerRow=new RowStyle(SizeType.Absolute,0)); root.RowStyles.Add(new RowStyle(SizeType.Percent,100)); root.RowStyles.Add(new RowStyle(SizeType.Absolute,32));
        root.Controls.Add(BuildHeader(),0,0); root.Controls.Add(BuildBanner(),0,1);
        var body=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=Padding.Empty };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,188)); body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        var host=new Panel { Dock=DockStyle.Fill,Margin=Padding.Empty };
        body.Controls.Add(BuildSidebar(),0,0); body.Controls.Add(host,1,0);
        root.Controls.Add(body,0,2); root.Controls.Add(BuildStatusBar(),0,3);
        Controls.Add(root);
        AddSection("Düzenleyici","app",BuildEditor(),host); AddSection("Sistem","ram",BuildSystem(),host);
        AddSection("Ses ve medya","music",BuildAudio(),host); AddSection("Bağlantı","link",BuildConnection(),host);

        trayMenu.Items.Add("Studio'yu aç",null,(_,_)=>RestoreWindow()); trayMenu.Items.Add("Çıkış",null,(_,_)=>ExitApp());
        tray=new NotifyIcon { Icon=appIcon??SystemIcons.Application,Text="Omnex Deck",Visible=true,ContextMenuStrip=trayMenu }; tray.DoubleClick+=(_,_)=>RestoreWindow();
        clock.Tick+=(_,_)=>Tick();
        studio.Store.Changed+=OnStoreChanged;
        ShowSection(0); LoadDocument(studio.Store.Read()); UpdatePairing(); UpdateEvidence();
        if(elevated) { foreach(var c in actionControls) c.Enabled=false; Status("Omnex yönetici olarak çalışıyor. Güvenlik için RAM, ses ve medya eylemleri kapalı; Studio'yu normal kullanıcı olarak yeniden açın.",true); }
        ResumeLayout();
    }

    // ================= lifecycle =================
    protected override async void OnShown(EventArgs e) {
        base.OnShown(e);
        clock.Start(); ExternalChange();
        try {
            Status("Sensörler ve bağlantı hazırlanıyor…");
            sensors.Start(); studio.Start(); await server.Start();
            started=true; pairButton.Enabled=connectButton.Enabled=true;
            if(!elevated) Status("Hazır. Taslakta düzenleyin, Uygula ile kaydedin.");
            await AutoUsbTick(); _=WatchUsb();
        } catch(Exception ex) { Status("Başlatılamadı: "+ex.Message,true); pairStatus.Text="Sunucu hazır olmadığı için kod açılamıyor."; }
        // Keep Studio unprivileged; request elevation only for its read-only sensor worker.
        if(!closing&&!elevated) await EnableElevated(automatic:true);
    }
    protected override async void OnFormClosing(FormClosingEventArgs e) {
        base.OnFormClosing(e);
        if(stopped) return;
        e.Cancel=true;
        if(!quitting&&e.CloseReason==CloseReason.UserClosing) {
            Hide();
            if(!trayHinted) { trayHinted=true; tray.ShowBalloonTip(4000,"Omnex Deck çalışıyor","Studio tepside çalışmaya devam ediyor. Çıkmak için tepsi menüsünden Çıkış'ı seçin.",ToolTipIcon.Info); }
            return;
        }
        if(closing) return;
        inspector.CommitPending();
        if(e.CloseReason is not (CloseReason.WindowsShutDown or CloseReason.TaskManagerClosing)&&Edited) {
            if(!Visible) RestoreWindow();
            if(!HostTheme.Confirm(this,"Uygulanmamış değişiklikler var","Taslaktaki değişiklikler kaydedilmedi ve çıkışta kaybolacak. Saklamak için Vazgeç'e basıp Uygula'yı kullanın.","Kaydetmeden çık")) { quitting=false; return; }
        }
        closing=true; Enabled=false; clock.Stop(); usbWatch.Cancel(); spotifyLogin?.Cancel(); studio.Store.Changed-=OnStoreChanged;
        try { await server.Stop(); } catch(Exception) { /* exiting; nothing to report to */ }
        try { studio.Dispose(); } catch(Exception) { }
        try { await Task.Run(sensors.Dispose); } catch(Exception) { }
        tray.Visible=false; tray.Dispose(); trayMenu.Dispose(); icons.Dispose(); tips.Dispose(); identity.Certificate.Dispose();
        stopped=true; Close();
    }
    private void RestoreWindow() { Show(); if(WindowState==FormWindowState.Minimized) WindowState=FormWindowState.Normal; Activate(); }
    private void ExitApp() { quitting=true; Close(); }
    protected override bool ProcessCmdKey(ref Message msg,Keys keyData) {
        if(keyData==(Keys.Control|Keys.S)) { Apply(); return true; }
        if(keyData==(Keys.Control|Keys.Z)&&ActiveControl is not TextBoxBase) { Undo(); return true; }
        return base.ProcessCmdKey(ref msg,keyData);
    }
    private void Status(string message,bool error=false) { status.Text=message; status.ForeColor=error?HostTheme.Coral:StudioUi.Muted; tips.SetToolTip(status,message); }
    private void Tick() {
        if(closing) return;
        ticks++; UpdateHeader(); UpdatePairing();
        if(ticks%2==0) { if(sections[1].Page.Visible) RefreshSystem(); if(sections[2].Page.Visible) RefreshAudio(); }
    }

    // ================= chrome =================
    private Control BuildHeader() {
        var header=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=9,RowCount=1,BackColor=StudioUi.Rail,Padding=new Padding(18,11,18,11),Margin=Padding.Empty };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        for(int i=0;i<6;i++) header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var brand=new Panel { Size=new Size(206,46),Margin=Padding.Empty,AccessibleName="Omnex Deck Studio",AccessibleRole=AccessibleRole.StaticText };
        brand.Paint+=(_,e)=>{
            var g=e.Graphics; g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias; g.Clear(StudioUi.Rail);
            StudioUi.Fill(g,new RectangleF(0,7,32,32),9,HostTheme.Blue);
            foreach(var (x,y) in new[] { (7,14),(17,14),(7,24),(17,24) }) StudioUi.Fill(g,new RectangleF(x,y,8,8),2.5f,x==17&&y==14?HostTheme.Mint:Color.White);
            TextRenderer.DrawText(g,"OMNEX / DECK",StudioUi.Title,new Point(42,4),Color.White); TextRenderer.DrawText(g,"Studio",StudioUi.Small,new Point(43,26),HostTheme.Mint);
        };
        linkState.AutoSize=false; linkState.Size=new Size(200,46); linkState.AutoEllipsis=true; linkState.TextAlign=ContentAlignment.MiddleLeft; linkState.Margin=new Padding(10,0,0,0);
        broomButton=StudioUi.IconButton("broom","RAM temizle",()=>_=CleanMemory(),tips); broomButton.Size=new Size(42,40); broomButton.Margin=new Padding(10,3,0,0); actionControls.Add(broomButton);
        undoButton=StudioUi.Button("Geri al",Undo,Tone.Neutral,"undo"); undoButton.Margin=new Padding(10,5,0,0); tips.SetToolTip(undoButton,"Taslaktaki son değişikliği geri al (Ctrl+Z)");
        applyButton=StudioUi.Button("Uygula",Apply,Tone.Primary,"check"); applyButton.Margin=new Padding(8,5,0,0); tips.SetToolTip(applyButton,"Taslağı doğrula ve kaydet (Ctrl+S)");
        foreach(var pill in new[] { cpuPill,gpuPill,ramPill }) pill.Size=new Size(116,46);
        header.Controls.Add(brand,0,0); header.Controls.Add(linkState,1,0);
        header.Controls.Add(cpuPill,3,0); header.Controls.Add(gpuPill,4,0); header.Controls.Add(ramPill,5,0);
        header.Controls.Add(broomButton,6,0); header.Controls.Add(undoButton,7,0); header.Controls.Add(applyButton,8,0);
        return header;
    }
    private Control BuildBanner() {
        var row=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=3,RowCount=1,Margin=Padding.Empty };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100)); row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bannerText.AutoSize=false; bannerText.Dock=DockStyle.Fill; bannerText.TextAlign=ContentAlignment.MiddleLeft; bannerText.AutoEllipsis=true;
        row.Controls.Add(bannerText,0,0); row.Controls.Add(StudioUi.Button("Güncel sürümü yükle",ReloadFromStore,Tone.Danger),1,0); row.Controls.Add(StudioUi.Button("Taslağı koru",HideBanner,Tone.Ghost),2,0);
        banner.Controls.Add(row); return banner;
    }
    private void ShowBanner(string text) { bannerText.Text=text; tips.SetToolTip(bannerText,text); bannerRow.Height=54; banner.Visible=true; }
    private void HideBanner() { bannerRow.Height=0; banner.Visible=false; }
    private Control BuildSidebar() {
        var side=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,BackColor=StudioUi.Rail,Padding=new Padding(12,18,12,14),Margin=Padding.Empty };
        side.RowStyles.Add(new RowStyle(SizeType.AutoSize)); side.RowStyles.Add(new RowStyle(SizeType.Percent,100)); side.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var foot=new FlowLayoutPanel { FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoSize=true,Margin=Padding.Empty };
        var note=StudioUi.Label("Pencereyi kapatınca tepside çalışmaya devam eder.",StudioUi.Small); note.MaximumSize=new Size(160,0);
        foot.Controls.Add(note); foot.Controls.Add(StudioUi.Label($"Omnex Deck {Version}",StudioUi.Small,StudioUi.Dim)); foot.Controls.Add(StudioUi.Button("Çıkış",ExitApp,Tone.Ghost));
        side.Controls.Add(nav,0,0); side.Controls.Add(foot,0,2); return side;
    }
    private void AddSection(string title,string glyph,Control page,Control host) {
        int index=sections.Count;
        var button=StudioUi.Button(title,()=>ShowSection(index),Tone.Ghost,glyph); button.AutoSize=false; button.Size=new Size(164,44); button.LeftAligned=true; button.Margin=new Padding(0,0,0,6);
        nav.Controls.Add(button); page.Dock=DockStyle.Fill; page.Visible=false; host.Controls.Add(page); sections.Add((button,page));
    }
    private void ShowSection(int index) {
        for(int i=0;i<sections.Count;i++) { sections[i].Page.Visible=i==index; sections[i].Button.Selected=i==index; sections[i].Button.Invalidate(); }
        if(index==1) RefreshSystem(); else if(index==2) RefreshAudio(true);
    }
    private Control BuildStatusBar() {
        var bar=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,BackColor=StudioUi.Rail,Padding=new Padding(18,0,18,0),Margin=Padding.Empty };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100)); bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        status.AutoSize=false; status.Dock=DockStyle.Fill; status.TextAlign=ContentAlignment.MiddleLeft; status.AutoEllipsis=true; status.Margin=Padding.Empty;
        draftState.Anchor=AnchorStyles.Right; draftState.Margin=new Padding(12,7,0,0);
        bar.Controls.Add(status,0,0); bar.Controls.Add(draftState,1,0); return bar;
    }
    private void UpdateHeader() {
        var s=sensors.Latest; bool fresh=(DateTimeOffset.UtcNow-s.SampledAt).TotalSeconds is >=0 and <=10;
        var visible=fresh?s.Sensors.Where(x=>!new[] { "resolution","limit","threshold" }.Any(w=>x.Name.Contains(w,StringComparison.OrdinalIgnoreCase))).ToArray():Array.Empty<Reading>();
        float? Temp(string kind)=>PrimaryTemperature.Select(kind,visible.Where(x=>x.Kind.StartsWith(kind,StringComparison.Ordinal)&&x.Unit=="°C").Select(x=>(x.Name,x.Value)));
        var gpu=visible.Where(x=>x.Kind.StartsWith("Gpu",StringComparison.Ordinal)&&x.Unit=="%"&&x.Name is "GPU Core" or "GPU Total" or "D3D 3D").Select(x=>x.Value).Max();
        cpuPill.Set(fresh?s.CpuLoad:null,Temp("Cpu")); gpuPill.Set(gpu,Temp("Gpu")); ramPill.Set(fresh?s.MemoryLoad:null,null);
        string F(float? v)=>v is { } x&&float.IsFinite(x)?$"{x:0}%":"—";
        var rail=fresh?$"CPU {F(s.CpuLoad)}   GPU {F(gpu)}   RAM {F(s.MemoryLoad)}":"Telemetri bekleniyor";
        if(rail!=railText) { railText=rail; canvas.Rail=rail; canvas.Invalidate(); }
    }

    // ================= workspace draft =================
    private ProfileDefinition? CurrentProfile=>draft.Profiles.FirstOrDefault(p=>p.Id==draft.SelectedProfileId)??draft.Profiles.FirstOrDefault();
    private PageDefinition? CurrentPage=>CurrentProfile?.Pages.FirstOrDefault(p=>p.Id==pageId)??CurrentProfile?.Pages.FirstOrDefault();
    private TileDefinition? CurrentTile=>CurrentPage?.Tiles.FirstOrDefault(t=>t.Id==tileId);
    private static string Json(WorkspaceDocument d)=>JsonSerializer.Serialize(d,WorkspaceJson.OptionsNoIndent);
    private bool Edited=>Json(draft)!=savedJson;

    private void LoadDocument(WorkspaceDocument doc) {
        // revision 0 with no profiles: phone import still pending. Show a default draft without persisting it.
        unsavedDefault=doc.Revision==0&&doc.Profiles.Count==0;
        draft=unsavedDefault?WorkspaceDocument.CreateDefault():doc;
        baseRevision=doc.Revision; savedJson=Json(draft); undo.Clear(); HideBanner(); RefreshAll();
    }
    private void RefreshAll() {
        refreshing=true;
        try {
            var profile=CurrentProfile; var page=CurrentPage; pageId=page?.Id; if(CurrentTile is null) tileId=null;
            FillList(profileList,draft.Profiles.Select(p=>new Entry(p.Id,p.Name,$"{p.Pages.Count} sayfa")),profile?.Id);
            FillList(pageList,(profile?.Pages??[]).Select(p=>new Entry(p.Id,p.Name,$"{p.Tiles.Count}/18 tuş")),page?.Id);
            canvasTitle.Text=profile is null||page is null?"":$"{profile.Name}  ›  {page.Name}"+(page.AutoApps.Count==0?"":$"   ·   otomatik: {string.Join(", ",page.AutoApps.Select(a=>a[..^4]))}");
            autoButton.Text=page is null||page.AutoApps.Count==0?"Otomatik geçiş…":$"Otomatik geçiş · {page.AutoApps.Count}"; autoButton.Enabled=page is not null;
            canvas.Footer=profile is null||page is null?"":$"{profile.Name}  ·  {page.Name}  ({profile.Pages.IndexOf(page)+1}/{profile.Pages.Count})";
            canvas.Present(page,tileId); inspector.Bind(CurrentTile);
            var edited=Edited;
            applyButton.Enabled=edited||unsavedDefault; undoButton.Enabled=undo.Count>0;
            draftState.Text=edited?"● Uygulanmamış değişiklikler":unsavedDefault?"Varsayılan taslak · henüz kaydedilmedi":$"Kaydedildi · sürüm {baseRevision}";
            draftState.ForeColor=edited?StudioUi.Amber:unsavedDefault?StudioUi.Muted:HostTheme.Mint;
            Text=edited?"Omnex Deck Studio •":"Omnex Deck Studio";
        } finally { refreshing=false; }
    }
    private static void FillList(ListBox list,IEnumerable<Entry> items,string? selected) {
        list.BeginUpdate();
        try { list.Items.Clear(); foreach(var e in items) { int i=list.Items.Add(e); if(e.Id==selected) list.SelectedIndex=i; } } finally { list.EndUpdate(); }
    }
    /// <summary>Single entry point for draft edits: snapshot for undo, apply, check geometry, roll back on failure.</summary>
    private bool Mutate(string what,Action change) {
        var before=WorkspaceJson.Clone(draft); var (page,tile)=(pageId,tileId);
        try { change(); CheckGeometry(); }
        catch(Exception ex) when(ex is ArgumentException or InvalidOperationException) { draft=before; pageId=page; tileId=tile; RefreshAll(); Status(ex.Message,true); return false; }
        undo.Add((before,page,tile)); if(undo.Count>100) undo.RemoveAt(0);
        RefreshAll(); Status(what+" · Kaydetmek için Uygula."); return true;
    }
    private void CheckGeometry() {
        foreach(var page in draft.Profiles.SelectMany(p=>p.Pages)) foreach(var t in page.Tiles)
            if(!DeckCanvas.Fits(page,t.Id,t.Column,t.Row,t.Width,t.Height)) throw new ArgumentException("Bu değişiklik için yer yok: tuş sayfa dışına taşıyor veya başka bir tuşla çakışıyor.");
    }
    private void Undo() {
        inspector.CommitPending();
        if(undo.Count==0) { Status("Geri alınacak değişiklik yok."); return; }
        var last=undo[^1]; undo.RemoveAt(undo.Count-1); draft=last.Doc; pageId=last.Page; tileId=last.Tile; RefreshAll(); Status("Son değişiklik geri alındı.");
    }
    private bool ValidateDraft(string title) {
        try { WorkspaceRules.Validate(WorkspaceJson.Clone(draft)); return true; }
        catch(ArgumentException ex) { Status(title+": "+ex.Message,true); StudioUi.Notice(this,title,ex.Message+"\n\nSorunu düzeltip tekrar deneyin; taslağınız korunuyor."); return false; }
    }
    private void Apply() {
        inspector.CommitPending();
        if(!(Edited||unsavedDefault)) { Status("Kaydedilecek değişiklik yok."); return; }
        if(!ValidateDraft("Taslak uygulanamadı")) return;
        try {
            var saved=studio.Save(WorkspaceJson.Clone(draft),baseRevision);
            LoadDocument(saved); // keeps the current page/tile selection when still present
            Status(studio.Store.BackupWarning??$"Uygulandı · sürüm {saved.Revision}. Telefon bir sonraki eşitlemede alır.",studio.Store.BackupWarning is not null);
        } catch(WorkspaceConflictException) {
            var current=studio.Store.Read();
            ShowBanner($"Profil başka bir yerde değişti (sürüm {current.Revision}). Taslağınız kaydedilmedi ve korunuyor.");
            Status("Kaydedilmedi: profil başka bir cihazda değişti. Otomatik yeniden deneme yapılmadı.",true);
            var choice=StudioUi.Dialog(this,"Profil başka yerde değişti","Telefon veya başka bir düzenleyici profili sizden önce kaydetti. Taslağınız kaydedilmedi ve hiçbir şey otomatik yeniden denenmeyecek.\n\nTaslağı koruyabilirsiniz (gerekirse “Yedeği dışa aktar” ile saklayın, güncel sürümü yükleyin, sonra “Yedekten geri yükle” ile taslağa geri getirin) ya da güncel sürümü yükleyip taslağı bırakabilirsiniz.",
                null,"Taslağı koru",null,("Güncel sürümü yükle",Tone.Danger));
            if(choice==1) { LoadDocument(studio.Store.Read()); Status($"Güncel sürüm yüklendi (sürüm {baseRevision}). Taslak bırakıldı."); }
        } catch(Exception ex) when(ex is ArgumentException or IOException or UnauthorizedAccessException or InvalidOperationException) { Status("Kaydedilemedi: "+ex.Message,true); }
    }
    private void OnStoreChanged() { // raised on the saving thread (phone request or our own Apply)
        if(closing||IsDisposed||!IsHandleCreated) return;
        try { BeginInvoke(new Action(ExternalChange)); } catch(InvalidOperationException) { }
    }
    private void ExternalChange() {
        if(closing||IsDisposed) return;
        var current=studio.Store.Read();
        if(current.Revision==baseRevision) return; // our own save, or nothing new
        lastExternal=DateTimeOffset.Now; lastExternalRevision=current.Revision; UpdateEvidence();
        if(!Edited) { LoadDocument(current); Status($"Profil başka bir cihazdan güncellendi; sürüm {current.Revision} yüklendi."); return; }
        ShowBanner($"Profil telefondan veya başka bir düzenleyiciden değişti (sürüm {current.Revision}). Taslağınızın üzerine yazılmadı.");
    }
    private void ReloadFromStore() {
        if(Edited&&!HostTheme.Confirm(this,"Güncel sürüm yüklensin mi?","Taslaktaki uygulanmamış değişiklikler silinir ve kayıtlı güncel profil yüklenir. İsterseniz önce “Yedeği dışa aktar” ile taslağı saklayın.","Taslağı sil ve yükle")) return;
        LoadDocument(studio.Store.Read()); Status($"Güncel sürüm yüklendi (sürüm {baseRevision}).");
    }

    // ================= editor =================
    private ListBox StyledList(string name) {
        var list=new ListBox { DrawMode=DrawMode.OwnerDrawFixed,ItemHeight=38,BorderStyle=BorderStyle.None,BackColor=StudioUi.Bg,ForeColor=StudioUi.Text,Dock=DockStyle.Fill,IntegralHeight=false,AccessibleName=name,Margin=new Padding(0,0,0,4) };
        list.DrawItem+=(_,e)=>{
            if(e.Index<0||e.Index>=list.Items.Count||list.Items[e.Index] is not Entry item) return;
            var g=e.Graphics; g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias; bool selected=(e.State&DrawItemState.Selected)!=0;
            using(var back=new SolidBrush(list.BackColor)) g.FillRectangle(back,e.Bounds);
            var r=new RectangleF(e.Bounds.X+1,e.Bounds.Y+2,e.Bounds.Width-3,e.Bounds.Height-4);
            StudioUi.Fill(g,r,8,selected?StudioUi.Raised:StudioUi.Surface);
            if(selected) StudioUi.Fill(g,new RectangleF(r.X+4,r.Y+9,3,r.Height-18),1.5f,HostTheme.Mint);
            if((e.State&DrawItemState.Focus)!=0&&list.Focused) StudioUi.Stroke(g,RectangleF.Inflate(r,-1,-1),7,HostTheme.Mint,1f,true);
            const TextFormatFlags flags=TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix;
            var detailWidth=TextRenderer.MeasureText(item.Detail,StudioUi.Small).Width;
            TextRenderer.DrawText(g,item.Name,selected?StudioUi.Strong:StudioUi.Body,new Rectangle((int)r.X+14,(int)r.Y,(int)r.Width-detailWidth-24,(int)r.Height),Color.White,flags|TextFormatFlags.Left);
            TextRenderer.DrawText(g,item.Detail,StudioUi.Small,new Rectangle((int)r.X,(int)r.Y,(int)r.Width-10,(int)r.Height),StudioUi.Dim,flags|TextFormatFlags.Right);
        };
        return list;
    }
    private FlowLayoutPanel ToolRow(params (string Glyph,string Name,Action Click,Tone Tone)[] items) {
        var row=new FlowLayoutPanel { AutoSize=true,WrapContents=false,Margin=new Padding(0,2,0,6) };
        foreach(var (glyph,name,click,tone) in items) { var b=StudioUi.IconButton(glyph,name,click,tips,tone); b.Margin=new Padding(0,0,6,0); row.Controls.Add(b); }
        return row;
    }
    private Control BuildEditor() {
        var grid=new TableLayoutPanel { ColumnCount=3,RowCount=1,Margin=Padding.Empty,Padding=Padding.Empty };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,228)); grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100)); grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,300));
        var left=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=1,RowCount=7,Padding=new Padding(16,10,8,12),Margin=Padding.Empty };
        foreach(var style in new[] { SizeType.AutoSize,SizeType.Percent,SizeType.AutoSize,SizeType.AutoSize,SizeType.Percent,SizeType.AutoSize,SizeType.AutoSize }) left.RowStyles.Add(new RowStyle(style,50));
        left.Controls.Add(StudioUi.Caps("PROFİLLER"),0,0); left.Controls.Add(profileList,0,1);
        left.Controls.Add(ToolRow(("plus","Yeni profil",AddProfile,Tone.Neutral),("edit","Profili yeniden adlandır",RenameProfile,Tone.Neutral),("copy","Profili çoğalt",DuplicateProfile,Tone.Neutral),("trash","Profili sil",DeleteProfile,Tone.Danger)),0,2);
        left.Controls.Add(StudioUi.Caps("SAYFALAR"),0,3); left.Controls.Add(pageList,0,4);
        var pageTools=new FlowLayoutPanel { FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoSize=true,Margin=Padding.Empty };
        pageTools.Controls.Add(ToolRow(("plus","Yeni sayfa",AddPage,Tone.Neutral),("edit","Sayfayı yeniden adlandır",RenamePage,Tone.Neutral),("copy","Sayfayı çoğalt",DuplicatePage,Tone.Neutral),("trash","Sayfayı sil",DeletePage,Tone.Danger)));
        autoButton=StudioUi.Button("Otomatik geçiş…",EditAutoApps,Tone.Ghost,"sequence"); autoButton.AutoSize=false; autoButton.Size=new Size(200,36); autoButton.LeftAligned=true; autoButton.Margin=new Padding(0,0,0,4);
        tips.SetToolTip(autoButton,"Bir uygulama Windows'ta öne gelince telefonun bu sayfayı açmasını sağlar.");
        pageTools.Controls.Add(autoButton); left.Controls.Add(pageTools,0,5);
        var tools=new FlowLayoutPanel { FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoSize=true,Margin=Padding.Empty };
        tools.Controls.Add(StudioUi.Caps("TASLAK"));
        foreach(var (text,glyph,click) in new (string,string,Action)[] { ("Doğrula","check",()=>{ if(ValidateDraft("Taslak geçerli değil")) Status("Taslak geçerli; Uygula ile kaydedebilirsiniz."); }),("Yedeği dışa aktar…","copy",ExportBackup),("Yedekten geri yükle…","undo",RestoreBackup) }) {
            var b=StudioUi.Button(text,click,Tone.Ghost,glyph); b.AutoSize=false; b.Size=new Size(200,36); b.LeftAligned=true; b.Margin=new Padding(0,0,0,4); tools.Controls.Add(b);
        }
        left.Controls.Add(tools,0,6);

        var center=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,Padding=new Padding(12,12,12,10),Margin=Padding.Empty };
        center.RowStyles.Add(new RowStyle(SizeType.AutoSize)); center.RowStyles.Add(new RowStyle(SizeType.Percent,100)); center.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var toolbar=new TableLayoutPanel { Dock=DockStyle.Fill,AutoSize=true,ColumnCount=2,Margin=Padding.Empty };
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100)); toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        canvasTitle.Anchor=AnchorStyles.Left; canvasTitle.AutoEllipsis=true;
        var tileButtons=new FlowLayoutPanel { AutoSize=true,WrapContents=false,Margin=Padding.Empty };
        tileButtons.Controls.Add(StudioUi.Button("Tuş ekle",AddTile,Tone.Primary,"plus")); tileButtons.Controls.Add(StudioUi.Button("Çoğalt",DuplicateTile,Tone.Neutral,"copy")); tileButtons.Controls.Add(StudioUi.Button("Sil",DeleteTile,Tone.Danger,"trash"));
        toolbar.Controls.Add(canvasTitle,0,0); toolbar.Controls.Add(tileButtons,1,0);
        var hint=StudioUi.Label("Sürükleyerek boş hücrelere taşıyın · Ok tuşları seçer, Ctrl+ok taşır, Delete siler · Boş hücreye çift tıklayınca tuş eklenir. Önizleme hiçbir eylemi çalıştırmaz.\n"+
            "Telefonda hızlı düzenleme: telefondan da ad, simge, renk, atama ve profil/sayfa seçimi değiştirilebilir. İki taraf aynı anda kaydederse hiçbiri sessizce üzerine yazmaz; yeniden yükleme sorulur.",StudioUi.Small);
        center.SizeChanged+=(_,_)=>hint.MaximumSize=new Size(Math.Max(200,center.ClientSize.Width-30),0);
        center.Controls.Add(toolbar,0,0); center.Controls.Add(canvas,0,1); center.Controls.Add(hint,0,2);
        grid.Controls.Add(left,0,0); grid.Controls.Add(center,1,0); grid.Controls.Add(inspector,2,0);

        profileList.SelectedIndexChanged+=(_,_)=>{
            if(refreshing||profileList.SelectedItem is not Entry e||e.Id==draft.SelectedProfileId) return;
            Mutate($"“{e.Name}” varsayılan profil olarak seçildi",()=>{ draft.SelectedProfileId=e.Id; pageId=null; tileId=null; });
        };
        pageList.SelectedIndexChanged+=(_,_)=>{ if(refreshing||pageList.SelectedItem is not Entry e||e.Id==pageId) return; pageId=e.Id; tileId=null; RefreshAll(); };
        canvas.ResolveImage=TileImage;
        canvas.IsUnavailable=t=>t.Action.Kind=="app"&&studio.Catalog.Items.Count>0&&studio.Catalog.Find(t.Action.Target) is null;
        canvas.SelectionChanged+=id=>{ tileId=id; inspector.Bind(CurrentTile); };
        canvas.MoveRequested+=MoveTile; canvas.AddRequested+=AddTileAt; canvas.DeleteRequested+=DeleteTile; canvas.Notice+=m=>Status(m,true);
        inspector.AppIcon=AppImage; inspector.LegacyIcon=icons.GetLegacy;
        inspector.Edit+=(id,what,change)=>{ if(refreshing||CurrentPage?.Tiles.FirstOrDefault(t=>t.Id==id) is not { } tile) return; Mutate(what,()=>change(tile)); };
        inspector.DuplicateRequested+=DuplicateTile; inspector.DeleteRequested+=DeleteTile; inspector.Status+=Status;
        return grid;
    }
    private Image? AppImage(string id)=>icons.Get("app:"+id,()=>studio.Catalog.IconFile(id));
    private Image? TileImage(TileDefinition t) {
        if(t.Icon.StartsWith("asset:",StringComparison.Ordinal)) { var id=t.Icon[6..]; return icons.Get("asset:"+id,()=>studio.Assets.FileFor(id)); }
        if(t.Icon is "auto" or "app") { if(t.Action.Kind=="app") return AppImage(t.Action.Target); if(t.Action.Kind=="legacyApp") return icons.GetLegacy(t.Action.Target); }
        return null;
    }
    private static string CopyName(string name)=>(name+" kopya").Length<=24?name+" kopya":name[..Math.Min(name.Length,18)].TrimEnd()+" kopya";
    private static void NewIds(PageDefinition page) { page.Id=WorkspaceDocument.NewId(); foreach(var t in page.Tiles) t.Id=WorkspaceDocument.NewId(); }
    private void AddProfile() {
        if(draft.Profiles.Count>=20) { Status("En fazla 20 profil olabilir.",true); return; }
        if(StudioUi.Prompt(this,"Yeni profil","Profil adı (en fazla 24 karakter). Varsayılan sayfa düzeniyle başlar.",$"Profil {draft.Profiles.Count+1}",24) is not { } name) return;
        var profile=new ProfileDefinition { Name=name,Pages=[PageDefinition.CreateDefault()] };
        Mutate("Profil eklendi",()=>{ draft.Profiles.Add(profile); draft.SelectedProfileId=profile.Id; pageId=null; tileId=null; });
    }
    private void RenameProfile() {
        if(CurrentProfile is not { } p||StudioUi.Prompt(this,"Profili yeniden adlandır","Yeni profil adı (en fazla 24 karakter).",p.Name,24) is not { } name||name==p.Name) return;
        Mutate("Profil yeniden adlandırıldı",()=>p.Name=name);
    }
    private void DuplicateProfile() {
        if(CurrentProfile is not { } source) return;
        if(draft.Profiles.Count>=20) { Status("En fazla 20 profil olabilir.",true); return; }
        var copy=WorkspaceJson.Clone(source); copy.Id=WorkspaceDocument.NewId(); copy.Name=CopyName(source.Name); foreach(var page in copy.Pages) NewIds(page);
        Mutate("Profil çoğaltıldı",()=>{ draft.Profiles.Insert(draft.Profiles.IndexOf(source)+1,copy); draft.SelectedProfileId=copy.Id; pageId=null; tileId=null; });
    }
    private void DeleteProfile() {
        if(CurrentProfile is not { } p) return;
        if(draft.Profiles.Count<=1) { Status("Son profil silinemez; en az bir profil gerekir.",true); return; }
        if(!HostTheme.Confirm(this,"Profil silinsin mi?",$"“{p.Name}” ve içindeki {p.Pages.Count} sayfa taslaktan kaldırılır. Uygula'ya basana kadar kayıtlı profil değişmez; Geri al ile dönebilirsiniz.","Profili sil")) return;
        Mutate("Profil silindi",()=>{ int i=draft.Profiles.IndexOf(p); draft.Profiles.RemoveAt(i); draft.SelectedProfileId=draft.Profiles[Math.Min(i,draft.Profiles.Count-1)].Id; pageId=null; tileId=null; });
    }
    private void AddPage() {
        if(CurrentProfile is not { } p) return;
        if(p.Pages.Count>=12) { Status("Bir profilde en fazla 12 sayfa olabilir.",true); return; }
        if(StudioUi.Prompt(this,"Yeni sayfa","Sayfa adı (en fazla 24 karakter). Boş bir 6×3 sayfa eklenir.",$"Sayfa {p.Pages.Count+1}",24) is not { } name) return;
        var page=new PageDefinition { Name=name };
        Mutate("Sayfa eklendi",()=>{ p.Pages.Add(page); pageId=page.Id; tileId=null; });
    }
    private void RenamePage() {
        if(CurrentPage is not { } page||StudioUi.Prompt(this,"Sayfayı yeniden adlandır","Yeni sayfa adı (en fazla 24 karakter).",page.Name,24) is not { } name||name==page.Name) return;
        Mutate("Sayfa yeniden adlandırıldı",()=>page.Name=name);
    }
    private void EditAutoApps() {
        if(CurrentProfile is not { } p||CurrentPage is not { } page||AutoSwitchEditor.Edit(this,p,page) is not { } apps) return;
        if(apps.SequenceEqual(page.AutoApps)) return;
        Mutate(apps.Count==0?"Otomatik geçiş kaldırıldı":"Otomatik geçiş güncellendi",()=>{
            foreach(var other in p.Pages.Where(x=>x!=page)) other.AutoApps.RemoveAll(apps.Contains);
            page.AutoApps=apps;
        });
    }
    private void DuplicatePage() {
        if(CurrentProfile is not { } p||CurrentPage is not { } source) return;
        if(p.Pages.Count>=12) { Status("Bir profilde en fazla 12 sayfa olabilir.",true); return; }
        var copy=WorkspaceJson.Clone(source); NewIds(copy); copy.Name=CopyName(source.Name); copy.AutoApps=[]; // one app opens one page
        Mutate("Sayfa çoğaltıldı",()=>{ p.Pages.Insert(p.Pages.IndexOf(source)+1,copy); pageId=copy.Id; tileId=null; });
    }
    private void DeletePage() {
        if(CurrentProfile is not { } p||CurrentPage is not { } page) return;
        if(p.Pages.Count<=1) { Status("Profilin son sayfası silinemez.",true); return; }
        if(!HostTheme.Confirm(this,"Sayfa silinsin mi?",$"“{page.Name}” ve içindeki {page.Tiles.Count} tuş taslaktan kaldırılır. Geri al ile dönebilirsiniz.","Sayfayı sil")) return;
        Mutate("Sayfa silindi",()=>{ int i=p.Pages.IndexOf(page); p.Pages.RemoveAt(i); pageId=p.Pages[Math.Min(i,p.Pages.Count-1)].Id; tileId=null; });
    }
    private static (int Col,int Row)? FindSpot(PageDefinition page,int w,int h) {
        for(int r=0;r<WorkspaceRules.Rows;r++) for(int c=0;c<WorkspaceRules.Columns;c++) if(DeckCanvas.Fits(page,null,c,r,w,h)) return (c,r);
        return null;
    }
    private void PageFull()=>StudioUi.Notice(this,"Sayfa dolu","6×3 ızgarada boş hücre kalmadı. Bir tuşu küçültün ya da silin veya yeni bir sayfa ekleyin.");
    private void AddTile() { if(CurrentPage is not { } page) return; if(page.Tiles.Count<18&&FindSpot(page,1,1) is { } spot) AddTileAt(spot.Col,spot.Row); else PageFull(); }
    private void AddTileAt(int c,int r) {
        if(CurrentPage is not { } page) return;
        if(page.Tiles.Count>=18||!DeckCanvas.Fits(page,null,c,r,1,1)) { Status("Bu hücre dolu.",true); return; }
        var tile=new TileDefinition { Column=c,Row=r };
        Mutate("Tuş eklendi",()=>{ page.Tiles.Add(tile); tileId=tile.Id; });
    }
    private void DuplicateTile() {
        if(CurrentPage is not { } page||CurrentTile is not { } source) return;
        int w=source.Width,h=source.Height; var spot=page.Tiles.Count<18?FindSpot(page,w,h):null;
        if(spot is null&&page.Tiles.Count<18) { spot=FindSpot(page,1,1); w=h=1; }
        if(spot is not { } s) { PageFull(); return; }
        var copy=WorkspaceJson.Clone(source); copy.Id=WorkspaceDocument.NewId(); copy.Column=s.Col; copy.Row=s.Row; copy.Width=w; copy.Height=h;
        Mutate("Tuş çoğaltıldı",()=>{ page.Tiles.Add(copy); tileId=copy.Id; });
    }
    private void DeleteTile() { if(CurrentPage is { } page&&CurrentTile is { } t) Mutate($"“{t.Label}” silindi",()=>{ page.Tiles.Remove(t); tileId=null; }); }
    private void MoveTile(string id,int c,int r) {
        if(CurrentPage is not { } page||page.Tiles.FirstOrDefault(x=>x.Id==id) is not { } t) return;
        if(!DeckCanvas.Fits(page,id,c,r,t.Width,t.Height)) { Status("Bu konuma taşınamaz: çakışma veya sayfa sınırı.",true); return; }
        Mutate("Tuş taşındı",()=>{ t.Column=c; t.Row=r; tileId=id; });
    }
    private void ExportBackup() {
        inspector.CommitPending();
        if(!ValidateDraft("Yedek oluşturulamadı")) return;
        using var dialog=new SaveFileDialog { Title="Deste yedeğini kaydet",Filter="Omnex Deck yedeği (*.omnexdeck)|*.omnexdeck",DefaultExt="omnexdeck",AddExtension=true,OverwritePrompt=true,FileName=$"OmnexDeck-{DateTime.Now:yyyyMMdd-HHmm}.omnexdeck" };
        if(dialog.ShowDialog(this)!=DialogResult.OK) return;
        try { studio.Assets.Export(dialog.FileName,WorkspaceJson.Clone(draft)); Status($"Taslak yedeklendi: {Path.GetFileName(dialog.FileName)} · eşleştirme bilgileri yedeğe dahil edilmez."); }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException) { Status("Yedek kaydedilemedi: "+ex.Message,true); }
    }
    private void RestoreBackup() {
        using var dialog=new OpenFileDialog { Title="Deste yedeğini aç",Filter="Omnex Deck yedeği (*.omnexdeck)|*.omnexdeck",CheckFileExists=true,RestoreDirectory=true };
        if(dialog.ShowDialog(this)!=DialogResult.OK) return;
        WorkspaceDocument restored;
        try { restored=studio.Assets.ReadBackup(dialog.FileName); } // validates document and asset integrity
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or JsonException or FormatException or OutOfMemoryException) {
            Status("Yedek okunamadı: "+ex.Message,true); StudioUi.Notice(this,"Yedek geri yüklenemedi",ex.Message); return;
        }
        if(!HostTheme.Confirm(this,"Taslak yedekle değiştirilsin mi?",$"Yedek doğrulandı: {restored.Profiles.Count} profil, {restored.Profiles.Sum(p=>p.Pages.Count)} sayfa. Yalnız taslak değişir; kaydetmek için Uygula'ya basmanız gerekir. Geri al ile dönebilirsiniz.","Taslağı değiştir")) return;
        Mutate("Yedek taslağa yüklendi",()=>{ restored.Revision=draft.Revision; draft=restored; pageId=null; tileId=null; });
    }

    // ================= system =================
    private Control BuildSystem() {
        var page=new TableLayoutPanel { ColumnCount=1,RowCount=5,Padding=new Padding(28,20,28,18),Margin=Padding.Empty };
        foreach(var (style,size) in new[] { (SizeType.AutoSize,0f),(SizeType.AutoSize,0f),(SizeType.Absolute,236f),(SizeType.AutoSize,0f),(SizeType.Percent,100f) }) page.RowStyles.Add(new RowStyle(style,size));
        var head=new FlowLayoutPanel { FlowDirection=FlowDirection.TopDown,AutoSize=true,WrapContents=false,Margin=Padding.Empty };
        head.Controls.Add(StudioUi.Label("Sistem",StudioUi.Heading,Color.White));
        head.Controls.Add(StudioUi.Label("Yalnız gerçek sensör örnekleri gösterilir; 10 saniyeden eski değerler “—” olur.",StudioUi.Body));
        if(elevated) head.Controls.Add(StudioUi.Label("Omnex yönetici olarak çalışıyor: eylemler kapalı. Normal kullanıcı olarak yeniden açın.",StudioUi.Strong,HostTheme.Coral));
        var actions=new FlowLayoutPanel { AutoSize=true,WrapContents=false,Margin=new Padding(0,8,0,0) };
        ramButton=StudioUi.Button("RAM temizle",()=>_=CleanMemory(),Tone.Primary,"broom"); actionControls.Add(ramButton);
        elevatedButton=StudioUi.Button("Yetkili sensör okuyucusunu aç…",()=>_=EnableElevated(),Tone.Neutral,"shield"); elevatedButton.Enabled=!elevated;
        tips.SetToolTip(elevatedButton,"Ayrı, salt okunur bir yardımcı süreç başlatır (UAC). Uygulama açmaz, komut çalıştırmaz.");
        actions.Controls.Add(ramButton); actions.Controls.Add(elevatedButton);
        var filters=new FlowLayoutPanel { AutoSize=true,WrapContents=false,Margin=new Padding(0,0,0,8) };
        sensorFilter.Items.AddRange(["Tümü","İşlemci (CPU)","Ekran kartı (GPU)","Bellek","Diğer"]); sensorFilter.SelectedIndex=0; sensorFilter.Width=180; sensorFilter.AccessibleName="Sensör grubu";
        sensorSearch.Width=220; sensorSearch.AccessibleName="Sensör ara"; sensorSearch.Margin=new Padding(10,0,0,0);
        sensorStatus.Margin=new Padding(14,4,0,0);
        filters.Controls.Add(sensorFilter); filters.Controls.Add(sensorSearch); filters.Controls.Add(sensorStatus);
        sensorFilter.SelectedIndexChanged+=(_,_)=>RefreshSystem(); sensorSearch.TextChanged+=(_,_)=>RefreshSystem();
        sensorView.Columns.Add("Sensör",320); sensorView.Columns.Add("Değer",140); sensorView.Columns.Add("Donanım",300);
        sensorView.DrawColumnHeader+=(_,e)=>{
            using(var back=new SolidBrush(StudioUi.Raised)) e.Graphics.FillRectangle(back,e.Bounds);
            TextRenderer.DrawText(e.Graphics,e.Header?.Text,StudioUi.Strong,Rectangle.Inflate(e.Bounds,-8,0),StudioUi.Muted,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
        };
        sensorView.DrawItem+=(_,e)=>e.DrawDefault=true; sensorView.DrawSubItem+=(_,e)=>e.DrawDefault=true;
        sensorView.Resize+=(_,_)=>{ int w=sensorView.ClientSize.Width; if(w>200) { sensorView.Columns[0].Width=w*44/100; sensorView.Columns[1].Width=w*18/100; sensorView.Columns[2].Width=w-w*44/100-w*18/100-4; } };
        page.Controls.Add(head,0,0); page.Controls.Add(actions,0,1); page.Controls.Add(chart,0,2); page.Controls.Add(filters,0,3); page.Controls.Add(sensorView,0,4);
        return page;
    }
    private static string GroupOf(Reading r)=>r.Kind.StartsWith("Cpu",StringComparison.Ordinal)?"İşlemci (CPU)":r.Kind.StartsWith("Gpu",StringComparison.Ordinal)?"Ekran kartı (GPU)":r.Kind.Contains("Memory",StringComparison.OrdinalIgnoreCase)?"Bellek":"Diğer";
    private void RefreshSystem() {
        chart.SetPoints(studio.Snapshot().History);
        var s=sensors.Latest; bool fresh=(DateTimeOffset.UtcNow-s.SampledAt).TotalSeconds is >=0 and <=10;
        sensorStatus.Text=!fresh?"Güncel sensör verisi yok; eski değerler gizlendi.":(s.Warning??$"Canlı · son örnek {s.SampledAt.ToLocalTime():HH:mm:ss}")+(sensors.ElevatedReader?" · yetkili okuyucu etkin":"");
        sensorStatus.ForeColor=fresh&&s.Warning is null?HostTheme.Mint:StudioUi.Amber;
        elevatedButton.Text=sensors.ElevatedReader?"Yetkili okuyucu çalışıyor":"Yetkili sensör okuyucusunu aç…";
        elevatedButton.Enabled=!elevated&&!enablingElevated&&!sensors.ElevatedReader;
        var group=sensorFilter.SelectedIndex>0?sensorFilter.SelectedItem as string:null; var query=sensorSearch.Text.Trim();
        string[] order=["İşlemci (CPU)","Ekran kartı (GPU)","Bellek","Diğer"];
        var rows=s.Sensors.Where(x=>!new[] { "resolution","limit","threshold" }.Any(w=>x.Name.Contains(w,StringComparison.OrdinalIgnoreCase)))
            .Where(x=>group is null||GroupOf(x)==group)
            .Where(x=>query.Length==0||x.Name.Contains(query,StringComparison.CurrentCultureIgnoreCase)||x.Hardware.Contains(query,StringComparison.CurrentCultureIgnoreCase))
            .OrderBy(x=>Array.IndexOf(order,GroupOf(x))).ThenBy(x=>x.Hardware).ThenBy(x=>x.Name).ToArray();
        var top=sensorView.TopItem?.Index??0; var selectedId=sensorView.SelectedItems.Count>0?sensorView.SelectedItems[0].Name:null;
        sensorView.BeginUpdate();
        try {
            sensorView.Items.Clear(); sensorView.Groups.Clear(); var groups=new Dictionary<string,ListViewGroup>();
            foreach(var r in rows) {
                var name=GroupOf(r); if(!groups.TryGetValue(name,out var g)) { g=new ListViewGroup(name,name); sensorView.Groups.Add(g); groups[name]=g; }
                var value=fresh&&r.Value is { } v&&float.IsFinite(v)&&!(r.Unit=="°C"&&v<=0)?$"{v:0.#} {r.Unit}":"—";
                sensorView.Items.Add(new ListViewItem(new[] { r.Name,value,r.Hardware },g) { Name=r.Id,Selected=r.Id==selectedId });
            }
            if(sensorView.Items.Count==0) sensorView.Items.Add(new ListViewItem(new[] { s.Sensors.Length==0?"Sensör verisi yok":"Bu filtrede sensör yok","—","" }));
            if(top>0&&top<sensorView.Items.Count) try { sensorView.TopItem=sensorView.Items[top]; } catch(InvalidOperationException) { }
        } finally { sensorView.EndUpdate(); }
    }
    private async Task EnableElevated(bool automatic=false) {
        if(closing||elevated||enablingElevated||sensors.ElevatedReader) return;
        if(!automatic&&!HostTheme.Confirm(this,"Yetkili sensör okuyucusu açılsın mı?","Bazı sıcaklık sensörleri yönetici izni gerektirir; Windows UAC onayı istenecek. Ayrı bir süreç yalnız sensör değerlerini okur, uygulama açmaz ve komut çalıştırmaz. Studio ve tuş eylemleri normal yetkide kalır.","UAC ile başlat")) return;
        enablingElevated=true; elevatedButton.Enabled=false; Status("Windows izin penceresi bekleniyor…");
        try { await sensors.EnableElevatedAsync(); Status(sensors.ElevatedReader?"Yetkili sensör okuyucusu çalışıyor.":"Okuyucu başlatıldı; veri bekleniyor."); }
        catch(Exception ex) { Status("Yetkili okuyucu açılamadı: "+ex.Message,true); }
        finally { enablingElevated=false; if(!IsDisposed) RefreshSystem(); }
    }
    private async Task CleanMemory() {
        if(elevated) { Status("Yönetici olarak çalışırken RAM temizliği kapalı.",true); return; }
        if(cleaning) return;
        cleaning=true; ramButton.Enabled=broomButton.Enabled=false; Status("RAM temizleniyor… uygulamalar kapatılmaz.");
        try {
            var result=await studio.Executor.ExecuteAsync(new ActionDefinition { Kind="memoryClean" });
            lastClean=DateTimeOffset.UtcNow; Status(result.Message);
            if(result.Result is MemoryCleanResult m) ShowCleanResult(m);
        } catch(ActionBusyException ex) {
            var wait=30-(DateTimeOffset.UtcNow-lastClean).TotalSeconds;
            Status(wait>0?$"RAM temizliği bekleme süresinde; yaklaşık {Math.Ceiling(wait)} sn sonra tekrar deneyin.":ex.Message+" (Her RAM temizliğinden sonra 30 sn bekleme uygulanır; telefondan başlatılmış olabilir.)",true);
        } catch(Exception ex) { lastClean=DateTimeOffset.UtcNow; Status("RAM temizliği başarısız: "+ex.Message,true); }
        finally { cleaning=false; if(!IsDisposed) ramButton.Enabled=broomButton.Enabled=!elevated; }
    }
    private void ShowCleanResult(MemoryCleanResult m) {
        static string Gb(long b)=>$"{b/1073741824.0:0.00} GB";
        long delta=m.BeforeUsedBytes-m.AfterUsedBytes;
        var grid=new TableLayoutPanel { AutoSize=true,ColumnCount=2,Margin=new Padding(0,4,0,0) };
        foreach(var (k,v) in new[] { ("Önce kullanılan",Gb(m.BeforeUsedBytes)),("Sonra kullanılan",Gb(m.AfterUsedBytes)),(delta>=0?"Boşalan":"Artış",$"{Math.Abs(delta)/1048576.0:0} MB"),("Küçültülen işlem",m.TrimmedProcesses.ToString()),("Atlanan işlem",m.SkippedProcesses.ToString()) }) {
            grid.Controls.Add(StudioUi.Label(k,StudioUi.Body).Pad(new Padding(0,2,24,2))); grid.Controls.Add(StudioUi.Label(v,StudioUi.Strong,Color.White).Pad(new Padding(0,2,0,2)));
        }
        StudioUi.Notice(this,"RAM temizliği tamamlandı","Ölçülen fiziksel bellek kullanımı aşağıdadır. Hiçbir uygulama kapatılmadı; Windows sayfaları hemen geri yükleyebilir ve kullanım yeniden artabilir. Sonraki temizlik için 30 sn bekleme süresi vardır.",grid);
    }

    // ================= audio & media =================
    private static CheckBox Toggle(string text)=>new() { Text=text,AutoSize=true,ForeColor=StudioUi.Text,BackColor=Color.Transparent,Font=StudioUi.Body,Margin=new Padding(0,6,0,4) };
    private Control BuildAudio() {
        var page=new TableLayoutPanel { ColumnCount=2,RowCount=3,Padding=new Padding(28,20,28,18),Margin=Padding.Empty };
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50)); page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
        page.RowStyles.Add(new RowStyle(SizeType.AutoSize)); page.RowStyles.Add(new RowStyle(SizeType.Absolute,350)); page.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        var head=new FlowLayoutPanel { FlowDirection=FlowDirection.TopDown,AutoSize=true,WrapContents=false,Margin=new Padding(0,0,0,10) };
        head.Controls.Add(StudioUi.Label("Ses ve medya",StudioUi.Heading,Color.White));
        head.Controls.Add(StudioUi.Label("Gerçek durum Windows'tan 2 sn'de bir okunur; bilinmeyen durumlar devre dışı görünür. Liste yenilenirken hiçbir aygıt değiştirilmez.",StudioUi.Body));
        if(elevated) head.Controls.Add(StudioUi.Label("Omnex yönetici olarak çalışıyor: ses ve medya eylemleri kapalı.",StudioUi.Strong,HostTheme.Coral));
        page.Controls.Add(head,0,0); page.SetColumnSpan(head,2);
        var output=new Card { Dock=DockStyle.Fill,AutoSize=false,Margin=new Padding(0,0,10,0) };
        output.Controls.Add(StudioUi.Caps("ÇIKIŞ SESİ").Pad(new Padding(0,0,0,6)));
        var level=new FlowLayoutPanel { AutoSize=true,WrapContents=false,Margin=Padding.Empty };
        volumeValue.Margin=new Padding(10,0,0,0); level.Controls.Add(volume); level.Controls.Add(volumeValue); output.Controls.Add(level);
        output.Controls.Add(muteBox); output.Controls.Add(micBox);
        output.Controls.Add(StudioUi.Caps("ÇIKIŞ AYGITI"));
        outputBox.Width=330; outputBox.FormattingEnabled=true; outputBox.AccessibleName="Çıkış aygıtı"; outputBox.Margin=new Padding(0,0,0,8);
        outputBox.Format+=(_,e)=>{ if(e.ListItem is AudioDevice d) e.Value=d.IsDefault?d.Name+"  (varsayılan)":d.Name; };
        outputApply=StudioUi.Button("Çıkışı uygula",()=>_=ApplyOutput(),Tone.Primary,"check");
        audioStatus.MaximumSize=new Size(380,0);
        output.Controls.Add(outputBox); output.Controls.Add(outputApply); output.Controls.Add(audioStatus);
        var media=new Card { Dock=DockStyle.Fill,AutoSize=false,Margin=new Padding(10,0,0,0) };
        media.Controls.Add(StudioUi.Caps("ŞİMDİ ÇALAN").Pad(new Padding(0,0,0,6)));
        foreach(var l in new[] { mediaTitle,mediaArtist,mediaState }) { l.MaximumSize=new Size(380,0); media.Controls.Add(l); }
        var transport=new FlowLayoutPanel { AutoSize=true,WrapContents=false,Margin=new Padding(0,14,0,0) };
        var previous=StudioUi.IconButton("previous","Önceki parça",()=>_=SendAudio("media",new SystemActionRequest { Command="previous" }),tips);
        playButton=StudioUi.IconButton("play","Oynat / Duraklat",()=>_=SendAudio("media",new SystemActionRequest { Command="playPause" }),tips,Tone.Primary);
        var next=StudioUi.IconButton("next","Sonraki parça",()=>_=SendAudio("media",new SystemActionRequest { Command="next" }),tips);
        foreach(var b in new[] { previous,playButton,next }) { b.Size=new Size(52,44); b.Margin=new Padding(0,0,10,0); transport.Controls.Add(b); }
        media.Controls.Add(transport);
        page.Controls.Add(output,0,1); page.Controls.Add(media,1,1);
        actionControls.AddRange([volume,muteBox,micBox,outputBox,outputApply,previous,playButton,next]);
        var spotifyCard=BuildSpotifyCard(); page.Controls.Add(spotifyCard,0,2); page.SetColumnSpan(spotifyCard,2);

        volume.Scroll+=(_,_)=>volumeValue.Text=$"{volume.Value}%";
        volume.MouseDown+=(_,_)=>sliderHeld=true;
        volume.MouseUp+=(_,_)=>{ sliderHeld=false; _=SendAudio("volume",new SystemActionRequest { Value=volume.Value }); };
        volume.KeyUp+=(_,e)=>{ if(e.KeyCode is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.PageUp or Keys.PageDown or Keys.Home or Keys.End) _=SendAudio("volume",new SystemActionRequest { Value=volume.Value }); };
        muteBox.CheckedChanged+=(_,_)=>{ if(!audioBinding) _=SendAudio("mute",new SystemActionRequest { Enabled=muteBox.Checked }); };
        micBox.CheckedChanged+=(_,_)=>{ if(!audioBinding) _=SendAudio("microphone",new SystemActionRequest { Enabled=micBox.Checked }); };
        return page;
    }
    // ================= spotify =================
    private readonly TextBox spotifyClient=StudioUi.Input("Client ID (32 karakter)");
    private readonly Label spotifyState=StudioUi.Label("",StudioUi.Body);
    private StudioButton spotifyConnect=null!, spotifyDisconnect=null!;
    private CancellationTokenSource? spotifyLogin;
    private Control BuildSpotifyCard() {
        var card=new Card { Dock=DockStyle.Fill,AutoSize=false,Margin=new Padding(0,20,0,0) };
        card.Controls.Add(StudioUi.Caps("SPOTIFY").Pad(new Padding(0,0,0,6)));
        var help=StudioUi.Label($"Telefonda çalma listeleri, son çalınanlar ve dokunarak çalma için. developer.spotify.com/dashboard'da bir uygulama oluşturun, Redirect URI olarak {SpotifyRules.RedirectUri} girin ve Client ID'yi buraya yapıştırın. Client secret gerekmez. Giriş sırasında yalnız bu bilgisayarda kısa süreli bir dinleyici açılır; erişim anahtarı Windows'ta şifreli saklanır, telefona gönderilmez.",StudioUi.Body);
        help.MaximumSize=new Size(820,0); card.Controls.Add(help);
        var row=new FlowLayoutPanel { AutoSize=true,WrapContents=false,Margin=new Padding(0,6,0,6) };
        spotifyClient.Width=330; spotifyClient.MaxLength=32; spotifyClient.Margin=new Padding(0,5,10,0); spotifyClient.AccessibleName="Spotify Client ID";
        spotifyClient.Text=studio.Spotify.Store.ClientId??"";
        spotifyConnect=StudioUi.Button("Spotify'a bağlan",()=>_=ConnectSpotify(),Tone.Primary,"link");
        spotifyDisconnect=StudioUi.Button("Bağlantıyı kes",DisconnectSpotify,Tone.Danger,"trash");
        row.Controls.Add(spotifyClient); row.Controls.Add(spotifyConnect); row.Controls.Add(spotifyDisconnect); card.Controls.Add(row);
        spotifyState.MaximumSize=new Size(820,0); card.Controls.Add(spotifyState);
        RefreshSpotify(null);
        return card;
    }
    private void RefreshSpotify(string? message,bool error=false) {
        var connected=studio.Spotify.Connected; var busy=spotifyLogin is not null;
        spotifyConnect.Text=busy?"Tarayıcıda giriş bekleniyor…":connected?"Yeniden bağlan":"Spotify'a bağlan";
        spotifyConnect.Enabled=!busy; spotifyDisconnect.Enabled=connected&&!busy; spotifyClient.Enabled=!busy;
        spotifyState.ForeColor=error?HostTheme.Coral:connected?HostTheme.Mint:StudioUi.Muted;
        spotifyState.Text=message??(connected?"● Bağlı · telefonda alt bardaki Spotify düğmesinden açılır.":"Bağlı değil.");
    }
    private async Task ConnectSpotify() {
        var id=spotifyClient.Text.Trim();
        if(!SpotifyRules.IsClientId(id)) { RefreshSpotify("Client ID 32 karakterlik bir kimlik olmalı (Dashboard › uygulamanız › Settings).",true); return; }
        spotifyLogin=new CancellationTokenSource(); RefreshSpotify("Tarayıcıda Spotify girişini tamamlayın (3 dakika içinde).");
        try { await SpotifyLogin.Run(studio.Spotify,id,spotifyLogin.Token); spotifyLogin.Dispose(); spotifyLogin=null; RefreshSpotify(null); Status("Spotify bağlandı."); }
        catch(Exception ex) when(ex is SpotifyException or HttpRequestException or TaskCanceledException or OperationCanceledException) {
            spotifyLogin?.Dispose(); spotifyLogin=null; if(IsDisposed) return;
            RefreshSpotify(ex is SpotifyException?ex.Message:"Spotify'a ulaşılamadı; internet bağlantısını kontrol edin.",true);
        }
    }
    private void DisconnectSpotify() {
        if(!HostTheme.Confirm(this,"Spotify bağlantısı kesilsin mi?","Bu bilgisayardaki Spotify erişim anahtarı silinir. Telefondaki Spotify paneli yeniden bağlanana kadar çalışmaz. Spotify hesabınızdan uygulama erişimini ayrıca spotify.com › Hesap › Uygulamalar'dan kaldırabilirsiniz.","Bağlantıyı kes")) return;
        studio.Spotify.Disconnect(); RefreshSpotify("Bağlantı kesildi; erişim anahtarı silindi.");
    }
    private async Task ApplyOutput() {
        if(outputBox.SelectedItem is not AudioDevice device) { Status("Önce bir çıkış aygıtı seçin.",true); return; }
        if(device.IsDefault) { Status($"“{device.Name}” zaten varsayılan çıkış."); return; }
        await SendAudio("output",new SystemActionRequest { DeviceId=device.Id });
    }
    private async Task SendAudio(string action,SystemActionRequest request) {
        if(elevated) { Status("Yönetici olarak çalışırken ses eylemleri kapalı.",true); return; }
        if(audioBusy) { Status("Önceki ses komutu sürüyor.",true); RefreshAudio(true); return; }
        audioBusy=true;
        try {
            var result=await Task.Run(()=>studio.SystemAction(action,request));
            audioHoldUntil=DateTimeOffset.UtcNow.AddSeconds(2.5); // let the 2 s poll catch up instead of flashing the old state
            Status(action=="media"?result.Message:action=="output"?"Çıkış aygıtı değiştirildi.":"Ses ayarı uygulandı.");
        } catch(Exception ex) { audioHoldUntil=default; Status("Ses komutu uygulanamadı: "+ex.Message,true); }
        finally { audioBusy=false; if(!IsDisposed) RefreshAudio(true); }
    }
    private void RefreshAudio(bool force=false) {
        // While a command is in flight, the slider is held, or a just-applied value is newer than the cached snapshot, keep the UI as is.
        if(sliderHeld||audioBusy||DateTimeOffset.UtcNow<audioHoldUntil) return;
        var (a,m,_)=studio.Snapshot();
        audioBinding=true; // programmatic updates below must never reach the device
        try {
            volume.Enabled=!elevated&&a.Volume.HasValue;
            if(a.Volume is { } v) volume.Value=Math.Clamp((int)Math.Round(v),0,100);
            volumeValue.Text=a.Volume.HasValue?$"{volume.Value}%":"—";
            muteBox.Enabled=!elevated&&a.Muted.HasValue; muteBox.Checked=a.Muted==true; muteBox.Text=a.Muted.HasValue?"Sessiz":"Sessiz (bilinmiyor)";
            micBox.Enabled=!elevated&&a.MicrophoneMuted.HasValue; micBox.Checked=a.MicrophoneMuted==true; micBox.Text=a.MicrophoneMuted.HasValue?"Mikrofonu sustur":"Mikrofon bulunamadı";
            var ids=string.Join("|",a.Outputs.Select(o=>o.Id+(o.IsDefault?"*":"")));
            if(ids!=outputIds&&!outputBox.DroppedDown) {
                var keep=(outputBox.SelectedItem as AudioDevice)?.Id; outputIds=ids;
                outputBox.BeginUpdate(); outputBox.Items.Clear(); foreach(var o in a.Outputs) outputBox.Items.Add(o); outputBox.EndUpdate();
                var pick=a.Outputs.FirstOrDefault(o=>o.Id==keep)??a.Outputs.FirstOrDefault(o=>o.IsDefault); if(pick is not null) outputBox.SelectedItem=pick;
            }
            outputBox.Enabled=outputApply.Enabled=!elevated&&a.Outputs.Length>0;
            audioStatus.Text=a.Outputs.Length==0&&a.Error is null?"Etkin çıkış aygıtı yok.":a.Error is null?"":"Ses durumu tam okunamadı: "+a.Error;
            mediaTitle.Text=m.Available?m.Title??"Başlık bildirilmedi":"Şu an medya oturumu yok";
            mediaArtist.Text=m.Available?m.Artist??"":"Desteklenen bir oynatıcı çaldığında burada görünür.";
            mediaState.Text=m.Error is not null?"Medya bilgisi okunamadı: "+m.Error:m.Available?(m.Playing?"Çalıyor":"Duraklatıldı")+(m.Application is { } app?" · "+app:""):"Düğmeler yine de medya tuşu gönderir.";
            if(playButton.Glyph!=(m.Playing?"pause":"play")) { playButton.Glyph=m.Playing?"pause":"play"; playButton.Invalidate(); }
        } finally { audioBinding=false; }
    }

    // ================= connection =================
    private Control BuildConnection() {
        var page=new FlowLayoutPanel { FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true,Padding=new Padding(28,20,28,18),Margin=Padding.Empty };
        page.Controls.Add(StudioUi.Label("Bağlantı",StudioUi.Heading,Color.White));
        page.Controls.Add(StudioUi.Label("Telefon yalnız USB kablosuyla, 127.0.0.1:47831 adresine yönlendirilerek bağlanır. Kabloyu takın ve telefondaki USB hata ayıklama iznini kabul edin.",StudioUi.Body));
        var usbCard=new Card(); usbCard.Controls.Add(StudioUi.Caps("USB").Pad(new Padding(0,0,0,6)));
        var row=new FlowLayoutPanel { AutoSize=true,WrapContents=false,Margin=new Padding(0,0,0,6) };
        deviceBox.Width=360; deviceBox.AccessibleName="USB cihazı"; deviceBox.Margin=new Padding(0,5,10,0);
        connectButton=StudioUi.Button("Yenile ve bağla",()=>_=ConnectUsb(),Tone.Primary,"link"); connectButton.Enabled=false;
        row.Controls.Add(deviceBox); row.Controls.Add(connectButton); usbCard.Controls.Add(row); usbCard.Controls.Add(usbStatus); usbCard.Controls.Add(phoneEvidence);
        var pairCard=new Card(); pairCard.Controls.Add(StudioUi.Caps("GÜVENLİ EŞLEŞTİRME").Pad(new Padding(0,0,0,6)));
        pairCard.Controls.Add(StudioUi.Label("Mevcut eşleştirme korunur. Yalnız ilk kurulumda veya yeniden eşleştirirken kod açın; hiçbir telefon otomatik eşleştirilmez veya unutulmaz.",StudioUi.Body));
        var pairRow=new FlowLayoutPanel { AutoSize=true,WrapContents=false,Margin=new Padding(0,4,0,4) };
        codeLabel.Margin=new Padding(0,0,18,0); codeLabel.AccessibleName="Eşleştirme kodu";
        pairButton=StudioUi.Button("Kodu aç",OpenPairing,Tone.Primary,"shield"); pairButton.Enabled=false; pairButton.Margin=new Padding(0,10,8,0);
        var revoke=StudioUi.Button("Telefonu unut…",RevokePhone,Tone.Danger,"trash"); revoke.Margin=new Padding(0,10,0,0);
        pairRow.Controls.Add(codeLabel); pairRow.Controls.Add(pairButton); pairRow.Controls.Add(revoke); pairCard.Controls.Add(pairRow); pairCard.Controls.Add(pairStatus);
        var idCard=new Card(); idCard.Controls.Add(StudioUi.Caps("SERTİFİKA KİMLİĞİ").Pad(new Padding(0,0,0,6)));
        idCard.Controls.Add(StudioUi.Label("Telefonda gösterilen kimliğin tamamıyla karşılaştırın.",StudioUi.Body));
        var fingerprint=new TextBox { Text=string.Join(" ",identity.Fingerprint.Chunk(8).Select(x=>new string(x))),ReadOnly=true,Multiline=true,WordWrap=true,Font=StudioUi.Mono,BackColor=StudioUi.Raised,ForeColor=Color.White,BorderStyle=BorderStyle.None,AccessibleName="Sertifika kimliği",Margin=new Padding(0,4,0,8) };
        idCard.Controls.Add(fingerprint);
        idCard.Controls.Add(StudioUi.Button("Tam kimliği kopyala",()=>{
            try { Clipboard.SetText(identity.Fingerprint); Status("Sertifika kimliğinin tamamı panoya kopyalandı."); }
            catch(Exception ex) when(ex is System.Runtime.InteropServices.ExternalException or ThreadStateException) { Status("Panoya kopyalanamadı: "+ex.Message,true); }
        },Tone.Neutral,"copy"));
        var about=new Card(); about.Controls.Add(StudioUi.Caps("SÜRÜM").Pad(new Padding(0,0,0,6)));
        about.Controls.Add(StudioUi.Label($"Omnex Deck {Version} · Windows Studio",StudioUi.Strong,Color.White));
        about.Controls.Add(StudioUi.Label("Telefon uygulamasının da aynı sürümde olduğundan emin olun.",StudioUi.Small));
        foreach(var card in new[] { usbCard,pairCard,idCard,about }) page.Controls.Add(card);
        void Fit() {
            int w=Math.Max(480,page.ClientSize.Width-page.Padding.Horizontal-6);
            foreach(Control c in page.Controls) {
                if(c is Label top) top.MaximumSize=new Size(w,0);
                if(c is not Card card) continue;
                card.MinimumSize=card.MaximumSize=new Size(w,0); int inner=w-card.Padding.Horizontal;
                foreach(Control x in card.Controls) if(x is Label l) l.MaximumSize=new Size(inner,0);
            }
            fingerprint.Width=w-idCard.Padding.Horizontal;
            fingerprint.Height=TextRenderer.MeasureText(fingerprint.Text,fingerprint.Font,new Size(fingerprint.Width-8,0),TextFormatFlags.WordBreak|TextFormatFlags.TextBoxControl).Height+10;
        }
        page.SizeChanged+=(_,_)=>Fit(); page.VisibleChanged+=(_,_)=>{ if(page.Visible) Fit(); };
        Fit();
        return page;
    }
    private async Task ConnectUsb() {
        if(!started) { usbStatus.Text="Sunucu hazır olmadan USB yönlendirmesi yapılmaz."; return; }
        connectButton.Enabled=false;
        await usbGate.WaitAsync(); usbStatus.ForeColor=StudioUi.Muted; usbStatus.Text="USB cihazları aranıyor…";
        try {
            var selected=(deviceBox.SelectedItem as UsbDevice)?.Serial;
            var found=await usb.Devices();
            deviceBox.Items.Clear(); deviceBox.Items.AddRange(found);
            var target=found.FirstOrDefault(x=>x.Serial==selected)??found.FirstOrDefault(x=>x.Model=="Venus_E3")??(found.Length==1?found[0]:null);
            if(target is null) {
                SetLink(null);
                usbStatus.Text=found.Length==0?"Telefon görünmüyor. Kabloyu, USB hata ayıklamayı ve telefondaki izin penceresini kontrol edin.":"Birden fazla telefon bağlı; listeden seçip “Yenile ve bağla”ya basın.";
                return;
            }
            deviceBox.SelectedItem=target; await usb.Connect(target);
            var model=target.Model.Replace('_',' '); SetLink(model); linkedSerial=target.Serial; lastAutoError=null;
            if(rememberedSerial!=target.Serial) { rememberedSerial=target.Serial; usbMemory.Save(target.Serial); }
            usbStatus.Text=$"USB yönlendirmesi ayarlandı · {model}. Kablo çıkıp takılırsa bu telefon otomatik yeniden bağlanır.";
        } catch(Exception ex) { SetLink(null); linkedSerial=null; usbStatus.ForeColor=HostTheme.Coral; usbStatus.Text="USB: "+ex.Message; }
        finally { usbGate.Release(); if(!IsDisposed) connectButton.Enabled=started; }
    }
    // Watches ADB every 3 s; re-creates the reverse tunnel for the remembered phone (or a lone Venus E3) only.
    private async Task WatchUsb() {
        using var timer=new PeriodicTimer(TimeSpan.FromSeconds(3));
        try { while(await timer.WaitForNextTickAsync(usbWatch.Token)) { if(closing||IsDisposed) return; await AutoUsbTick(); } }
        catch(OperationCanceledException) { }
    }
    private async Task AutoUsbTick() {
        if(!started||closing||!await usbGate.WaitAsync(0)) return;
        try {
            var found=await usb.Devices();
            if(closing||IsDisposed) return;
            if(!deviceBox.DroppedDown&&!deviceBox.Items.Cast<UsbDevice>().SequenceEqual(found)) {
                var keep=deviceBox.SelectedItem as UsbDevice; deviceBox.Items.Clear(); deviceBox.Items.AddRange(found);
                deviceBox.SelectedItem=found.FirstOrDefault(d=>d.Serial==(keep?.Serial??linkedSerial??rememberedSerial));
            }
            var target=UsbAutoPolicy.Choose(found,rememberedSerial);
            if(target is null) {
                if(linkedSerial is not null) {
                    linkedSerial=null; SetLink(null); usbStatus.ForeColor=StudioUi.Muted;
                    usbStatus.Text="Telefon bağlantısı kesildi. Kablo yeniden takılınca otomatik bağlanacak.";
                    Status("Telefon USB bağlantısı kesildi.");
                } else if(found.Length>0&&rememberedSerial is null&&usbStatus.ForeColor!=HostTheme.Coral) {
                    usbStatus.ForeColor=StudioUi.Muted; usbStatus.Text="Telefonu listeden seçip “Yenile ve bağla”ya basın; sonraki takışlarda otomatik bağlanır.";
                }
                return;
            }
            var model=target.Model.Replace('_',' ');
            if(await usb.IsReversed(target)) {
                if(linkedSerial!=target.Serial) { linkedSerial=target.Serial; SetLink(model); usbStatus.ForeColor=StudioUi.Muted; usbStatus.Text=$"USB yönlendirmesi etkin · {model}."; }
                lastAutoError=null; return;
            }
            await usb.Connect(target);
            if(closing||IsDisposed) return;
            var wasLinked=linkedSerial is not null; linkedSerial=target.Serial; lastAutoError=null; SetLink(model);
            usbStatus.ForeColor=StudioUi.Muted; usbStatus.Text=$"USB otomatik bağlandı · {model} · {DateTime.Now:HH:mm:ss}. Telefonda Omnex Deck'i açın.";
            Status(wasLinked?$"USB tüneli yenilendi · {model}.":$"Telefon otomatik bağlandı · {model}.");
        } catch(Exception ex) {
            // ADB hiccups during plug/unplug are normal; report once, retry on the next tick.
            if(closing||IsDisposed||ex.Message==lastAutoError) return;
            lastAutoError=ex.Message;
            if(linkedSerial is not null) { linkedSerial=null; SetLink(null); }
            usbStatus.ForeColor=HostTheme.Coral; usbStatus.Text="USB otomatik bağlanamadı: "+ex.Message+" Tekrar deneniyor.";
        } finally { usbGate.Release(); }
    }
    private void SetLink(string? model) {
        linkState.Text=model is null?"● USB yönlendirilmedi":$"● USB yönlendirildi · {model}"; linkState.ForeColor=model is null?StudioUi.Muted:HostTheme.Mint;
        tips.SetToolTip(linkState,model is null?"Bağlantı sekmesinden USB yönlendirmesini kurun.":"adb reverse ayarlandı. Telefonun çevrimiçi olduğu ayrıca doğrulanmaz.");
    }
    private void UpdateEvidence()=>phoneEvidence.Text=lastExternal is { } t
        ?$"Son dış profil kaydı: {t:HH:mm:ss} (sürüm {lastExternalRevision}) · telefondan veya başka bir düzenleyiciden geldi."
        :"Bu oturumda henüz telefondan profil kaydı alınmadı.";
    private void OpenPairing() {
        if(!started) { Status("Sunucu hazır değil; kod açılamaz.",true); return; }
        try { codeLabel.Text=server.Gate.Open(); pairingEnds=DateTimeOffset.UtcNow.AddMinutes(5); UpdatePairing(); Status("Eşleştirme kodu 5 dakika açık. Kodu telefona girin."); }
        catch(Exception ex) { Status("Kod açılamadı: "+ex.Message,true); }
    }
    private void RevokePhone() {
        if(!HostTheme.Confirm(this,"Telefon eşleştirmesi silinsin mi?","Telefonun erişimi hemen kesilir. Tekrar bağlanmak için yeni kodla eşleştirme gerekir. Deste profilleri silinmez.","Eşleştirmeyi sil")) return;
        try { server.Revoke(); codeLabel.Text="Kapalı"; pairingEnds=default; UpdatePairing(); Status("Telefon eşleştirmesi silindi."); }
        catch(Exception ex) { Status("Eşleştirme silinemedi: "+ex.Message,true); }
    }
    private void UpdatePairing() {
        if(pairingEnds!=default&&!server.Gate.IsOpen) {
            codeLabel.Text=DateTimeOffset.UtcNow>=pairingEnds?"Süre doldu":"Kapandı"; pairingEnds=default;
            pairStatus.Text="Kod kullanıldı, süresi doldu veya çok fazla yanlış deneme yapıldı. Gerekirse yeni kod açın."; return;
        }
        if(pairingEnds==default) {
            if(!started) { if(pairStatus.Text.Length==0) pairStatus.Text="Sunucu başlatılınca kod açılabilir."; }
            else if(codeLabel.Text=="Kapalı") pairStatus.Text="Kod kapalı · Yeni telefon eşleştirmek için kod açın.";
            return;
        }
        var seconds=Math.Max(0,(int)Math.Ceiling((pairingEnds-DateTimeOffset.UtcNow).TotalSeconds));
        pairStatus.Text=$"Kod {seconds/60}:{seconds%60:00} boyunca geçerli · 5 yanlış denemede kapanır.";
    }
}
