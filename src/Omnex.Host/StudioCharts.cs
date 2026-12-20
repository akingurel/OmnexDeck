using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace Omnex.Host;

internal enum Tone { Neutral, Primary, Danger, Ghost }

/// <summary>Studio visual tokens and styled dialogs. Colors extend HostTheme; fonts are app-lifetime singletons.</summary>
internal static class StudioUi
{
    internal static readonly Color Bg=HostTheme.Ink, Rail=Color.FromArgb(10,20,48), Surface=Color.FromArgb(16,31,70), Raised=Color.FromArgb(26,47,100),
        Line=Color.FromArgb(40,64,122), Text=Color.FromArgb(238,243,255), Muted=HostTheme.Muted, Dim=Color.FromArgb(108,125,162),
        Purple=Color.FromArgb(136,96,255), Amber=Color.FromArgb(255,184,76), Sky=Color.FromArgb(98,150,255);
    internal static readonly Font Small=new("Segoe UI",9f), Body=new("Segoe UI",10f), Strong=new("Segoe UI Semibold",10f), Title=new("Segoe UI Semibold",13f),
        Heading=new("Segoe UI Semibold",19f), Display=new("Segoe UI Semibold",28f), CapsFont=new("Segoe UI Semibold",8.25f), Mono=new("Consolas",11f);

    internal static Color TileColor(string? name)=>name switch { "navy"=>Color.FromArgb(34,64,138),"blue"=>HostTheme.Blue,"coral"=>HostTheme.Coral,"mint"=>HostTheme.Mint,"purple"=>Purple,"amber"=>Amber,_=>Raised };
    internal static Color OnTile(string? name)=>name is "mint" or "amber"?Bg:Color.White;
    internal static Color Mix(Color a,Color b,float t)=>Color.FromArgb((int)(a.A+(b.A-a.A)*t),(int)(a.R+(b.R-a.R)*t),(int)(a.G+(b.G-a.G)*t),(int)(a.B+(b.B-a.B)*t));

