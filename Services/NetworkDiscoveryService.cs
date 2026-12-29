using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Collections.Concurrent;

namespace TapoViewer.Services;

/// <summary>
/// Ağdaki TP-Link Tapo kameralarını TCP port 554 (RTSP) taramasıyla keşfeder.
/// Otomatik subnet tespiti, çoklu ağ arayüzü desteği, iptal ve ilerleme bildirimi sunar.
/// </summary>
public sealed class NetworkDiscoveryService : IDisposable
{
    private const int RtspPort = 554;
    private const int TcpTimeoutMs = 1000; // TCP bağlantı zaman aşımı
    private const int MaxHostsToScan = 4096; // Çok büyük subnetlerde UI/bellek koruması

    public event Action<string>? CameraFound;
    public event Action<string>? ErrorOccurred;
    public event Action<double>? ProgressChanged; // Tarama ilerlemesi (0-100)

    public async Task<List<string>> ScanSubnetAsync(string subnetCidr, int maxConcurrentTasks = 100, CancellationToken? cancellationToken = null)
    {
        var foundIps = new ConcurrentBag<string>();
        var processedCount = 0;
        var lastReportedPercent = -1;

        using var cts = cancellationToken.HasValue
            ? CancellationTokenSource.CreateLinkedTokenSource(cancellationToken.Value)
            : new CancellationTokenSource();
        var token = cts.Token;

        using var semaphore = new SemaphoreSlim(Math.Max(1, maxConcurrentTasks));

        try
        {
            var ips = SubnetToIps(subnetCidr, out var totalHostCount);
            var total = ips.Count;
            Logger.Info($"Subnet tarama başlatıldı: {subnetCidr} ({totalHostCount} IP, taranacak: {total})");

            if (totalHostCount > ips.Count)
            {
                var warn = LocalizationService.Instance.Format("Scan_Warn_TooLarge", totalHostCount, ips.Count);
                Logger.Warn(warn);
                ErrorOccurred?.Invoke(warn);
            }

            if (total == 0)
            {
                Logger.Info("Subnet tarama: taranacak IP yok.");
                return new List<string>();
            }

            var progressStep = Math.Max(1, total / 100);
            var tasks = new List<Task>(total);

            foreach (var ip in ips)
            {
                if (token.IsCancellationRequested)
                    break;

                try
                {
                    await semaphore.WaitAsync(token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }

                tasks.Add(Task.Run(async () =>
                {
                    try
                    {
                        token.ThrowIfCancellationRequested();

                        var isOpen = await IsPortOpenAsync(ip, RtspPort, TcpTimeoutMs, token).ConfigureAwait(false);
                        if (isOpen)
                        {
                            foundIps.Add(ip);
                            CameraFound?.Invoke(ip);
                            Logger.Info($"Kamera bulundu: {ip}");
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        // İptal: sessizce çık
                    }
                    catch
                    {
                        // Erişilemeyen IP / soket hatası: yoksay
                    }
                    finally
                    {
                        var count = Interlocked.Increment(ref processedCount);
                        if (count == total || count % progressStep == 0)
                        {
                            var pct = (double)count / total * 100.0;
                            var intPct = (int)pct;
                            if (Interlocked.Exchange(ref lastReportedPercent, intPct) != intPct || count == total)
                                ProgressChanged?.Invoke(pct);
                        }
                        semaphore.Release();
                    }
                }));
            }

            await Task.WhenAll(tasks).ConfigureAwait(false);

            if (token.IsCancellationRequested)
                throw new OperationCanceledException(token);

            var result = foundIps.OrderBy(IpToLong).ToList();
            Logger.Info($"Subnet tarama tamamlandı: {result.Count} kamera bulundu");
            return result;
        }
        catch (OperationCanceledException)
        {
            Logger.Info($"Subnet tarama iptal edildi: {subnetCidr}");
            throw;
        }
        catch (Exception ex)
        {
            ErrorOccurred?.Invoke(LocalizationService.Instance.Format("Scan_Error", ex.Message));
            Logger.Error($"Subnet tarama hatası: {ex.Message}");
            return foundIps.OrderBy(IpToLong).ToList();
        }
    }

    /// <summary>
    /// Bilgisayardaki tüm ağ arayüzlerinden otomatik olarak subnetleri tespit eder.
    /// </summary>
    public List<string> GetLocalSubnets()
    {
        var subnets = new List<string>();

        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                // Sadece aktif, loopback olmayan ve Ethernet/WiFi arayüzleri
                if (ni.OperationalStatus != OperationalStatus.Up)
                    continue;
                if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                    continue;

                foreach (var uni in ni.GetIPProperties().UnicastAddresses)
                {
                    if (uni.Address.AddressFamily != AddressFamily.InterNetwork)
                        continue;

                    var ip = uni.Address;
                    var mask = uni.IPv4Mask;
                    if (mask == null)
                        continue;

                    // 169.254.x.x (APIPA) adreslerini atla
                    var ipBytes = ip.GetAddressBytes();
                    if (ipBytes[0] == 169 && ipBytes[1] == 254)
                        continue;

                    var subnet = GetSubnetCidr(ip, mask);
                    if (!subnets.Contains(subnet))
                        subnets.Add(subnet);
                }
            }
        }
        catch (Exception ex)
        {
            Logger.Warn($"Alt ağ tespit hatası: {ex.Message}");
        }

        return subnets;
    }

