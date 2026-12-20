using Omnex.Core;

namespace Omnex.Host;

/// <summary>Modal editor for up to 12 typed, non-nested steps. Works on a copy; Result is set only after host validation passes.</summary>
internal sealed class SequenceEditor : Form
{
    private static readonly (string Kind,string Name)[] StepKinds=[("app","Uygulama aç"),("folder","Klasör aç"),("url","Web sitesi"),("hotkey","Klavye kısayolu"),("media","Medya / ses"),("screenshot","Ekran görüntüsü"),("delay","Bekle")];
    private readonly ApplicationCatalog catalog;
    private readonly List<ActionDefinition> steps;
    private readonly FlowLayoutPanel rows;
    private readonly Label summary, error;
    private readonly StudioButton add;
    private readonly ToolTip tips=new();
    public ActionDefinition? Result { get; private set; }

    public SequenceEditor(ActionDefinition sequence,ApplicationCatalog catalog) {
        this.catalog=catalog; steps=sequence.Steps.Select(s=>WorkspaceJson.Clone(s)).ToList();
        Text="Çoklu eylem"; StartPosition=FormStartPosition.CenterParent; ShowInTaskbar=false; MinimizeBox=false; MaximizeBox=false;
        BackColor=StudioUi.Bg; ForeColor=StudioUi.Text; Font=StudioUi.Body; AutoScaleDimensions=new SizeF(96f,96f); AutoScaleMode=AutoScaleMode.Dpi;
        ClientSize=new Size(820,600); MinimumSize=new Size(780,480);
        var layout=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=1,RowCount=5,Padding=new Padding(24,20,24,16) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        foreach(var style in new[] { SizeType.AutoSize,SizeType.AutoSize,SizeType.Percent,SizeType.AutoSize,SizeType.AutoSize }) layout.RowStyles.Add(new RowStyle(style,100));
        layout.Controls.Add(StudioUi.Label("Çoklu eylem",StudioUi.Heading,Color.White),0,0);
        var intro=StudioUi.Label("En fazla 12 adım sırayla çalışır. Her bekleme en fazla 5 sn, toplam bekleme en fazla 30 sn olabilir. RAM temizliği ve iç içe çoklu eylem eklenemez. Burada hiçbir adım çalıştırılmaz.",StudioUi.Body);
        intro.MaximumSize=new Size(760,0); layout.Controls.Add(intro,0,1);
        rows=new FlowLayoutPanel { Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true,BackColor=StudioUi.Rail,Padding=new Padding(8),Margin=new Padding(0,8,0,8) };
        rows.Resize+=(_,_)=>{ foreach(Control c in rows.Controls) c.Width=RowWidth; };
        layout.Controls.Add(rows,0,2);
        var info=new FlowLayoutPanel { FlowDirection=FlowDirection.TopDown,AutoSize=true,WrapContents=false,Margin=Padding.Empty };
        summary=StudioUi.Label("",StudioUi.Strong,StudioUi.Text); error=StudioUi.Label("",StudioUi.Body,HostTheme.Coral); error.MaximumSize=new Size(760,0);
        info.Controls.Add(summary); info.Controls.Add(error); layout.Controls.Add(info,0,3);
        var footer=new TableLayoutPanel { Dock=DockStyle.Fill,AutoSize=true,ColumnCount=2,Margin=new Padding(0,6,0,0) };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100)); footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        add=StudioUi.Button("Adım ekle",AddStep,Tone.Neutral,"plus");
        var buttons=new FlowLayoutPanel { AutoSize=true,FlowDirection=FlowDirection.RightToLeft,WrapContents=false,Margin=Padding.Empty };
        var save=StudioUi.Button("Kaydet",Save,Tone.Primary,"check"); var cancel=StudioUi.Button("Vazgeç",()=>DialogResult=DialogResult.Cancel,Tone.Ghost);
        save.Margin=cancel.Margin=new Padding(10,0,0,0); buttons.Controls.Add(save); buttons.Controls.Add(cancel);
        footer.Controls.Add(add,0,0); footer.Controls.Add(buttons,1,0); layout.Controls.Add(footer,0,4);
        Controls.Add(layout); CancelButton=cancel;
        Rebuild();
    }

    private int RowWidth=>Math.Max(560,rows.ClientSize.Width-rows.Padding.Horizontal-4);

    private void AddStep() {
        if(steps.Count>=12) return;
        steps.Add(new ActionDefinition { Kind="media",Target="playPause" }); Rebuild();
    }
    private void Rebuild() {
        var old=rows.Controls.Cast<Control>().ToArray();
        rows.SuspendLayout(); rows.Controls.Clear(); foreach(var c in old) c.Dispose();
        for(int i=0;i<steps.Count;i++) rows.Controls.Add(Row(i));
        if(steps.Count==0) rows.Controls.Add(StudioUi.Label("Henüz adım yok. “Adım ekle” ile başlayın.",StudioUi.Body).Pad(new Padding(10)));
        rows.ResumeLayout(); add.Enabled=steps.Count<12; Check(false);
        if(focusRow is int f&&f<steps.Count&&rows.Controls[f] is Card row&&row.Controls.Count>1) row.Controls[1].Focus(); // keep keyboard position
        focusRow=null;
    }
    private int? focusRow;
    private Control Row(int index) {
        var step=steps[index];
        var card=new Card { FlowDirection=FlowDirection.LeftToRight,AutoSize=false,Width=RowWidth,Height=54,Radius=10,Padding=new Padding(10,9,10,9),Margin=new Padding(0,0,0,8) };
        card.Controls.Add(StudioUi.Label($"{index+1}.",StudioUi.Strong,Color.White).Pad(new Padding(0,8,8,0)));
        var kind=StudioUi.Combo(); kind.Width=170; kind.AccessibleName=$"{index+1}. adım türü"; kind.Margin=new Padding(0,4,10,0);
        foreach(var k in StepKinds) kind.Items.Add(k.Name);
        kind.SelectedIndex=Array.FindIndex(StepKinds,k=>k.Kind==step.Kind);
        kind.SelectionChangeCommitted+=(_,_)=>{
            var next=StepKinds[kind.SelectedIndex].Kind; if(next==steps[index].Kind) return;
            steps[index]=new ActionDefinition { Kind=next,Target=next=="media"?"playPause":"",DelayMs=next=="delay"?500:0 };
            focusRow=index; BeginInvoke(new Action(Rebuild)); // the combo raising this event is disposed by Rebuild
        };
        card.Controls.Add(kind);
        card.Controls.Add(Editor(step,index));
        var tools=new FlowLayoutPanel { AutoSize=true,WrapContents=false,Margin=Padding.Empty };
        var up=StudioUi.IconButton("next","Yukarı taşı",()=>Swap(index,index-1),tips); up.Text="↑"; up.Glyph=null; up.Enabled=index>0;
        var down=StudioUi.IconButton("next","Aşağı taşı",()=>Swap(index,index+1),tips); down.Text="↓"; down.Glyph=null; down.Enabled=index<steps.Count-1;
        var remove=StudioUi.IconButton("trash","Adımı sil",()=>{ steps.RemoveAt(index); BeginInvoke(new Action(Rebuild)); },tips,Tone.Danger);
        foreach(var b in new[] { up,down,remove }) { b.Margin=new Padding(6,0,0,0); tools.Controls.Add(b); }
        card.Controls.Add(tools);
        return card;
    }
    private Control Editor(ActionDefinition step,int index) {
        const int width=300; var margin=new Padding(0,4,6,0);
        switch(step.Kind) {
            case "app": {
                var app=catalog.Find(step.Target);
                var button=StudioUi.Button(app?.Name??(step.Target.Length==0?" Uygulama seç":"Uygulama bulunamadı · yeniden seç"),()=>{
                    using var picker=new ApplicationPicker(catalog); // returns a selection, never launches
                    if(picker.ShowDialog(this)==DialogResult.OK&&picker.SelectedApplication is { } chosen) { steps[index].Target=chosen.Id; BeginInvoke(new Action(Rebuild)); }
                },step.Target.Length==0?Tone.Primary:Tone.Neutral,"app");
                button.AutoSize=false; button.Size=new Size(width,34); button.LeftAligned=true; button.Margin=new Padding(0,0,6,0); return button;
            }
            case "folder": {
                var button=StudioUi.Button(step.Target.Length==0?"Klasör seç":step.Target,()=>{
                    using var dialog=new FolderBrowserDialog { Description="Adımın açacağı klasör",UseDescriptionForTitle=true,ShowNewFolderButton=false };
                    if(dialog.ShowDialog(this)==DialogResult.OK&&Path.IsPathFullyQualified(dialog.SelectedPath)) { steps[index].Target=dialog.SelectedPath; BeginInvoke(new Action(Rebuild)); }
                },step.Target.Length==0?Tone.Primary:Tone.Neutral,"folder");
                button.AutoSize=false; button.Size=new Size(width,34); button.LeftAligned=true; button.Margin=new Padding(0,0,6,0); tips.SetToolTip(button,step.Target); return button;
            }
            case "url" or "hotkey": {
                var box=StudioUi.Input(step.Kind=="url"?"https://ornek.com":"Ctrl+Shift+S"); box.Text=step.Target; box.Width=width; box.Margin=margin; box.MaxLength=2048; box.AccessibleName=$"{index+1}. adım hedefi";
                box.TextChanged+=(_,_)=>{ steps[index].Target=box.Text.Trim(); Check(false); }; return box;
            }
            case "media": {
                var combo=StudioUi.Combo(); combo.Width=width; combo.Margin=margin; combo.AccessibleName=$"{index+1}. adım medya eylemi";
                foreach(var m in TileInspector.MediaCommands) combo.Items.Add(m.Name);
                combo.SelectedIndex=Math.Max(0,Array.FindIndex(TileInspector.MediaCommands,m=>m.Target==step.Target));
                combo.SelectionChangeCommitted+=(_,_)=>{ steps[index].Target=TileInspector.MediaCommands[combo.SelectedIndex].Target; Check(false); }; return combo;
            }
            case "delay": {
                var row=new FlowLayoutPanel { AutoSize=true,WrapContents=false,Margin=margin };
                var number=new NumericUpDown { Minimum=0,Maximum=5000,Increment=100,Value=Math.Clamp(step.DelayMs,0,5000),Width=90,BackColor=StudioUi.Raised,ForeColor=StudioUi.Text,BorderStyle=BorderStyle.FixedSingle,AccessibleName=$"{index+1}. adım bekleme (ms)" };
                number.ValueChanged+=(_,_)=>{ steps[index].DelayMs=(int)number.Value; Check(false); };
                row.Controls.Add(number); row.Controls.Add(StudioUi.Label("ms (en fazla 5000)",StudioUi.Body).Pad(new Padding(8,4,0,0))); return row;
            }
            default: return StudioUi.Label("Tüm ekranlar Resimler › OmnexDeck klasörüne kaydedilir.",StudioUi.Small).Pad(new Padding(0,9,6,0));
        }
    }
    private void Swap(int a,int b) {
        if(a<0||b<0||a>=steps.Count||b>=steps.Count) return;
        (steps[a],steps[b])=(steps[b],steps[a]); BeginInvoke(new Action(Rebuild));
    }
    private ActionDefinition Build()=>new() { Kind="sequence",Steps=steps.Select(s=>WorkspaceJson.Clone(s)).ToList() };
    private bool Check(bool showEmpty) {
        var total=steps.Where(s=>s.Kind=="delay").Sum(s=>s.DelayMs);
        summary.Text=$"{steps.Count}/12 adım · toplam bekleme {total/1000.0:0.#} / 30 sn";
        summary.ForeColor=total>30000?HostTheme.Coral:StudioUi.Text;
        if(steps.Count==0&&!showEmpty) { error.Text=""; return false; }
        try { WorkspaceRules.ValidateAction(Build()); error.Text=""; return true; }
        catch(ArgumentException ex) { var bad=FirstInvalid(); error.Text=(bad>=0?$"{bad+1}. adım: ":"")+ex.Message; return false; }
    }
    private int FirstInvalid() {
        for(int i=0;i<steps.Count;i++) { try { WorkspaceRules.ValidateAction(steps[i],true); } catch(ArgumentException) { return i; } }
        return -1;
    }
    private void Save() { if(!Check(true)) return; Result=Build(); DialogResult=DialogResult.OK; }
    protected override void Dispose(bool disposing) { if(disposing) tips.Dispose(); base.Dispose(disposing); }
}