    internal static GraphicsPath Round(RectangleF r,float radius) {
        var path=new GraphicsPath(); float d=Math.Max(1f,Math.Min(radius*2,Math.Min(r.Width,r.Height)));
        path.AddArc(r.X,r.Y,d,d,180,90); path.AddArc(r.Right-d,r.Y,d,d,270,90); path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90); path.AddArc(r.X,r.Bottom-d,d,d,90,90);
        path.CloseFigure(); return path;
    }
    internal static void Fill(Graphics g,RectangleF r,float radius,Color color) { if(r.Width<1||r.Height<1) return; using var path=Round(r,radius); using var brush=new SolidBrush(color); g.FillPath(brush,path); }
    internal static void Stroke(Graphics g,RectangleF r,float radius,Color color,float width=1f,bool dashed=false) {
        if(r.Width<1||r.Height<1) return; using var path=Round(r,radius); using var pen=new Pen(color,width); if(dashed) pen.DashPattern=[4f,3f]; g.DrawPath(pen,path);
    }
    internal static Label Label(string text,Font font,Color? color=null)=>new() { Text=text,AutoSize=true,Font=font,ForeColor=color??Muted,BackColor=Color.Transparent,Margin=new Padding(0,2,0,6),UseMnemonic=false };
    internal static Label Caps(string text)=>Label(text,CapsFont,Dim).Pad(new Padding(0,14,0,6));
    internal static T Pad<T>(this T control,Padding margin) where T:Control { control.Margin=margin; return control; }
    internal static StudioButton Button(string text,Action click,Tone tone=Tone.Neutral,string? glyph=null) {
        var b=new StudioButton { Text=text,Tone=tone,Glyph=glyph,AccessibleName=text }; b.Click+=(_,_)=>click(); return b;
    }
    internal static StudioButton IconButton(string glyph,string name,Action click,ToolTip tips,Tone tone=Tone.Neutral) {
        var b=Button("",click,tone,glyph); b.AccessibleName=name; b.AutoSize=false; b.Size=new Size(40,34); tips.SetToolTip(b,name); return b;
    }
    internal static TextBox Input(string? placeholder=null)=>new() { BackColor=Raised,ForeColor=Text,BorderStyle=BorderStyle.FixedSingle,Font=Body,PlaceholderText=placeholder??"" };
    internal static ComboBox Combo()=>new() { DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.Flat,BackColor=Raised,ForeColor=Text,Font=Body };

    /// <summary>Styled modal. Returns 1-based index of the chosen button, 0 for cancel/Esc. <paramref name="accept"/> may veto a choice.</summary>
    internal static int Dialog(IWin32Window owner,string title,string message,Control? extra,string cancelText,Func<int,bool>? accept,params (string Text,Tone Tone)[] buttons) {
        using var form=new Form { Text=title,FormBorderStyle=FormBorderStyle.FixedDialog,StartPosition=FormStartPosition.CenterParent,ShowInTaskbar=false,MinimizeBox=false,MaximizeBox=false,
            BackColor=Bg,ForeColor=Text,Font=Body,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,Padding=new Padding(0,0,26,20) };
        var stack=new FlowLayoutPanel { FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoSize=true,Location=new Point(26,22),Margin=Padding.Empty };
        var heading=Label(title,Title,Color.White); heading.MaximumSize=new Size(480,0); stack.Controls.Add(heading);
        var body=Label(message,Body); body.MaximumSize=new Size(480,0); body.Margin=new Padding(0,6,0,10); stack.Controls.Add(body);
        if(extra is not null) { extra.Width=480; stack.Controls.Add(extra); }
        var row=new FlowLayoutPanel { FlowDirection=FlowDirection.RightToLeft,WrapContents=false,AutoSize=true,MinimumSize=new Size(480,0),Margin=new Padding(0,16,0,0) };
        int result=0;
        for(int i=0;i<buttons.Length;i++) {
            int index=i+1;
            var b=Button(buttons[i].Text,()=>{ if(accept is null||accept(index)) { result=index; form.DialogResult=DialogResult.OK; } },buttons[i].Tone);
            b.Margin=new Padding(10,0,0,0); row.Controls.Add(b); if(i==0) form.AcceptButton=b;
        }
        var cancel=Button(cancelText,()=>form.DialogResult=DialogResult.Cancel,buttons.Length==0?Tone.Primary:Tone.Ghost); cancel.Margin=new Padding(10,0,0,0);
        row.Controls.Add(cancel); form.CancelButton=cancel; if(buttons.Length==0) form.AcceptButton=cancel;
        stack.Controls.Add(row); form.Controls.Add(stack);
        if(extra is TextBox) form.ActiveControl=extra;
        return form.ShowDialog(owner)==DialogResult.OK?result:0;
    }
    internal static void Notice(IWin32Window owner,string title,string message,Control? extra=null)=>Dialog(owner,title,message,extra,"Tamam",null);
    internal static string? Prompt(IWin32Window owner,string title,string message,string initial,int max) {
        var box=Input(); box.Text=initial; box.MaxLength=max; box.Margin=new Padding(0,4,0,0); box.AccessibleName=title;
        string? value=null;
        var chosen=Dialog(owner,title,message,box,"Vazgeç",_=>{
            var text=box.Text.Trim();
            if(text.Length<1||text.Length>max||text.Any(char.IsControl)) { box.BackColor=Color.FromArgb(92,30,46); return false; }
            value=text; return true;
        },("Kaydet",Tone.Primary));
        return chosen==1?value:null;
    }
}

