#nullable enable
using System;

namespace EraTW.Next.GEmuera;

internal enum CommandArea { Event, Travel, Scene, Items, People, System }
internal readonly record struct PresentedCommand(CommandArea Area, string Caption, bool Dangerous)
{
    public string Section => Area switch {
        CommandArea.Travel => "地点与移动", CommandArea.Scene => "场景行动", CommandArea.Items => "物品",
        CommandArea.People => "同场人物", CommandArea.System => "系统", _ => "做出选择"
    };
}

internal interface IInteractionMap
{
    PresentedCommand Route(string function, string label, string value, int count);
}

/// <summary>Uses script context only for presentation. The returned caption never supplies input.</summary>
internal sealed class InteractionMap : IInteractionMap
{
    // Only the reviewed command table gives these values a stable meaning.
    // Unrecognized or repeated choices keep their original directory entries.
    internal static string? TrainingGroup(string value, string? revision, int occurrences, bool hasPartner)
    {
        if (occurrences != 1 || revision != "f485df35978c4cc4df6835ccc8bb293c7d72b915eaee0144cb77e94942a7ba4f")
            return null;
        return value switch
        {
            "301" => hasPartner ? "交流" : "日常",
            "302" or "332" or "368" when hasPartner => "交流",
            "403" => "休憩",
            "410" or "411" => "日常",
            _ => null
        };
    }

    public PresentedCommand Route(string function, string label, string value, int count)
    {
        var caption = label.Trim();
        int start = caption.IndexOf('['), end = caption.IndexOf(']');
        if (end > 1 && caption[0] == '[' && caption[1..end].Trim() == value &&
            caption[(end + 1)..].TrimStart() is { Length: > 0 } body)
        {
            var name = function is "COM400" or "COM604" or "OTHERREGIONS"
                ? body.TrimStart('-').TrimStart() : body;
            caption = name.Length == 0 ? body : name;
        }
        // The original COM400 text navigator also prints name[n]. Only
        // remove a single matching suffix, never derive a value from it.
        else if (function == "COM400" && end == caption.Length - 1 &&
            start > 0 && end > start + 1 && caption[(start + 1)..end].Trim() == value)
            caption = caption[..start].TrimEnd();
        bool risk = caption is "退出游戏" or "返回标题" or "退出至标题" or "结束游戏" or "删除存档" or
            "清空缓存" or "重置默认" or "恢复默认" or "タイトルに戻る" or "ゲーム終了" or "Exit Game";
        CommandArea area = function.ToUpperInvariant() switch
        {
            "COM400" or "COM400_BODY" or "COM604" or "SKIP_MOVE" or "OTHERREGIONS" => CommandArea.Travel,
            "SHOW_USERCOM" or "SHOW_COM" or "SHOW_TRAIN" => CommandArea.Scene,
            "SHOW_SHOP" or "SHOW_ALLITEM" or "SHOW_ITEM" or "COOKING_UI" => CommandArea.Items,
            "SHOW_CHARA_LIST_DT" or "SHOW_CHARA_LIST" => CommandArea.People,
            "SYSTEM_TITLE" or "SAVEGAME" or "LOADGAME" => CommandArea.System,
            "ASK_CHOICES" => CommandArea.Event,
            _ => count <= 6 ? CommandArea.Event : CommandArea.Scene
        };
        return new(risk ? CommandArea.System : area, caption.Length > 0 ? caption : value, risk);
    }
}
