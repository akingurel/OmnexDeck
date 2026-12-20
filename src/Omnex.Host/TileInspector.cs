using System.Runtime.InteropServices;
using Omnex.Core;

namespace Omnex.Host;

/// <summary>Keyboard-accessible grid of painted choices (icons, colors).</summary>
internal sealed class ChoiceGrid : Control
{
    private const int CellSize=36, Space=6;
    private readonly ToolTip tip=new();
    private readonly int count;
    private int focus, lastTip=-1;
    public int Selected { get; private set; }=-1;
    public Action<Graphics,int,Rectangle>? PaintCell;
    public Func<int,string>? NameOf;
    public event Action<int>? Picked;
    public ChoiceGrid(int count) { this.count=count; SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw|ControlStyles.Selectable,true); TabStop=true; }
    private int Columns=>Math.Max(1,(Width+Space)/(CellSize+Space));
    private Rectangle Rect(int i)=>new(i%Columns*(CellSize+Space),i/Columns*(CellSize+Space),CellSize,CellSize);
    private int HitTest(Point p) { for(int i=0;i<count;i++) if(Rect(i).Contains(p)) return i; return -1; }
    public void SetSelected(int index) { Selected=index; if(index>=0) focus=index; Invalidate(); }
    private void Pick(int i) { if(i<0||i>=count) return; focus=i; Invalidate(); if(i==Selected) return; Selected=i; Picked?.Invoke(i); }
    protected override void OnResize(EventArgs e) { base.OnResize(e); int h=(count+Columns-1)/Columns*(CellSize+Space); if(Height!=h) Height=h; }
    protected override void OnPaint(PaintEventArgs e) {
        var g=e.Graphics; g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias; g.Clear(Parent?.BackColor??StudioUi.Rail);
        for(int i=0;i<count;i++) {
            var r=Rect(i); StudioUi.Fill(g,r,8,i==Selected?StudioUi.Mix(HostTheme.Blue,StudioUi.Bg,0.25f):StudioUi.Raised);
            PaintCell?.Invoke(g,i,Rectangle.Inflate(r,-8,-8));
            if(i==Selected) StudioUi.Stroke(g,RectangleF.Inflate(r,-1,-1),8,HostTheme.Mint,2f);
            else if(i==focus&&Focused&&ShowFocusCues) StudioUi.Stroke(g,RectangleF.Inflate(r,-1,-1),8,Color.White,1f,true);
        }
    }
    protected override void OnMouseDown(MouseEventArgs e) { Focus(); base.OnMouseDown(e); if(e.Button==MouseButtons.Left) Pick(HitTest(e.Location)); }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); var i=HitTest(e.Location); if(i!=lastTip) { lastTip=i; tip.SetToolTip(this,i>=0?NameOf?.Invoke(i):null); } }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    protected override bool IsInputKey(Keys key)=>key is Keys.Left or Keys.Right or Keys.Up or Keys.Down||base.IsInputKey(key);
    protected override void OnKeyDown(KeyEventArgs e) {
        base.OnKeyDown(e);
        int next=e.KeyCode switch { Keys.Left=>focus-1,Keys.Right=>focus+1,Keys.Up=>focus-Columns,Keys.Down=>focus+Columns,_=>focus };
        if(e.KeyCode is Keys.Space or Keys.Enter) { Pick(focus); e.Handled=true; }
        else if(next!=focus&&next>=0&&next<count) { focus=next; AccessibleDescription=NameOf?.Invoke(focus); Invalidate(); e.Handled=true; }
    }
    protected override void Dispose(bool disposing) { if(disposing) tip.Dispose(); base.Dispose(disposing); }
}

