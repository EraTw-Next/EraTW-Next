using EraTW.Next.GEmuera;
using static Program;

internal static class CommandChecks
{
    public static void Run()
    {
        const string packet = "f485df35978c4cc4df6835ccc8bb293c7d72b915eaee0144cb77e94942a7ba4f";
        Check(InteractionMap.TrainingGroup("403", packet, 1, false) == "休憩" &&
            InteractionMap.TrainingGroup("403", packet, 1, true) == "休憩" &&
            InteractionMap.TrainingGroup("403", packet, 0, false) == null &&
            InteractionMap.TrainingGroup("403", packet, 2, false) == null &&
            InteractionMap.TrainingGroup("403", "mod", 1, false) == null &&
            InteractionMap.TrainingGroup("402", packet, 1, false) == null,
            "Rest requires the unique reviewed command, independent of partner");
        Check(InteractionMap.TrainingGroup("301", packet, 1, false) == "日常" &&
            InteractionMap.TrainingGroup("301", packet, 1, true) == "交流" &&
            InteractionMap.TrainingGroup("368", packet, 1, false) == null &&
            InteractionMap.TrainingGroup("410", packet, 1, true) == "日常", "Training group placement changed");
        var routes = new InteractionMap();
        foreach (var label in new[] { "返回标题", "[100] 返回标题", "[100] - 返回标题", "[100]-返回标题" })
            Check(routes.Route("COM604", label, "100", 2) is { Dangerous: true, Caption: "返回标题" },
                "Travel prefix hid a destructive command.");
        Check(routes.Route("COM400", "返回标题 [ 100 ]", "100", 2) is { Dangerous: true, Caption: "返回标题" } &&
            !routes.Route("COM400", "返回标题[101]", "100", 2).Dangerous &&
            !routes.Route("MOD", "返回标题[100]", "100", 2).Dangerous,
            "Suffix risk must match the printed COM400 command.");
        Check(!routes.Route("COM604", "[100] - 返回", "100", 2).Dangerous, "Normal return became destructive.");
        var wait = new PresentationWaitKey(Guid.NewGuid(), 4, 5, 6, 7, 8, "request");
        IHostCommandProxy proxy = new HostCommandProxy(() => wait);
        int calls = 0;
        bool Sink(string original) { ++calls; return original == " ００7 "; }
        foreach (var stale in new[] { wait with { Session = Guid.Empty }, wait with { Revision = 9 },
            wait with { Request = 9 }, wait with { Load = 9 }, wait with { Content = 9 },
            wait with { Generation = 9 }, wait with { Decision = null } })
            Check(!proxy.TryDispatch(stale, " ００7 ", Sink), "a stale control submitted");
        var repaint = wait with { Request = 11, Revision = 13, Generation = 12 };
        Check(wait.SameDecision(repaint) && !proxy.TryDispatch(repaint, " ００7 ", Sink),
            "A stable human choice must survive redisplay without reviving a raw request");
        foreach (var different in new[] { repaint with { Session = Guid.Empty }, repaint with { Load = 9 },
            repaint with { Content = 9 }, repaint with { Decision = null }, repaint with { Decision = "next" },
            repaint with { Request = -1 } })
            Check(!wait.SameDecision(different), "A different decision inherited a pending press");
        Check(calls == 0 && proxy.TryDispatch(wait, " ００7 ", Sink) && calls == 1, "wait identity or value");
        Check(!proxy.TryDispatch(wait, "", Sink) && calls == 2, "receipt not propagated");
        Check(!new HostCommandProxy(() => null).TryDispatch(wait, " ００7 ", Sink), "absent wait");
        IInteractionMap map = new InteractionMap();
        Check(map.Route("COM400_BODY", "[07] 旧街道", "07", 21) is
            { Area: CommandArea.Travel, Caption: "旧街道" }, "movement");
        Check(map.Route("ASK_CHOICES", "[1] Yes", "2", 2) is
            { Area: CommandArea.Event, Caption: "[1] Yes" }, "non-matching number lost");
        Check(map.Route("SHOW_SHOP", "道具", "400", 30).Area == CommandArea.Items, "shop");
        Check(map.Route("MOD", "400", "400", 22).Caption == "400", "numeric-only item lost");
        Check(map.Route("SHOW_USERCOM", "交流", "300", 40).Area == CommandArea.Scene, "commands");
        Check(map.Route("MOD", "[3] 删除存档", "3", 90).Dangerous, "danger exposed");
        Check(!map.Route("MOD", "退出森林", "0", 2).Dangerous, "ordinary exit misclassified");
        IHotkeyFocusRouter grid = new HotkeyFocusRouter();
        grid.BindChoices(["101", "102", "103", "104", "105"]);
        grid.ChoiceColumns = 2;
        int Move(Hotkey key, int index)
        {
            grid.Route(key, HotkeyFocus.Choices, 0, focusedIndex: index);
            grid.Route(key, HotkeyFocus.Choices, 1, pressed: false);
            return grid.PreviewIndex;
        }
        Check(Move(Hotkey.Down, 0) == 2 && Move(Hotkey.Up, 3) == 1 && Move(Hotkey.Right, 1) == 2 &&
            Move(Hotkey.Down, 3) == 4 && Move(Hotkey.Left, 2) == 1, "grid focus order");
        var pace = new ReadingPace();
        Check(!pace.Advance(wait, 8, false), "automatic playback enabled by default");
        pace.Mode = ReadingSpeed.Auto;
        Check(!pace.Advance(wait, 1, false) && !pace.Advance(wait, 50, true) &&
            !pace.Advance(wait, 1, false) && pace.Advance(wait, 2, false) &&
            !pace.Advance(wait, 20, false), "paused or repeated automatic wait");
        pace.Mode = ReadingSpeed.Fast;
        Check(pace.Advance(wait with { Request = 8 }, .5, false) &&
            !pace.Advance(null, 1, false) && pace.Mode == ReadingSpeed.Manual,
            "skipped a branch or lost the request boundary");
        Check(CommandEcho.Count(["[2] 走", "  ", "[1] 看", "剧情"], ["[1] 看", "[2] 走"]) == 3 &&
            CommandEcho.Count(["[2] 走", "说了些什么"], ["[1] 看", "[2] 走"]) == 0 &&
            CommandEcho.Count(["[2] 走", "[1] 看"], ["[1] 看", "[1] 看"]) == 0 &&
            CommandEcho.Count(["剧情"], ["剧情"]) == 0, "hiding unmatched prose");
        var gate = new UiConfirmation();
        int runs = 0;
        var old = gate.Ask(() => runs++);
        gate.Cancel();
        var current = gate.Ask(() => runs++);
        Check(!gate.Accept(old) && runs == 0 && gate.Accept(current) && !gate.Accept(current) && runs == 1,
            "stale or double confirmation");
    }
}
