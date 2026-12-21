#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace EraTW.Next.GEmuera;

internal static class ModMagicTests
{
    private sealed class Native : Dictionary<ModField,long>, IModNativeBridge
    {
        public long? Read(ModField field) => TryGetValue(field, out long value) ? value : null;
        public void Write(ModField field, long value)
        {
            if (field is not (ModField.Money or ModField.Stamina))
                throw new InvalidOperationException("Unexpected magic write: " + field);
            this[field] = value;
        }
    }

    private static void Require(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException("Next 双术：" + reason);
    }

    internal static void Run(ModDataTable table)
    {
        long N(string row, string column) => long.Parse(table.Get(row, column)!, CultureInfo.InvariantCulture);
        long healPrice = N("heal", "price"), wardPrice = N("ward", "price"), max = N("next", "maxMp");
        // 仅角色下标、余额和体力起点为合成夹具，报价与效果取自传入的 Next 表。
        var native = new Native
        {
            [ModField.MasterIndex] = 7, [ModField.Money] = healPrice - 1,
            [ModField.Stamina] = 100, [ModField.MaxStamina] = 300
        };
        var pipeline = new ModHookPipeline(native);
        pipeline.Register(ModMagic.Id, "1", true);
        ModMagic.Install(pipeline, table);
        int published = 0;
        bool RunCommand(string id) => pipeline.Execute(ModMagic.Id, id, () => ++published);
        long Value(string key) => pipeline.State.Read(ModMagic.Id)[key];
        long Hit(string key, long loss) => pipeline.Dispatch(ModPoint.Damage, ModPhase.Before, key, new(loss)).Value;
        void After(ModPoint point, string key, long result) => pipeline.Dispatch(point, ModPhase.After, key, new(result));

        // 1. 默认空槽只提供显式启用；投影及回调不初始化。
        After(ModPoint.Command, "COM300", 1);
        After(ModPoint.TurnEnd, "EVENTCOMEND", 0);
        var off = pipeline.Describe();
        var empty = pipeline.State.Read(ModMagic.Id);
        Require(empty.IsEmpty && !ModMagic.ValidState(table, empty) && off.Metrics.IsEmpty &&
            off.Commands.Single().Id == "enable" && RunCommand("enable"), "默认状态或启用入口");
        var initial = pipeline.State.Read(ModMagic.Id);
        var metrics = pipeline.Describe().Metrics;
        Require(ModMagic.ValidState(table, initial) && metrics.Single(m => m.Id == "mp").Value == max &&
            metrics.Single(m => m.Id == "level").Value == N("next", "startLevel"), "初始等级或法力");

        // 2. 差一元不可购买，不扣款、不发书、不发布。
        Require(!RunCommand("buy.heal") && native[ModField.Money] == healPrice - 1 && published == 1 &&
            ReferenceEquals(initial, pipeline.State.Read(ModMagic.Id)), "余额不足仍成交");

        // 3. 购书后须研读；施法实际写入体力且封顶。
        native[ModField.Money] = healPrice + wardPrice;
        long afterHeal = max - N("heal", "cost");
        long healed = Math.Min(300L, 100 + N("heal", "power"));
        Require(RunCommand("buy.heal") && native[ModField.Money] == wardPrice &&
            pipeline.Describe().Commands.Single().Id == "learn.heal" && RunCommand("learn.heal") &&
            Value("level") == N("heal", "level") && RunCommand("cast.heal") &&
            native[ModField.Stamina] == healed && Value("mp") == afterHeal, "回春术购学或施法结算");

        // 4. 第二本书与单次护盾：敌方和非 MASTER 伤害穿过，不触发扣费或消耗。
        long afterWard = afterHeal - N("ward", "cost");
        Require(RunCommand("buy.ward") && native[ModField.Money] == 0 && RunCommand("learn.ward") &&
            Value("level") == N("ward", "level") && RunCommand("cast.ward") && !RunCommand("cast.ward") &&
            Value("mp") == afterWard && Value("shield") == 1, "护身术购学、重施或扣费");
        var saved = pipeline.State.Capture() ?? throw new InvalidOperationException("Missing magic snapshot");
        long loss = N("ward", "power") + 9;
        Require(Hit("BATTLE_ATK:ENEMY_HP:0", loss) == loss && Hit("BASE:0:0", loss) == loss &&
            Hit("BASE:7:0", 1) == 1 && Hit("BASE:7:0", loss) == 9 && Hit("BASE:7:0", loss) == loss &&
            Value("shield") == 0 && Value("mp") == afterWard, "入伤目标、减免量或单次消费");

        // 5. 读回受击前的同一份模块快照。
        pipeline.State.Reset();
        var restore = pipeline.State.Prepare(saved);
        restore();
        Require(ModMagic.ValidState(table, pipeline.State.Read(ModMagic.Id)) && Value("heal") == 2 &&
            Value("ward") == 2 && Value("shield") == 1 && Value("mp") == afterWard, "读档未恢复术式");

        // 6. 同一普通行动的两种结束通知只结算一次。
        After(ModPoint.Command, "COM300", 1);
        After(ModPoint.TurnEnd, "EVENTCOMEND", 0);
        After(ModPoint.TurnEnd, "EVENTTURNEND", 0);
        long turn = Math.Min(max, afterWard + N("next", "turnMp"));
        Require(Value("mp") == turn && Value("pending") == 0, "普通回合恢复");

        // 7. 按 VM 的 Rest → Command 顺序，休息替代普通恢复。
        After(ModPoint.Rest, "COM403", 1);
        After(ModPoint.Command, "COM403", 1);
        After(ModPoint.TurnEnd, "EVENTCOMEND", 0);
        After(ModPoint.TurnEnd, "EVENTTURNEND", 0);
        long rested = Math.Min(max, turn + N("next", "restMp"));
        Require(Value("mp") == rested && Value("pending") == 0 && pipeline.Faults == 0, "休息重复、漏结或钩子熔断");

        // 8. 让发布在两侧写入可见后失败，必须共同回滚。
        native[ModField.Stamina] = 100;
        var prior = pipeline.State.Read(ModMagic.Id);
        bool staged = false;
        bool applied = pipeline.Execute(ModMagic.Id, "cast.heal", () =>
        {
            staged = native[ModField.Stamina] == healed && Value("mp") == rested - N("heal", "cost");
            throw new InvalidOperationException("Injected magic publish failure");
        });
        Require(!applied && staged && native[ModField.Stamina] == 100 && pipeline.Faults == 1 &&
            ReferenceEquals(prior, pipeline.State.Read(ModMagic.Id)), "发布失败未原子回滚");
    }
}
