using System;

namespace D4Companion.Helpers
{
    public enum WorldEventKind
    {
        Helltide,
        WorldBoss,
        Legion
    }

    public sealed record WorldEventSnapshot(
        WorldEventKind Kind,
        bool IsActive,
        bool IsSoon,
        TimeSpan Remaining,
        DateTimeOffset NextBoundaryUtc,
        string CycleKey,
        string DetailZh,
        string DetailEn)
    {
        public string FormatCountdown()
        {
            var clamped = Remaining < TimeSpan.Zero ? TimeSpan.Zero : Remaining;
            return clamped.TotalHours >= 1
                ? $"{(int)clamped.TotalHours}:{clamped.Minutes:D2}:{clamped.Seconds:D2}"
                : $"{clamped.Minutes:D2}:{clamped.Seconds:D2}";
        }

        public string GetDetail(bool isChinese) => isChinese ? DetailZh : DetailEn;
    }

    public sealed record WorldEventsState(
        WorldEventSnapshot Helltide,
        WorldEventSnapshot WorldBoss,
        WorldEventSnapshot Legion);

    /// <summary>
    /// Deterministic Diablo IV world-event schedule calculator (Helltide, World Boss, Legion).
    /// Runs completely offline from UTC wall-clock time without fragile third-party scraping.
    /// </summary>
    public static class WorldEventSchedule
    {
        // Diablo IV S4+ cadences:
        // - Helltide: 55m active from :00 to :55 every hour, 5m reset from :55 to :00.
        // - Legion: every 25 minutes on a fixed UTC cadence.
        // - World Boss: every 3 hours 30 minutes (210 min) rotating Ashava / Avarice / Wandering Death.
        private static readonly DateTimeOffset LegionAnchorUtc = new(2024, 5, 14, 0, 0, 0, TimeSpan.Zero);
        private static readonly TimeSpan LegionInterval = TimeSpan.FromMinutes(25);
        private static readonly TimeSpan LegionSoonWindow = TimeSpan.FromMinutes(5);

        private static readonly DateTimeOffset WorldBossAnchorUtc = new(2024, 5, 14, 0, 30, 0, TimeSpan.Zero);
        private static readonly TimeSpan WorldBossInterval = TimeSpan.FromMinutes(210);
        private static readonly TimeSpan WorldBossSoonWindow = TimeSpan.FromMinutes(15);

        private static readonly (string Zh, string En)[] WorldBossRotation =
        [
            ("阿煞巴", "Ashava"),
            ("贪魔", "Avarice"),
            ("漫游死亡", "Wandering Death")
        ];

        public static WorldEventsState GetState(DateTimeOffset utcNow)
        {
            var utc = utcNow.ToUniversalTime();
            return new WorldEventsState(
                GetHelltide(utc),
                GetWorldBoss(utc),
                GetLegion(utc));
        }

        private static WorldEventSnapshot GetHelltide(DateTimeOffset utc)
        {
            var hourStart = new DateTimeOffset(utc.Year, utc.Month, utc.Day, utc.Hour, 0, 0, TimeSpan.Zero);
            var endOfActive = hourStart.AddMinutes(55);
            var nextStart = hourStart.AddHours(1);

            if (utc < endOfActive)
            {
                var remaining = endOfActive - utc;
                return new WorldEventSnapshot(
                    WorldEventKind.Helltide,
                    IsActive: true,
                    IsSoon: remaining <= TimeSpan.FromMinutes(5),
                    Remaining: remaining,
                    NextBoundaryUtc: endOfActive,
                    CycleKey: $"helltide-active-{hourStart:yyyyMMddHH}",
                    DetailZh: "进行中",
                    DetailEn: "Active");
            }
            else
            {
                var remaining = nextStart - utc;
                return new WorldEventSnapshot(
                    WorldEventKind.Helltide,
                    IsActive: false,
                    IsSoon: true,
                    Remaining: remaining,
                    NextBoundaryUtc: nextStart,
                    CycleKey: $"helltide-next-{nextStart:yyyyMMddHH}",
                    DetailZh: "即将开启",
                    DetailEn: "Starting soon");
            }
        }

        private static WorldEventSnapshot GetLegion(DateTimeOffset utc)
        {
            long intervalTicks = LegionInterval.Ticks;
            long elapsedTicks = utc.UtcTicks - LegionAnchorUtc.UtcTicks;
            long cycleIndex = (long)Math.Floor((double)elapsedTicks / intervalTicks) + 1;
            var nextSpawn = new DateTimeOffset(LegionAnchorUtc.UtcTicks + cycleIndex * intervalTicks, TimeSpan.Zero);
            var remaining = nextSpawn - utc;

            return new WorldEventSnapshot(
                WorldEventKind.Legion,
                IsActive: false,
                IsSoon: remaining <= LegionSoonWindow,
                Remaining: remaining,
                NextBoundaryUtc: nextSpawn,
                CycleKey: $"legion-{cycleIndex}",
                DetailZh: remaining <= LegionSoonWindow ? "即将集结" : "距下次",
                DetailEn: remaining <= LegionSoonWindow ? "Gathering" : "Next");
        }

        private static WorldEventSnapshot GetWorldBoss(DateTimeOffset utc)
        {
            long intervalTicks = WorldBossInterval.Ticks;
            long elapsedTicks = utc.UtcTicks - WorldBossAnchorUtc.UtcTicks;
            long cycleIndex = (long)Math.Floor((double)elapsedTicks / intervalTicks) + 1;
            var nextSpawn = new DateTimeOffset(WorldBossAnchorUtc.UtcTicks + cycleIndex * intervalTicks, TimeSpan.Zero);
            var remaining = nextSpawn - utc;

            int bossIdx = (int)(((cycleIndex % WorldBossRotation.Length) + WorldBossRotation.Length) % WorldBossRotation.Length);
            var (zh, en) = WorldBossRotation[bossIdx];

            return new WorldEventSnapshot(
                WorldEventKind.WorldBoss,
                IsActive: false,
                IsSoon: remaining <= WorldBossSoonWindow,
                Remaining: remaining,
                NextBoundaryUtc: nextSpawn,
                CycleKey: $"worldboss-{cycleIndex}",
                DetailZh: zh,
                DetailEn: en);
        }
    }
}
