#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace EraTW.Next.GEmuera;

// Next 双术：玩家自选的独立规则。表中 level 是读完该书后的等级。
internal static class ModMagic
{
    internal const string Id = "snake.magic-system";
    private const int MoneyLimit = 1_000_000_000; // ModCommand.Write 的原生金额边界
    private sealed record Spell(int Level, int Price, int Cost, int Power);
    private sealed record Rules(int StartLevel, int MaxMp, int TurnMp, int RestMp, Spell Heal, Spell Ward);

    private static Rules? ReadRules(ModDataTable table)
    {
        if (table is null || table.Keys.Count() != 3) return null;
        int Number(string row, string column)
        {
            string? cell = table.Get(row, column);
            return int.TryParse(cell, NumberStyles.None, CultureInfo.InvariantCulture, out int n) &&
                n > 0 && n.ToString(CultureInfo.InvariantCulture) == cell ? n : 0;
        }
        Spell ReadSpell(string row) => new(Number(row, "level"), Number(row, "price"),
            Number(row, "cost"), Number(row, "power"));
        var r = new Rules(Number("next", "startLevel"), Number("next", "maxMp"),
            Number("next", "turnMp"), Number("next", "restMp"), ReadSpell("heal"), ReadSpell("ward"));
        bool Valid(Spell spell, int previous) => spell.Level > previous && spell.Price is > 0 and <= MoneyLimit &&
            spell.Cost > 0 && spell.Cost <= r.MaxMp && spell.Power > 0;
        return r.StartLevel > 0 && r.TurnMp > 0 && r.TurnMp < r.RestMp && r.RestMp <= r.MaxMp &&
            Valid(r.Heal, r.StartLevel) && Valid(r.Ward, r.Heal.Level) ? r : null;
    }

    internal static bool ValidTable(ModDataTable table) => ReadRules(table) is not null;
    internal static bool ValidState(ModDataTable table, IReadOnlyDictionary<string,long> state) =>
        ReadRules(table) is { } rules && Active(rules, state);

    // 两本书各自只有未购、已购、已学三态。法力和护盾属于玩家，不绑定角色数组下标。
    private static bool Active(Rules r, IReadOnlyDictionary<string,long> state)
    {
        if (state is not { Count: 7 } || state.Keys.Any(k => k is not
            ("enabled" or "level" or "mp" or "heal" or "ward" or "shield" or "pending"))) return false;
        long heal = state["heal"], ward = state["ward"], mp = state["mp"];
        if (state["enabled"] != 1 || mp < 0 || mp > r.MaxMp || heal is < 0 or > 2 || ward is < 0 or > 2 ||
            state["shield"] is < 0 or > 1 || state["pending"] is < 0 or > 2) return false;
        if (heal != 2 && (ward != 0 || mp != r.MaxMp)) return false;
        if (ward != 2 && state["shield"] != 0 || mp == r.MaxMp && state["pending"] != 0) return false;
        return state["level"] == (ward == 2 ? r.Ward.Level : heal == 2 ? r.Heal.Level : r.StartLevel);
    }

    private static long? BalanceAfter(ModRead c, Spell spell) =>
        c.Read(ModField.Money) is long money && money >= spell.Price && money <= MoneyLimit ? money - spell.Price : null;

    private static long? HealTo(ModRead c, Spell spell)
    {
        if (c.Read(ModField.Stamina) is not long now || now < 0 ||
            c.Read(ModField.MaxStamina) is not long cap || now >= cap) return null;
        return now + Math.Min(cap - now, spell.Power);
    }

