"""Pure final overlay pass. Input is the LF, decoded, already patched host file."""

_ROOT = "Scripts/Emuera/"
_SYSTEM = _ROOT + "GameProc/Process.SystemProc.cs"
_CHILD = _ROOT + "GameProc/Function/Instraction.Child.cs"
EXTRA_PATHS = (_SYSTEM, _CHILD)


def _replace(text: str, old: str, new: str, expected: int = 1) -> str:
    count = text.count(old)
    if count != expected:
        raise AssertionError(f"Mod VM anchor {old!r}: expected {expected}, found {count}")
    return text.replace(old, new.replace("@next.", "global::EraTW.Next.GEmuera."))


def _state(text: str) -> str:
    # New frame per invocation, including the VM's unrolled #PRI/#LATER path.
    create = "ExecutionContext context = new ExecutionContext(call.TopLabel, CurrentContext);"
    # A fresh root frame, not ShiftNext or a nested call. A restored event already ran Before.
    text = _replace(text, create, create + """
            if (!isClone && functionList.Count == 0 && call.IsEvent && call.FunctionName == "EVENTFIRST")
                @next.ModHost.Before(@next.ModPoint.NewGame, "EVENTFIRST");
            if (!isClone) @next.ModVmHooks.Enter(call, srcArgs, context);""")
    shift = "PushContext(new ExecutionContext(called.CurrentLabel, CurrentContext));"
    text = _replace(text, shift, shift + "\n                    if (!isClone) @next.ModVmHooks.Enter(called, null, CurrentContext);")
    # Even a refused command goes through normal In / Out, trace, Region, Kojo,
    # continuation and system-state handling. Never short-circuit GetValue.
    entered = "currentLine = call.CurrentLabel;\n            lineCount++;"
    text = _replace(text, entered, entered + """
            if (context.NextModRefusal is long nextRefusal)
            {
                GlobalStatic.VEvaluator.RESULT = nextRefusal;
                Return(nextRefusal);
            }""")
    ret = "EraTW.Next.GEmuera.NativeKojo.Returned(called, ret);"
    text = _replace(text, ret, "if (!isClone) @next.ModVmHooks.Returning(called, CurrentContext, ref ret);\n\t\t\t" + ret)
    method = "EraTW.Next.GEmuera.NativeKojo.Returned(functionList[functionList.Count - 1],"
    text = _replace(text, method, "if (!isClone) ret = @next.ModVmHooks.ReturningMethod(CurrentCalled, CurrentContext, ret);\n            " + method)
    jump = "if (called.IsJump)"
    text = _replace(text, jump, "if (!isClone) @next.ModVmHooks.BattleExit(called, ret, false);\n\t\t\t" + jump)
    jump_pop = "functionList.Remove(called);"
    text = _replace(text, jump_pop, jump_pop + "\n                if (!isClone) @next.ModVmHooks.BattleExit(called, ret, true);")
    # Return reaches this removal only when no later event group remains.
    pop = "currentLine = called.ReturnAddress;\n                functionList.RemoveAt(functionList.Count - 1);"
    text = _replace(text, pop, pop + """
                if (!isClone) @next.ModVmHooks.BattleExit(called, ret, true);
                if (!isClone && functionList.Count == 0 && called.IsEvent && called.FunctionName == "EVENTFIRST" &&
                    @next.ModVmHooks.CompletedFirst(this, begintype))
                    @next.ModHost.After(@next.ModPoint.NewGame, "EVENTFIRST");""")
    # Begin() has already rejected a deferred shop transition at this point.
    text = _replace(text, "switch (begintype)", """bool nextFirst = !isClone && begintype != BeginType.NULL && functionList.Count != 0 &&
                functionList[0].IsEvent && functionList[0].FunctionName == "EVENTFIRST" &&
                @next.ModVmHooks.CompletedFirst(this, begintype);
            var nextScene = !isClone && begintype != BeginType.NULL && @next.ModHost.Has(@next.ModPoint.Scene)
                ? begintype.ToString() : null;
            if (nextScene != null) @next.ModHost.Before(@next.ModPoint.Scene, nextScene, (long)sysStateCode);
            switch (begintype)""")
    end = "begintype = BeginType.NULL;\n\t\t\treturn;"
    return _replace(text, end, "begintype = BeginType.NULL;\n            if (nextFirst) @next.ModHost.After(@next.ModPoint.NewGame, \"EVENTFIRST\");\n            if (nextScene != null) @next.ModHost.After(@next.ModPoint.Scene, nextScene, (long)sysStateCode);\n\t\t\treturn;")


