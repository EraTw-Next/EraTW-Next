#nullable enable
using System;

namespace EraTW.Next.GEmuera;

// The player enables the native debug option through its original menu. No Agent permit is consumed or issued.
internal static class ModMaster
{
    internal const string Id = "snake.gensokyo-master";
    internal const string Affection = "affection";
    internal static void Install(ModHookPipeline pipeline)
    {
        static bool Allowed(ModRead read) => read.Read(ModField.MasterEnabled) == 1;
        void Meter(string id, string label, ModField field) =>
            pipeline.Metric(Id, id, label, read => Allowed(read) ? read.Read(field) : null);
        Meter("stamina", "自身体力", ModField.Stamina);
        Meter("spirit", "自身气力", ModField.Spirit);
        Meter("day", "日期（天）", ModField.Day);
        void Adjust(string id, string label, ModField field, long low, long high, long step)
        {
            Meter(id, label, field);
            foreach (int direction in new[] { -1, 1 })
            {
                long delta = direction * step;
                long? Next(ModRead read) => Allowed(read) && read.Read(field) is long n && n >= low && n <= high &&
                    n + delta >= low && n + delta <= high ? n + delta : null;
                pipeline.CommandFor(Id, id + (direction > 0 ? ".up" : ".down"), label + (direction > 0 ? " +" : " −") + step,
                    read => Next(read).HasValue, command =>
                    {
                        if (Next(command) is not long value) return false;
                        command.Write(field, value);
                        return true;
                    }, field);
            }
        }
        Adjust("strength", "自身战斗能力", ModField.Strength, 0, 100, 1);
        Adjust(Affection, "当前目标好感", ModField.Affection, -1000000, 1000000, 1);
        Adjust("time", "当日时刻（分钟）", ModField.Time, 0, 1439, 10);
        Adjust("weather", "天气编号", ModField.Weather, 0, 13, 1);
    }
}
