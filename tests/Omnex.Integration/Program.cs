using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;

if(args.Length!=1) throw new ArgumentException("Integration info file required");
var info=JsonDocument.Parse(File.ReadAllText(args[0])).RootElement;
var pin=info.GetProperty("fingerprint").GetString();
var handler=new HttpClientHandler { ServerCertificateCustomValidationCallback=(_,cert,_,_)=>cert?.GetCertHashString(HashAlgorithmName.SHA256)==pin };
using var client=new HttpClient(handler) { BaseAddress=new Uri("https://127.0.0.1:47832"),Timeout=TimeSpan.FromSeconds(10) };
var checks=0;
void Check(bool ok,string label) { if(!ok) throw new Exception("FAIL "+label); checks++; Console.WriteLine("PASS "+label); }
Check((await client.GetAsync("/v1/status")).StatusCode==HttpStatusCode.Unauthorized,"Unauthenticated telemetry denied");
Check((await client.PostAsJsonAsync("/v1/pair",new { code="wrong" })).StatusCode==HttpStatusCode.Forbidden,"Wrong pairing code denied");
var paired=await client.PostAsJsonAsync("/v1/pair",new { code=info.GetProperty("code").GetString() });
Check(paired.StatusCode==HttpStatusCode.OK,"Correct pairing accepted over pinned TLS");
var token=(await paired.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString();
client.DefaultRequestHeaders.Authorization=new("Bearer",token);
Check((await client.PostAsJsonAsync("/v1/pair",new { code=info.GetProperty("code").GetString() })).StatusCode==HttpStatusCode.Forbidden,"Pairing code cannot be reused");
await Task.Delay(2500);
var status=await client.GetFromJsonAsync<JsonElement>("/v1/status");
Check(status.GetProperty("sampleAgeSeconds").GetDouble()<10,"Telemetry is fresh");
Check(status.GetProperty("sensors").ValueKind==JsonValueKind.Array,"Sensor payload has native-client schema");
Check(!status.GetProperty("sensors").EnumerateArray().Any(x=>x.GetProperty("unit").GetString()=="°C" && x.GetProperty("value").ValueKind==JsonValueKind.Number && x.GetProperty("value").GetDouble()==0),"Invalid zero temperature not exposed");
var actions=await client.GetFromJsonAsync<JsonElement>("/v1/actions");
Check(actions.GetArrayLength()==9,"Nine allowlisted controls available");
Check(actions.EnumerateArray().Single(x=>x.GetProperty("id").GetString()=="memoryClean").GetProperty("enabled").GetBoolean(),"Manual RAM cleanup advertised");
Check(actions.EnumerateArray().Count(x=>x.GetProperty("id").GetString()!.StartsWith("app")&&!x.GetProperty("enabled").GetBoolean())==4,"Unconfigured slots are disabled");
Check((await client.PostAsJsonAsync("/v1/actions/app4",new {})).StatusCode==HttpStatusCode.NotFound,"Unconfigured fourth slot cannot execute");
Check((await client.PostAsJsonAsync("/v1/actions/cmd",new { path="cmd.exe" })).StatusCode==HttpStatusCode.NotFound,"Arbitrary command rejected");
Check((await client.PostAsJsonAsync("/v1/actions/volumeUp",new {})).StatusCode==HttpStatusCode.Conflict,"Missing command ID rejected before side effects");
Check((await client.PostAsJsonAsync("/v1/actions/memoryClean",new {})).StatusCode==HttpStatusCode.Conflict,"RAM cleanup without request ID rejected before side effects");
async Task<HttpResponseMessage> PostFresh(string path,object body,string? id=null) {
    using var request=new HttpRequestMessage(HttpMethod.Post,path){Content=JsonContent.Create(body)};
    request.Headers.Add("X-Request-Id",id??Guid.NewGuid().ToString());return await client.SendAsync(request);
}
var emptyWorkspace=await client.GetAsync("/v2/workspace");
Check(emptyWorkspace.IsSuccessStatusCode,"Studio workspace endpoint available");
var initial=await emptyWorkspace.Content.ReadFromJsonAsync<JsonElement>();
Check(initial.GetProperty("revision").GetInt64()==0,"Uninitialized workspace retains migration opportunity");
var migrated=await PostFresh("/v2/workspace/import",new{profiles=new[]{new{id="legacy",name="Eski profil",slots=new[]{new{action="app1",label="Korunan ad",icon="code",palette="mint"}}}},selectedId="legacy"});
Check(migrated.IsSuccessStatusCode,"Legacy phone profiles imported through authenticated API");
var doc=System.Text.Json.Nodes.JsonNode.Parse(await migrated.Content.ReadAsStringAsync())!;
Check(doc["profiles"]![0]!["pages"]![0]!["tiles"]![0]!["label"]!.GetValue<string>()=="Korunan ad","Migration retains custom label");
Check((await PostFresh("/v2/workspace/import",new{profiles=Array.Empty<object>(),selectedId=""})).StatusCode==HttpStatusCode.Conflict,"Migration cannot overwrite existing workspace");
doc["profiles"]![0]!["name"]="Güncel";
var requestId=Guid.NewGuid().ToString();
var saved=await PostFresh("/v2/workspace/save",new{expectedRevision=1,document=doc},requestId);
Check(saved.IsSuccessStatusCode,"Revision-matched workspace save accepted");
Check((await saved.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("revision").GetInt64()==2,"Save increments revision");
Check((await PostFresh("/v2/workspace/save",new{expectedRevision=1,document=doc})).StatusCode==HttpStatusCode.Conflict,"Stale workspace save rejected");
Check((await PostFresh("/v2/workspace/save",new{expectedRevision=2,document=doc},requestId)).StatusCode==HttpStatusCode.Conflict,"Duplicate workspace request rejected");
var bad=doc.DeepClone();bad["profiles"]![0]!["pages"]![0]!["tiles"]![1]!["column"]=0;
Check((await PostFresh("/v2/workspace/save",new{expectedRevision=2,document=bad})).StatusCode==HttpStatusCode.BadRequest,"Overlapping tile layout rejected over API");
var injected=doc.DeepClone();injected["profiles"]![0]!["pages"]![0]!["tiles"]![0]!["action"] = new System.Text.Json.Nodes.JsonObject{["kind"]="legacyApp",["target"]="C:\\Windows\\System32\\cmd.exe",["steps"]=new System.Text.Json.Nodes.JsonArray()};
Check((await PostFresh("/v2/workspace/save",new{expectedRevision=2,document=injected})).StatusCode==HttpStatusCode.BadRequest,"New arbitrary legacy executable binding rejected");
var newHotkey=doc.DeepClone();newHotkey["profiles"]![0]!["pages"]![0]!["tiles"]![0]!["action"]=new System.Text.Json.Nodes.JsonObject{["kind"]="hotkey",["target"]="WIN+R",["steps"]=new System.Text.Json.Nodes.JsonArray()};
Check((await PostFresh("/v2/workspace/save",new{expectedRevision=2,document=newHotkey})).StatusCode==HttpStatusCode.BadRequest,"Phone cannot author a new raw keystroke binding");
Check((await PostFresh("/v2/execute/not-a-tile",new{})).StatusCode==HttpStatusCode.NotFound,"Execution requires saved tile identity");
Check((await client.PostAsJsonAsync("/v2/system/volume",new{value=10})).StatusCode==HttpStatusCode.Conflict,"Audio mutation without replay ID rejected before side effect");
Check((await client.GetAsync("/v2/icon/unknown")).StatusCode==HttpStatusCode.NotFound,"Unknown icon fails closed");
Check((await client.GetAsync("/v2/status")).IsSuccessStatusCode,"Studio status endpoint available");
client.DefaultRequestHeaders.Authorization=new("Bearer","invalid");
Check((await client.GetAsync("/v1/actions")).StatusCode==HttpStatusCode.Unauthorized,"Invalid token rejected");
using var badPin=new HttpClient(new HttpClientHandler { ServerCertificateCustomValidationCallback=(_,_,_,_)=>false });
bool rejected=false; try { await badPin.GetAsync("https://127.0.0.1:47832/v1/status"); } catch(HttpRequestException) { rejected=true; }
Check(rejected,"Wrong certificate pin rejects TLS connection");
Console.WriteLine($"{checks}/{checks} integration checks passed");


