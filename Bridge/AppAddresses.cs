using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Linq;
using System.Text.Json;

public record Endpoint(string Host = "", int Port = 0)
{
    public static int DefaultPort(string id) => id switch
    {
        "vmix" => 8099, "free" => 5505, "atem" => 9910, _ => 0
    };

    // Resolve local capture eligibility from the bridge's interfaces, never the tablet's.
    public bool IsLocal() =>
        string.Equals(Host, "localhost", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(Host, Environment.MachineName, StringComparison.OrdinalIgnoreCase) ||
        IPAddress.TryParse(Host, out var ip) && (IPAddress.IsLoopback(ip) ||
            NetworkInterface.GetAllNetworkInterfaces().Any(n => n.OperationalStatus == OperationalStatus.Up &&
                n.GetIPProperties().UnicastAddresses.Any(a => a.Address.Equals(ip))));

    public static Dictionary<string, Endpoint> Parse(string json)
    {
        var entries = JsonSerializer.Deserialize<Dictionary<string, Endpoint>>(json,
            new JsonSerializerOptions(JsonSerializerDefaults.Web) { AllowDuplicateProperties = false })
            ?? throw new FormatException("Enter a JSON object.");
        foreach (var (id, ep) in entries.ToArray())
        {
            if (id is not ("vmix" or "easy" or "free" or "atem"))
                throw new FormatException($"Unknown app '{id}'. Use vmix, easy, free or atem.");
            if (ep == null || ep.Port is < 0 or > 65535)
                throw new FormatException($"{id} needs a port from 1 to 65535 or the default.");
            var host = ep.Host?.Trim() ?? "";
            if (host == "" && id == "easy" && ep.Port == 0)
            {
                entries[id] = new Endpoint();
                continue;
            }
            var kind = Uri.CheckHostName(host);
            if (kind == UriHostNameType.Unknown || id == "atem" && kind != UriHostNameType.IPv4 ||
                host.All(c => char.IsDigit(c) || c == '.') &&
                    (!IPAddress.TryParse(host, out var ip) || ip.ToString() != host))
                throw new FormatException($"{id} needs " + (id == "atem" ? "an IPv4 address." : "a computer name or IP address without a URL or port."));
            entries[id] = ep with { Host = host };
        }
        return entries;
    }
}