/// <summary>Owner-drawn rounded button; keeps native Button focus, keyboard and Accept/Cancel semantics.</summary>
internal sealed class StudioButton : Button
{
    private bool hover,pressed;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Tone Tone { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public string? Glyph { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool Selected { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool LeftAligned { get; set; }
    public StudioButton() {
        SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
        FlatStyle=FlatStyle.Flat; FlatAppearance.BorderSize=0; Font=StudioUi.Strong; ForeColor=Color.White; Cursor=Cursors.Hand;
        AutoSize=true; AutoSizeMode=AutoSizeMode.GrowAndShrink; Margin=new Padding(0,0,8,0); UseMnemonic=false;
    }
    public override Size GetPreferredSize(Size proposed) {
        int text=string.IsNullOrEmpty(Text)?0:TextRenderer.MeasureText(Text,Font,Size.Empty,TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine).Width;
        int width=text+(Glyph is null?30:text>0?56:20);
        return new Size(Math.Max(width,text==0?40:84),36);
    }
    protected override void OnMouseEnter(EventArgs e) { hover=true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover=pressed=false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { if(e.Button==MouseButtons.Left) { pressed=true; Invalidate(); } base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { pressed=false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnPaint(PaintEventArgs e) {
        var g=e.Graphics; g.SmoothingMode=SmoothingMode.AntiAlias; var back=Parent?.BackColor??StudioUi.Bg; g.Clear(back);
        var fill=Tone switch { Tone.Primary=>HostTheme.Blue, Tone.Danger=>Color.FromArgb(74,28,46), Tone.Ghost=>Selected?StudioUi.Raised:back, _=>StudioUi.Raised };
        if(!Enabled) fill=StudioUi.Mix(fill,StudioUi.Bg,0.55f); else if(pressed) fill=StudioUi.Mix(fill,Color.Black,0.22f); else if(hover) fill=StudioUi.Mix(fill,Color.White,Tone==Tone.Ghost?0.07f:0.13f);
        var r=new RectangleF(0.5f,0.5f,Width-1.5f,Height-1.5f); StudioUi.Fill(g,r,9,fill);
        if(Selected) using(var bar=new SolidBrush(HostTheme.Mint)) g.FillRectangle(bar,new RectangleF(4,Height*0.28f,3,Height*0.44f));
        if(Focused&&ShowFocusCues) StudioUi.Stroke(g,RectangleF.Inflate(r,-1.5f,-1.5f),8,HostTheme.Mint,1.6f);
        var fore=!Enabled?StudioUi.Dim:Tone==Tone.Danger?Color.FromArgb(255,150,152):Tone==Tone.Ghost&&!Selected?StudioUi.Text:Color.White;
        const TextFormatFlags flags=TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix;
        int textWidth=Text.Length==0?0:TextRenderer.MeasureText(Text,Font,Size.Empty,TextFormatFlags.NoPrefix).Width;
        int x=LeftAligned?18:0;
        if(Glyph is not null) {
            const int size=18; int total=size+(textWidth>0?8+textWidth:0); int gx=LeftAligned?18:Math.Max(4,(Width-total)/2);
            VectorIcons.Draw(g,Glyph,new RectangleF(gx,(Height-size)/2f,size,size),fore); x=gx+size+8;
            if(textWidth>0) TextRenderer.DrawText(g,Text,Font,new Rectangle(x,0,Math.Max(1,Width-x-6),Height),fore,flags|TextFormatFlags.Left);
        } else TextRenderer.DrawText(g,Text,Font,new Rectangle(x,0,Width-x,Height),fore,flags|(LeftAligned?TextFormatFlags.Left:TextFormatFlags.HorizontalCenter));
    }
}

/// <summary>Rounded surface that lays out children top-down (or as a row) and paints its own corners.</summary>
internal class Card : FlowLayoutPanel
{
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public int Radius { get; set; }=14;
    public Card() {
        FlowDirection=FlowDirection.TopDown; WrapContents=false; AutoSize=true; AutoSizeMode=AutoSizeMode.GrowAndShrink;
        Padding=new Padding(18,14,18,16); BackColor=StudioUi.Surface; DoubleBuffered=true; ResizeRedraw=true; Margin=new Padding(0,0,0,14);
    }
    protected override void OnPaintBackground(PaintEventArgs e) {
        e.Graphics.Clear(Parent?.BackColor??StudioUi.Bg); e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
        StudioUi.Fill(e.Graphics,new RectangleF(0,0,Width-1,Height-1),Radius,BackColor);
    }
}

/// <summary>Resolves real app/asset icons to detached bitmap copies (no file locks); owns and disposes every bitmap.</summary>
internal sealed class IconCache : IDisposable
{
    private readonly Dictionary<string,Bitmap> images=new(StringComparer.Ordinal);
    private readonly HashSet<string> failed=new(StringComparer.Ordinal);
    private static bool Soft(Exception ex)=>ex is IOException or UnauthorizedAccessException or ArgumentException or OutOfMemoryException or ExternalException;
    public Image? Get(string key,Func<string?> locate) {
        if(images.TryGetValue(key,out var hit)) return hit;
        if(failed.Contains(key)) return null;
        string? path; try { path=locate(); } catch(Exception ex) when(Soft(ex)) { path=null; }
        if(path is null) return null; // not cached: the catalog may extract the icon later
        try { using var stream=new MemoryStream(File.ReadAllBytes(path)); using var raw=Image.FromStream(stream); var copy=new Bitmap(raw); images[key]=copy; return copy; }
        catch(Exception ex) when(Soft(ex)) { failed.Add(key); return null; }
    }
    /// <summary>Icon of an imported legacy EXE binding; reads icon resources only, never starts the file.</summary>
    public Image? GetLegacy(string exe) {
        var key="legacy:"+exe;
        if(images.TryGetValue(key,out var hit)) return hit;
        if(failed.Contains(key)||!File.Exists(exe)) return null;
        try { using var icon=Icon.ExtractAssociatedIcon(exe); if(icon is null) { failed.Add(key); return null; } var bitmap=icon.ToBitmap(); images[key]=bitmap; return bitmap; }
        catch(Exception ex) when(Soft(ex)) { failed.Add(key); return null; }
    }
    public void Dispose() { foreach(var image in images.Values) image.Dispose(); images.Clear(); failed.Clear(); }
}

internal static class VectorIcons
{
    internal static readonly Dictionary<string,string> Names=new() {
        ["auto"]="Otomatik",["app"]="Uygulama",["globe"]="Web",["code"]="Kod",["music"]="Müzik",["capture"]="Ekran görüntüsü",["play"]="Oynat",["mute"]="Sessiz",
        ["minus"]="Azalt",["plus"]="Artır",["ram"]="RAM",["folder"]="Klasör",["keyboard"]="Klavye",["sequence"]="Çoklu eylem",["mic"]="Mikrofon",["next"]="Sonraki",["previous"]="Önceki" };
    public static void Draw(Graphics g,string key,RectangleF r,Color color) {
        float s=Math.Min(r.Width,r.Height), x=r.X+(r.Width-s)/2, y=r.Y+(r.Height-s)/2;
        PointF P(float a,float b)=>new(x+a*s,y+b*s);
        RectangleF R(float a,float b,float w,float h)=>new(x+a*s,y+b*s,w*s,h*s);
        var mode=g.SmoothingMode; g.SmoothingMode=SmoothingMode.AntiAlias;
        using var pen=new Pen(color,Math.Max(1.4f,s*0.085f)) { StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round };
        using var brush=new SolidBrush(color);
        switch(key) {
            case "globe": g.DrawEllipse(pen,R(.12f,.12f,.76f,.76f)); g.DrawEllipse(pen,R(.33f,.12f,.34f,.76f)); g.DrawLine(pen,P(.12f,.5f),P(.88f,.5f)); break;
            case "code": g.DrawLines(pen,new[]{P(.34f,.26f),P(.1f,.5f),P(.34f,.74f)}); g.DrawLines(pen,new[]{P(.66f,.26f),P(.9f,.5f),P(.66f,.74f)}); g.DrawLine(pen,P(.57f,.18f),P(.43f,.82f)); break;
            case "music": g.DrawLines(pen,new[]{P(.38f,.72f),P(.38f,.2f),P(.8f,.12f),P(.8f,.62f)}); g.FillEllipse(brush,R(.17f,.62f,.24f,.2f)); g.FillEllipse(brush,R(.59f,.54f,.24f,.2f)); break;
            case "capture":
                foreach(var (a,b,dx,dy) in new[]{(.12f,.12f,1f,1f),(.88f,.12f,-1f,1f),(.12f,.88f,1f,-1f),(.88f,.88f,-1f,-1f)}) g.DrawLines(pen,new[]{P(a,b+dy*.22f),P(a,b),P(a+dx*.22f,b)});
                g.DrawEllipse(pen,R(.36f,.36f,.28f,.28f)); break;
            case "play": g.FillPolygon(brush,new[]{P(.28f,.16f),P(.28f,.84f),P(.84f,.5f)}); break;
            case "pause": g.FillRectangle(brush,R(.24f,.18f,.18f,.64f)); g.FillRectangle(brush,R(.58f,.18f,.18f,.64f)); break;
            case "next": g.FillPolygon(brush,new[]{P(.16f,.2f),P(.16f,.8f),P(.62f,.5f)}); g.DrawLine(pen,P(.78f,.22f),P(.78f,.78f)); break;
            case "previous": g.FillPolygon(brush,new[]{P(.84f,.2f),P(.84f,.8f),P(.38f,.5f)}); g.DrawLine(pen,P(.22f,.22f),P(.22f,.78f)); break;
            case "mute": g.FillPolygon(brush,new[]{P(.1f,.38f),P(.28f,.38f),P(.5f,.18f),P(.5f,.82f),P(.28f,.62f),P(.1f,.62f)}); g.DrawLine(pen,P(.64f,.38f),P(.88f,.62f)); g.DrawLine(pen,P(.88f,.38f),P(.64f,.62f)); break;
            case "minus": g.DrawLine(pen,P(.2f,.5f),P(.8f,.5f)); break;
            case "plus": g.DrawLine(pen,P(.2f,.5f),P(.8f,.5f)); g.DrawLine(pen,P(.5f,.2f),P(.5f,.8f)); break;
            case "ram": g.DrawRectangle(pen,x+.12f*s,y+.3f*s,.76f*s,.4f*s); foreach(var px in new[]{.28f,.44f,.6f,.76f}) { g.DrawLine(pen,P(px-.04f,.7f),P(px-.04f,.84f)); g.DrawLine(pen,P(px-.04f,.16f),P(px-.04f,.3f)); } break;
            case "folder": g.DrawPolygon(pen,new[]{P(.1f,.24f),P(.4f,.24f),P(.48f,.34f),P(.9f,.34f),P(.9f,.8f),P(.1f,.8f)}); break;
            case "keyboard": using(var path=StudioUi.Round(R(.06f,.26f,.88f,.5f),s*.08f)) g.DrawPath(pen,path); foreach(var kx in new[]{.24f,.42f,.6f,.78f}) g.FillEllipse(brush,R(kx-.04f,.38f,.08f,.08f)); g.DrawLine(pen,P(.3f,.62f),P(.7f,.62f)); break;
            case "sequence": foreach(var ly in new[]{.24f,.5f,.76f}) { g.FillEllipse(brush,R(.12f,ly-.07f,.14f,.14f)); g.DrawLine(pen,P(.38f,ly),P(.88f,ly)); } break;
            case "mic": using(var path=StudioUi.Round(R(.37f,.1f,.26f,.46f),s*.13f)) g.DrawPath(pen,path); g.DrawArc(pen,R(.22f,.2f,.56f,.5f),20,140); g.DrawLine(pen,P(.5f,.7f),P(.5f,.88f)); g.DrawLine(pen,P(.36f,.88f),P(.64f,.88f)); break;
            case "app": foreach(var (a,b) in new[]{(.12f,.12f),(.54f,.12f),(.12f,.54f),(.54f,.54f)}) using(var path=StudioUi.Round(R(a,b,.34f,.34f),s*.08f)) g.DrawPath(pen,path); break;
            case "broom": g.DrawLine(pen,P(.84f,.1f),P(.5f,.48f)); g.FillPolygon(brush,new[]{P(.4f,.4f),P(.64f,.6f),P(.48f,.9f),P(.1f,.76f)}); break;
            case "undo": g.DrawLines(pen,new[]{P(.34f,.18f),P(.14f,.38f),P(.34f,.58f)}); g.DrawBezier(pen,P(.16f,.38f),P(.62f,.3f),P(.92f,.5f),P(.68f,.84f)); break;
            case "check": g.DrawLines(pen,new[]{P(.16f,.52f),P(.4f,.76f),P(.86f,.26f)}); break;
            case "edit": g.DrawLine(pen,P(.24f,.76f),P(.74f,.26f)); g.DrawLine(pen,P(.16f,.88f),P(.4f,.88f)); break;
            case "copy": g.DrawRectangle(pen,x+.32f*s,y+.32f*s,.52f*s,.52f*s); g.DrawLines(pen,new[]{P(.16f,.66f),P(.16f,.16f),P(.66f,.16f)}); break;
            case "trash": g.DrawLine(pen,P(.16f,.26f),P(.84f,.26f)); g.DrawLine(pen,P(.4f,.14f),P(.6f,.14f)); g.DrawLines(pen,new[]{P(.26f,.26f),P(.32f,.86f),P(.68f,.86f),P(.74f,.26f)}); break;
            case "link": g.DrawEllipse(pen,R(.08f,.34f,.48f,.32f)); g.DrawEllipse(pen,R(.44f,.34f,.48f,.32f)); break;
            case "shield": g.DrawPolygon(pen,new[]{P(.5f,.1f),P(.86f,.24f),P(.8f,.6f),P(.5f,.9f),P(.2f,.6f),P(.14f,.24f)}); break;
            default: foreach(var (a,b) in new[]{(.2f,.2f),(.56f,.2f),(.2f,.56f),(.56f,.56f)}) g.FillEllipse(brush,R(a,b,.24f,.24f)); break; // "auto"
        }
        g.SmoothingMode=mode;
    }
}

/// <summary>Header gauge: real value or an em dash when the sample is missing or stale.</summary>
internal sealed class MetricPill : Control
{
    private readonly string title; private readonly Color accent; private float? percent; private string sub="";
    public MetricPill(string title,Color accent) {
        this.title=title; this.accent=accent; SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
        Size=new Size(126,46); Margin=new Padding(8,0,0,0); AccessibleRole=AccessibleRole.StaticText; AccessibleName=title;
    }
    public void Set(float? value,float? temperature) {
        var text=temperature is { } t?$"{t:0}°C":"";
        if(value==percent&&text==sub) return;
        percent=value; sub=text; AccessibleDescription=value is { } v?$"{v:0}% {text}":"veri yok"; Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e) {
        var g=e.Graphics; g.SmoothingMode=SmoothingMode.AntiAlias; g.Clear(Parent?.BackColor??StudioUi.Rail);
        StudioUi.Fill(g,new RectangleF(0.5f,0.5f,Width-1.5f,Height-1.5f),10,StudioUi.Surface);
        TextRenderer.DrawText(g,title,StudioUi.CapsFont,new Point(11,5),StudioUi.Dim);
        TextRenderer.DrawText(g,percent is { } p?$"{p:0}%":"—",StudioUi.Title,new Rectangle(9,15,Width-18,24),Color.White,TextFormatFlags.Left|TextFormatFlags.VerticalCenter);
        if(sub.Length>0) TextRenderer.DrawText(g,sub,StudioUi.Small,new Rectangle(0,15,Width-11,24),StudioUi.Muted,TextFormatFlags.Right|TextFormatFlags.VerticalCenter);
        var bar=new RectangleF(11,Height-8,Width-22,3); StudioUi.Fill(g,bar,1.5f,StudioUi.Line);
        if(percent is { } v) StudioUi.Fill(g,new RectangleF(bar.X,bar.Y,bar.Width*Math.Clamp(v,0,100)/100f,bar.Height),1.5f,accent);
    }
}

/// <summary>CPU/GPU/RAM history from StudioServices.Snapshot().History. Only real samples are drawn; gaps break the line.</summary>
internal sealed class HistoryChart : Control
{
    private static readonly (string Name,Color Color,Func<HistoryPoint,float?> Value)[] Series=[("CPU",StudioUi.Sky,p=>p.CpuLoad),("GPU",HostTheme.Mint,p=>p.GpuLoad),("RAM",HostTheme.Coral,p=>p.MemoryLoad)];
    private HistoryPoint[] points=[];
    public HistoryChart() { SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true); AccessibleName="CPU, GPU ve RAM geçmişi"; }
    public void SetPoints(HistoryPoint[] value) { points=value; Invalidate(); }
    protected override void OnPaint(PaintEventArgs e) {
        var g=e.Graphics; g.SmoothingMode=SmoothingMode.AntiAlias; g.Clear(Parent?.BackColor??StudioUi.Bg);
        StudioUi.Fill(g,new RectangleF(0,0,Width-1,Height-1),14,StudioUi.Surface);
        TextRenderer.DrawText(g,"Son 10 dakika",StudioUi.Strong,new Point(18,12),Color.White);
        var end=DateTimeOffset.UtcNow; var start=end.AddMinutes(-10);
        var latest=points.Length>0&&end-points[^1].SampledAt<TimeSpan.FromSeconds(10)?points[^1]:null; // stale values are not presented as current
        int lx=Width-18;
        for(int i=Series.Length-1;i>=0;i--) {
            var s=Series[i]; var value=latest is null?null:s.Value(latest); var text=$"{s.Name} {(value is { } v?$"{v:0}%":"—")}";
            lx-=TextRenderer.MeasureText(text,StudioUi.Small).Width; TextRenderer.DrawText(g,text,StudioUi.Small,new Point(lx,14),StudioUi.Muted);
            lx-=14; StudioUi.Fill(g,new RectangleF(lx,18,9,9),3,s.Color); lx-=12;
        }
        var plot=new RectangleF(50,44,Width-68,Height-74); if(plot.Width<40||plot.Height<30) return;
        using(var grid=new Pen(Color.FromArgb(34,56,108)))
            for(int pct=0;pct<=100;pct+=25) { float y=plot.Bottom-plot.Height*pct/100f; g.DrawLine(grid,plot.X,y,plot.Right,y); TextRenderer.DrawText(g,$"{pct}%",StudioUi.Small,new Rectangle(4,(int)y-9,40,18),StudioUi.Dim,TextFormatFlags.Right|TextFormatFlags.VerticalCenter); }
        TextRenderer.DrawText(g,"10 dk önce",StudioUi.Small,new Point((int)plot.X,(int)plot.Bottom+6),StudioUi.Dim);
        TextRenderer.DrawText(g,"şimdi",StudioUi.Small,new Rectangle((int)plot.Right-80,(int)plot.Bottom+6,80,18),StudioUi.Dim,TextFormatFlags.Right);
        if(!points.Any(p=>p.SampledAt>=start)) { TextRenderer.DrawText(g,"Henüz gerçek örnek yok. Sensör verisi geldikçe çizilir.",StudioUi.Body,Rectangle.Round(plot),StudioUi.Muted,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.WordBreak); return; }
        float X(DateTimeOffset t)=>plot.X+(float)((t-start).TotalSeconds/600.0)*plot.Width;
        float Y(float v)=>plot.Bottom-plot.Height*Math.Clamp(v,0,100)/100f;
        foreach(var s in Series) {
            using var pen=new Pen(s.Color,2f) { LineJoin=LineJoin.Round }; using var dot=new SolidBrush(s.Color);
            var run=new List<PointF>(); DateTimeOffset? previous=null;
            void Flush() { if(run.Count>1) g.DrawLines(pen,run.ToArray()); else if(run.Count==1) g.FillEllipse(dot,run[0].X-2,run[0].Y-2,4,4); run.Clear(); }
            foreach(var p in points) {
                if(p.SampledAt<start) continue;
                var v=s.Value(p);
                if(v is null||(previous is { } q&&(p.SampledAt-q).TotalSeconds>8)) Flush();
                if(v is { } value) run.Add(new PointF(X(p.SampledAt),Y(value)));
                previous=p.SampledAt;
            }
            Flush();
        }
    }
}
