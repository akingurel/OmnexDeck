using Omnex.Core;
using Omnex.Host;
using System.Drawing.Imaging;
using System.Text.Json.Nodes;

int checks=0;void Check(string name,Action body){body();checks++;Console.WriteLine("PASS "+name);}void Assert(bool ok){if(!ok)throw new Exception("Assertion failed");}
var root=Path.Combine(Path.GetTempPath(),"OmnexNativeTests-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
try {
    var data=Path.Combine(root,"data");Directory.CreateDirectory(data);File.WriteAllText(Path.Combine(data,"identity.bin"),"fake-secret-must-not-export");
    var assets=new AssetStore(data);var source=Path.Combine(root,"icon.png");using(var bitmap=new Bitmap(32,32)){using var g=Graphics.FromImage(bitmap);g.Clear(Color.Coral);bitmap.Save(source,ImageFormat.Png);}
    string id="";Check("Custom icon normalized and content addressed",()=>{id=assets.Import(source);Assert(id.Length==64&&assets.FileFor(id)!=null);using var image=Image.FromFile(assets.FileFor(id)!);Assert(image.Width==128&&image.Height==128);});
    var doc=WorkspaceDocument.CreateDefault();doc.Profiles[0].Pages[0].Tiles[0].Icon="asset:"+id;var file=Path.Combine(root,"deck.omnexdeck");
    Check("Backup includes referenced image but no pairing data",()=>{assets.Export(file,doc);var text=File.ReadAllText(file);Assert(text.Contains(id)&&!text.Contains("fake-secret")&&!text.Contains("identity.bin"));});
    Check("Restore imports deck and image in fresh store",()=>{var fresh=new AssetStore(Path.Combine(root,"restored"));var imported=fresh.ReadBackup(file);WorkspaceRules.Validate(imported);Assert(imported.Profiles[0].Pages[0].Tiles[0].Icon=="asset:"+id&&fresh.FileFor(id)!=null);});
    Check("Corrupt icon checksum is rejected",()=>{var bad=JsonNode.Parse(File.ReadAllText(file))!;bad["assets"]![id]=Convert.ToBase64String([1,2,3,4]);var path=Path.Combine(root,"corrupt.omnexdeck");File.WriteAllText(path,bad.ToJsonString());bool rejected=false;try{assets.ReadBackup(path);}catch(InvalidDataException){rejected=true;}Assert(rejected);});
    Check("Backup path traversal image key is rejected",()=>{var bad=JsonNode.Parse(File.ReadAllText(file))!;var encoded=bad["assets"]![id]!.GetValue<string>();bad["assets"]=new JsonObject{["../../escape"]=encoded};var path=Path.Combine(root,"traversal.omnexdeck");File.WriteAllText(path,bad.ToJsonString());bool rejected=false;try{assets.ReadBackup(path);}catch(InvalidDataException){rejected=true;}Assert(rejected);});
    Check("Portable app selection does not launch and survives restart",()=>{var catalogFolder=Path.Combine(root,"catalog");string appId;using(var catalog=new ApplicationCatalog(catalogFolder)){var app=catalog.AddPortable(Environment.ProcessPath!);appId=app.Id;Assert(app.Name.Length>0&&catalog.Items.Count==1);}using(var catalog=new ApplicationCatalog(catalogFolder)){Assert(catalog.Find(appId)!=null);}});
    Check("Portable app rejects nonexecutables",()=>{using var catalog=new ApplicationCatalog(Path.Combine(root,"catalog2"));bool rejected=false;try{catalog.AddPortable(source);}catch(ArgumentException){rejected=true;}Assert(rejected);});
    Check("Icon lookup cannot escape assets directory",()=>Assert(assets.FileFor("../identity.bin")==null));
    Check("Audio range rejects invalid values before mutation",()=>{using var audio=new AudioService();foreach(var value in new[]{float.NaN,float.PositiveInfinity,-1f,101f}){bool rejected=false;try{audio.SetVolume(value);}catch(ArgumentOutOfRangeException){rejected=true;}Assert(rejected);}});
    Console.WriteLine($"{checks} native checks passed");
} finally {Directory.Delete(root,true);}
