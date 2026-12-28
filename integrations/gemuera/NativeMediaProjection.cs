#nullable enable
using System.Collections.Generic;
using EraTW.Next.GEmuera;

namespace MinorShift.Emuera.GameView;

// A displayed row belongs to exactly one output interval. Restored rows and
// earlier history have no authority to start a new clip. Keep only resource
// names on the live UI projection, never graphics handles or historical text.
internal sealed partial class ConsoleDisplayLine
{
    internal long MediaInterval = -1;

    internal static string[]? CurrentSpriteKeys(ConsoleDisplayLine[] rows)
    {
        List<string>? keys = null;
        foreach (var row in rows)
        {
            if (row?.MediaInterval != NextBridge.OutputStart || row.Buttons is null) continue;
            foreach (var button in row.Buttons)
                foreach (var part in button.StrArray)
                    if (part is ConsoleImagePart { ResourceName.Length: > 0 } image)
                        (keys ??= new()).Add(image.ResourceName);
        }
        return keys?.ToArray();
    }
}
