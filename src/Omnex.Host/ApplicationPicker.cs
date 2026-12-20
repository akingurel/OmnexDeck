using System.Drawing.Drawing2D;
using System.Globalization;

namespace Omnex.Host;

/// <summary>Modal installed-application chooser. Selecting (button, Enter or double-click) only returns the entry; it never launches it.</summary>
public sealed class ApplicationPicker : Form
{
    private static readonly CompareInfo Turkish=CultureInfo.GetCultureInfo("tr-TR").CompareInfo;
    private static readonly Color ListBack=Color.FromArgb(11,24,58), ListAlt=Color.FromArgb(14,30,70);
    private readonly ApplicationCatalog catalog;
    private readonly TextBox search;
    private readonly ListView list;
    private readonly Label status;
    private readonly Button selectButton, refreshButton;
    private readonly ImageList rowSizer;
    private readonly Font baseFont, nameFont, titleFont;
    private readonly Dictionary<string,Image?> icons=new(StringComparer.Ordinal);
    private CancellationTokenSource? refreshCts;
    private bool loading;
    private string? error;

    public InstalledApplication? SelectedApplication { get; private set; }

    public ApplicationPicker(ApplicationCatalog catalog) {
        this.catalog=catalog ?? throw new ArgumentNullException(nameof(catalog));
        var baseSize=Math.Max(9f,(SystemFonts.MessageBoxFont?.SizeInPoints ?? 9f)*10f/9f); // follows Windows text size
        baseFont=new Font("Segoe UI",baseSize); nameFont=new Font("Segoe UI",baseSize,FontStyle.Bold); titleFont=new Font("Segoe UI",baseSize*1.6f,FontStyle.Bold); Font=baseFont;
        Text="Uygulama seç"; StartPosition=FormStartPosition.CenterParent; ShowInTaskbar=false; MinimizeBox=false; MaximizeBox=false; KeyPreview=true;
        BackColor=HostTheme.Ink; ForeColor=Color.White; AutoScaleDimensions=new SizeF(96f,96f); AutoScaleMode=AutoScaleMode.Dpi;
        ClientSize=new Size(640,620); MinimumSize=new Size(520,480);

        var layout=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=1,RowCount=6,Padding=new Padding(22,18,22,16) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        foreach(var style in new[] { SizeType.AutoSize,SizeType.AutoSize,SizeType.AutoSize,SizeType.AutoSize,SizeType.Percent,SizeType.AutoSize }) layout.RowStyles.Add(new RowStyle(style,100));

        var title=new Label { Text="Uygulama seç",AutoSize=true,Font=titleFont,ForeColor=Color.White,Margin=new Padding(0,0,0,4) };
        var subtitle=new Label { Text="Bilgisayarınızda yüklü uygulamalardan birini seçin. Seçim uygulamayı açmaz.",AutoSize=true,ForeColor=HostTheme.Muted,Anchor=AnchorStyles.Left|AnchorStyles.Right,Margin=new Padding(0,0,0,12) };
        search=new TextBox { PlaceholderText="Uygulama ara…",Dock=DockStyle.Fill,BackColor=HostTheme.Navy,ForeColor=Color.White,BorderStyle=BorderStyle.FixedSingle,Margin=new Padding(0,0,0,8),AccessibleName="Uygulama ara" };
        status=new Label { AutoSize=true,ForeColor=HostTheme.Muted,Anchor=AnchorStyles.Left|AnchorStyles.Right,Margin=new Padding(0,0,0,8) };

        list=new ListView { Dock=DockStyle.Fill,View=View.Details,HeaderStyle=ColumnHeaderStyle.None,FullRowSelect=true,MultiSelect=false,HideSelection=false,OwnerDraw=true,
            BorderStyle=BorderStyle.None,BackColor=ListBack,ForeColor=Color.White,Margin=new Padding(0,0,0,12),AccessibleName="Uygulamalar" };
        list.Columns.Add("Uygulama");
        rowSizer=new ImageList { ImageSize=new Size(1,Math.Min(256,Font.Height*2+18)) }; // only controls row height
        list.SmallImageList=rowSizer;

        var footer=new TableLayoutPanel { Dock=DockStyle.Fill,AutoSize=true,ColumnCount=2,RowCount=1,Margin=Padding.Empty };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100)); footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var portable=new LinkLabel { Text="Listede yok? Taşınabilir uygulama ekle",AutoSize=true,Anchor=AnchorStyles.Left,LinkColor=HostTheme.Mint,ActiveLinkColor=Color.White,VisitedLinkColor=HostTheme.Mint,Margin=new Padding(0,0,12,0) };
        var buttons=new FlowLayoutPanel { AutoSize=true,FlowDirection=FlowDirection.RightToLeft,WrapContents=false,Anchor=AnchorStyles.Right,Margin=Padding.Empty };
        selectButton=HostTheme.Button("Seç",Choose,true); selectButton.Enabled=false; selectButton.Margin=Padding.Empty;
        var cancel=HostTheme.Button("Vazgeç",()=>DialogResult=DialogResult.Cancel);
        refreshButton=HostTheme.Button("Yenile",()=>_=RefreshAsync());
        foreach(var b in new[] { selectButton,cancel,refreshButton }) { b.Margin=new Padding(10,0,0,0); buttons.Controls.Add(b); }
        footer.Controls.Add(portable,0,0); footer.Controls.Add(buttons,1,0);

        layout.Controls.Add(title,0,0); layout.Controls.Add(subtitle,0,1); layout.Controls.Add(search,0,2); layout.Controls.Add(status,0,3); layout.Controls.Add(list,0,4); layout.Controls.Add(footer,0,5);
        Controls.Add(layout); AcceptButton=selectButton; CancelButton=cancel; ActiveControl=search;

        search.TextChanged+=(_,_)=>Populate();
        search.KeyDown+=(_,e)=>{ if(e.KeyCode==Keys.Down&&list.Items.Count>0) { list.Focus(); if(list.SelectedIndices.Count==0) { list.Items[0].Selected=true; list.Items[0].Focused=true; } e.Handled=true; } };
        list.DrawItem+=DrawRow;
        list.Resize+=(_,_)=>{ if(list.Columns.Count>0) list.Columns[0].Width=Math.Max(50,list.ClientSize.Width); };
        list.SelectedIndexChanged+=(_,_)=>selectButton.Enabled=list.SelectedIndices.Count>0;
        list.DoubleClick+=(_,_)=>Choose(); // selects only, never launches
        list.KeyDown+=(_,e)=>{ if(e.KeyCode==Keys.Enter) { Choose(); e.Handled=true; } };
        portable.LinkClicked+=(_,_)=>AddPortable();
        Shown+=(_,_)=>{ Populate(); _=RefreshAsync(); };
        FormClosing+=(_,_)=>refreshCts?.Cancel();
    }

    private async Task RefreshAsync() {
        if(loading||IsDisposed) return;
        loading=true; error=null; refreshButton.Enabled=false;
        refreshCts?.Dispose(); refreshCts=new CancellationTokenSource(); var token=refreshCts.Token;
        UpdateStatus(list.Items.Count);
        try { await catalog.RefreshAsync(token); error=catalog.Warning; } // continuation resumes on the UI thread
        catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
        catch (Exception ex) { error=ex.Message; }
        if(IsDisposed||token.IsCancellationRequested) return;
        loading=false; refreshButton.Enabled=true;
        ClearIcons(); Populate();
    }

    private void Populate() {
        if(IsDisposed) return;
        var query=search.Text.Trim(); var previous=Current?.Id;
        var matches=catalog.Items.Where(a=>query.Length==0||Turkish.IndexOf(a.Name,query,CompareOptions.IgnoreCase|CompareOptions.IgnoreNonSpace)>=0).ToList();
        list.BeginUpdate();
        try {
            list.Items.Clear();
            foreach(var app in matches) {
                var item=new ListViewItem(app.Name) { Tag=app,ToolTipText=ApplicationCatalog.KindLabel(app.Kind) };
                list.Items.Add(item);
                if(app.Id==previous) { item.Selected=true; item.Focused=true; }
            }
        } finally { list.EndUpdate(); }
        if(list.SelectedItems.Count>0) list.SelectedItems[0].EnsureVisible();
        selectButton.Enabled=list.SelectedIndices.Count>0;
        UpdateStatus(matches.Count);
    }

    private void UpdateStatus(int shown) {
        var total=catalog.Items.Count; var query=search.Text.Trim();
        status.ForeColor=error is null?HostTheme.Muted:HostTheme.Coral;
        status.Text=error is not null?$"Uygulama listesi yenilenemedi: {error} Yenile ile tekrar deneyebilirsiniz."
            :loading&&total==0?"Yüklü uygulamalar aranıyor…"
            :loading?$"Liste güncelleniyor… ({total} uygulama)"
            :total==0?"Hiç uygulama bulunamadı. Yenile'yi deneyin veya taşınabilir uygulama ekleyin."
            :shown==0?$"“{query}” ile eşleşen uygulama yok."
            :query.Length==0?$"{total} uygulama":$"{shown} / {total} uygulama";
    }

    private InstalledApplication? Current=>list.SelectedItems.Count>0?list.SelectedItems[0].Tag as InstalledApplication:null;

    private void Choose() {
        if(Current is not { } app) return;
        SelectedApplication=app; DialogResult=DialogResult.OK;
    }

    private void AddPortable() {
        using var dialog=new OpenFileDialog { Title="Taşınabilir uygulama seç",Filter="Uygulamalar (*.exe)|*.exe",CheckFileExists=true,Multiselect=false,DereferenceLinks=true,RestoreDirectory=true };
        if(dialog.ShowDialog(this)!=DialogResult.OK) return;
        try { SelectedApplication=catalog.AddPortable(dialog.FileName); DialogResult=DialogResult.OK; }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or InvalidOperationException or ObjectDisposedException) {
            status.ForeColor=HostTheme.Coral; status.Text="Uygulama eklenemedi: "+ex.Message;
        }
    }

    private void DrawRow(object? sender,DrawListViewItemEventArgs e) {
        if(e.Item.Tag is not InstalledApplication app) return;
        var g=e.Graphics; var row=new Rectangle(0,e.Bounds.Top,list.ClientSize.Width,e.Bounds.Height); var selected=e.Item.Selected;
        using(var back=new SolidBrush(selected?HostTheme.Blue:e.ItemIndex%2==0?ListBack:ListAlt)) g.FillRectangle(back,row);
        var pad=Math.Max(6,row.Height/8); var size=row.Height-2*pad;
        var iconRect=new Rectangle(row.Left+12,row.Top+pad,size,size);
        if(IconFor(app) is { } image) { g.InterpolationMode=InterpolationMode.HighQualityBicubic; g.PixelOffsetMode=PixelOffsetMode.HighQuality; g.DrawImage(image,iconRect); }
        else using(var empty=new SolidBrush(HostTheme.Navy)) g.FillRectangle(empty,iconRect); // neutral slot, no invented icon
        var left=iconRect.Right+14; var width=Math.Max(10,row.Right-left-12); var half=size/2;
        const TextFormatFlags flags=TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine;
        TextRenderer.DrawText(g,app.Name,nameFont,new Rectangle(left,row.Top+pad,width,half),Color.White,flags);
        TextRenderer.DrawText(g,ApplicationCatalog.KindLabel(app.Kind),Font,new Rectangle(left,row.Top+pad+half,width,size-half),selected?Color.White:HostTheme.Muted,flags);
        if(e.Item.Focused&&list.Focused) ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(row,-2,-2));
    }

    private Image? IconFor(InstalledApplication app) {
        if(icons.TryGetValue(app.Id,out var cached)) return cached;
        Image? image=null;
        if((app.IconPath ?? catalog.IconFile(app.Id)) is { } path) {
            try { using var stream=new MemoryStream(File.ReadAllBytes(path)); using var raw=Image.FromStream(stream); image=new Bitmap(raw); } // copy: no file lock
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or OutOfMemoryException) { image=null; }
        }
        icons[app.Id]=image; return image;
    }

    private void ClearIcons() { foreach(var image in icons.Values) image?.Dispose(); icons.Clear(); }

    protected override void Dispose(bool disposing) {
        if(disposing) { refreshCts?.Cancel(); refreshCts?.Dispose(); refreshCts=null; ClearIcons(); rowSizer.Dispose(); }
        base.Dispose(disposing);
        if(disposing) { nameFont.Dispose(); titleFont.Dispose(); baseFont.Dispose(); }
    }
}