def _system(text: str) -> str:
    for name, complete in (("ComAbleXX", "false"), ("ShowUserCom", "true")):
        marker = f"state.SystemState = SystemStateCode.Train_Call{name};"
        text = _replace(text, marker, marker + f"\n                @next.ModVmHooks.CommandList(comAble, {complete});")
    # Real COM_ABLE calls already delivered the effective RESULT. Only the
    # missing-label path uses the engine default. Keep its slot numbering.
    text = _replace(text, "if (Config.ComAbleDefault == 0)",
                    "if (!@next.ModVmHooks.DefaultGate(comName, Config.ComAbleDefault))")
    return _replace(text, "if (vEvaluator.BuyItem(systemResult))", """bool nextPurchase = @next.ModHost.Has(@next.ModPoint.Purchase);
                    if (nextPurchase && @next.ModHost.Before(@next.ModPoint.Purchase, "BuyItem", systemResult).Cancelled)
                    {
                        endCallShowShop();
                        return;
                    }
                    bool nextBought = vEvaluator.BuyItem(systemResult);
                    if (nextPurchase) @next.ModHost.After(@next.ModPoint.Purchase, "BuyItem", systemResult, nextBought ? "bought" : "rejected");
                    if (nextBought)""")


def _variables(text: str) -> str:
    # Match a concrete token class, not identically spelled local/REF stores.
    # SafeAdd and PlusValue's read-back of the actual cell stay native.
    for kind in ("Int1DVariableToken", "CharaInt1DVariableToken", "StaticInt1DVariableToken",
                 "PrivateInt1DVariableToken", "Int1DConstantToken"):
        marker = f"private sealed class {kind} :"
        if text.count(marker) != 1:
            raise AssertionError(f"Mod VM token boundary: {kind}")
        start = text.index(marker)
        end = text.index("private sealed class ", start + len(marker))
        part = text[start:end]
        if kind == "Int1DConstantToken":
            part = _replace(part, "this.array = array;", "this.array = array; if (varCode == VariableCode.ITEMPRICE) CanRestructure = false;")
            part = _replace(part, "return array[arguments[0]];", """long nextValue = array[arguments[0]];
                return Code == VariableCode.ITEMPRICE
                    ? @next.ModVmHooks.Price(arguments[0], nextValue, true) : nextValue;""")
        else:
            target = "array[arguments[0]]"
            store = "Store(Code, array, arguments[0], {rhs})"
            if kind == "CharaInt1DVariableToken":
                target = "chara.DataIntegerArray[VarCodeInt][arguments[1]]"
                store = "Store(Code, chara.DataIntegerArray[VarCodeInt], arguments[1], {rhs}, arguments[0])"
            elif kind != "Int1DVariableToken":
                store = "CombatStore(Name, array, arguments[0], {rhs})"
            for rhs in ("value", f"SafeArithmetic.SafeAdd({target}, value)"):
                part = _replace(part, f"{target} = {rhs};", "@next.ModVmHooks." + store.format(rhs=rhs) + ";")
        text = text[:start] + part + text[end:]
    return text


def _media(text: str, statement: str, point: str, value: str = "0", name: str = "null",
           expected: int = 1) -> str:
    # All operands have already been evaluated and validated. A subscriber may
    # veto a presentation, not inject asset paths or change the VM instruction.
    args = f"@next.ModPoint.{point}, func.Function.Name, {value}, {name}"
    return _replace(text, statement, f"""bool nextMedia = !state.IsClone && @next.ModHost.Has(@next.ModPoint.{point});
                if (!nextMedia || !@next.ModHost.Before({args}).Cancelled)
                {{
                    {statement}
                    if (nextMedia) @next.ModHost.After({args});
                }}""", expected)