    internal static void Install(ModHookPipeline pipeline, ModDataTable table)
    {
        var r = ReadRules(table) ?? throw new InvalidDataException("Next 双术表无效");
        bool Enabled(ModRead c) => Active(r, c.Values);
        pipeline.CommandFor(Id, "enable", $"启用可选规则·Next 双术（免费，{r.StartLevel}级，法力{r.MaxMp}）",
            c => c.Values.IsEmpty, c =>
            {
                c.Set("enabled", 1);
                c.Set("level", r.StartLevel);
                c.Set("mp", r.MaxMp);
                c.Set("heal", 0);
                c.Set("ward", 0);
                c.Set("shield", 0);
                c.Set("pending", 0);
                return true;
            });
        pipeline.Metric(Id, "level", $"魔法等级（{r.Heal.Level}级可购护身术）", c => Enabled(c) ? c.Get("level") : null);
        pipeline.Metric(Id, "mp", $"法力（上限{r.MaxMp}，行动成功回合+{r.TurnMp}，休息改为+{r.RestMp}）",
            c => Enabled(c) ? c.Get("mp") : null);

        pipeline.Metric(Id, "shield", "护身术剩余次数", c => Enabled(c) ? c.Get("shield") : null);
        pipeline.Metric(Id, "balance", "魔法商店 · 可用余额", c => Enabled(c) ? c.Read(ModField.Money) : null);
        void Offer(string key, string name, Spell spell, int requiredLevel)
        {
            pipeline.CommandFor(Id, "buy." + key, $"魔法商店·{name}书（需{requiredLevel}级，花费{spell.Price}元）",
                c => Enabled(c) && c.Get("level") == requiredLevel && c.Get(key) == 0 && BalanceAfter(c, spell).HasValue,
                c =>
                {
                    if (BalanceAfter(c, spell) is not long balance) return false;
                    c.Write(ModField.Money, balance);
                    c.Set(key, 1);
                    return true;
                }, ModField.Money);
            pipeline.CommandFor(Id, "learn." + key, $"学习{name}（已购书，免费升至{spell.Level}级）",
                c => Enabled(c) && c.Get(key) == 1, c =>
                {
                    c.Set(key, 2);
                    c.Set("level", spell.Level);
                    return true;
                });
        }
        Offer("heal", "回春术", r.Heal, r.StartLevel);
        Offer("ward", "护身术", r.Ward, r.Heal.Level);
        pipeline.CommandFor(Id, "cast.heal", $"回春术（耗{r.Heal.Cost}法力，体力未满时最多恢复{r.Heal.Power}）",
            c => Enabled(c) && c.Get("heal") == 2 && c.Get("mp") >= r.Heal.Cost && HealTo(c, r.Heal).HasValue,
            c =>
            {
                if (HealTo(c, r.Heal) is not long stamina) return false;
                c.Write(ModField.Stamina, stamina);
                c.Set("mp", c.Get("mp") - r.Heal.Cost);
                return true;
            }, ModField.Stamina);
        pipeline.CommandFor(Id, "cast.ward", $"护身术（耗{r.Ward.Cost}法力，不叠加；下次战斗受伤≥2时最多减{r.Ward.Power}，至少受1）",
            c => Enabled(c) && c.Get("ward") == 2 && c.Get("shield") == 0 && c.Get("mp") >= r.Ward.Cost,
            c =>
            {
                c.Set("mp", c.Get("mp") - r.Ward.Cost);
                c.Set("shield", 1);
                return true;
            });

        // ModVmHooks.Store 仅在 BATTLE_DEF 将 BASE 体力损失送进 Hit；Hit 不接受零伤害。
        pipeline.On(Id, ModPoint.Damage, ModPhase.Before, 0, c =>
        {
            if (c.Value <= 1 || c.Get("shield") != 1 || !Enabled(c) ||
                c.Read(ModField.MasterIndex) is not long master || master is < 0 or > int.MaxValue ||
                c.Key != $"BASE:{master}:0") return;
            c.Value = Math.Max(1L, c.Value - r.Ward.Power);
            c.Set("shield", 0);
        });

        // Finish 先发 Rest，再发 Command。只记录一次成功行动，首个回合结束通知兑现并清除。
        void Queue(ModContext c, int kind)
        {
            if (Enabled(c)) c.Set("pending", c.Text != "cancelled" && c.Value != 0 && c.Get("mp") < r.MaxMp ? kind : 0);
        }
        pipeline.On(Id, ModPoint.Rest, ModPhase.After, 0, c =>
        {
            if (c.Key == "COM403") Queue(c, 2);
        });
        pipeline.On(Id, ModPoint.Command, ModPhase.After, 0, c =>
        {
            if (c.Key != "COM403" || c.Text == "cancelled") Queue(c, 1);
        });
        pipeline.On(Id, ModPoint.TurnEnd, ModPhase.After, 0, c =>
        {
            if (c.Key is not ("EVENTCOMEND" or "EVENTTURNEND") || c.Get("pending") == 0 || !Enabled(c)) return;
            int gain = c.Get("pending") == 2 ? r.RestMp : r.TurnMp;
            c.Set("mp", Math.Min(r.MaxMp, c.Get("mp") + gain));
            c.Set("pending", 0);
        });
    }
}
