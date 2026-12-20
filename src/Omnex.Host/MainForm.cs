namespace Omnex.Host;
public sealed class MainForm : Form
{
    private readonly Identity identity;
    private readonly Sensors sensors=new();
    private readonly Actions actions;
    private readonly DeckServer server;
    private readonly UsbBridge usb=new();
    private readonly NotifyIcon tray;
    private readonly System.Windows.Forms.Timer timer=new() { Interval=2000 };
    private readonly Label status=new() { AutoSize=true,MaximumSize=new Size(710,0),Margin=new Padding(0,8,0,8) };
    private readonly Label usbStatus=new() { AutoSize=true,MaximumSize=new Size(710,0),Text="USB cihazları kontrol ediliyor…" };
    private readonly ComboBox devices=new() { DropDownStyle=ComboBoxStyle.DropDownList,Width=390 };
    private readonly TextBox code=new() { ReadOnly=true,Width=170,Font=new Font("Segoe UI",20,FontStyle.Bold),Text="Kapalı" };
    private readonly ListView readings=new() { View=View.Details,FullRowSelect=true,HideSelection=false,Dock=DockStyle.Fill,BackColor=HostTheme.Ink,ForeColor=Color.White,BorderStyle=BorderStyle.None,HeaderStyle=ColumnHeaderStyle.Nonclickable };
    private readonly Label cpuMeter=HostTheme.Label("CPU  —",17,true);
    private readonly Label gpuMeter=HostTheme.Label("GPU  —",17,true);
    private readonly Label ramMeter=HostTheme.Label("RAM  —",17,true);
    private readonly Label pairingStatus=HostTheme.Label("Kod kapalı · Yeni eşleştirme için kod açın.",10);
    private readonly ComboBox sensorFilter=new() { DropDownStyle=ComboBoxStyle.DropDownList,Width=160 };
    private readonly ToolTip tips=new();
    private bool quitting,stopped;
    private DateTimeOffset pairingEnds;
    public MainForm()
    {
        Text="Omnex Deck · USB"; ClientSize=new Size(940,730); MinimumSize=new Size(800,660); StartPosition=FormStartPosition.CenterScreen;
        BackColor=HostTheme.Ink; ForeColor=Color.White; Font=new Font("Segoe UI",10);
        identity=new Identity(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"OmnexDeck"));
        actions=new Actions(identity.Folder); server=new DeckServer(identity,sensors,actions);
        var body=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=1,RowCount=5,Padding=new Padding(24) }; Controls.Add(body);
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        body.RowStyles.Add(new RowStyle(SizeType.Absolute,50)); body.RowStyles.Add(new RowStyle(SizeType.Absolute,76));
        body.RowStyles.Add(new RowStyle(SizeType.Absolute,56)); body.RowStyles.Add(new RowStyle(SizeType.Percent,100)); body.RowStyles.Add(new RowStyle(SizeType.Absolute,44));
        body.Controls.Add(HostTheme.Label("OMNEX  /  DECK    ·    USB",23,true),0,0);
        var meters=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=3,BackColor=HostTheme.Navy,Padding=new Padding(12),Margin=new Padding(0,8,0,10) };
        foreach(var meter in new[]{cpuMeter,gpuMeter,ramMeter}) { meters.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f/3)); meter.Dock=DockStyle.Fill; meter.TextAlign=ContentAlignment.MiddleLeft; meters.Controls.Add(meter); }
        body.Controls.Add(meters,0,1);
        var nav=new FlowLayoutPanel { Dock=DockStyle.Fill,WrapContents=false,Margin=Padding.Empty }; body.Controls.Add(nav,0,2);
        var pageHost=new Panel { Dock=DockStyle.Fill }; body.Controls.Add(pageHost,0,3);
        var pages=new List<(Button Button,Control Page)>();
        void SelectPage(int index) { for(int i=0;i<pages.Count;i++) { pages[i].Page.Visible=i==index; pages[i].Button.BackColor=i==index?HostTheme.Blue:HostTheme.Navy; } }
        void AddPage(string title,Control page) { int index=pages.Count; var tab=MakeButton(title,()=>SelectPage(index)); tab.MinimumSize=new Size(145,40); tab.Margin=new Padding(0,0,10,0); nav.Controls.Add(tab); page.Dock=DockStyle.Fill; page.Visible=false; pageHost.Controls.Add(page); pages.Add((tab,page)); }
        var connection=HostTheme.VerticalPage();
        connection.Controls.Add(HostTheme.Label("Telefon bağlantısı",18,true));
        connection.Controls.Add(HostTheme.Label("Kabloyu takın; telefondaki USB hata ayıklama iznini kabul edin.",10));
        var usbRow=new FlowLayoutPanel { AutoSize=true,Margin=new Padding(0,10,0,8) }; devices.Width=380; devices.Margin=new Padding(0,8,10,0); usbRow.Controls.Add(devices);
        var connect=MakeButton("USB bağla",()=>{}); connect.BackColor=HostTheme.Blue; connect.Click+=async(_,_)=> { connect.Enabled=false; try { await ConnectUsb(); } finally { connect.Enabled=true; } }; usbRow.Controls.Add(connect);
        connection.Controls.Add(usbRow); usbStatus.ForeColor=HostTheme.Muted; connection.Controls.Add(usbStatus);
        connection.Controls.Add(HostTheme.Label("Güvenli eşleştirme",17,true).WithMargin(new Padding(0,24,0,8)));
        connection.Controls.Add(HostTheme.Label("Mevcut eşleştirme korunur. İlk kurulumda veya yeniden eşleştirirken kod açın.",10));
        var pairing=new FlowLayoutPanel { AutoSize=true,Margin=new Padding(0,12,0,8) }; connection.Controls.Add(pairing);
        code.BackColor=HostTheme.Navy; code.ForeColor=HostTheme.Mint; code.BorderStyle=BorderStyle.None; code.TextAlign=HorizontalAlignment.Center; code.Margin=new Padding(0,0,14,0); pairing.Controls.Add(code);
        var pair=MakeButton("Kodu aç",()=> { code.Text=server.Gate.Open(); pairingEnds=DateTimeOffset.UtcNow.AddMinutes(5); UpdateReadings(); }); pair.BackColor=HostTheme.Blue; pairing.Controls.Add(pair);
        var forget=MakeButton("Telefonu unut",()=> { if(!HostTheme.Confirm(this,"Telefon eşleştirmesi silinsin mi?","Telefonun erişimi kesilir. Tekrar bağlanmak için yeni kodla eşleştirme gerekir.","Eşleştirmeyi sil")) return; server.Revoke(); code.Text="Kapalı"; pairingEnds=default; UpdateReadings(); }); forget.ForeColor=HostTheme.Coral; pairing.Controls.Add(forget);
        connection.Controls.Add(pairingStatus);
        connection.Controls.Add(HostTheme.Label("Sertifika kimliği · telefondaki kimliğin tamamıyla karşılaştırın",10));
        var fingerprint=new TextBox { Text=string.Join(" ",identity.Fingerprint.Chunk(8).Select(x=>new string(x))),ReadOnly=true,Multiline=true,Width=760,Height=58,BackColor=HostTheme.Navy,ForeColor=Color.White,Font=new Font("Consolas",11),BorderStyle=BorderStyle.FixedSingle,WordWrap=true };
        connection.Controls.Add(fingerprint);
        connection.SizeChanged+=(_,_)=> { fingerprint.Width=Math.Max(300,connection.ClientSize.Width-24); foreach(Control control in connection.Controls) if(control is Label label) label.MaximumSize=new Size(Math.Max(300,connection.ClientSize.Width-24),0); };
        AddPage("Bağlantı",connection);
        var sensorPage=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=1,RowCount=4 };
        sensorPage.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100)); sensorPage.RowStyles.Add(new RowStyle(SizeType.Absolute,46)); sensorPage.RowStyles.Add(new RowStyle(SizeType.Absolute,48)); sensorPage.RowStyles.Add(new RowStyle(SizeType.Percent,100)); sensorPage.RowStyles.Add(new RowStyle(SizeType.Absolute,38));
        var sensorTop=new FlowLayoutPanel { Dock=DockStyle.Fill,WrapContents=false }; sensorTop.Controls.Add(HostTheme.Label("Sistem sensörleri",18,true));
        sensorFilter.Items.AddRange(["Tümü","CPU","GPU","RAM"]); sensorFilter.SelectedIndex=0; sensorFilter.Margin=new Padding(30,5,0,0); sensorFilter.SelectedIndexChanged+=(_,_)=>UpdateReadings(); sensorTop.Controls.Add(sensorFilter);
        sensorPage.Controls.Add(sensorTop,0,0); status.AutoSize=false; status.Dock=DockStyle.Fill; status.ForeColor=HostTheme.Muted; sensorPage.Controls.Add(status,0,1);
        readings.Columns.Add("Donanım",280); readings.Columns.Add("Sensör",360); readings.Columns.Add("Değer",120); sensorPage.Controls.Add(readings,0,2);
        readings.Resize+=(_,_)=> { if(readings.ClientSize.Width>100) { readings.Columns[0].Width=readings.ClientSize.Width*36/100; readings.Columns[1].Width=readings.ClientSize.Width*44/100; readings.Columns[2].Width=Math.Max(80,readings.ClientSize.Width*20/100-8); } };
        sensorPage.Controls.Add(HostTheme.Label("— Veri yok veya güncel değil · Sıcaklık için sensör desteği ve uygun izin gerekir.",9),0,3);
        AddPage("Sensörler",sensorPage); AddPage("Kısayollar",BuildShortcuts()); SelectPage(0);
        var footer=new FlowLayoutPanel { Dock=DockStyle.Fill,WrapContents=false,Margin=new Padding(0,8,0,0) };
        footer.Controls.Add(HostTheme.Label("Kapatınca tepside çalışır · Kabloyu yeniden takınca USB bağla'ya basın.",9)); footer.Controls.Add(MakeButton("Çıkış",()=> { quitting=true; Close(); })); body.Controls.Add(footer,0,4);
        var menu=new ContextMenuStrip(); menu.Items.Add("Paneli aç",null,(_,_)=>Restore()); menu.Items.Add("Çıkış",null,(_,_)=> { quitting=true; Close(); });
        tray=new NotifyIcon { Icon=SystemIcons.Application,Text="Omnex Deck · USB",Visible=true,ContextMenuStrip=menu }; tray.DoubleClick+=(_,_)=>Restore();
        timer.Tick+=(_,_)=>UpdateReadings();
        Shown+=async(_,_)=> { try { status.Text="Sensörler ve bağlantı hazırlanıyor…"; sensors.Start(); await server.Start(); status.Text="Hazır · Eşleştirmeyi açarak telefonu bağlayın."; pair.Enabled=true; timer.Start(); await ConnectUsb(); } catch(Exception ex) { status.Text="Başlatılamadı: "+ex.Message; usbStatus.Text=status.Text; usbStatus.ForeColor=HostTheme.Coral; pairingStatus.Text="Sunucu hazır olmadığı için kod açılamıyor."; pair.Enabled=false; } }; pair.Enabled=false;
        FormClosing+=async(_,e)=> {
            if(stopped) return;
            e.Cancel=true;
            if(!quitting && e.CloseReason==CloseReason.UserClosing) { Hide(); return; }
            if(!Enabled) return;
            Enabled=false; timer.Stop();
            try { await server.Stop(); await Task.Run(sensors.Dispose); }
            finally { tray.Dispose(); timer.Dispose(); tips.Dispose(); identity.Certificate.Dispose(); stopped=true; Close(); }
        };
    }
    private async Task ConnectUsb() {
        try {
            var selected=(devices.SelectedItem as UsbDevice)?.Serial;
            var found=await usb.Devices(); devices.Items.Clear(); devices.Items.AddRange(found);
            var target=found.FirstOrDefault(x=>x.Serial==selected)??found.FirstOrDefault(x=>x.Model=="Venus_E3")??(found.Length==1?found[0]:null);
            if(target==null) { usbStatus.Text=found.Length==0?"Telefon görünmüyor. Kabloyu, USB hata ayıklamayı ve telefondaki izin penceresini kontrol et.":"Birden fazla telefon var; listeden seçip USB bağla'ya bas."; return; }
            devices.SelectedItem=target; await usb.Connect(target); usbStatus.Text="USB hazır · "+target.Model.Replace('_',' ')+" · Telefonda Omnex Deck'i aç.";
        } catch(Exception ex) { usbStatus.Text=ex.Message; }
    }
    private void Restore() { Show(); WindowState=FormWindowState.Normal; Activate(); }
    private Control BuildShortcuts() {
        var panel=HostTheme.VerticalPage();
        panel.Controls.Add(HostTheme.Label("Telefon kısayolları",18,true));
        panel.Controls.Add(HostTheme.Label("Dört uygulama yuvası tüm telefon profillerinde ortaktır. Ad, simge ve rengi telefondan düzenleyin.",10));
        panel.Controls.Add(HostTheme.Label("EXE seçimi otomatik kaydedilir; uygulama burada çalıştırılmaz.",10));
        for(int i=0;i<Actions.SlotIds.Length;i++) {
            var id=Actions.SlotIds[i];
            var row=new TableLayoutPanel { Width=800,Height=90,ColumnCount=3,RowCount=2,BackColor=HostTheme.Navy,Padding=new Padding(12),Margin=new Padding(0,12,0,0) };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100)); row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,112)); row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,112));
            row.RowStyles.Add(new RowStyle(SizeType.Absolute,26)); row.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            var name=HostTheme.Label("",11,true); row.Controls.Add(name,0,0);
            var path=new TextBox { ReadOnly=true,Dock=DockStyle.Fill,BackColor=HostTheme.Navy,ForeColor=HostTheme.Muted,BorderStyle=BorderStyle.None,Margin=new Padding(0,6,10,0) }; row.Controls.Add(path,0,1);
            var clear=MakeButton("Temizle",()=>{}); clear.ForeColor=HostTheme.Coral;
            void RefreshSlot() { var value=actions.PathFor(id); name.Text=$"{id[^1]}  /  "+(value==null?"Uygulama atanmadı":Path.GetFileNameWithoutExtension(value)); path.Text=value??"Windows uygulaması (.exe) seçin"; tips.SetToolTip(path,path.Text); clear.Enabled=value!=null; }
            var choose=HostTheme.Button("EXE seç",()=> {
                using var picker=new OpenFileDialog { Filter="Windows uygulaması (*.exe)|*.exe",Title=$"{id} için uygulama seç" };
                if(picker.ShowDialog(this)!=DialogResult.OK) return;
                try { actions.Set(id,picker.FileName); RefreshSlot(); } catch(Exception ex) { MessageBox.Show(this,ex.Message,"Kaydedilemedi",MessageBoxButtons.OK,MessageBoxIcon.Error); }
            },true);
            clear.Click+=(_,_)=> { if(!HostTheme.Confirm(this,"Kısayol ataması kaldırılsın mı?",$"Kısayol {id[^1]} tüm telefon profillerinde kullanılamaz hâle gelir. Uygulamanın dosyası silinmez.","Atamayı kaldır")) return; try { actions.Clear(id); RefreshSlot(); } catch(Exception ex) { MessageBox.Show(this,ex.Message,"Kaydedilemedi",MessageBoxButtons.OK,MessageBoxIcon.Error); } };
            row.Controls.Add(choose,1,0); row.SetRowSpan(choose,2); row.Controls.Add(clear,2,0); row.SetRowSpan(clear,2); RefreshSlot(); panel.Controls.Add(row);
            panel.SizeChanged+=(_,_)=> { row.Width=Math.Max(530,panel.ClientSize.Width-24); name.MaximumSize=new Size(Math.Max(150,row.Width-270),0); };
        }
        return panel;
    }
    private static Button MakeButton(string title,Action click)=>HostTheme.Button(title,click);
    private void UpdateReadings() {
        if(pairingEnds!=default && DateTimeOffset.UtcNow>=pairingEnds) { code.Text="Süre doldu"; pairingEnds=default; }
        if(pairingEnds!=default && !server.Gate.IsOpen) { code.Text="Kapalı"; pairingEnds=default; }
        var seconds=Math.Max(0,(int)Math.Ceiling((pairingEnds-DateTimeOffset.UtcNow).TotalSeconds));
        pairingStatus.Text=pairingEnds==default?"Kod kapalı · Yeni eşleştirme için kod açın.":$"Kod süresi {seconds/60}:{seconds%60:00} · 5 yanlış denemede kapanır.";
        var snapshot=sensors.Latest; var fresh=(DateTimeOffset.UtcNow-snapshot.SampledAt).TotalSeconds is >=0 and <=10;
        status.Text=!fresh?"Güncel sensör verisi bekleniyor…":snapshot.Warning??$"Canlı · Son örnek {snapshot.SampledAt.ToLocalTime():HH:mm:ss}";
        string Format(float? v)=>fresh && v.HasValue && float.IsFinite(v.Value)?$"{v:F0}":"—";
        var visible=snapshot.Sensors.Where(s=>!new[]{"resolution","limit","threshold"}.Any(x=>s.Name.Contains(x,StringComparison.OrdinalIgnoreCase))).ToArray();
        float? Temperature(string kind)=>Omnex.Core.PrimaryTemperature.Select(kind,visible.Where(s=>s.Kind.StartsWith(kind,StringComparison.Ordinal) && s.Unit=="°C").Select(s=>(s.Name,s.Value)));
        var gpuLoad=visible.Where(s=>s.Kind.StartsWith("Gpu",StringComparison.Ordinal) && s.Unit=="%" && s.Name is "GPU Core" or "GPU Total" or "D3D 3D").Select(s=>s.Value).DefaultIfEmpty(null).Max();
        cpuMeter.Text=$"CPU {Format(snapshot.CpuLoad)}% · {Format(Temperature("Cpu"))} °C";
        gpuMeter.Text=$"GPU {Format(gpuLoad)}% · {Format(Temperature("Gpu"))} °C";
        ramMeter.Text=$"RAM {Format(snapshot.MemoryLoad)}%";
        if(readings.Columns.Count==0) return;
        var filter=sensorFilter.SelectedIndex;
        var rows=visible.Where(s=>filter switch { 1=>s.Kind.StartsWith("Cpu",StringComparison.Ordinal),2=>s.Kind.StartsWith("Gpu",StringComparison.Ordinal),3=>s.Kind.Contains("Memory",StringComparison.OrdinalIgnoreCase),_=>true }).ToArray();
        var oldTop=readings.TopItem?.Index??0; var selection=readings.SelectedItems.Count>0?readings.SelectedItems[0].Name:null;
        readings.BeginUpdate(); readings.Items.Clear();
        foreach(var sensor in rows) {
            var value=sensor.Unit=="°C" && sensor.Value<=0?null:sensor.Value;
            var item=new ListViewItem([sensor.Hardware,sensor.Name,$"{Format(value)} {sensor.Unit}"]) { Name=sensor.Id,Selected=sensor.Id==selection };
            readings.Items.Add(item);
        }
        if(rows.Length==0) readings.Items.Add(new ListViewItem(["—","Bu grupta sensör verisi yok","—"]));
        if(oldTop<readings.Items.Count) readings.TopItem=readings.Items[oldTop]; readings.EndUpdate();
    }
}