internal sealed class AppCard : Control
{
    private Image? image; private string title="", detail=""; private bool warning;
    public AppCard() { SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true); Height=64; Margin=new Padding(0,0,0,8); AccessibleRole=AccessibleRole.StaticText; }
    public void Set(Image? icon,string name,string info,bool problem) { image=icon; title=name; detail=info; warning=problem; AccessibleName=name; AccessibleDescription=info; Invalidate(); }
    protected override void OnPaint(PaintEventArgs e) {
        var g=e.Graphics; g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias; g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic; g.Clear(Parent?.BackColor??StudioUi.Rail);
        StudioUi.Fill(g,new RectangleF(0,0,Width-1,Height-1),10,StudioUi.Raised);
        var icon=new Rectangle(12,12,40,40);
        if(image is not null) g.DrawImage(image,icon); else VectorIcons.Draw(g,"app",icon,warning?HostTheme.Coral:StudioUi.Muted);
        const TextFormatFlags flags=TextFormatFlags.Left|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix;
        TextRenderer.DrawText(g,title,StudioUi.Strong,new Rectangle(62,12,Width-70,20),Color.White,flags);
        TextRenderer.DrawText(g,detail,StudioUi.Small,new Rectangle(62,33,Width-70,18),warning?HostTheme.Coral:StudioUi.Muted,flags);
    }
}

/// <summary>Right-hand property inspector. Every change is raised as a draft mutation; the form owns undo, validation and refresh.</summary>
internal sealed class TileInspector : Panel
{
    internal static readonly (string Kind,string Name)[] Kinds=[("none","Eylem yok"),("app","Uygulama aç"),("folder","Klasör aç"),("url","Web sitesi aç"),("hotkey","Klavye kısayolu"),
        ("media","Medya / ses"),("screenshot","Ekran görüntüsü"),("memoryClean","RAM temizliği"),("sequence","Çoklu eylem")];
    internal static readonly (string Target,string Name)[] MediaCommands=[("playPause","Oynat / Duraklat"),("next","Sonraki parça"),("previous","Önceki parça"),("mute","Sessiz aç/kapat"),
        ("volumeDown","Sesi azalt"),("volumeUp","Sesi artır"),("microphone","Mikrofon aç/kapat")];
    private static readonly string[] ColorNames=["Lacivert","Mavi","Mercan","Nane","Mor","Kehribar"];
    private const int W=254;
    private readonly StudioServices studio;
    private readonly FlowLayoutPanel body, appGroup, folderGroup, targetGroup, sequenceGroup;
    private readonly Label empty, position, actionHint, targetExample, targetError, sequenceSummary, iconNote;
    private readonly TextBox labelBox, targetBox, folderBox;
    private readonly ComboBox kindBox, mediaBox;
    private readonly AppCard appCard=new() { Width=W };
    private readonly ChoiceGrid iconGrid, colorGrid;
    private readonly NumericUpDown widthBox, heightBox;
    private string[] kindKeys=[];
    private TileDefinition? tile;
    private bool binding;
    public Func<string,Image?>? AppIcon, LegacyIcon;
    public event Action<string,string,Action<TileDefinition>>? Edit;
    public event Action? DuplicateRequested, DeleteRequested;
    public event Action<string,bool>? Status;

