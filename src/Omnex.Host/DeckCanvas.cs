using System.Drawing.Drawing2D;
using Omnex.Core;

namespace Omnex.Host;

/// <summary>Live 6×3 phone preview. Selects, drags and keyboard-moves tiles; never executes a tile's action.</summary>
internal sealed class DeckCanvas : Control
{
    private PageDefinition? page;
    private string? selected, dragId;
    private Point downAt; private PointF grab; private bool dragging; private (int Col,int Row)? target;
    public Func<TileDefinition,Image?>? ResolveImage;
    public Func<TileDefinition,bool>? IsUnavailable;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public string Footer { get; set; }="";
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public string Rail { get; set; }="";
    public event Action<string?>? SelectionChanged;
    public event Action<string,int,int>? MoveRequested;
    public event Action<int,int>? AddRequested;
    public event Action? DeleteRequested;
    public event Action<string>? Notice;

    public DeckCanvas() {
        SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw|ControlStyles.Selectable,true);
        TabStop=true; BackColor=StudioUi.Bg; MinimumSize=new Size(380,240); AccessibleName="Deste önizlemesi"; AccessibleRole=AccessibleRole.Grouping;
    }
    public void Present(PageDefinition? value,string? selection) {
        page=value; selected=selection; CancelDrag();
        var tile=page?.Tiles.FirstOrDefault(t=>t.Id==selected);
        AccessibleDescription=tile is null?"Tuş seçili değil. Ok tuşlarıyla seçin, Ctrl+ok ile taşıyın.":$"{tile.Label}, sütun {tile.Column+1}, satır {tile.Row+1}";
        Invalidate();
    }

    internal static bool Fits(PageDefinition page,string? exclude,int c,int r,int w,int h)=>
        c>=0&&r>=0&&w>=1&&h>=1&&c+w<=WorkspaceRules.Columns&&r+h<=WorkspaceRules.Rows&&
        !page.Tiles.Any(t=>t.Id!=exclude&&c<t.Column+t.Width&&t.Column<c+w&&r<t.Row+t.Height&&t.Row<r+h);
    internal static string IconKey(TileDefinition t)=>t.Icon!="auto"?t.Icon:t.Action.Kind switch {
        "app" or "legacyApp"=>"app","folder"=>"folder","url"=>"globe","hotkey"=>"keyboard","screenshot"=>"capture","memoryClean"=>"ram","sequence"=>"sequence",
        "media"=>t.Action.Target switch { "playPause"=>"play","next"=>"next","previous"=>"previous","mute"=>"mute","volumeDown"=>"minus","volumeUp"=>"plus","microphone"=>"mic",_=>"play" },
        _=>"auto" };

    // ---------- geometry ----------
    private RectangleF Phone { get {
        float w=Width-36, h=Height-36; const float ratio=1.775f; // 568×320 dp landscape phone
        if(w/h>ratio) w=h*ratio; else h=w/ratio;
        return new RectangleF((Width-w)/2,(Height-h)/2,Math.Max(1,w),Math.Max(1,h));
    } }
    private RectangleF Screen=>RectangleF.Inflate(Phone,-Phone.Height*0.04f,-Phone.Height*0.04f);
    private RectangleF Grid { get { var s=Screen; float pad=s.Height*0.045f, rail=s.Height*0.12f, foot=s.Height*0.12f; return new RectangleF(s.X+pad,s.Y+rail,s.Width-pad*2,s.Height-rail-foot); } }
    private float Gap=>Math.Max(4f,Grid.Width*0.012f);
    private SizeF CellSize { get { var g=Grid; return new SizeF((g.Width-Gap*5)/6,(g.Height-Gap*2)/3); } }
    private RectangleF Cell(int c,int r,int w=1,int h=1) { var g=Grid; var size=CellSize; return new RectangleF(g.X+c*(size.Width+Gap),g.Y+r*(size.Height+Gap),size.Width*w+Gap*(w-1),size.Height*h+Gap*(h-1)); }
    private (int Col,int Row) CellAt(PointF p) { var g=Grid; var size=CellSize; return (Math.Clamp((int)Math.Floor((p.X-g.X)/(size.Width+Gap)),0,5),Math.Clamp((int)Math.Floor((p.Y-g.Y)/(size.Height+Gap)),0,2)); }
    private TileDefinition? TileAt(PointF p)=>page?.Tiles.LastOrDefault(t=>Cell(t.Column,t.Row,t.Width,t.Height).Contains(p));
    private TileDefinition? Current=>page?.Tiles.FirstOrDefault(t=>t.Id==selected);

    // ---------- input ----------
    private void Select(string? id) { if(id==selected) return; selected=id; Invalidate(); SelectionChanged?.Invoke(id); }
    private void CancelDrag() { dragId=null; dragging=false; target=null; Cursor=Cursors.Default; }
    protected override void OnMouseDown(MouseEventArgs e) {
        Focus(); base.OnMouseDown(e);
        if(e.Button!=MouseButtons.Left||page is null) return;
        var tile=TileAt(e.Location); Select(tile?.Id);
        if(tile is null) return;
        var rect=Cell(tile.Column,tile.Row,tile.Width,tile.Height); dragId=tile.Id; downAt=e.Location; grab=new PointF(e.X-rect.X,e.Y-rect.Y);
    }
    protected override void OnMouseMove(MouseEventArgs e) {
        base.OnMouseMove(e);
        if(dragId is null||e.Button!=MouseButtons.Left||page?.Tiles.FirstOrDefault(t=>t.Id==dragId) is not { } tile) { Cursor=page is not null&&TileAt(e.Location) is not null?Cursors.Hand:Cursors.Default; return; }
        if(!dragging&&Math.Abs(e.X-downAt.X)+Math.Abs(e.Y-downAt.Y)<6) return;
        dragging=true; Cursor=Cursors.SizeAll; var size=CellSize;
        var (c,r)=CellAt(new PointF(e.X-grab.X+size.Width/2,e.Y-grab.Y+size.Height/2));
        var next=(Math.Min(c,6-tile.Width),Math.Min(r,3-tile.Height));
        if(target!=next) { target=next; Invalidate(); }
    }
    protected override void OnMouseUp(MouseEventArgs e) {
        base.OnMouseUp(e);
        if(dragging&&target is { } t&&page?.Tiles.FirstOrDefault(x=>x.Id==dragId) is { } tile&&(t.Col!=tile.Column||t.Row!=tile.Row)) {
            if(Fits(page,tile.Id,t.Col,t.Row,tile.Width,tile.Height)) MoveRequested?.Invoke(tile.Id,t.Col,t.Row);
            else Notice?.Invoke("Bu konuma taşınamaz: başka bir tuşla çakışıyor.");
        }
        CancelDrag(); Invalidate();
    }
    protected override void OnMouseCaptureChanged(EventArgs e) { if(dragging&&!Capture) { CancelDrag(); Invalidate(); } base.OnMouseCaptureChanged(e); }
    protected override void OnMouseDoubleClick(MouseEventArgs e) {
        base.OnMouseDoubleClick(e);
        if(page is null||e.Button!=MouseButtons.Left||!Grid.Contains(e.Location)||TileAt(e.Location) is not null) return;
        var (c,r)=CellAt(e.Location); AddRequested?.Invoke(c,r);
    }
    protected override bool IsInputKey(Keys keyData)=>(keyData&~Keys.Control) is Keys.Left or Keys.Right or Keys.Up or Keys.Down||base.IsInputKey(keyData);
    protected override void OnKeyDown(KeyEventArgs e) {
        base.OnKeyDown(e);
        if(page is null) return;
        if(e.KeyCode==Keys.Delete&&selected is not null) { DeleteRequested?.Invoke(); e.Handled=true; return; }
        (int dx,int dy)=e.KeyCode switch { Keys.Left=>(-1,0),Keys.Right=>(1,0),Keys.Up=>(0,-1),Keys.Down=>(0,1),_=>(0,0) };
        if(dx==0&&dy==0) return;
        e.Handled=true;
        var current=Current;
        if(current is null) { Select(page.Tiles.OrderBy(t=>t.Row).ThenBy(t=>t.Column).FirstOrDefault()?.Id); return; }
        if(e.Control) {
            if(Fits(page,current.Id,current.Column+dx,current.Row+dy,current.Width,current.Height)) MoveRequested?.Invoke(current.Id,current.Column+dx,current.Row+dy);
            else Notice?.Invoke("Tuş bu yöne taşınamaz: sınır veya başka bir tuş var.");
            return;
        }
        float cx=current.Column+current.Width/2f, cy=current.Row+current.Height/2f;
        var next=page.Tiles.Where(t=>t.Id!=current.Id).Select(t=>(Tile:t,Dx:t.Column+t.Width/2f-cx,Dy:t.Row+t.Height/2f-cy))
            .Where(x=>dx!=0?Math.Sign(x.Dx)==dx&&Math.Abs(x.Dx)>0.01f:Math.Sign(x.Dy)==dy&&Math.Abs(x.Dy)>0.01f)
            .OrderBy(x=>dx!=0?Math.Abs(x.Dx)+Math.Abs(x.Dy)*2:Math.Abs(x.Dy)+Math.Abs(x.Dx)*2).Select(x=>x.Tile).FirstOrDefault();
        if(next is not null) Select(next.Id);
    }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    // ---------- painting ----------
    protected override void OnPaint(PaintEventArgs e) {
        var g=e.Graphics; g.SmoothingMode=SmoothingMode.AntiAlias; g.InterpolationMode=InterpolationMode.HighQualityBicubic; g.PixelOffsetMode=PixelOffsetMode.HighQuality;
        if(Width<40||Height<40) { g.Clear(StudioUi.Bg); return; } // minimized/collapsed: gradient brushes reject empty rectangles
        using(var back=new LinearGradientBrush(ClientRectangle,StudioUi.Bg,StudioUi.Rail,90f)) g.FillRectangle(back,ClientRectangle);
        var phone=Phone; var screen=Screen;
        StudioUi.Fill(g,new RectangleF(phone.X,phone.Y+10,phone.Width,phone.Height),phone.Height*0.09f,Color.FromArgb(70,0,0,0));
        StudioUi.Fill(g,phone,phone.Height*0.09f,Color.FromArgb(3,8,22));
        StudioUi.Stroke(g,phone,phone.Height*0.09f,StudioUi.Line,1.5f);
        StudioUi.Fill(g,screen,phone.Height*0.06f,Color.FromArgb(8,17,42));
        var railRect=new Rectangle((int)(screen.X+screen.Height*0.05f),(int)screen.Y,(int)(screen.Width-screen.Height*0.1f),(int)(screen.Height*0.12f));
        TextRenderer.DrawText(g,Rail,StudioUi.Small,railRect,StudioUi.Muted,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(g,"OMNEX",StudioUi.CapsFont,railRect,HostTheme.Mint,TextFormatFlags.Right|TextFormatFlags.VerticalCenter);
        var footRect=new Rectangle(railRect.X,(int)(screen.Bottom-screen.Height*0.12f),railRect.Width,(int)(screen.Height*0.12f));
        TextRenderer.DrawText(g,Footer,StudioUi.Small,footRect,StudioUi.Muted,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
        if(page is null) { TextRenderer.DrawText(g,"Sayfa yok",StudioUi.Title,Rectangle.Round(Grid),StudioUi.Muted,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter); return; }
        var size=CellSize; float radius=Math.Max(6f,Math.Min(size.Width,size.Height)*0.16f);
        var used=new bool[6,3];
        foreach(var t in page.Tiles) for(int x=t.Column;x<Math.Min(6,t.Column+t.Width);x++) for(int y=t.Row;y<Math.Min(3,t.Row+t.Height);y++) if(x>=0&&y>=0) used[x,y]=true;
        for(int c=0;c<6;c++) for(int r=0;r<3;r++) if(!used[c,r]) {
            var cell=Cell(c,r); StudioUi.Stroke(g,RectangleF.Inflate(cell,-1,-1),radius,Color.FromArgb(44,68,124),1f,true);
            VectorIcons.Draw(g,"plus",new RectangleF(cell.X+cell.Width/2-7,cell.Y+cell.Height/2-7,14,14),Color.FromArgb(60,90,150));
        }
        foreach(var t in page.Tiles) DrawTile(g,t,Cell(t.Column,t.Row,t.Width,t.Height),radius,dragging&&t.Id==dragId);
        if(dragging&&target is { } drop&&page.Tiles.FirstOrDefault(t=>t.Id==dragId) is { } moving) {
            var ok=Fits(page,moving.Id,drop.Col,drop.Row,moving.Width,moving.Height); var rect=Cell(drop.Col,drop.Row,moving.Width,moving.Height);
            var accent=ok?HostTheme.Mint:HostTheme.Coral;
            StudioUi.Fill(g,rect,radius,Color.FromArgb(56,accent)); StudioUi.Stroke(g,RectangleF.Inflate(rect,-1,-1),radius,accent,2f,!ok);
        }
        if(Focused&&selected is null) StudioUi.Stroke(g,RectangleF.Inflate(Grid,5,5),radius,HostTheme.Mint,1.2f,true);
    }
    private void DrawTile(Graphics g,TileDefinition t,RectangleF rect,float radius,bool ghost) {
        var color=StudioUi.TileColor(t.Color); var fore=StudioUi.OnTile(t.Color); int alpha=ghost?90:255;
        using(var path=StudioUi.Round(rect,radius)) using(var brush=new LinearGradientBrush(rect,Color.FromArgb(alpha,StudioUi.Mix(color,Color.White,0.14f)),Color.FromArgb(alpha,color),90f)) g.FillPath(brush,path);
        if(t.Id==selected&&!ghost) {
            StudioUi.Stroke(g,RectangleF.Inflate(rect,3,3),radius+3,HostTheme.Mint,2.6f);
            if(Focused) StudioUi.Stroke(g,RectangleF.Inflate(rect,-2,-2),radius-2,Color.FromArgb(150,Color.White),1f,true);
        }
        float icon=Math.Min(44f,Math.Min(rect.Width,rect.Height)*0.36f); bool compact=rect.Height<icon+40;
        var font=rect.Height>90&&rect.Width>90?StudioUi.Strong:StudioUi.Small; int textHeight=compact?font.Height:font.Height*2+2;
        float top=rect.Y+Math.Max(4,(rect.Height-icon-textHeight-6)/2);
        var iconRect=new RectangleF(rect.X+(rect.Width-icon)/2,top,icon,icon);
        if(ResolveImage?.Invoke(t) is { } image) g.DrawImage(image,iconRect); else VectorIcons.Draw(g,IconKey(t),iconRect,Color.FromArgb(alpha,fore));
        var label=new Rectangle((int)rect.X+6,(int)(iconRect.Bottom+5),(int)rect.Width-12,Math.Max(1,(int)Math.Min(textHeight,rect.Bottom-iconRect.Bottom-6)));
        TextRenderer.DrawText(g,t.Label,font,label,Color.FromArgb(alpha,fore),TextFormatFlags.HorizontalCenter|TextFormatFlags.Top|TextFormatFlags.WordBreak|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
        if(t.Action.Kind=="none") StudioUi.Stroke(g,new RectangleF(rect.Right-15,rect.Y+7,8,8),4,Color.FromArgb(alpha,fore),1.4f);
        else if(IsUnavailable?.Invoke(t)==true) StudioUi.Fill(g,new RectangleF(rect.Right-16,rect.Y+7,9,9),4.5f,HostTheme.Coral);
    }
}
