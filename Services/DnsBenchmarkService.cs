using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Calcium.Models;

namespace Calcium.Services;

/// <summary>
/// Measures real DNS resolution latency by sending raw UDP DNS A-record queries (port 53).
/// More accurate than ICMP ping because many DNS providers rate-limit or drop ping packets.
/// </summary>
public static class DnsBenchmarkService
{
    private static readonly (string Preset, string Primary, string Secondary)[] Resolvers =
    {
        ("Cloudflare", "1.1.1.1", "1.0.0.1"),
        ("Quad9", "9.9.9.9", "149.112.112.112"),
        ("Google", "8.8.8.8", "8.8.4.4"),
        ("AdGuard", "94.140.14.14", "94.140.15.15")
    };

    private static readonly string[] TestDomains =
    {
        "example.com",
        "cloudflare.com",
        "microsoft.com"
    };

    public static async Task<List<DnsBenchmarkResult>> BenchmarkAsync(CancellationToken ct = default)
    {
        var tasks = Resolvers.Select(r => ProbeResolverAsync(r.Preset, r.Primary, r.Secondary, ct));
        var results = (await Task.WhenAll(tasks)).ToList();

        var ordered = results
            .OrderBy(r => r.LatencyMs ?? double.MaxValue)
            .ToList();

        var reachable = ordered.Where(r => r.LatencyMs.HasValue).ToList();
        if (reachable.Count > 0)
        {
            reachable[0].IsFastest = true;
            var maxMs = Math.Max(reachable.Max(r => r.LatencyMs!.Value), 1.0);
            foreach (var r in reachable)
            {
                r.BarRatio = Math.Clamp((r.LatencyMs!.Value / maxMs) * 100.0, 12.0, 100.0);
                r.Status = r.IsFastest ? "Fastest" : "OK";
            }
        }

        foreach (var r in ordered.Where(r => !r.LatencyMs.HasValue))
        {
            r.BarRatio = 0;
            r.Status = "Unreachable";
        }

        return ordered;
    }

    private static async Task<DnsBenchmarkResult> ProbeResolverAsync(string preset, string primary, string secondary, CancellationToken ct)
    {
        var result = new DnsBenchmarkResult
        {
            Preset = preset,
            PrimaryIp = primary,
            SecondaryIp = secondary,
            Status = "Testing…"
        };

        var samples = new List<double>();
        var endpoint = new IPEndPoint(IPAddress.Parse(primary), 53);

        for (int i = 0; i < TestDomains.Length; i++)
        {
            var ms = await QueryOnceAsync(endpoint, TestDomains[i], (ushort)(0x4300 + i), ct);
            if (ms.HasValue)
                samples.Add(ms.Value);
        }

        if (samples.Count > 0)
            result.LatencyMs = samples.Average();

        return result;
    }

    private static async Task<double?> QueryOnceAsync(IPEndPoint endpoint, string domain, ushort txId, CancellationToken ct)
    {
        try
        {
            var packet = BuildDnsQuery(txId, domain);
            using var udp = new UdpClient();
            udp.Connect(endpoint);

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromMilliseconds(1500));

            var sw = Stopwatch.StartNew();
            await udp.SendAsync(packet, timeoutCts.Token);
            var response = await udp.ReceiveAsync(timeoutCts.Token);
            sw.Stop();

            if (response.Buffer.Length >= 2 && response.Buffer[0] == packet[0] && response.Buffer[1] == packet[1])
                return sw.Elapsed.TotalMilliseconds;

            return null;
        }
        catch
        {
            return null;
        }
    }

    private static byte[] BuildDnsQuery(ushort txId, string domain)
    {
        var bytes = new List<byte>(64)
        {
            (byte)(txId >> 8), (byte)(txId & 0xFF), // Transaction ID
            0x01, 0x00,                               // Standard query, recursion desired
            0x00, 0x01,                               // QDCOUNT = 1
            0x00, 0x00,                               // ANCOUNT = 0
            0x00, 0x00,                               // NSCOUNT = 0
            0x00, 0x00                                // ARCOUNT = 0
        };

        foreach (var label in domain.Split('.'))
        {
            bytes.Add((byte)label.Length);
            foreach (var ch in label)
                bytes.Add((byte)ch);
        }

        bytes.Add(0x00);       // End of QNAME
        bytes.Add(0x00); bytes.Add(0x01); // QTYPE = A
        bytes.Add(0x00); bytes.Add(0x01); // QCLASS = IN
        return bytes.ToArray();
    }
}