    public TileInspector(StudioServices studio) {
        this.studio=studio; AutoScroll=true; BackColor=StudioUi.Rail;
        var stack=new FlowLayoutPanel { FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoSize=true,Location=new Point(18,16),Margin=Padding.Empty };
        stack.Controls.Add(StudioUi.Label("Tuş özellikleri",StudioUi.Title,Color.White));
        empty=Wrap(StudioUi.Label("Önizlemeden bir tuş seçin ya da boş hücreye çift tıklayarak yeni tuş ekleyin.",StudioUi.Body)); stack.Controls.Add(empty);
        body=Column(); stack.Controls.Add(body);
        position=StudioUi.Label("",StudioUi.Small); body.Controls.Add(position);

        body.Controls.Add(StudioUi.Caps("ETİKET"));
        labelBox=Field(StudioUi.Input("Tuş adı")); labelBox.MaxLength=32; labelBox.AccessibleName="Tuş adı (en fazla 32 karakter)"; body.Controls.Add(labelBox);
        labelBox.Leave+=(_,_)=>CommitLabel();
        labelBox.KeyDown+=(_,e)=>{
            if(e.KeyCode==Keys.Enter) { CommitLabel(); e.SuppressKeyPress=true; }
            else if(e.KeyCode==Keys.Escape&&tile is not null) { Quiet(()=>labelBox.Text=tile.Label); e.SuppressKeyPress=true; }
        };

        body.Controls.Add(StudioUi.Caps("EYLEM"));
        kindBox=Field(StudioUi.Combo()); kindBox.AccessibleName="Eylem türü"; kindBox.SelectionChangeCommitted+=(_,_)=>KindChanged(); body.Controls.Add(kindBox);
        appGroup=Column(appCard,StudioUi.Button(" Uygulama seç",PickApp,Tone.Primary,"app"));
        folderBox=Field(StudioUi.Input()); folderBox.ReadOnly=true; folderBox.PlaceholderText="Klasör seçilmedi"; folderBox.AccessibleName="Klasör yolu";
        folderGroup=Column(folderBox,StudioUi.Button("Klasör seç",PickFolder,Tone.Primary,"folder"));
        targetBox=Field(StudioUi.Input()); targetBox.AccessibleName="Hedef";
        targetBox.TextChanged+=(_,_)=>{ if(!binding) ShowTargetError(); };
        targetBox.Leave+=(_,_)=>CommitTarget();
        targetBox.KeyDown+=(_,e)=>{ if(e.KeyCode==Keys.Enter) { CommitTarget(); e.SuppressKeyPress=true; } };
        targetExample=Wrap(StudioUi.Label("",StudioUi.Small)); targetError=Wrap(StudioUi.Label("",StudioUi.Small,HostTheme.Coral));
        targetGroup=Column(targetBox,targetExample,targetError);
        mediaBox=Field(StudioUi.Combo()); mediaBox.AccessibleName="Medya eylemi"; foreach(var m in MediaCommands) mediaBox.Items.Add(m.Name);
        mediaBox.SelectionChangeCommitted+=(_,_)=>{ if(mediaBox.SelectedIndex>=0) { var target=MediaCommands[mediaBox.SelectedIndex].Target; Raise("Medya eylemi",t=>t.Action=new ActionDefinition { Kind="media",Target=target }); } };
        sequenceSummary=Wrap(StudioUi.Label("",StudioUi.Body,StudioUi.Text));
        sequenceGroup=Column(sequenceSummary,StudioUi.Button("Adımları düzenle",EditSequence,Tone.Primary,"sequence"));
        actionHint=Wrap(StudioUi.Label("",StudioUi.Small));
        foreach(Control c in new Control[] { appGroup,folderGroup,targetGroup,mediaBox,sequenceGroup,actionHint }) body.Controls.Add(c);

        body.Controls.Add(StudioUi.Caps("SİMGE"));
        iconGrid=new ChoiceGrid(WorkspaceRules.Icons.Length) { Width=W,AccessibleName="Simge",NameOf=i=>VectorIcons.Names.GetValueOrDefault(WorkspaceRules.Icons[i],WorkspaceRules.Icons[i]),Margin=new Padding(0,0,0,6) };
        iconGrid.PaintCell=(g,i,r)=>VectorIcons.Draw(g,WorkspaceRules.Icons[i],r,Color.White);
        iconGrid.Picked+=i=>Raise("Simge",t=>t.Icon=WorkspaceRules.Icons[i]);
        iconNote=Wrap(StudioUi.Label("",StudioUi.Small));
        body.Controls.Add(iconGrid); body.Controls.Add(iconNote); body.Controls.Add(StudioUi.Button("Özel simge içe aktar…",ImportIcon,Tone.Neutral,"plus"));

        body.Controls.Add(StudioUi.Caps("RENK"));
        colorGrid=new ChoiceGrid(WorkspaceRules.Colors.Length) { Width=W,AccessibleName="Renk",NameOf=i=>ColorNames[i] };
        colorGrid.PaintCell=(g,i,r)=>StudioUi.Fill(g,RectangleF.Inflate(r,3,3),6,StudioUi.TileColor(WorkspaceRules.Colors[i]));
        colorGrid.Picked+=i=>Raise("Renk",t=>t.Color=WorkspaceRules.Colors[i]);
        body.Controls.Add(colorGrid);

        body.Controls.Add(StudioUi.Caps("BOYUT (HÜCRE)"));
        widthBox=Number(6,"Genişlik"); heightBox=Number(3,"Yükseklik");
        widthBox.ValueChanged+=(_,_)=>{ if(!binding) { var v=(int)widthBox.Value; Raise("Genişlik",t=>t.Width=v); } };
        heightBox.ValueChanged+=(_,_)=>{ if(!binding) { var v=(int)heightBox.Value; Raise("Yükseklik",t=>t.Height=v); } };
        var size=new FlowLayoutPanel { AutoSize=true,WrapContents=false,Margin=Padding.Empty };
        foreach(Control c in new Control[] { StudioUi.Label("Genişlik",StudioUi.Body).Pad(new Padding(0,6,6,0)),widthBox,StudioUi.Label("Yükseklik",StudioUi.Body).Pad(new Padding(14,6,6,0)),heightBox }) size.Controls.Add(c);
        body.Controls.Add(size);

        var actions=new FlowLayoutPanel { AutoSize=true,WrapContents=false,Margin=new Padding(0,18,0,0) };
        actions.Controls.Add(StudioUi.Button("Çoğalt",()=>DuplicateRequested?.Invoke(),Tone.Neutral,"copy"));
        actions.Controls.Add(StudioUi.Button("Sil",()=>DeleteRequested?.Invoke(),Tone.Danger,"trash"));
        body.Controls.Add(actions);
        body.Controls.Add(Wrap(StudioUi.Label("Değişiklikler önce taslağa yazılır; telefona gitmesi için üstteki Uygula'ya basın. Geri al: Ctrl+Z. Önizlemede seçim hiçbir eylemi çalıştırmaz.",StudioUi.Small)).Pad(new Padding(0,14,0,16)));
        Controls.Add(stack);
        Bind(null);
    }

