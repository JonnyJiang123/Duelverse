#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Duelverse.Core
{
    public sealed class DiskQuotaDecision
    {
        public bool Allowed { get; }
        public string Reason { get; }
        public long CurrentBytes { get; }
        public long ProjectedBytes { get; }
        public long AvailableFreeBytes { get; }

        private DiskQuotaDecision(bool allowed, string reason, long current, long projected, long availableFree)
        {
            Allowed = allowed;
            Reason = reason;
            CurrentBytes = current;
            ProjectedBytes = projected;
            AvailableFreeBytes = availableFree;
        }

        public static DiskQuotaDecision Permit(long current, long projected, long availableFree)
            => new DiskQuotaDecision(true, "", current, projected, availableFree);

        public static DiskQuotaDecision Reject(string reason, long current, long projected, long availableFree)
            => new DiskQuotaDecision(false, reason, current, projected, availableFree);
    }

    /// <summary>
    /// Guards mutable user content (BYOC packs, replays and caches) against the
    /// 512 MB product quota and the 1 GB device-free-space floor.
    /// </summary>
    public sealed class DiskQuotaGuard
    {
        public const long UserDataQuotaBytes = 512L * 1024 * 1024;
        public const long MinimumFreeBytes = 1024L * 1024 * 1024;

        public long QuotaBytes { get; }
        public long FreeSpaceFloorBytes { get; }

        public DiskQuotaGuard(long quotaBytes = UserDataQuotaBytes, long freeSpaceFloorBytes = MinimumFreeBytes)
        {
            if (quotaBytes <= 0) throw new ArgumentOutOfRangeException(nameof(quotaBytes));
            if (freeSpaceFloorBytes < 0) throw new ArgumentOutOfRangeException(nameof(freeSpaceFloorBytes));
            QuotaBytes = quotaBytes;
            FreeSpaceFloorBytes = freeSpaceFloorBytes;
        }

        public long Measure(IEnumerable<string> roots)
        {
            if (roots == null) throw new ArgumentNullException(nameof(roots));
            long total = 0;
            foreach (string root in roots.Where(path => !string.IsNullOrWhiteSpace(path)))
            {
                if (File.Exists(root))
                {
                    total = checked(total + new FileInfo(root).Length);
                    continue;
                }
                if (!Directory.Exists(root)) continue;
                foreach (string file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
                {
                    try { total = checked(total + new FileInfo(file).Length); }
                    catch (FileNotFoundException) { }
                    catch (DirectoryNotFoundException) { }
                }
            }
            return total;
        }

        public DiskQuotaDecision Evaluate(IEnumerable<string> roots, long incomingBytes, long availableFreeBytes)
        {
            if (incomingBytes < 0) throw new ArgumentOutOfRangeException(nameof(incomingBytes));
            long current = Measure(roots);
            long projected;
            try { projected = checked(current + incomingBytes); }
            catch (OverflowException)
            {
                return DiskQuotaDecision.Reject("用户数据大小溢出。", current, long.MaxValue, availableFreeBytes);
            }
            if (projected > QuotaBytes)
            {
                return DiskQuotaDecision.Reject(
                    $"导入后将占用 {Megabytes(projected)} MB，超过 {Megabytes(QuotaBytes)} MB 用户内容配额。",
                    current, projected, availableFreeBytes);
            }
            if (availableFreeBytes >= 0 && availableFreeBytes - incomingBytes < FreeSpaceFloorBytes)
            {
                return DiskQuotaDecision.Reject(
                    $"设备剩余空间不足，需保留至少 {Megabytes(FreeSpaceFloorBytes)} MB。",
                    current, projected, availableFreeBytes);
            }
            return DiskQuotaDecision.Permit(current, projected, availableFreeBytes);
        }

        private static long Megabytes(long bytes) => (bytes + 1024 * 1024 - 1) / (1024 * 1024);
    }
}
