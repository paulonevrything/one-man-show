using Microsoft.Data.Sqlite;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Net;
using System.Text.Json.Nodes;

public sealed class Store(string path)
{
    readonly string connection = new SqliteConnectionStringBuilder { DataSource = path }.ToString();
    SqliteCommand Open(SqliteConnection db, string sql, string key, string value = "")
    {
        db.Open(); var cmd = db.CreateCommand(); cmd.CommandText = sql;
        cmd.Parameters.AddWithValue("$k", key); cmd.Parameters.AddWithValue("$v", value); return cmd;
    }
    public void Put(string key, string value)
    {
        using var db = new SqliteConnection(connection);
        using var cmd = Open(db, "CREATE TABLE IF NOT EXISTS kv(k TEXT PRIMARY KEY,v TEXT); INSERT OR REPLACE INTO kv VALUES($k,$v)", key, value);
        cmd.ExecuteNonQuery();
    }
    public string? Get(string key)
    {
        using var db = new SqliteConnection(connection);
        using var cmd = Open(db, "SELECT v FROM kv WHERE k=$k", key);
        return (string?)cmd.ExecuteScalar();
    }
    public Dictionary<string, JsonNode?> List(string prefix)
    {
        using var db = new SqliteConnection(connection);
        using var cmd = Open(db, "SELECT k,v FROM kv WHERE k LIKE $k", prefix + "%");
        using var rows = cmd.ExecuteReader(); Dictionary<string, JsonNode?> result = [];
        while (rows.Read()) result.Add(rows.GetString(0)[prefix.Length..], JsonNode.Parse(rows.GetString(1)));
        return result;
    }
    public void Delete(string key)
    {
        using var db = new SqliteConnection(connection);
        using var cmd = Open(db, "DELETE FROM kv WHERE k=$k", key); cmd.ExecuteNonQuery();
    }
}
public static class Certificates
{
    public static X509Certificate2 Create(string dir, IPAddress ip)
    {
        string path = Path.Combine(dir, "authority.pfx");
        X509Certificate2 ca;
        if (!File.Exists(path))
        {
            using var key = RSA.Create(3072);
            var req = new CertificateRequest("CN=One Man Show " + Guid.NewGuid().ToString("N")[..8], key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            req.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, true, 0, true));
            req.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign, true));
            ca = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(10));
            var bytes = ca.Export(X509ContentType.Pfx);
            if (OperatingSystem.IsWindows()) bytes = ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser);
            File.WriteAllBytes(path, bytes);
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
        else
        {
            var bytes = File.ReadAllBytes(path);
            if (OperatingSystem.IsWindows()) bytes = ProtectedData.Unprotect(bytes, null, DataProtectionScope.CurrentUser);
            ca = X509CertificateLoader.LoadPkcs12(bytes, null, X509KeyStorageFlags.EphemeralKeySet);
        }
        File.WriteAllBytes(Path.Combine(dir, "OneManShow.cer"), ca.Export(X509ContentType.Cert));
        using var server = RSA.Create(2048);
        var request = new CertificateRequest("CN=" + ip, server, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var san = new SubjectAlternativeNameBuilder(); san.AddIpAddress(ip); san.AddDnsName("localhost");
        request.CertificateExtensions.Add(san.Build());
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new Oid("1.3.6.1.5.5.7.3.1") }, false));
        using var cert = request.Create(ca, DateTimeOffset.UtcNow.AddMinutes(-10), DateTimeOffset.UtcNow.AddDays(180), RandomNumberGenerator.GetBytes(16));
        ca.Dispose();
        var leaf = cert.CopyWithPrivateKey(server);
        if (!OperatingSystem.IsWindows()) return leaf;
        // Windows Schannel needs a key container for the server credential.
        using (leaf)
        {
            var pfx = leaf.Export(X509ContentType.Pfx);
            try { return X509CertificateLoader.LoadPkcs12(pfx, null, X509KeyStorageFlags.UserKeySet); }
            finally { CryptographicOperations.ZeroMemory(pfx); }
        }
    }
}