    private static T Field<T>(T control) where T:Control { control.Width=W; control.Margin=new Padding(0,0,0,8); return control; }
    private static Label Wrap(Label label) { label.MaximumSize=new Size(W,0); return label; }
    private static FlowLayoutPanel Column(params Control[] children) { var f=new FlowLayoutPanel { FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoSize=true,Margin=Padding.Empty }; f.Controls.AddRange(children); return f; }
    private static NumericUpDown Number(int max,string name)=>new() { Minimum=1,Maximum=max,Value=1,Width=56,BackColor=StudioUi.Raised,ForeColor=StudioUi.Text,BorderStyle=BorderStyle.FixedSingle,AccessibleName=name,Margin=new Padding(0,0,0,4) };
    private void Quiet(Action action) { var was=binding; binding=true; try { action(); } finally { binding=was; } }
    private void Raise(string what,Action<TileDefinition> change) { if(!binding&&tile is not null) Edit?.Invoke(tile.Id,what,change); }
    public void CommitPending() { CommitLabel(); CommitTarget(); }

    internal static string Describe(ActionDefinition a)=>a.Kind switch {
        "delay"=>$"Bekle {a.DelayMs/1000.0:0.#} sn",
        "media"=>MediaCommands.FirstOrDefault(m=>m.Target==a.Target).Name??"Medya",
        _=>Kinds.FirstOrDefault(k=>k.Kind==a.Kind).Name??a.Kind };