def _instructions(text: str) -> str:
    text = _replace(text, "string path = global::GenericUtils.ResolveSoundPath(arg.TermList[0].GetStrValue(exm));",
                    "string nextSound = arg.TermList[0].GetStrValue(exm);\n                string path = global::GenericUtils.ResolveSoundPath(nextSound);")
    text = _media(text, "global::GenericUtils.PlaySoundFile(path, repeat);", "Effect", "repeat", "nextSound")
    text = _media(text, "global::GenericUtils.StopSounds();", "Effect")
    text = _media(text, "global::GenericUtils.PlayBgmFile(global::GenericUtils.ResolveSoundPath(name));", "Bgm", name="name")
    text = _media(text, "global::GenericUtils.StopBgm();", "Bgm")
    text = _media(text, "exm.Console.AddBackgroundImage(name, depth, opacity);", "Background", "depth", "name", 2)
    text = _media(text, "exm.Console.ClearBackgroundImage();", "Background")
    text = _replace(text, "exm.Console.RemoveBackground(arg.TermList[0].GetStrValue(exm));",
                    "string nextImage = arg.TermList[0].GetStrValue(exm);\n                exm.Console.RemoveBackground(nextImage);")
    text = _media(text, "exm.Console.RemoveBackground(nextImage);", "Background", name="nextImage")
    text = _replace(text, "exm.Console.ClearImageLayer(arg.Term.GetIntValue(exm));",
                    "var nextDepth = arg.Term.GetIntValue(exm);\n                exm.Console.ClearImageLayer(nextDepth);")
    text = _media(text, "exm.Console.ClearImageLayer(nextDepth);", "Effect", "nextDepth")
    text = _media(text, "exm.Console.ClearImageLayerAll();", "Effect")
    text = _media(text, "exm.Console.SetImageLayer(name, depth, x, y, width, height, opacity, colorMatrix, followScroll);",
                  "Effect", "depth", "name")
    return _media(text, "exm.Console.SetImageLayer(spriteName, depth, x, y, width, height, opacity, colorMatrix, true);",
                  "Effect", "depth", "spriteName")


def patch_mod_vm(path: str, text: str) -> str:
    if path == _ROOT + "GameProc/Process.State.cs":
        return _state(text)
    if path == _SYSTEM:
        return _system(text)
    if path == _CHILD:
        return _instructions(text)
    if path == _ROOT + "GameData/Variable/VariableToken.cs":
        return _variables(text)
    if path == _ROOT + "GameData/Variable/VariableEvaluator.cs":
        text = _replace(text, "if (MONEY < itemPrice[index])",
                        "long nextPrice = @next.ModVmHooks.Price(itemNo, itemPrice[index]);\n\t\t\tif (MONEY < nextPrice)")
        text = _replace(text, "MONEY -= itemPrice[index];", """if (@next.ModHost.Has(@next.ModPoint.Grant) &&
                @next.ModHost.Before(@next.ModPoint.Grant, "BuyItem", itemNo).Cancelled) return false;
            MONEY -= nextPrice;""")
        return _replace(text, "BOUGHT = itemNo;", """BOUGHT = itemNo;
            if (@next.ModHost.Has(@next.ModPoint.Grant))
                @next.ModHost.After(@next.ModPoint.Grant, "BuyItem", itemNo);""")
    if path == _ROOT + "GameProc/Process.ScriptProc.cs":
        text = _replace(text, "Int64 price = vEvaluator.ITEMPRICE[i];",
                        "Int64 price = @next.ModVmHooks.Price(i, vEvaluator.ITEMPRICE[i]);")
        return _media(text, "exm.Console.SetBgColor(c);", "Background", "c.ToArgb()", expected=2)
    if path == _ROOT + "GameView/PrintStringBuffer.cs":
        marker = "builder.Append(str);\n                NextAppended(str);"
        return _replace(text, marker, "var nextVoice = @next.ModVmHooks.Dialogue(ref str, !force_button);\n                " + marker +
                        "\n                @next.ModVmHooks.Printed(nextVoice, str);", 2)
    if path == _ROOT + "GameView/EmueraConsole.Print.cs":
        # PRINT_IMG's size expressions have already run. Never remove an input target.
        image = "printBuffer.Append(new ConsoleImagePart(name, buttonName, mappingName, height, width, ypos));"
        text = _replace(text, image, """bool nextImage = buttonName == null && mappingName == null &&
                    @next.ModHost.Has(@next.ModPoint.Effect) && GlobalStatic.Process?.State?.IsClone == false;
                if (nextImage && @next.ModHost.Before(@next.ModPoint.Effect, "PRINT_IMG", 0, name).Cancelled) return;
                """ + image + """
                if (nextImage) @next.ModHost.After(@next.ModPoint.Effect, "PRINT_IMG", 0, name);""")
        marker = "printBuffer.AppendPlainText(str, Style);"
        return _replace(text, marker, "var nextVoice = @next.ModVmHooks.Dialogue(ref str, true);\n            " + marker +
                        "\n            @next.ModVmHooks.Printed(nextVoice, str);", 2)
    return text
