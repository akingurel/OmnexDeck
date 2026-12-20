using Omnex.Core;

var tests = new (string Name, Action Run)[] {
    ("Pairing indicator closes on success, lockout, expiry and revocation", () => {
        var now=DateTimeOffset.UtcNow; var gate=new PairingGate(()=>now);
        Check(!gate.IsOpen); var code=gate.Open(); Check(gate.IsOpen);
        gate.Pair(code); Check(!gate.IsOpen);
        gate.Open(); for(int i=0;i<5;i++) gate.Pair("invalid"); Check(!gate.IsOpen);
        gate.Open(); now=now.AddMinutes(5); Check(!gate.IsOpen);
        gate.Open(); gate.Revoke(); Check(!gate.IsOpen);
    }),
    ("Closed pairing rejects guesses", () => Check(new PairingGate().Pair("000000") == null)),
    ("Correct code yields authorized token and closes window", () => {
        var gate = new PairingGate(); var code = gate.Open(); var token = gate.Pair(code);
        Check(token != null && token.Length >= 43 && gate.Authorize(token));
        Check(gate.Pair(code) == null && !gate.Authorize(null) && !gate.Authorize(""));
    }),
    ("Five failed guesses lock even the correct code", () => {
        var gate = new PairingGate(); var code = gate.Open();
        for (int i=0;i<5;i++) Check(gate.Pair("invalid") == null);
        Check(gate.Pair(code) == null);
    }),
    ("Expired pairing rejects correct code", () => {
        var now=DateTimeOffset.UtcNow; var gate = new PairingGate(() => now); var code=gate.Open();
        now=now.AddMinutes(5); Check(gate.Pair(code)==null);
    }),
    ("Revocation and new pairing reject old token", () => {
        var gate=new PairingGate(); var old=gate.Pair(gate.Open()); gate.Revoke(); Check(!gate.Authorize(old));
        var fresh=gate.Pair(gate.Open()); Check(gate.Authorize(fresh) && !gate.Authorize(old));
    }),
    ("Restored token must be valid", () => {
        var gate=new PairingGate(); gate.Restore("bad"); Check(!gate.Authorize("bad"));
        var original=new PairingGate(); var token=original.Pair(original.Open())!; gate.Restore(token); Check(gate.Authorize(token));
    }),
    ("Unavailable/nonfinite values remain null, real zero survives", () => {
        Check(SensorValue.Clean(null)==null && SensorValue.Clean(float.NaN)==null && SensorValue.Clean(float.PositiveInfinity)==null);
        Check(SensorValue.Clean(0)==0 && SensorValue.Clean(72.5f)==72.5f);
    }),
    ("Zero CPU temperature from unavailable driver is not presented as valid", () => {
        Check(SensorValue.Temperature(0)==null && SensorValue.Temperature(float.NaN)==null);
        Check(SensorValue.Temperature(57)==57 && SensorValue.Clean(0)==0);
    }),
    ("Only private and loopback clients admitted", () => {
        foreach(var ip in new[]{"127.0.0.1","10.0.0.1","172.16.1.2","172.31.255.255","192.168.1.5","::1","::ffff:192.168.1.2"}) Check(LocalNetwork.Allows(ip));
        foreach(var ip in new[]{"8.8.8.8","172.15.0.1","172.32.0.1","192.169.0.1","0.0.0.0","example.com"}) Check(!LocalNetwork.Allows(ip));
    }),
    ("Replayed and malformed commands rejected", () => {
        var now=DateTimeOffset.UtcNow; var guard=new ReplayGuard(()=>now); var id=Guid.NewGuid().ToString();
        Check(guard.Accept(id)); Check(!guard.Accept(id)); Check(!guard.Accept("bad"));
        now=now.AddMinutes(2); Check(guard.Accept(id));
    })
};
int failed=0;
foreach(var test in tests) { try { test.Run(); Console.WriteLine("PASS " + test.Name); } catch(Exception ex) { failed++; Console.WriteLine("FAIL " + test.Name + ": " + ex.Message); } }
Console.WriteLine($"{tests.Length-failed}/{tests.Length} passed"); return failed==0?0:1;
static void Check(bool ok) { if(!ok) throw new Exception("Behavior assertion failed"); }