    public void Bind(TileDefinition? value) {
        var sameTile=tile?.Id==value?.Id;
        binding=true;
        try {
            tile=value; empty.Visible=value is null; body.Visible=value is not null;
            if(value is null) return;
            var action=value.Action; var kind=action.Kind;
            position.Text=$"Sütun {value.Column+1} · Satır {value.Row+1} · {value.Width}×{value.Height} hücre";
            if(!(sameTile&&labelBox.Focused)) labelBox.Text=value.Label;
            var kinds=Kinds.ToList(); if(kind=="legacyApp") kinds.Insert(2,("legacyApp","Eski uygulama ataması"));
            var keys=kinds.Select(k=>k.Kind).ToArray();
            if(!keys.SequenceEqual(kindKeys)) { kindKeys=keys; kindBox.Items.Clear(); foreach(var k in kinds) kindBox.Items.Add(k.Name); }
            kindBox.SelectedIndex=Array.IndexOf(kindKeys,kind);
            appGroup.Visible=kind is "app" or "legacyApp"; folderGroup.Visible=kind=="folder"; targetGroup.Visible=kind is "url" or "hotkey"; mediaBox.Visible=kind=="media"; sequenceGroup.Visible=kind=="sequence";
            if(kind=="app") {
                var app=studio.Catalog.Find(action.Target);
                if(app is not null) appCard.Set(AppIcon?.Invoke(app.Id),app.Name,ApplicationCatalog.KindLabel(app.Kind),false);
                else if(action.Target.Length==0) appCard.Set(null,"Uygulama seçilmedi","Yüklü uygulamalar listesinden seçin.",true);
                else appCard.Set(null,"Uygulama bulunamadı","Kaldırılmış olabilir; yeniden seçin.",true);
            } else if(kind=="legacyApp") appCard.Set(LegacyIcon?.Invoke(action.Target),Path.GetFileNameWithoutExtension(action.Target),File.Exists(action.Target)?"Eski atama (içe aktarıldı)":"Eski atama · dosya bulunamıyor",!File.Exists(action.Target));
            folderBox.Text=kind=="folder"?action.Target:"";
            if(kind is "url" or "hotkey") {
                if(!(sameTile&&targetBox.Focused)) targetBox.Text=action.Target;
                targetBox.PlaceholderText=kind=="url"?"https://":"Ctrl+Shift+S";
                targetExample.Text=kind=="url"?"Örnek: https://www.youtube.com · yalnız http/https adresleri.":"Örnek: Ctrl+Shift+S · Win+D · Ctrl+F5 · Alt+Tab. Değiştiriciler + tek tuş.";
            }
            ShowTargetError();
            if(kind=="media") mediaBox.SelectedIndex=Array.FindIndex(MediaCommands,m=>m.Target==action.Target);
            if(kind=="sequence") {
                var delay=action.Steps.Where(s=>s.Kind=="delay").Sum(s=>s.DelayMs);
                sequenceSummary.Text=action.Steps.Count==0?"Henüz adım yok. Uygulamadan önce en az bir adım ekleyin."
                    :$"{action.Steps.Count} adım · bekleme {delay/1000.0:0.#} sn\n"+string.Join(" → ",action.Steps.Take(4).Select(Describe))+(action.Steps.Count>4?" …":"");
            }
            actionHint.Text=kind switch {
                "none"=>"Bu tuşa basıldığında hiçbir şey olmaz.",
                "app"=>"Seçim uygulamayı açmaz; uygulama yalnız telefondaki tuşa basılınca açılır.",
                "legacyApp"=>"Telefondan içe aktarılan eski EXE ataması korunuyor. Listeden yeni bir uygulama seçerek değiştirebilirsiniz.",
                "folder"=>"Klasör Dosya Gezgini'nde açılır.", "url"=>"Varsayılan tarayıcıda açılır.", "hotkey"=>"Kısayol o an odakta olan uygulamaya gönderilir.",
                "media"=>"Windows medya oturumuna veya varsayılan ses aygıtına gönderilir.", "screenshot"=>"Tüm ekranlar Resimler › OmnexDeck klasörüne kaydedilir.",
                "memoryClean"=>"Uygulamaları kapatmadan çalışma kümelerini küçültür; ardından 30 sn bekleme süresi vardır.",
                "sequence"=>"Adımlar sırayla çalışır; biri başarısız olursa kalanlar çalışmaz.", _=>"" };
            iconGrid.SetSelected(Array.IndexOf(WorkspaceRules.Icons,value.Icon));
            iconNote.Text=value.Icon.StartsWith("asset:",StringComparison.Ordinal)?"Özel simge kullanılıyor. Hazır bir simge seçerek değiştirebilirsiniz."
                :value.Icon=="auto"?"Otomatik: uygulamanın gerçek simgesi ya da eyleme uygun çizim.":"";
            colorGrid.SetSelected(Array.IndexOf(WorkspaceRules.Colors,value.Color));
            widthBox.Maximum=6; heightBox.Maximum=3;
            widthBox.Value=Math.Clamp(value.Width,1,6); heightBox.Value=Math.Clamp(value.Height,1,3);
            widthBox.Maximum=Math.Max(widthBox.Value,6-value.Column); heightBox.Maximum=Math.Max(heightBox.Value,3-value.Row);
        } finally { binding=false; }
    }