    /// <summary>
    /// IP ve subnet maskesinden CIDR notasyonunda subnet döndürür (örn. 192.168.1.0/24).
    /// </summary>
    private static string GetSubnetCidr(IPAddress ip, IPAddress mask)
    {
        var ipBytes = ip.GetAddressBytes();
        var maskBytes = mask.GetAddressBytes();
        var subnetBytes = new byte[4];
        var prefixLength = 0;

        for (int i = 0; i < 4; i++)
        {
            subnetBytes[i] = (byte)(ipBytes[i] & maskBytes[i]);
            var maskByte = maskBytes[i];
            while (maskByte != 0)
            {
                prefixLength += maskByte & 1;
                maskByte >>= 1;
            }
        }

        return $"{new IPAddress(subnetBytes)}/{prefixLength}";
    }

    /// <summary>
    /// CIDR notasyonunda verilen subnetteki IP'leri döndürür (ağ ve yayın dışı).
    /// Bellek koruması için en fazla MaxHostsToScan adet IP üretir.
    /// </summary>
    private static List<string> SubnetToIps(string cidr, out long totalHostCount)
    {
        var parts = cidr.Split('/');
        var ip = IPAddress.Parse(parts[0]);
        var prefix = int.Parse(parts[1]);
        prefix = Math.Clamp(prefix, 0, 32);

        var ipBytes = ip.GetAddressBytes();
        if (BitConverter.IsLittleEndian)
            Array.Reverse(ipBytes);
        var ipValue = BitConverter.ToUInt32(ipBytes, 0);

        var fullMask = prefix == 0 ? 0u : 0xFFFFFFFFu << (32 - prefix);
        var network = ipValue & fullMask;
        var broadcast = network | ~fullMask;

        // Ağ ve yayın adresleri hariç
        var hostCount = broadcast > network + 1 ? (long)broadcast - network - 1 : 0;
        totalHostCount = hostCount;

        var result = new List<string>();
        var limit = (int)Math.Min(hostCount, MaxHostsToScan);
        result.Capacity = limit;

        for (uint i = network + 1; i < broadcast && result.Count < limit; i++)
        {
            var bytes = BitConverter.GetBytes(i);
            if (BitConverter.IsLittleEndian)
                Array.Reverse(bytes);
            result.Add(new IPAddress(bytes).ToString());
        }

        return result;
    }

    private static uint IpToLong(string ip)
    {
        var bytes = IPAddress.Parse(ip).GetAddressBytes();
        if (BitConverter.IsLittleEndian)
            Array.Reverse(bytes);
        return BitConverter.ToUInt32(bytes, 0);
    }

    /// <summary>
    /// Belirtilen IP'nin belirtilen portta açık olup olmadığını denetler.
    /// İptal token'ı bağlantı denemesini anında iptal eder.
    /// </summary>
    private static async Task<bool> IsPortOpenAsync(string ip, int port, int timeoutMs, CancellationToken token)
    {
        try
        {
            using var client = new TcpClient();
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeoutCts.CancelAfter(timeoutMs);

            await client.ConnectAsync(ip, port, timeoutCts.Token).ConfigureAwait(false);
            return client.Connected;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            return false;
        }
    }

    public void Dispose()
    {
        GC.SuppressFinalize(this);
    }
}
