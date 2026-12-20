using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace Omnex.Host;

public sealed class Identity
{
    public string Folder { get; }
    public X509Certificate2 Certificate { get; }
    public string Fingerprint => Certificate.GetCertHashString(HashAlgorithmName.SHA256);
    public Identity(string folder)
    {
        Folder=folder; Directory.CreateDirectory(folder);
        var file=Path.Combine(folder,"identity.bin");
        // Windows Schannel requires a user key container for the TLS server handshake.
        if(File.Exists(file)) Certificate=X509CertificateLoader.LoadPkcs12(Unprotect(File.ReadAllBytes(file)),null,X509KeyStorageFlags.UserKeySet);
        else {
            using var rsa=RSA.Create(2048);
            var req=new CertificateRequest("CN=Omnex Deck",rsa,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
            req.CertificateExtensions.Add(new X509BasicConstraintsExtension(false,false,0,true));
            req.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature|X509KeyUsageFlags.KeyEncipherment,true));
            req.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new("1.3.6.1.5.5.7.3.1") },true));
            var san=new SubjectAlternativeNameBuilder(); san.AddDnsName("localhost"); req.CertificateExtensions.Add(san.Build());
            using var generated=req.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1),DateTimeOffset.UtcNow.AddYears(5));
            var pfx=generated.Export(X509ContentType.Pfx);
            File.WriteAllBytes(file,Protect(pfx));
            Certificate=X509CertificateLoader.LoadPkcs12(pfx,null,X509KeyStorageFlags.UserKeySet);
        }
    }
    public string? LoadToken() { var file=Path.Combine(Folder,"phone.bin"); return File.Exists(file)?Encoding.UTF8.GetString(Unprotect(File.ReadAllBytes(file))):null; }
    public void SaveToken(string token) => File.WriteAllBytes(Path.Combine(Folder,"phone.bin"),Protect(Encoding.UTF8.GetBytes(token)));
    public void ForgetToken() { var file=Path.Combine(Folder,"phone.bin"); if(File.Exists(file)) File.Delete(file); }
    private static byte[] Protect(byte[] bytes)=>ProtectedData.Protect(bytes,null,DataProtectionScope.CurrentUser);
    private static byte[] Unprotect(byte[] bytes)=>ProtectedData.Unprotect(bytes,null,DataProtectionScope.CurrentUser);
}