    private void CommitLabel() {
        if(binding||tile is null) return;
        var text=labelBox.Text.Trim(); if(text==tile.Label) return;
        if(text.Length is <1 or >32||text.Any(char.IsControl)) { Status?.Invoke("Tuş adı 1–32 karakter olmalı.",true); Quiet(()=>labelBox.Text=tile.Label); return; }
        Raise("Tuş adı",t=>t.Label=text);
    }
    private void CommitTarget() {
        if(binding||tile is null||tile.Action.Kind is not ("url" or "hotkey")) return;
        var text=targetBox.Text.Trim(); var kind=tile.Action.Kind; if(text==tile.Action.Target) return;
        Raise(kind=="url"?"Web adresi":"Kısayol",t=>t.Action=new ActionDefinition { Kind=kind,Target=text });
    }
    private void ShowTargetError() {
        var kind=tile?.Action.Kind; if(kind is not ("url" or "hotkey")) { targetError.Text=""; return; }
        var text=targetBox.Text.Trim();
        if(text.Length==0) { targetError.Text=kind=="url"?"Web adresi girin.":"Kısayol girin."; return; }
        try { WorkspaceRules.ValidateAction(new ActionDefinition { Kind=kind,Target=text }); targetError.Text=""; } catch(ArgumentException ex) { targetError.Text=ex.Message; }
    }
    private void KindChanged() {
        if(binding||tile is null||kindBox.SelectedIndex<0) return;
        var kind=kindKeys[kindBox.SelectedIndex]; if(kind==tile.Action.Kind) return;
        var next=new ActionDefinition { Kind=kind,Target=kind=="media"?"playPause":"" };
        Raise("Eylem türü",t=>t.Action=next);
    }
    private void PickApp() {
        if(tile is null) return;
        using var picker=new ApplicationPicker(studio.Catalog); // selection only; the picker never launches anything
        if(picker.ShowDialog(FindForm())!=DialogResult.OK||picker.SelectedApplication is not { } app) return;
        bool rename=tile.Label=="Yeni tuş"; var name=app.Name.Length>32?app.Name[..32].Trim():app.Name;
        Raise("Uygulama",t=>{ t.Action=new ActionDefinition { Kind="app",Target=app.Id }; if(rename) t.Label=name; });
        Status?.Invoke($"“{app.Name}” seçildi; uygulama açılmadı. Kaydetmek için Uygula.",false);
    }
    private void PickFolder() {
        if(tile is null) return;
        using var dialog=new FolderBrowserDialog { Description="Tuşun açacağı klasörü seçin",UseDescriptionForTitle=true,ShowNewFolderButton=false };
        if(tile.Action.Kind=="folder"&&Directory.Exists(tile.Action.Target)) dialog.SelectedPath=tile.Action.Target;
        if(dialog.ShowDialog(FindForm())!=DialogResult.OK) return;
        var path=dialog.SelectedPath;
        if(string.IsNullOrEmpty(path)||!Path.IsPathFullyQualified(path)) { Status?.Invoke("Bu konum klasör olarak kullanılamaz; diskteki bir klasör seçin.",true); return; }
        Raise("Klasör",t=>t.Action=new ActionDefinition { Kind="folder",Target=path });
    }
    private void EditSequence() {
        if(tile is null) return;
        using var editor=new SequenceEditor(tile.Action.Kind=="sequence"?WorkspaceJson.Clone(tile.Action):new ActionDefinition { Kind="sequence" },studio.Catalog);
        if(editor.ShowDialog(FindForm())!=DialogResult.OK||editor.Result is not { } result) return; // cancel leaves the draft untouched
        Raise("Çoklu eylem",t=>t.Action=result);
    }
    private void ImportIcon() {
        if(tile is null) return;
        using var dialog=new OpenFileDialog { Title="Özel simge seç",Filter="Görseller (*.png;*.jpg;*.jpeg;*.bmp;*.gif)|*.png;*.jpg;*.jpeg;*.bmp;*.gif",CheckFileExists=true,RestoreDirectory=true };
        if(dialog.ShowDialog(FindForm())!=DialogResult.OK) return;
        try { var id=studio.Assets.Import(dialog.FileName); Raise("Özel simge",t=>t.Icon="asset:"+id); }
        catch(Exception ex) when(ex is ArgumentException or IOException or UnauthorizedAccessException or OutOfMemoryException or ExternalException) { Status?.Invoke("Simge içe aktarılamadı: "+ex.Message,true); }
    }
}
