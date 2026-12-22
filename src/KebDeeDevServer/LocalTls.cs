using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace KebDeeDevServer;

internal static class LocalTls
{
    internal const string Certificate = "localhost.crt";
    internal const string PrivateKey = "localhost.key";
    internal const string PublicDer = "localhost.cer";
    internal static string Folder(DevStack stack) => stack.At("etc","tls");
    private static string[] Hosts(DevStack stack) => new[] {"localhost"}.Concat(
        stack.Settings.EnableVirtualHosts ? stack.ProjectDomains().Select(p=>p.Host) : Array.Empty<string>())
        .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x=>x,StringComparer.Ordinal).ToArray();

    internal static string Generate(DevStack stack)
    {
        if(stack.ApacheOwned) throw new InvalidOperationException("Stop Apache before generating a certificate.");
        var names=Hosts(stack);
        if(names.Length>201) throw new InvalidOperationException("Too many local domains.");
        using var key=RSA.Create(3072);
        var request=new CertificateRequest("CN=KebDee local development",key,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
        var san=new SubjectAlternativeNameBuilder();
        foreach(var name in names) san.AddDnsName(name);
        san.AddIpAddress(IPAddress.Loopback);
        request.CertificateExtensions.Add(san.Build());
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false,false,0,true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature|X509KeyUsageFlags.KeyEncipherment,true));
        var usages=new OidCollection { new Oid("1.3.6.1.5.5.7.3.1") };
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(usages,false));
        using var cert=request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5),DateTimeOffset.UtcNow.AddDays(365));
        string dir=Folder(stack);
        Directory.CreateDirectory(dir);
        // Never store the key in www. New certificate is deliberately not added to any trust store.
        string tmp=Path.Combine(dir,Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmp);
        try
        {
            File.WriteAllText(Path.Combine(tmp,Certificate),cert.ExportCertificatePem(),new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(tmp,PrivateKey),key.ExportPkcs8PrivateKeyPem(),new UTF8Encoding(false));
            File.WriteAllBytes(Path.Combine(tmp,PublicDer),cert.Export(X509ContentType.Cert));
            File.WriteAllLines(Path.Combine(tmp,"hosts.txt"),names);
            foreach(string f in new[]{Certificate,PrivateKey,PublicDer,"hosts.txt"})
                File.Move(Path.Combine(tmp,f),Path.Combine(dir,f),true);
        }
        finally { try{Directory.Delete(tmp,true);}catch{} }
        return cert.GetCertHashString(HashAlgorithmName.SHA256);
    }
    internal static void Validate(DevStack stack)
    {
        string dir=Folder(stack);
        if(!File.Exists(Path.Combine(dir,Certificate))||!File.Exists(Path.Combine(dir,PrivateKey))||!File.Exists(Path.Combine(dir,"hosts.txt")))
            throw new InvalidOperationException("Generate a local HTTPS certificate first.");
        if(!File.ReadAllLines(Path.Combine(dir,"hosts.txt")).SequenceEqual(Hosts(stack),StringComparer.Ordinal))
            throw new InvalidOperationException("Local domains changed. Generate a new certificate or disable HTTPS before starting Apache.");
        using var cert=X509Certificate2.CreateFromPemFile(Path.Combine(dir,Certificate),Path.Combine(dir,PrivateKey));
        if(cert.NotAfter<=DateTime.Now || cert.NotBefore>DateTime.Now)
            throw new InvalidOperationException("HTTPS certificate is expired or not yet valid. Generate a new one.");
    }
}
