namespace Omnex.Host;

internal static class HostTheme
{
    internal static readonly Color Ink=Color.FromArgb(7,14,36), Navy=Color.FromArgb(17,42,99), Blue=Color.FromArgb(13,73,255),
        Mint=Color.FromArgb(112,243,189), Coral=Color.FromArgb(255,86,91), Muted=Color.FromArgb(151,170,204);
    internal static Label Label(string text,float size,bool bold=false)=>new() { Text=text,AutoSize=true,Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular),ForeColor=bold?Color.White:Muted,Margin=new Padding(0,4,0,6),MaximumSize=new Size(800,0) };
    internal static T WithMargin<T>(this T control,Padding margin) where T:Control { control.Margin=margin; return control; }
    internal static FlowLayoutPanel VerticalPage()=>new() { Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true,Padding=new Padding(0,10,0,12) };
    internal static Button Button(string text,Action click,bool primary=false) {
        var button=new Button { Text=text,AutoSize=true,MinimumSize=new Size(92,40),BackColor=primary?Blue:Navy,ForeColor=Color.White,FlatStyle=FlatStyle.Flat,Padding=new Padding(10,4,10,4),Margin=new Padding(0,0,10,0),Cursor=Cursors.Hand };
        button.FlatAppearance.BorderSize=0; button.FlatAppearance.MouseOverBackColor=Color.FromArgb(35,69,137); button.Click+=(_,_)=>click(); return button;
    }
    internal static bool Confirm(Form owner,string title,string message,string action) {
        using var dialog=new Form { Text=title,ClientSize=new Size(540,240),MinimumSize=new Size(480,280),StartPosition=FormStartPosition.CenterParent,BackColor=Ink,ForeColor=Color.White,Font=owner.Font,ShowInTaskbar=false,MinimizeBox=false,MaximizeBox=false };
        var layout=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,Padding=new Padding(22) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100)); layout.RowStyles.Add(new RowStyle(SizeType.AutoSize)); layout.RowStyles.Add(new RowStyle(SizeType.Percent,100)); layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var heading=Label(title,17,true); heading.MaximumSize=new Size(470,0); layout.Controls.Add(heading,0,0);
        var description=Label(message,11); description.AutoSize=false; description.Dock=DockStyle.Fill; layout.Controls.Add(description,0,1);
        var buttons=new FlowLayoutPanel { AutoSize=true,FlowDirection=FlowDirection.RightToLeft,Dock=DockStyle.Fill };
        var cancel=Button("Vazgeç",()=>dialog.DialogResult=DialogResult.Cancel); var confirm=Button(action,()=>dialog.DialogResult=DialogResult.OK); confirm.ForeColor=Coral;
        buttons.Controls.Add(cancel); buttons.Controls.Add(confirm); layout.Controls.Add(buttons,0,2); dialog.Controls.Add(layout); dialog.CancelButton=cancel;
        return dialog.ShowDialog(owner)==DialogResult.OK;
    }
}
