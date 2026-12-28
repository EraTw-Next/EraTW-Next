using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using MinorShift.Emuera.GameData;
using MinorShift.Emuera.GameData.Expression;
using MinorShift.Emuera.GameData.Variable;
using MinorShift.Emuera.GameProc.Function;
using MinorShift.Emuera.Sub;
using J = System.Text.Json.JsonElement;
using Host = EraTW.Next.GEmuera;
using Core = EraTW.Next.KojoCore;

public partial class NextWorkbench
{
    internal static void ReturnBinary()
    {
        var tree = (Godot.SceneTree)Godot.Engine.GetMainLoop();
        if (tree.CurrentScene is NextWorkbench workbench) _ = workbench.CloseAsync(0);
        else tree.Quit(0);
    }

    internal static void RejectN01(string reason)
    {
        var tree = (Godot.SceneTree)Godot.Engine.GetMainLoop();
        bool binary = MinorShift.Emuera.GameProc.ErbLoader.BinarySelected;
        if (tree.CurrentScene is not NextWorkbench workbench) { tree.Quit(binary ? 1 : 2); return; }
        if (binary)
            workbench.ShowStartupRecovery("title", "游戏包标题加载失败 · " + reason);
        else _ = workbench.ExitPlayerAsync(2);
    }
}

namespace MinorShift.Emuera.GameView
{
    internal sealed partial class EmueraConsole
    {
        // The Kojo mailbox bypasses EmueraConsole's keyboard input handler.
        internal bool NextButtonAccepts(long request, long value) => NextAccepts(request) &&
            inputReq.InputType == GameProc.InputType.IntButton && CurrentGenerationButtonAcceptsInt(value);
    }
}

namespace MinorShift.Emuera.GameProc.Function
{
    internal sealed partial class FunctionIdentifier
    {
        // Bound IR only: do not register a command or change SET for other assignments.
        internal static FunctionIdentifier N01FixedUpdate(OperatorCode op) =>
            new("SET", FunctionCode.SET, new FixedUpdateInstruction(op), METHOD_SAFE);

        // Installed on host system labels only. Never registered as a script command.
        internal static FunctionIdentifier N01Scene(Host.KojoRoute route) =>
            new("CALL", FunctionCode.CALL, new SceneInstruction(route), FLOW_CONTROL);

        private sealed class SceneInstruction(Host.KojoRoute route) : AbstractInstruction
        {
            public override void DoInstruction(ExpressionMediator exm, InstructionLine func, ProcessState state) =>
                GlobalStatic.Process.NextEnterScene(state, func, route);
        }

        private sealed class FixedUpdateInstruction(OperatorCode op) : AbstractInstruction
        {
            public override void DoInstruction(ExpressionMediator exm, InstructionLine func, ProcessState state)
            {
                var arg = (SpSetArgument)func.Argument;
                // GetFixedVariableTerm stages both indices on the original term. An EXP column
                // method can re-enter this line, so capture the owner in this frame first.
                var dest = arg.VariableDest;
                var cell = dest.Identifier.Code == VariableCode.EXP
                    ? new FixedVariableTerm(dest.Identifier) {
                        Index1 = dest.GetElementInt(0, exm), Index2 = dest.GetElementInt(1, exm)
                    }
                    : dest.GetFixedVariableTerm(exm);
                if (cell.IsString)
                {
                    string prefix = cell.GetStrValue(exm);
                    string suffix = arg.Term.GetStrValue(exm);
                    cell.SetValue(prefix + suffix, exm);
                    return;
                }
                long before = cell.GetIntValue(exm);
                long delta = arg.Term.GetIntValue(exm);
                cell.SetValue(op switch {
                    OperatorCode.Plus => SafeArithmetic.SafeAdd(before, delta),
                    OperatorCode.Minus => SafeArithmetic.SafeSubtract(before, delta),
                    OperatorCode.BitOr => before | delta,
                    OperatorCode.BitAnd => before & delta,
                    OperatorCode.BitXor => before ^ delta,
                    _ => throw new InvalidOperationException("N01 fixed update operator")
                }, exm);
            }
        }
    }
}

namespace MinorShift.Emuera.GameProc
{
    // Mode is selected once per child process. Never retain a label, operand or packet across sessions.
    internal sealed partial class ErbLoader
    {
        private static readonly string PackPath = Environment.GetEnvironmentVariable("ERATW_N01_PACK");
        private static readonly string PackHash = Environment.GetEnvironmentVariable("ERATW_N01_SHA256");
        private static readonly string KojoPair = Environment.GetEnvironmentVariable("ERATW_N01_KOJO_PAIR");
        private static readonly string Wire = Environment.GetEnvironmentVariable("ERATW_N01_IDENTITY");
        internal static bool BinarySelected => Wire != null || PackPath?.EndsWith(".etw", StringComparison.OrdinalIgnoreCase) == true;
        internal static bool N01Selected => BinarySelected || PackPath != null || PackHash != null || KojoPair != null;
        private static Host.PackageReader reader;
        private static Host.PackageSession package;
        private static Host.CompatDispatch binaryServices;
        private static string binaryDlcTable;
        private static bool installed;
        internal static InstructionLine BinaryFence { get; private set; }
        internal static Host.PackageIdentity BinaryIdentity => reader?.Identity;
        internal static byte[] BinaryGrantDigest { get; private set; }

        private static Host.F002CharacterArtAdapter art;

        private static bool ApproveBinary(EraTW.Next.KojoCore.Binding b, string name, EraTW.Next.KojoCore.Signature sig) =>
            Boot22Allows(b, name, sig) || W3BatchAllows(b, name, sig) || Host.CompatDispatch.Authorize(b, name, sig);

        // The authority is the live mount + native root, never a grant or a
        // package argument. Only a fresh tail can be renamed, copied or removed.
        private sealed class BinarySystem(Process process) : Host.ISystemGate
        {
            private CharacterData tail, backup, destination;
            private object owner;
            private object initializedTitle;
            private long number;
            private int slot;
            private bool creating;
            private sealed record Mob(int Actor, long No, CharacterData Character, CharacterData Master, byte[] Data);
            private Mob mob;
            private sealed record Rebuild(object Activation, int Actor, CharacterData Before, CharacterData Master);
            private Rebuild rebuild;
            private bool pendingDrop, restoringCsv;

            private static bool PlainMob(int index) => Field("CA_ENTITY_UID", index, 0) == 0 &&
                Field("CA_ENTITY_WORLD", index, 0) == 0 && Field("CA_ENTITY_TOKEN", index, 0) == 0;

            private int CurrentMob()
            {
                var vm = GlobalStatic.VEvaluator;
                int actor = NextMobIdentity();
                if (!process.NextMobRoot() || actor < 1 || vm.CHARANUM > 300 || vm.MASTER < 0 ||
                    vm.MASTER >= vm.CHARANUM || !PlainMob(actor)) throw new Core.CoreException("CAPABILITY_DENIED");
                return actor;
            }

            // DELCHARA would dispose the previous occupant. Stage the exact tail
            // instead and run E's ADDCHARA only in the same generator activation.
            private void RebuildMob(bool add, object activation, long argument)
            {
                var vm = GlobalStatic.VEvaluator;
                var list = vm.VariableData.CharacterList;
                int actor = CurrentMob();
                if (argument != actor || actor != list.Count - 1 || list[actor].NO != actor ||
                    Field("CA_ENABLED", 0) != 0 || tail != null || restoringCsv || pendingDrop ||
                    vm.ExistCsv(actor, false) != 1 || mob != null && RequireMob(false).Actor != actor)
                    throw new Core.CoreException("CAPABILITY_DENIED");
                var master = list[(int)vm.MASTER];
                if (!add)
                {
                    if (rebuild != null) throw new Core.CoreException("CAPABILITY_DENIED");
                    rebuild = new(activation, actor, list[actor], master);
                    return;
                }
                if (rebuild is not { } old || !ReferenceEquals(old.Activation, activation) || old.Actor != actor ||
                    !ReferenceEquals(old.Before, list[actor]) || !ReferenceEquals(old.Master, master))
                    throw new Core.CoreException("CAPABILITY_DENIED");
                rebuild = null;
                list.RemoveAt(actor);
                try
                {
                    vm.AddCharacter(actor);
                    if (list.Count != actor + 1 || list[actor].NO != old.Before.NO || CurrentMob() != actor ||
                        !ReferenceEquals(list[(int)vm.MASTER], master)) throw new Core.CoreException("HOST_FAULT");
                    // Keep the previous SAVECHARA bytes; only the live identity changes.
                    if (mob != null) mob = mob with { Character = list[actor] };
                }
                catch
                {
                    if (list.Count == actor + 1) vm.DelCharacter(actor);
                    list.Add(old.Before);
                    throw;
                }
                old.Before.Dispose();
            }

            public void SnapshotMob()
            {
                if (tail != null || pendingDrop || restoringCsv || rebuild != null) throw new Core.CoreException("CAPABILITY_DENIED");
                mob = null;
                int actor = CurrentMob();
                var vm = GlobalStatic.VEvaluator;
                var list = vm.VariableData.CharacterList;
                var character = list[actor];
                // Only E's saved fields survive a SAVECHARA/LOADCHARA round trip.
                // The logical TEMP_MOB slot never resolves a player file.
                using var stream = new MemoryStream();
                using (var writer = new EraBinaryDataWriter(stream))
                {
                    writer.WriteHeader();
                    character.SaveToStreamBinary(writer, vm.VariableData);
                    writer.WriteEOF();
                }
                mob = new(actor, character.NO, character, list[(int)vm.MASTER], stream.ToArray());
            }

            private Mob RequireMob(bool csv)
            {
                var vm = GlobalStatic.VEvaluator;
                var list = vm.VariableData.CharacterList;
                if (mob is not { } saved || saved.Actor != CurrentMob() || saved.No != list[saved.Actor].NO ||
                    !ReferenceEquals(list[saved.Actor], saved.Character) || !ReferenceEquals(list[(int)vm.MASTER], saved.Master) ||
                    (Field("CA_ENABLED", 0) != 0) != csv || tail != null || restoringCsv ||
                    (csv ? list.Count >= 300 || vm.TARGET == list.Count || vm.ASSI == list.Count : saved.Actor != list.Count - 1))
                    throw new Core.CoreException("CAPABILITY_DENIED");
                return saved;
            }

            public void RestoreMob(bool csv)
            {
                if (pendingDrop == csv) throw new Core.CoreException("CAPABILITY_DENIED");
                pendingDrop = false;
                var saved = RequireMob(csv);
                mob = null; // An aborted transfer cannot be replayed.
                var vm = GlobalStatic.VEvaluator;
                var list = vm.VariableData.CharacterList;
                vm.RESULT = 0;
                using var stream = new MemoryStream(saved.Data, writable: false);
                using var reader = EraBinaryDataReader.CreateReader(stream) ?? throw new Core.CoreException("HOST_FAULT");
                var restored = new CharacterData(GlobalStatic.ConstantData, vm.VariableData);
                int before = list.Count;
                try
                {
                    restored.LoadFromStreamBinary(reader);
                    if (restored.NO != saved.No) throw new Core.CoreException("CAPABILITY_DENIED");
                    // :121 is staged until its adjacent :122. Detach without
                    // disposing the old tail until the replacement is proven.
                    if (!csv) list.RemoveAt(saved.Actor);
                    slot = list.Count;
                    list.Add(restored);
                    if (!PlainMob(slot) || list.Count != slot + 1 || (!csv && NextMobIdentity() != slot))
                        throw new Core.CoreException("CAPABILITY_DENIED");
                }
                catch
                {
                    if (ReferenceEquals(list[^1], restored)) list.RemoveAt(list.Count - 1);
                    if (!csv && list.Count == before - 1) list.Add(saved.Character);
                    restored.Dispose();
                    throw;
                }
                if (csv)
                {
                    mob = saved;
                    tail = restored;
                    number = saved.No;
                    creating = false;
                    restoringCsv = true;
                }
                else
                {
                    saved.Character.Dispose();
                    mob = saved with { Character = restored };
                }
                vm.RESULT = 1;
            }

            public void ConsumeLoad(Host.KojoSession session)
            {
                if (tail != null || pendingDrop || restoringCsv || !ReferenceEquals(GlobalStatic.Process, process))
                    throw new Core.CoreException("CAPABILITY_DENIED");
                process.NextConsumeLoad(session);
            }

            public void RequireRoot(Host.KojoSession session, Host.PackageSession mounted, Host.PackageKey root, bool dispatch)
            {
                if (!installed || !ReferenceEquals(mounted, package) || reader?.Identity != mounted.Identity ||
                    !Host.NativeN01CheckpointIdentity.Loaded() || GlobalStatic.Process is not { } live ||
                    !ReferenceEquals(live, process) || !live.NextSystemRoot(session, this, root))
                    throw new Core.CoreException("CAPABILITY_DENIED");
                if (dispatch && (tail != null || restoringCsv || pendingDrop || rebuild != null || !live.NextDispatchAllowed))
                    throw new Core.CoreException("CAPABILITY_DENIED");
                if (tail != null)
                {
                    RequireTail();
                    if (creating && number > 0 && CompletedEntity()) FinishTail(false);
                }
            }

            private static long Field(string name, params long[] indices)
            {
                if (!BinaryGlobals.TryGetValue(name, out var token) ||
                    token != GlobalStatic.IdentifierDictionary.GetVariableToken(name, null, false))
                    throw new Core.CoreException("CAPABILITY_DENIED");
                token.CheckElement(indices);
                return token.GetIntValue(GlobalStatic.EMediator, indices);
            }

            private bool CompletedEntity()
            {
                long uid = Field("CA_ENTITY_UID", slot, 0);
                if (number <= 0 || tail.NO != number || Field("CA_ENABLED", 0) == 0 ||
                    uid is <= 0 or > 20000 || uid > Field("CA_COUNT", 0) ||
                    Field("CA_WORLD_TOKEN", 0) <= 0 || Field("CA_RECORD", uid, 16) <= 0 ||
                    Field("CA_RECORD", uid, 12) == 0 || Field("CA_RECORD", uid, 0) != 4 ||
                    Field("CA_ENTITY_WORLD", slot, 0) != Field("CA_WORLD_TOKEN", 0) ||
                    Field("CA_ENTITY_TOKEN", slot, 0) != Field("CA_RECORD", uid, 16)) return false;
                for (int i = 0; i < slot; ++i) if (Field("CA_ENTITY_UID", i, 0) == uid) return false;
                return true;
            }

            private void RequireTail()
            {
                var list = GlobalStatic.VEvaluator.VariableData.CharacterList;
                if (tail == null || list.Count != slot + 1 || !ReferenceEquals(list[slot], tail))
                    throw new Core.CoreException("HOST_FAULT");
            }

            private void FinishTail(bool rollback)
            {
                RequireTail();
                var evaluator = GlobalStatic.VEvaluator;
                try
                {
                    if (rollback && backup != null) backup.CopyTo(destination, evaluator.VariableData);
                }
                finally
                {
                    if (rollback || !creating) evaluator.DelCharacter(slot);
                    backup?.Dispose();
                    backup = destination = tail = null;
                    owner = null;
                }
                if (evaluator.CHARANUM != slot + (creating && !rollback ? 1 : 0))
                    throw new Core.CoreException("HOST_FAULT");
            }

            public void Boundary(byte state, uint waitId = 0)
            {
                if (state != 1)
                {
                    mob = null;
                    process.NextEndSystemSave(state == 2);
                }
                if (rebuild != null)
                {
                    rebuild = null; // No list mutation until the matching ADDCHARA.
                    if (state != 3) throw new Core.CoreException("CAPABILITY_DENIED");
                }
                if (pendingDrop)
                {
                    if (state == 1 && waitId == Host.RestoreSite.MobWait) return;
                    pendingDrop = false;
                    if (state != 3) throw new Core.CoreException("CAPABILITY_DENIED");
                }
                if (restoringCsv)
                {
                    restoringCsv = false;
                    if (tail == null) FinishMobCopy(rollback: true);
                    else FinishTail(true);
                    if (state != 3) throw new Core.CoreException("CAPABILITY_DENIED");
                    return;
                }
                if (tail == null) return;
                RequireTail();
                if (state != 3 && creating && CompletedEntity()) FinishTail(false);
                else
                {
                    FinishTail(true);
                    if (state != 3) throw new Core.CoreException("CAPABILITY_DENIED");
                }
            }

            private void FinishMobCopy(bool rollback)
            {
                try
                {
                    if (rollback) backup.CopyTo(destination, GlobalStatic.VEvaluator.VariableData);
                }
                finally
                {
                    backup.Dispose();
                    backup = destination = null;
                    owner = null;
                    restoringCsv = false;
                }
            }

            public Core.Value Apply(string name, object activation, Core.DataRef source, ReadOnlySpan<Core.Value> args)
            {
                var evaluator = GlobalStatic.VEvaluator;
                var data = evaluator.VariableData;
                var list = data.CharacterList;
                if (pendingDrop || rebuild != null && name != "system.add-character")
                    throw new Core.CoreException("CAPABILITY_DENIED");
                if (name == "system.title-globals")
                {
                    if (!args.IsEmpty || tail != null || restoringCsv || !process.NextDispatchAllowed ||
                        ReferenceEquals(initializedTitle, activation))
                        throw new Core.CoreException("CAPABILITY_DENIED");
                    initializedTitle = activation;
                    // TITLE.ERB:12-15. SAVEGLOBAL has no RESULT assignment.
                    evaluator.RESULT = evaluator.LoadGlobal() ? 1 : 0;
                    evaluator.RESULT = Host.NativeRegion.ReadValue("GLOBAL", 0) is long value
                        ? value : throw new Core.CoreException("CAPABILITY_DENIED");
                    evaluator.SaveGlobal();
                    evaluator.RESULT = evaluator.LoadGlobal() ? 1 : 0;
                    return default;
                }
                if (name is "system.disable-input-macro" or "system.enable-input-macro")
                {
                    string command = name == "system.disable-input-macro" ? "DISABLE_INPUT_MACRO" : "ENABLE_INPUT_MACRO";
                    if (tail != null || restoringCsv || !args.IsEmpty ||
                        !GameData.Function.FunctionMethodCreator.GetMethodList(Program.Compatibility)
                            .TryGetValue(command, out var method) || method.ReturnType != EraType.Integer ||
                        method.CheckArgumentType(command, []) != null)
                        throw new Core.CoreException("CAPABILITY_DENIED");
                    // The native METHOD instruction both changes the process latch and writes RESULT.
                    evaluator.RESULT = method.GetIntValue(GlobalStatic.EMediator, []);
                    return default;
                }
                if (name is "system.chkdata" or "system.check-save" or "system.save-live" or "system.save-mark" or "system.save-global")
                {
                    if (tail != null || restoringCsv) throw new Core.CoreException("CAPABILITY_DENIED");
                    return process.NextSystemSave(name, activation, source, args);
                }
                var origin = source == default ? default : package.ExecutedSource(source);
                if (rebuild != null || origin.Path == Host.RestoreSite.GeneratorPath &&
                    name is ("system.delete-character" or "system.add-character"))
                {
                    bool add = name == "system.add-character";
                    if (origin.Path != Host.RestoreSite.GeneratorPath || origin.Digest != Host.RestoreSite.GeneratorHash ||
                        origin.Occurrence != 1 || origin.First != origin.Last ||
                        (origin.First, origin.Start, origin.Stop) != (add ? (16u, 354UL, 367UL) : (15u, 339UL, 352UL)))
                        throw new Core.CoreException("CAPABILITY_DENIED");
                    RebuildMob(add, activation, args[0].Scalar);
                    return default;
                }
                if (name == "system.delete-character" && origin == (Host.PhaseSite.Snapshot.Path,
                    Host.PhaseSite.Snapshot.Digest, 121u, 121u, 1u, 3210UL, 3236UL))
                {
                    if (args[0].Scalar != RequireMob(false).Actor) throw new Core.CoreException("CAPABILITY_DENIED");
                    pendingDrop = true;
                    return default;
                }
                if (restoringCsv)
                {
                    if (!process.NextMobRoot() || Field("CA_ENABLED", 0) == 0 || mob == null ||
                        mob.Actor != CurrentMob() || !ReferenceEquals(mob.Character, list[mob.Actor]) ||
                        !ReferenceEquals(mob.Master, list[(int)evaluator.MASTER]) || mob.Character.NO != mob.No ||
                        origin.Path != Host.RestoreSite.CsvPath || origin.Digest != Host.RestoreSite.CsvHash ||
                        origin.First != origin.Last || origin.Occurrence != 1)
                        throw new Core.CoreException("CAPABILITY_DENIED");
                    if (name == "system.copy-character" && backup == null && args[1].Scalar == mob.Actor &&
                        (origin.First, origin.Start, origin.Stop) is (39, 1023, 1056) && PlainMob(slot))
                        owner = activation; // Fall through to the ordinary backed-up COPYCHARA below.
                    else if (name == "system.delete-character" && backup != null && tail != null &&
                        ReferenceEquals(owner, activation) && args[0].Scalar == slot && PlainMob(slot) &&
                        (origin.First, origin.Start, origin.Stop) is (40, 1058, 1079))
                    {
                        evaluator.DelCharacter(slot);
                        tail = null; // Keep the backup through the original NO assignment.
                        return default;
                    }
                    else if (name == "system.character-no" && tail == null && backup != null &&
                        ReferenceEquals(owner, activation) && list.Count == slot &&
                        args[0].Scalar == mob.Actor && args[1].Scalar == mob.No &&
                        (origin.First, origin.Start, origin.Stop) is (41, 1081, 1107))
                    {
                        // COPYCHARA already restored the identical NO. Never grant a rename.
                        FinishMobCopy(rollback: false);
                        return default;
                    }
                    else throw new Core.CoreException("CAPABILITY_DENIED");
                }
                if (!process.NextCharacterRoot() || Field("CA_ENABLED", 0) == 0 || list.Count is < 1 or > 300 ||
                    evaluator.MASTER < 0 || evaluator.MASTER >= list.Count)
                    throw new Core.CoreException("CAPABILITY_DENIED");
                if (name is "system.add-character" or "system.add-void-character")
                {
                    if (tail != null) throw new Core.CoreException("CAPABILITY_DENIED");
                    creating = name == "system.add-void-character";
                    slot = list.Count;
                    number = creating ? -1 : args[0].Scalar;
                    if (slot >= (creating ? 296 : 300) || evaluator.TARGET == slot || evaluator.ASSI == slot ||
                        !creating && (number < 0 || evaluator.ExistCsv(number, false) != 1))
                        throw new Core.CoreException("CAPABILITY_DENIED");
                    if (creating) evaluator.AddPseudoCharacter(); else evaluator.AddCharacter(number);
                    tail = list[slot];
                    owner = activation;
                    RequireTail();
                    if (!creating && tail.NO != number) throw new Core.CoreException("HOST_FAULT");
                    return default;
                }
                if (tail == null || !ReferenceEquals(owner, activation) || args[0].Scalar != slot ||
                    evaluator.MASTER == slot || evaluator.TARGET == slot || evaluator.ASSI == slot)
                    throw new Core.CoreException("CAPABILITY_DENIED");
                if (name == "system.character-no" && creating && number == -1)
                {
                    long no = args[1].Scalar;
                    var ids = GlobalStatic.IdentifierDictionary;
                    var token = ids.GetVariableToken("NO", null, false);
                    if (no is < 1 or > 300 || no >= ids.GetVariableToken("RELATION", null, false).GetLength(0) ||
                        evaluator.GetChara(no) >= 0 || evaluator.ExistCsv(no, false) != 0 ||
                        token is not { Code: VariableCode.NO, IsCharacterData: true, IsInteger: true,
                            IsReference: false, IsConst: false, IsPrivate: false, IsForbid: false, Dimension: 0 })
                        throw new Core.CoreException("CAPABILITY_DENIED");
                    token.CheckElement([slot]);
                    token.SetValue(no, [slot]);
                    if (tail.NO != no) throw new Core.CoreException("HOST_FAULT");
                    number = no;
                }
                else if (name == "system.copy-character" && !creating && backup == null)
                {
                    long dest = args[1].Scalar;
                    if (dest < 1 || dest >= slot || dest == evaluator.MASTER || tail.NO != number ||
                        Field("CA_ENTITY_UID", dest, 0) != 0 || Field("CA_ENTITY_UID", slot, 0) != 0)
                        throw new Core.CoreException("CAPABILITY_DENIED");
                    destination = list[(int)dest];
                    var old = new CharacterData(GlobalStatic.ConstantData, data);
                    try { destination.CopyTo(old, data); }
                    catch { old.Dispose(); throw; }
                    backup = old;
                    evaluator.CopyChara(slot, dest);
                    if (!ReferenceEquals(list[(int)dest], destination) || destination.NO != number)
                        throw new Core.CoreException("HOST_FAULT");
                }
                else if (name == "system.delete-character" && !creating && backup != null && destination.NO == number)
                    FinishTail(false);
                else throw new Core.CoreException("CAPABILITY_DENIED");
                return default;
            }
        }

        private sealed class BinaryKeyTriggered : Core.IAtomicHost
        {
            public Core.ServiceResult Invoke(uint id, ReadOnlySpan<Core.Value> args, ulong invocation)
            {
                if (args is not [{ Kind: 1 }] || !Host.NextBridge.IsOwnerThread ||
                    !GameData.Function.FunctionMethodCreator.GetMethodList(Program.Compatibility)
                        .TryGetValue("GETKEYTRIGGERED", out var method))
                    throw new Core.CoreException("CAPABILITY_DENIED");
                // E consumes the key latch. This statement writes RESULT once;
                // it is neither a foldable query nor an integer-valued service.
                GlobalStatic.VEvaluator.RESULT = method.GetIntValue(GlobalStatic.EMediator, [new SingleTerm(args[0].Scalar)]);
                return new(0, default, "OK");
            }
        }

        private sealed class BinaryIfRand(int count) : Core.IAtomicHost
        {
            public Core.ServiceResult Invoke(uint id, ReadOnlySpan<Core.Value> args, ulong invocation)
            {
                if (count is < 1 or > 20 || args.Length != count + 1 || args[0] is not { Kind: 2, Text: { } template })
                    throw new Core.CoreException("CAPABILITY_DENIED");
                var fields = template.Split('|');
                if (fields.Length != count) throw new Core.CoreException("CAPABILITY_DENIED");
                var bag = new List<long>();
                var remove = new HashSet<long>();
                int deletions = 0;
                static long Number(string text)
                {
                    if (!long.TryParse(text, System.Globalization.NumberStyles.AllowLeadingSign,
                            System.Globalization.CultureInfo.InvariantCulture, out long value))
                        throw new Core.CoreException("HOST_FAULT");
                    return value;
                }
                for (int i = 0; i < count; i++)
                {
                    if (args[i + 1].Kind != 1) throw new Core.CoreException("CAPABILITY_DENIED");
                    if (args[i + 1].Scalar == 0) continue;
                    var parts = fields[i].Split(',');
                    if (parts.Length > 1000) throw new Core.CoreException("HOST_FAULT");
                    foreach (var part in parts)
                    {
                        string item = part.Replace("　", "").Replace(" ", "");
                        if (item.Length == 0) continue;
                        bool delete = item[0] == 'D';
                        if (delete) item = item[1..];
                        int separator = item.IndexOf("TO", StringComparison.Ordinal);
                        long first = Number(separator < 0 ? item : item[..separator]);
                        long last = separator < 0 ? first : Number(item[(separator + 2)..]);
                        if (first > last) (first, last) = (last, first);
                        for (long n = first; ; n++)
                        {
                            if (delete)
                            {
                                if (++deletions > 10000) throw new Core.CoreException("HOST_FAULT");
                                remove.Add(n);
                            }
                            else
                            {
                                if (bag.Count == 10000) throw new Core.CoreException("HOST_FAULT");
                                bag.Add(n);
                            }
                            if (n == last) break;
                        }
                    }
                }
                // SPLIT is local here: RESULT never needs a scratch write or a grant.
                bag.RemoveAll(remove.Contains);
                if (bag.Count == 0) throw new Core.CoreException("HOST_FAULT");
                int draw = checked((int)GlobalStatic.VEvaluator.GetNextRand(bag.Count));
                return new(0, Core.Value.I64(bag[draw]), "OK");
            }
        }

        private sealed class BinaryArt(string wire) : Host.IArtEffect
        {
            public void Clear()
            {
                art?.Clear();
                Host.TitleDemo.Clear();
            }
            public EraTW.Next.KojoCore.ServiceResult Invoke(uint id, ReadOnlySpan<EraTW.Next.KojoCore.Value> args, ulong invocation)
                => new(1, default, "CAPABILITY_DENIED"); // Requires actual executing node and route.
            public EraTW.Next.KojoCore.ServiceResult Present(Host.PackageKey key, EraTW.Next.KojoCore.DataRef source,
                object activation, ReadOnlySpan<EraTW.Next.KojoCore.Value> args)
            {
                var origin = package.ExecutedSource(source);
                if (key == package.Title && origin.Path == Host.TitleLoadSite.Pin.Path)
                {
                    try
                    {
                        if (wire == "aa.play" && args is [{ Kind: 2, Text: "BADAPPLE" }] &&
                            Host.TitleDemoSite.Matches(origin, 145))
                            Host.TitleDemo.Start(activation);
                        else if (wire != "aa.close" || !args.IsEmpty ||
                                 !Host.TitleDemoSite.Matches(origin, 167) || !Host.TitleDemo.End(activation))
                            return new(1, default, "CAPABILITY_DENIED");
                    }
                    catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException
                        or ArgumentException or NotSupportedException or InvalidOperationException)
                    {
                        return new(2, default, "HOST_FAULT");
                    }
                    return new(0, default, "OK");
                }
                var route = package.RouteIdentity(key);
                if (origin.Occurrence != 1 || origin.Path != Host.F002Archive.Source ||
                    !string.Equals(origin.Digest, Host.F002Archive.SourceSha, StringComparison.OrdinalIgnoreCase) ||
                    !(route.ActorNo == 49 && route.Author == "天空录觉" ||
                      route.Domain == "system" && route.ActorNo == uint.MaxValue && route.Author.Length == 0))
                    return new(1, default, "CAPABILITY_DENIED");
                if (wire == "aa.show" && args is [{ Kind: 2, Text: not null }])
                    // System roots can call the private authored body. Its independently pinned file,
                    // SHA and real byte span establish the owner; the opaque execution activation
                    // separates even two calls from the same event. Never infer ARG from the page.
                    art.Show(activation, route.EventKey, origin.First, origin.Last, origin.Start, origin.Stop);
                else if (wire == "aa.close" && args.IsEmpty && origin.Last == origin.First &&
                    (origin.First, origin.Start, origin.Stop) is (4982, 562973, 562981) or (5872, 671680, 671689))
                    art.End(activation);
                else return new(1, default, "CAPABILITY_DENIED");
                return new(0, default, "OK");
            }
        }

        internal static Func<Host.KojoMount> OpenBinary(string game,
            IEnumerable<Host.CompatDispatch.Permit> permits = null)
        {
            string[] f = Wire?.Split(';');
            string mode = Environment.GetEnvironmentVariable("ERATW_N01_ADMISSION");
            string version = Environment.GetEnvironmentVariable("ERATW_N01_VERSION");
            string workspace = Directory.GetParent(game).FullName;
            if (reader != null || KojoPair != null || !Hex(version) || mode is not ("import" or "cold") ||
                string.IsNullOrEmpty(PackPath) || !Path.IsPathFullyQualified(PackPath) ||
                !PackPath.EndsWith(".etw", StringComparison.OrdinalIgnoreCase) ||
                f == null || f.Length != 8 || f[0] != "ETWKJ001" || !long.TryParse(f[1], out long length) ||
                !f.Skip(2).All(Hex) || PackHash != f[2] || f[7] != f[2] ||
                File.ReadAllText(Path.Combine(workspace, "native.identity")) != Wire)
                throw new Host.PackageException("PACK_DIGEST", "selection");
            var identity = new Host.PackageIdentity(length, f[2], f[3], f[4], f[5], f[6], f[7]);
            string host = identity.HostAbiAndTablesSha256;
            var sites = permits?.ToArray() ?? [];
            if (sites.Except(Host.CompatDispatch.NativeSites()).Any())
                throw new Host.PackageException("PACK_CAPABILITY", "untrusted compatibility site");
            var approve = sites.Length == 0 ? null : Host.CompatDispatch.Policy(sites);
            if (mode == "cold")
            {
                string receipt = Path.Combine(Directory.GetParent(workspace).FullName, "versions", version);
                if (!OperatingSystem.IsWindows() || File.ReadAllText(receipt) != Wire)
                    throw new Host.PackageException("PACK_DIGEST", "unregistered version");
                reader = Host.PackageReader.OpenCold(PackPath, identity, host, ApproveBinary,
                    approveItem: approve);
            }
            else reader = Host.PackageReader.Import(PackPath, host, ApproveBinary,
                approveItem: approve);
            if (reader.Identity != identity) throw new Host.PackageException("PACK_DIGEST", "import identity");
            package = reader.OpenSession();
            art = new(PackPath + ".f002", identity.PackageSha256);
            // E also writes RESULT:0 and may fall back to RESULTS when a
            // supplied vector cannot accept the write. No implicit write grant.
            var writable = package.Grants.Where(b => b is { Mode: 3, Scope: 4, Permission: 2, Owner: 0, Limit: 0 })
                .Select(package.Name).ToHashSet(StringComparer.Ordinal);
            foreach (var binding in package.Grants)
            {
                string endpoint = package.Name(binding);
                if (endpoint.StartsWith("bulk.msort.", StringComparison.Ordinal) && !writable.Contains("write.RESULT"))
                    throw new Host.PackageException("PACK_CAPABILITY", "ARRAYMSORT result");
                if (!endpoint.StartsWith("map.", StringComparison.Ordinal)) continue;
                string[] parts = endpoint.Split('.');
                bool vector = parts[1] is ("MAP_GETKEYS" or "MAP_VALUES") && parts[2] == "si";
                if ((vector || parts[1] == "MAP_FINDKEY") && !writable.Contains("write.RESULT") ||
                    vector && (!writable.Contains("write.RESULTS") || parts.Length == 4 && !writable.Contains("write." + parts[3])))
                    throw new Host.PackageException("PACK_CAPABILITY", "map destination");
            }
            BinaryGrantDigest = Host.CompatDispatch.GrantDigest(package);
            if (Host.NativeN01CheckpointIdentity.HostHash(game) != host)
                throw new Host.PackageException("PACK_CAPABILITY", "host grants or CSV");
            if (package.Grants.Any(b => package.Name(b) == "W52_ERD_DLC"))
            {
                // Fixed member of the CSV set covered by HostHash. No caller path.
                string table = Path.Combine(game, "CSV", "DLC_Toggle@1.csv");
                if (!File.Exists(table) || (File.GetAttributes(table) & FileAttributes.ReparsePoint) != 0)
                    throw new Host.PackageException("PACK_CAPABILITY", "DLC_Toggle@1");
                binaryDlcTable = table;
            }
            var key = package.Title;
            var program = package.Enter(key, out _);
            var route = new Host.KojoRoute(key.Domain, key.ActorNo, key.Author, key.EventClass, key.EventKey, key.Variant);
            return () =>
            {
                if (!installed || reader?.Identity != identity) throw new Host.PackageException("PACK_ROUTE", "SYSTEM_TITLE");
                var ports = new BinaryPorts(workspace);
                var reads = new List<KeyValuePair<EraTW.Next.KojoCore.Binding, EraTW.Next.KojoCore.IAtomicHost>>();
                VariableToken photo = null;
                if (package.Grants.Any(g => package.Name(g) is Host.CompatDispatch.PhotoCapture or "host.regex_photo"))
                {
                    var owner = new FunctionLabelLine(new ScriptPosition(identity.PackageSha256 + ".etw", 53),
                        "ADD_CUSTOM_MESSAGE_COM101", null);
                    if (!owner.AddPrivateVariable(new UserDefinedVariableData { Name = "TEMP_INFO", Private = true,
                            Static = true, Dimension = 1, Lengths = [1], TypeIsStr = true }) ||
                        (photo = owner.GetPrivateVariable("TEMP_INFO")) == null)
                        throw new Host.PackageException("PACK_CAPABILITY", "private regex destination");
                }
                foreach (var grant in package.Grants)
                {
                    string name = package.Name(grant);
                    if (grant.Mode == 5) continue; // Bound at InstallBinary with the native mediator.
                    if (name is "J" or "write.J" or "V" or "write.V")
                    {
                        string bank = name[^1..];
                        var vector = GlobalStatic.IdentifierDictionary.GetVariableToken(bank, null, false);
                        if (!BinaryCell(vector, bank, false, 1) || vector.GetLength(0) != 200)
                            throw new Host.PackageException("PACK_CAPABILITY", bank + " extent");
                    }
                    if (name.StartsWith("system.", StringComparison.Ordinal)) continue; // Scheduler only.
                    if (name.StartsWith("host.ifrand.", StringComparison.Ordinal))
                        reads.Add(new(grant, new BinaryIfRand(int.Parse(name[12..], System.Globalization.CultureInfo.InvariantCulture))));
                    else if (name.StartsWith("frame.", StringComparison.Ordinal) || name.StartsWith("wide.", StringComparison.Ordinal)) continue; // Bound by the owning KojoSession.
                    else if (Boot22Endpoint(name) is { } boot22)
                        reads.Add(new(grant, boot22));
                    else if (W3BatchEndpoint(name) is { } batch)
                        reads.Add(new(grant, batch));
                    else if (grant.Mode == 6 && name == "style.default") ports.DefaultStyle = grant.Id;
                    else if (grant.Mode == 4 && name == "host.bgi")
                        reads.Add(new(grant, new BinaryBackground(identity, Path.Combine(game, "resources.pak"))));
                    else if (grant.Mode == 4 && name.StartsWith("host.xml.", StringComparison.Ordinal))
                        reads.Add(new(grant, new BinaryXml(name)));
                    else if (grant.Mode == 4 && Host.CompatDispatch.Qol.TryGetValue(name, out var site))
                        reads.Add(new(grant, new BinaryQol(name, site)));
                    else if (grant.Mode == 4 && name.StartsWith("map.", StringComparison.Ordinal))
                        reads.Add(new(grant, new BinaryMap(name)));
                    else if (grant.Mode == 4 && (name == "host.dt_ids" || name.StartsWith("dt.", StringComparison.Ordinal)))
                        reads.Add(new(grant, new BinaryNativeTable(name)));
                    else if (grant.Mode == 4 && name.StartsWith("host.tr_", StringComparison.Ordinal))
                        reads.Add(new(grant, new BinaryTranslation(name)));
                    else if (grant.Mode == 4 && name is ("host.menu.pop" or "host.menu.sequence"))
                        reads.Add(new(grant, new BinaryMenu(name)));
                    else if (grant.Mode == 4 && name == "host.key_triggered") reads.Add(new(grant, new BinaryKeyTriggered()));
                    else if (grant.Mode == 4 && name == "host.clear_memory") reads.Add(new(grant, new BinaryClearMemory()));
                    else if (name is Host.CompatDispatch.PhotoCapture or "host.regex_photo")
                        reads.Add(new(grant, new BinaryPhoto(photo, name == "host.regex_photo")));
                    else if (name is "host.wait_no_focus" or "host.wait_expiry_only" or "host.wait_one_text")
                        continue; // Core scheduler operations only.
                    else if (grant.Mode == 6 && name is ("aa.show" or "aa.play" or "aa.close"))
                        reads.Add(new(grant, new BinaryArt(name)));
                    else if (grant.Mode == 6 && name is ("force-wait" or "wait-any-key"))
                        reads.Add(new(grant, new BinaryPorts.KeyMode(ports, name)));
                    else if (name is "host.wait_options" or "host.wait_display" or "host.wait_mouse_options")
                        reads.Add(new(grant, new BinaryPorts.WaitOptions(ports, name != "host.wait_display", name == "host.wait_mouse_options")));
                    else if (grant.Mode == 1 && name.StartsWith("erh.", StringComparison.Ordinal))
                        reads.Add(new(grant, new BinaryGlobal(name[4..], false)));
                    else if (grant.Mode == 3 && name.StartsWith("write.erh.", StringComparison.Ordinal))
                        reads.Add(new(grant, new BinaryGlobal(name[10..], true)));
                    else if (grant.Mode is 3 or 4 && name.StartsWith("bulk.", StringComparison.Ordinal))
                        reads.Add(new(grant, new BinaryBulk(name.Split('.'))));
                    else if (grant.Mode == 3 && name.StartsWith("fill.", StringComparison.Ordinal))
                        reads.Add(new(grant, new BinaryFill(name[7..], name[5] - '0')));
                    else if (grant.Mode == 3 && name.StartsWith("write.", StringComparison.Ordinal))
                        reads.Add(new(grant, new BinaryWrite(name[6..], grant.Scope)));
                    else if (grant.Permission == 4 && grant.Mode == 1 && name != "SPLIT_ITEM")
                        reads.Add(new(grant, new BinaryPure(name)));
                    else if (grant.Permission == 4 && grant.Mode is 1 or 4 or 6 or 7)
                        reads.Add(new(grant, new BinaryEffect(name)));
                    else if (grant.Mode == 1) reads.Add(new(grant, new BinaryRead(name)));
                    else if (grant.Mode == 3 && name == "kojo.com-result") reads.Add(new(grant, new BinaryComResult()));
                    else throw new Host.PackageException("PACK_CAPABILITY", name);
                }
                return new Host.KojoMount((ulong)DateTime.UtcNow.Ticks, program, new Host.RouteDispatch(package, Host.CompatDispatch.DispatchAllowed) { Gate = new BinarySystem(GlobalStatic.Process) },
                    binaryServices, ports, reads, route, ports.Publish, ports.Rebind);
            };
        }

        internal static void CloseBinary()
        {
            Host.TitleDemo.Clear();
            art?.Dispose(); art = null;
            BinaryQol.Close();
            BinaryTranslation.Close();
            BinaryGlobals.Clear();
            binaryDlcTable = null;
            binaryServices = null;
            BinaryGrantDigest = null;
            BinaryFence = null;
            installed = false;
            package?.Dispose(); package = null;
            reader?.Dispose(); reader = null;
        }

        private bool InstallBinary(LabelDictionary dictionary)
        {
            if (package == null || installed || dictionary.Initialized || dictionary.Count != 0 || Program.AnalysisMode)
                throw new Host.PackageException("PACK_ROUTE", "unbound title");
            // The package can request, but never define, these audited ERH layouts.
            // Use the same native factories and reset/save ownership as DeclareShared.
            var required = package.Grants.Where(b => b is { Mode: 1, Permission: 1 } or { Mode: 3, Permission: 2 })
                .Select(package.Name).Select(name => name.StartsWith("write.", StringComparison.Ordinal) ? name[6..]
                    : name.StartsWith("fill.", StringComparison.Ordinal) ? name[7..] : name)
                .ToHashSet(StringComparer.Ordinal);
            if (binaryDlcTable != null) required.Add("erh.DLC_Toggle");
            foreach (var binding in package.Grants)
            {
                string endpoint = package.Name(binding);
                if (endpoint == Host.CompatDispatch.ErhColumnSum) required.Add("erh.初期貞操");
                if (endpoint == "system.save-mark") required.Add("erh.NEW_SAVE_MARK");
                if (endpoint is Host.RestoreSite.Character or Host.RestoreSite.Mob)
                    required.UnionWith(["RANDOM_CHARANUM", "erh.CA_ENTITY_WORLD", "erh.CA_ENTITY_TOKEN"]);
                if (endpoint is "system.add-void-character" or "system.add-character" or Host.RestoreSite.Character or Host.RestoreSite.Mob)
                {
                    required.Add("erh.CA_ENABLED");
                    required.Add("erh.CA_ENTITY_UID");
                }
                if (endpoint == "system.add-void-character")
                    required.UnionWith(["erh.CA_WORLD_TOKEN", "erh.CA_COUNT", "erh.CA_RECORD", "erh.CA_ENTITY_WORLD", "erh.CA_ENTITY_TOKEN"]);
                if (binding.Mode == 1 && endpoint == "W52_ERD_TALENT") required.Add("erh.M_TALENT");
                // The pinned list endpoints access these tokens internally, not via ordinary GETs.
                if (binding.Mode == 4 && endpoint == ListWire + "cell")
                    required.UnionWith(["erh.CHRLIST", "erh.COLUMN_NAME"]);
                if (binding.Mode == 4 && endpoint is ListWire + "get" or ListWire + "getattr" or
                    ListWire + "add" or ListWire + "column" or ListWire + "attr")
                    required.Add("LIST_BY_DT_XML");
                if (binding.Mode == 5 && endpoint is Host.TitleLoadSite.Manage or Host.TitleLoadSite.Name)
                    required.Add("erh.NEW_SAVE_MARK");
                if (!endpoint.StartsWith("bulk.", StringComparison.Ordinal)) continue;
                foreach (string bank in endpoint.Split('.').Skip(2))
                    required.Add(Host.CompatDispatch.Writable(bank) ? bank : "erh." + bank);
            }
            if (package.Grants.Any(b => b.Mode == 5 && package.Name(b) == Host.TitleLoadSite.Save))
            {
                required.Add("erh.NEW_SAVE_MARK");
                foreach (string field in new[] { "MAIN_MAP", "GMF_HOME_MAP", "GENSOKYO_MAP_FIX" })
                    if (!required.Contains("erh." + field)) required.Add(field);
            }
            void Declare(string name, int size, bool text, bool character, bool save)
            {
                if (!required.Contains(name)) return;
                var ids = GlobalStatic.IdentifierDictionary;
                string error = "";
                int severity = 0;
                ids.CheckUserVarName(ref error, ref severity, name.ToUpperInvariant());
                Require(severity == 0 && !Banks.Contains(name.ToUpperInvariant()), "binary shared conflict");
                var decl = new UserDefinedVariableData {
                    Name = Config.ICVariable ? name.ToUpper() : name, TypeIsStr = text, Dimension = 1,
                    Lengths = [size], Save = save, CharaData = character
                };
                var data = parentProcess.VEvaluator.VariableData;
                VariableToken token = character ? data.CreateUserDefCharaVariable(decl) : data.CreateUserDefVariable(decl);
                Require(!token.IsPrivate && !token.IsReference && !token.IsConst && !token.IsGlobal &&
                    token.IsSavedata == save && token.IsCharacterData == character && token.Dimension == 1 &&
                    token.GetLength(0) == size && (text ? token.IsString : token.IsInteger), "binary shared storage");
                ids.AddUseDefinedVariable(token);
                Require(ids.GetVariableToken(name, null, false) == token, "binary shared registration");
                BinaryGlobals.Add(name, token);
            }
            Declare("MAIN_MAP", 1, false, false, true);
            Declare("Activity_Duration", 300, false, false, true);
            Declare("Activity_Type", 300, false, false, true);
            Declare("CHILDNAME", 101, true, true, true);
            Declare("CHECK_PHOTO", 7, true, false, false);
            foreach (var (name, layout) in Host.CompatDispatch.Layouts)
                Declare(name, layout.Size, layout.Text, layout.Character, layout.Save);
            foreach (var (name, field) in Host.CompatDispatch.Erh.OrderBy(x => x.Value.Source, StringComparer.Ordinal).ThenBy(x => x.Value.Line))
            {
                if (!required.Contains("erh." + name)) continue;
                var ids = GlobalStatic.IdentifierDictionary;
                string error = "";
                int severity = 0;
                ids.CheckUserVarName(ref error, ref severity, name.ToUpperInvariant());
                Require(severity == 0 && !Banks.Contains(name.ToUpperInvariant()) && !required.Contains(name) &&
                    (!field.Save || Config.SystemSaveInBinary), "ERH owner or save conflict");
                var decl = new UserDefinedVariableData {
                    Name = Config.ICVariable ? name.ToUpper() : name, TypeIsStr = field.Text, Global = field.Global,
                    Dimension = field.Lengths.Length, Lengths = field.Lengths.ToArray(), Save = field.Save,
                    CharaData = field.Character, DefaultInt = field.Numbers?.ToArray(), DefaultStr = field.Strings?.ToArray()
                };
                var data = parentProcess.VEvaluator.VariableData;
                VariableToken token = field.Character ? data.CreateUserDefCharaVariable(decl) : data.CreateUserDefVariable(decl);
                Require((field.Character || token is UserDefinedVariableToken { IsStatic: true }) &&
                    !token.IsPrivate && !token.IsReference && !token.IsConst && !token.IsLocal && !token.IsCalc && !token.IsForbid &&
                    token.Name == decl.Name && token.IsGlobal == field.Global && token.IsSavedata == field.Save &&
                    token.IsCharacterData == field.Character && token.Dimension == field.Lengths.Length &&
                    field.Lengths.Select((size, axis) => token.GetLength(axis) == size).All(ok => ok) &&
                    (field.Text ? token.IsString : token.IsInteger), "ERH storage");
                ids.AddUseDefinedVariable(token);
                Require(ids.GetVariableToken(name, null, false) == token, "ERH registration");
                BinaryGlobals.Add(name, token);
            }
            if (binaryDlcTable != null)
            {
                // HeaderFileLoader is bypassed by binary mounts. Populate the
                // native @1 dictionary now, never perform IO inside a query.
                var dlc = BinaryGlobals["DLC_Toggle"];
                Require((Config.UseERD || Program.Compatibility.Snake.AllowsUserDefinedVariableResolution) &&
                    dlc.Dimension == 2 && dlc.GetLength(0) == 200 && dlc.GetLength(1) == 10, "DLC_Toggle metadata");
                var constants = GlobalStatic.ConstantData;
                constants.UserDefineLoadData([binaryDlcTable], dlc.Name + "@1", dlc.GetLength(0),
                    Config.DisplayReport, new ScriptPosition(binaryDlcTable, 1));
                Require(constants.GetKeywordDictionary(out _, dlc.Code, 0, dlc.Name) is { Count: > 0 }, "DLC_Toggle table");
            }
            // The engine runs SYSTEM_TITLE before the owner mailbox exists. Park it
            // until NextStartKojo binds the actual route; never expose this fence.
            labelDic = dictionary;
            string source = BinaryIdentity.PackageSha256 + ".etw";
            var pos = new ScriptPosition(source, 1);
            var label = new FunctionLabelLine(pos, "SYSTEM_TITLE", null)
                { Depth = 0, IsSystem = true, Arg = [], Def = [] };
            label.ParentLabelLine = label;
            dictionary.AddFilename(source); dictionary.AddLabel(label);
            var scenes = new List<(FunctionLabelLine Label, InstructionLine Line)>();
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            var phases = package.Grants.Where(b => b.Mode == 5).Select(package.Name).ToHashSet(StringComparer.Ordinal);
            foreach (var (name, order, priority, later, key) in package.SceneEntries())
            {
                string phase = name switch
                {
                    "SYSTEM_LOADEND" => Host.RestoreSite.Live,
                    "EVENTFIRST" => Host.PhaseSite.First,
                    "EVENTEND" => phases.FirstOrDefault(Host.PhaseSite.IsAfter) ?? throw new Host.PackageException("PACK_ROUTE", name),
                    "SHOW_SHOP" or "USERSHOP" or "SYSTEM_AUTOSAVE" or "SAVEINFO" or "EVENTSHOP" or "EVENTBUY" => Host.PhaseSite.Shop,
                    "SHOW_STATUS" or "SHOW_USERCOM" or "USERCOM" or "SOURCE_CHECK" or "CALLTRAINEND" or
                        "EVENTTRAIN" or "EVENTCOM" or "EVENTCOMEND" => Host.PhaseSite.Train,
                    _ when NumericComProcedure(name) => Host.PhaseSite.Train,
                    _ => throw new Host.PackageException("PACK_ROUTE", name)
                };
                bool isEvent = IdentifierDictionary.IsEventLabelName(name);
                int ordinal = counts.GetValueOrDefault(name) + 1;
                if (!phases.Contains(phase) || !isEvent && !IdentifierDictionary.IsSystemLabelName(name) ||
                    (order == 0 ? ordinal != 1 : !isEvent || ordinal != order))
                    throw new Host.PackageException("PACK_ROUTE", name);
                counts[name] = ordinal;
                int position = 3 + 2 * scenes.Count;
                var root = new FunctionLabelLine(new ScriptPosition(source, position), name, null)
                    { Depth = 0, IsSystem = true, IsEvent = isEvent, IsPri = priority, IsLater = later, Arg = [], Def = [] };
                root.ParentLabelLine = root;
                dictionary.AddLabel(root);
                var entry = new InstructionLine(new ScriptPosition(source, position + 1),
                    FunctionIdentifier.N01Scene(new(key.Domain, key.ActorNo, key.Author, key.EventClass, key.EventKey, key.Variant)), null)
                    { ParentLabelLine = root, Argument = new VoidArgument() };
                addLine(new NullLine(), addLine(entry, root));
                scenes.Add((root, entry));
            }
            dictionary.SortLabels();
            foreach (var (root, line) in scenes)
            {
                if (root.IsError || line.IsError || (root.IsEvent
                        ? dictionary.GetEventLabels(root.LabelName)?.Any(g => g.Contains(root)) != true
                        : dictionary.GetNonEventLabel(root.LabelName) != root))
                    throw new Host.PackageException("PACK_ROUTE", root.LabelName);
            }
            if (dictionary.GetNonEventLabel("SYSTEM_TITLE") != label) throw new Host.PackageException("PACK_ROUTE");
            var fence = new InstructionLine(new ScriptPosition(source, 2), GlobalStatic.IdentifierDictionary.GetFunctionIdentifier("WAIT"), null)
                { ParentLabelLine = label, Argument = new VoidArgument() };
            addLine(new NullLine(), addLine(fence, label));
            nestCheck(label);
            dictionary.Initialized = true;
            setJumpTo(label);
            if (fence.IsError || !noError || ParserMediator.HasWarning) throw new Host.PackageException("PACK_DECODE", source);
            binaryServices = Host.CompatDispatch.BindNative(package, BinaryOperation,
                beginTitleLoad: parentProcess.NextBeginTitleLoad);
            // Observe only labels installed from this validated package. Never
            // borrow the source IDs or annotations of a legacy IR build.
            Host.NativeRegion.BindVerifiedN01([source], BinaryIdentity.PackageSha256);
            BinaryFence = fence;
            installed = true;
            return true;
        }
        private static InvalidDataException Reject(string reason) => new("N01: " + reason);
        private static void Require(bool ok, string reason = "invalid shape")
        {
            if (!ok) throw Reject(reason);
        }

        private static bool Hex(string s) => s is { Length: 64 } && s.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
        private static bool Nil(J x) => x.ValueKind == JsonValueKind.Null;
        private static string Text(J x)
        {
            string s = x.GetString();
            Require(s != null && !s.Contains('\0'));
            return s;
        }
        // Private cell names, never labels or saved/shared declarations.
        private string CellId(J x)
        {
            string s = Text(x);
            if (orderedWriters == null) return Id(x);
            string core = s.StartsWith('『') && s.EndsWith('』') && s.Length > 2 ? s[1..^1]
                : s.EndsWith('％') ? s[..^1] : s;
            Require(s.Length <= 512 && core.Length > 0 && !char.IsDigit(core[0])
                    && (!s.StartsWith('『') || !core.Contains('／'))
                    && core.Split('／').All(part => part.Length > 0
                        && part.All(c => char.IsLetterOrDigit(c) || c == '_')), "private cell identifier");
            return s;
        }
        private static string Id(J x)
        {
            string s = Text(x);
            Require(s.Length is > 0 and <= 512 && !char.IsDigit(s[0]) && s.All(c => char.IsLetterOrDigit(c) || c == '_'), "identifier");
            return s;
        }
        // Only ordinary procedure labels and their direct Call records admit U+FF06.
        private static string LabelId(J x, bool method, bool orderedHeader = false)
        {
            string s = Text(x);
            if (orderedHeader && !method && s.StartsWith('『'))
            {
                Require(s.Length is >= 4 and <= 512 && s.EndsWith("？』", StringComparison.Ordinal)
                        && (char.IsLetter(s[1]) || s[1] == '_')
                        && s[1..^2].All(c => char.IsLetterOrDigit(c) || c is '_' or '、'), "enclosed label");
                return s;
            }
            if (method && !s.Contains('？')) return Id(x);
            Require(s.Length is > 0 and <= 512 && !char.IsDigit(s[0]) && s[0] != '＆' && s[^1] != '＆'
                    && s[0] != '？' && !s.Contains("＆＆") && s.All(c => char.IsLetterOrDigit(c) || c is '_' or '？'
                        || !method && (c == '＆' || orderedHeader && c is >= '①' and <= '⑳')), "procedure identifier");
            return s;
        }
        private static int Number(J x, int max, int min = 0)
        {
            int n = x.GetInt32();
            Require(n >= min && n <= max, "range");
            return n;
        }
        private static J[] Items(J x, int max, int min = 0)
        {
            Require(x.GetArrayLength() >= min && x.GetArrayLength() <= max, "array size");
            return x.EnumerateArray().ToArray();
        }
        private static void Fields(J x, params string[] keys)
        {
            var expected = new HashSet<string>(keys, StringComparer.Ordinal);
            foreach (var p in x.EnumerateObject()) Require(expected.Remove(p.Name), "duplicate/unknown field");
            Require(expected.Count == 0, "missing field");
        }
        private static void Typed(J x, string kind, params string[] keys)
        {
            Fields(x, keys.Prepend("type").ToArray());
            Require(Text(x.GetProperty("type")) == kind, "operand kind");
        }
        private static ScriptPosition Position(int source, J span)
        {
            Require(span.GetArrayLength() == 3 && span[1].GetInt32() >= 0 && span[2].GetInt32() > span[1].GetInt32(), "span");
            // Diagnostic-only synthetic IDs: a source name must never become a filesystem lookup.
            return new ScriptPosition(SourceKey(source), Number(span[0], int.MaxValue, 1));
        }

        private static string SourceKey(int source) => "N01-" + source + ".ir39";

        // Aliases carry positions only. They must never enter the executable label dictionary.
        private static void CheckOrigins(J unit, FunctionLabelLine label, HashSet<int> executable,
                                         HashSet<(int, int)> headers)
        {
            int source = unit.GetProperty("source").GetInt32();
            int offset = unit.GetProperty("header")[1].GetInt32();
            Require(headers.Add((source, offset)), "duplicate header");
            var origins = Items(unit.GetProperty("origins"), 100000);
            var placeholders = Items(unit.GetProperty("placeholders"), 1);
            if (origins.Length == 0 && placeholders.Length == 0) return;
            if (label.IsMethod)
            {
                Require(!label.IsSystem && !label.IsEvent && label.MethodType == EraType.Integer
                        && placeholders.Length == 0, "method origin");
                CheckMethodOrigins(unit, origins, executable, headers);
                return;
            }
            Require(!label.IsSystem && !label.IsEvent, "non-ordinary origin");
            var cells = Items(unit.GetProperty("private"), 3);
            Require(cells.Length == 0 || placeholders.Length == 0, "procedure origin placeholder");
            J ops = unit.GetProperty("ops");
            int count = ops.GetArrayLength();
            static bool After(J a, J b) => a[0].GetInt32() > b[0].GetInt32() && a[1].GetInt32() > b[2].GetInt32();
            if (cells.Length != 0)
            {
                // No hidden state may be coalesced. Validate the static parameter
                // shape, or the separately bounded three-cell ordinary procedure.
                // Both primary and origin declaration positions lie between their
                // header and first actual op.
                Require(count > 0, "procedure origin ops");
                J firstOp = ops[0].GetProperty("at");
                J previousCellAt = unit.GetProperty("header");
                foreach (J cell in cells)
                {
                    J at = cell.GetProperty("at");
                    Position(source, at);
                    Require(After(at, unit.GetProperty("header")) && After(at, previousCellAt)
                            && After(firstOp, at), "procedure private position");
                    previousCellAt = at;
                }
                if (cells.Length == 3 || cells.Length == 2 && unit.GetProperty("params").GetArrayLength() == 2)
                    ValidateStaticOrigin(unit, cells);
                else
                {
                    // The sole static cell must be the actual by-value parameter;
                    // at most one extra dynamic scalar may carry a 0/1 initializer.
                    J param = Items(unit.GetProperty("params"), 1, 1)[0];
                    J dest = param.GetProperty("dest");
                    Require(param.GetProperty("default").ValueKind == JsonValueKind.Number
                            && dest.GetProperty("type").ValueEquals("Slot")
                            && Items(dest.GetProperty("indices"), 1, 1)[0].GetInt32() == 0,
                            "procedure origin parameter");
                    string paramBank = Id(dest.GetProperty("bank"));
                    int staticIndex = -1, dynamicCount = 0;
                    for (int i = 0; i < cells.Length; ++i)
                    {
                        J cell = cells[i];
                        Require(cell.GetProperty("type").ValueEquals("Private")
                                && cell.GetProperty("size").GetInt32() == 1
                                && !cell.GetProperty("const").GetBoolean(), "procedure origin private");
                        bool dynamic = cell.GetProperty("dynamic").GetBoolean();
                        string cellName = Id(cell.GetProperty("name"));
                        if (!dynamic)
                        {
                            Require(staticIndex == -1 && cell.GetProperty("initial").GetArrayLength() == 0
                                    && cellName == paramBank, "procedure origin parameter");
                            staticIndex = i;
                        }
                        else
                        {
                            ++dynamicCount;
                            Require(cells.Length == 2 && dynamicCount == 1
                                    && cell.GetProperty("initial").GetArrayLength() <= 1
                                    && !StringComparer.OrdinalIgnoreCase.Equals(cellName, paramBank),
                                    "procedure origin dynamic private");
                        }
                    }
                    Require(staticIndex >= 0 && dynamicCount == cells.Length - 1, "procedure origin private arity");
                }
            }
            if (placeholders.Length != 0)
            {
                J empty = placeholders[0];
                Fields(empty, "source", "header");
                J at = empty.GetProperty("header");
                Position(source, at);
                Require(origins.Length == 0 && unit.GetProperty("params").GetArrayLength() == 0 && count > 0
                        && Nil(unit.GetProperty("localSize")) && Nil(unit.GetProperty("localsSize"))
                        && Text(ops[0].GetProperty("kind")) is not ("fallthrough" or "placeholder")
                        && empty.GetProperty("source").GetInt32() == source && headers.Add((source, at[1].GetInt32())),
                        "placeholder pair");
            }
            foreach (var origin in origins)
            {
                if (cells.Length == 0) Fields(origin, "source", "header", "ops");
                else Fields(origin, "source", "header", "private", "ops");
                int src = Number(origin.GetProperty("source"), int.MaxValue);
                J header = origin.GetProperty("header");
                Position(src, header);
                int start = header[1].GetInt32();
                var originOps = Items(origin.GetProperty("ops"), count, count);
                if (cells.Length != 0)
                {
                    var originPrivate = Items(origin.GetProperty("private"), cells.Length, cells.Length);
                    J firstOriginOp = originOps[0];
                    J previousSpan = header;
                    foreach (J at in originPrivate)
                    {
                        Position(src, at);
                        Require(After(at, header) && After(at, previousSpan) && After(firstOriginOp, at),
                                "procedure origin private position");
                        previousSpan = at;
                    }
                }
                Require(executable.Contains(src) && (src > source || src == source && start > offset)
                        && headers.Add((src, start)), "origin order");
                foreach (var span in originOps)
                {
                    Position(src, span);
                    Require(span[0].GetInt32() >= header[0].GetInt32() && span[1].GetInt32() >= start, "origin position");
                }
                source = src;
                offset = start;
            }
        }

        private static void CheckMethodOrigins(J unit, J[] origins, HashSet<int> executable, HashSet<(int, int)> headers)
        {
            // Declare checks parameter identity, type and slot zero. No other private state may be shared.
            var parameterItems = Items(unit.GetProperty("params"), 256);
            var parameters = parameterItems
                .Select(p => Id(p.GetProperty("dest").GetProperty("bank"))).ToHashSet(StringComparer.Ordinal);
            var declarations = Items(unit.GetProperty("private"), 17);
            J primary = unit.GetProperty("header"), method = unit.GetProperty("method");
            static bool After(J a, J b) => a[0].GetInt32() > b[0].GetInt32() && a[1].GetInt32() > b[2].GetInt32();
            Require(After(method, primary), "method position");
            bool restricted = parameterItems.Length == 0 && declarations.Length == 3
                && declarations.Any(d => d.GetProperty("size").ValueKind == JsonValueKind.Number
                                         && d.GetProperty("size").GetInt32() > 1);
            J previous = primary;
            if (!restricted)
            {
                foreach (J d in declarations)
                {
                    Require((d.GetProperty("type").ValueEquals("PrivateText") || d.GetProperty("type").ValueEquals("Private"))
                            && !d.GetProperty("dynamic").GetBoolean()
                            && !d.GetProperty("const").GetBoolean() && d.GetProperty("size").GetInt32() == 1
                            && d.GetProperty("initial").GetArrayLength() == 0 && parameters.Contains(Id(d.GetProperty("name"))),
                            "method origin private");
                    J at = d.GetProperty("at");
                    Require(After(at, previous) && (After(at, method) || After(method, at)), "private position");
                    previous = at;
                }
            }
            else
            {
                Require(ValidateRestrictedIntegerMethod(unit, declarations), "restricted method origin");
                foreach (J d in declarations)
                {
                    J at = d.GetProperty("at");
                    Require(After(at, previous) && (After(at, method) || After(method, at)), "private position");
                    previous = at;
                }
            }
            J ops = unit.GetProperty("ops");
            int count = ops.GetArrayLength();
            Require(count is >= 1 and <= 1_000_000, "method operation count");
            foreach (J op in ops.EnumerateArray())
            {
                J at = op.GetProperty("at");
                Require(!op.GetProperty("kind").ValueEquals("placeholder"), "method placeholder");
                // An empty method's synthesized RETURNF 0 can share the #FUNCTION span.
                if (count == 1 && op.GetProperty("kind").ValueEquals("return-method")
                        && op.GetProperty("value").ValueKind == JsonValueKind.Number && op.GetProperty("value").GetInt64() == 0
                        && at[0].GetInt32() == method[0].GetInt32() && at[1].GetInt32() == method[1].GetInt32()
                        && at[2].GetInt32() == method[2].GetInt32()) continue;
                Require(After(at, previous) && After(at, method), "method operation position");
            }

            // The compiler proves byte and typed-IR identity. Only the line and byte origins
            // can shift in a byte-identical block; no source lookup or second binding is needed.
            int lastSource = unit.GetProperty("source").GetInt32();
            foreach (J origin in origins)
            {
                Fields(origin, "source", "header", "method", "private", "ops");
                int src = Number(origin.GetProperty("source"), int.MaxValue);
                J header = origin.GetProperty("header");
                Position(src, header);
                Require(src > lastSource && executable.Contains(src) && headers.Add((src, header[1].GetInt32())), "method origin source");
                int lines = header[0].GetInt32() - primary[0].GetInt32();
                int bytes = header[1].GetInt32() - primary[1].GetInt32();
                void CheckSpan(J at, J original)
                {
                    Position(src, at);
                    Require(at[0].GetInt32() - original[0].GetInt32() == lines && at[1].GetInt32() - original[1].GetInt32() == bytes
                            && at[2].GetInt32() - original[2].GetInt32() == bytes, "method origin position");
                }
                CheckSpan(header, primary);
                CheckSpan(origin.GetProperty("method"), method);
                var spans = Items(origin.GetProperty("private"), declarations.Length, declarations.Length);
                for (int i = 0; i < spans.Length; i++) CheckSpan(spans[i], declarations[i].GetProperty("at"));
                var positions = Items(origin.GetProperty("ops"), count, count);
                int index = 0;
                foreach (J op in ops.EnumerateArray()) CheckSpan(positions[index++], op.GetProperty("at"));
                lastSource = src;
            }
        }

        private static bool SlotZero(J slot)
        {
            if (slot.ValueKind != JsonValueKind.Object || !slot.TryGetProperty("type", out J tp)
                || tp.ValueKind != JsonValueKind.String || tp.GetString() != "Slot"
                || !slot.TryGetProperty("indices", out J indices) || indices.ValueKind != JsonValueKind.Array
                || indices.GetArrayLength() != 1)
                return false;
            return indices[0].ValueKind == JsonValueKind.Number
                && indices[0].TryGetInt64(out long value) && value == 0;
        }

        private static string NodeType(J node)
        {
            return node.ValueKind == JsonValueKind.Object && node.TryGetProperty("type", out J tp)
                && tp.ValueKind == JsonValueKind.String ? tp.GetString() : "";
        }

        private static void ValidateStaticOrigin(J unit, J[] cells)
        {
            var parameters = Items(unit.GetProperty("params"), cells.Length, cells.Length);
            var privateNames = new HashSet<string>(StringComparer.Ordinal);
            foreach (J cell in cells)
            {
                Require(NodeType(cell) == "Private"
                        && cell.TryGetProperty("size", out J size) && size.ValueKind == JsonValueKind.Number
                        && size.TryGetInt64(out long sizeValue) && sizeValue == 1
                        && cell.GetProperty("dynamic").ValueKind == JsonValueKind.False
                        && cell.GetProperty("const").ValueKind == JsonValueKind.False
                        && cell.GetProperty("initial").GetArrayLength() == 0,
                        "restricted procedure private");
                Require(privateNames.Add(Id(cell.GetProperty("name"))), "restricted procedure private name");
            }
            var intParams = new HashSet<string>(StringComparer.Ordinal);
            int argsCount = 0;
            foreach (J param in parameters)
            {
                J dest = param.GetProperty("dest");
                Require(SlotZero(dest), "restricted procedure parameter");
                string bank = Id(dest.GetProperty("bank"));
                J def = param.GetProperty("default");
                if (bank == "ARGS")
                {
                    Require(argsCount == 0 && NodeType(def) == "Literal", "restricted procedure args");
                    ++argsCount;
                }
                else
                {
                    Require(privateNames.Contains(bank)
                            && def.ValueKind == JsonValueKind.Number && def.TryGetInt64(out _)
                            && intParams.Add(bank), "restricted procedure int parameter");
                }
            }
            Require(argsCount == cells.Length - 2 && intParams.Count == 2, "restricted procedure parameter arity");
            string temp = null;
            foreach (string name in privateNames)
            {
                if (intParams.Contains(name)) continue;
                Require(temp == null, "restricted procedure temp arity");
                temp = name;
            }
            Require((temp != null) == (cells.Length == 3), "restricted procedure temp");
            ValidateStaticOps(unit.GetProperty("ops"), temp, intParams);
        }

        private static void ValidateStaticOps(J ops, string temp, HashSet<string> intParams)
        {
            var allowed = new HashSet<string>(StringComparer.Ordinal)
            {
                "if", "elseif", "else", "end", "store", "format", "text", "newline",
                "reset-foreground", "foreground", "set-font", "wait"
            };
            bool localReady = false, tempReady = false;
            int depth = 0;

            bool Pure(J node)
            {
                if (node.ValueKind == JsonValueKind.Number) return node.TryGetInt64(out _);
                if (node.ValueKind != JsonValueKind.Object) return false;
                string type = NodeType(node);
                if (type == "Slot")
                {
                    string bank = Text(node.GetProperty("bank"));
                    return intParams.Contains(bank) && SlotZero(node);
                }
                if (type == "Builtin")
                {
                    if (Text(node.GetProperty("name")) != "MAX") return false;
                    foreach (J arg in node.GetProperty("args").EnumerateArray())
                        if (!Pure(arg)) return false;
                    return true;
                }
                if (type == "Expr")
                {
                    string op = Text(node.GetProperty("op"));
                    J args = node.GetProperty("args");
                    if (op is not ("+" or "-" or "*" or "/") || args.GetArrayLength() != 2) return false;
                    foreach (J arg in args.EnumerateArray())
                        if (!Pure(arg)) return false;
                    return true;
                }
                return false;
            }

            bool Scan(J node)
            {
                if (node.ValueKind == JsonValueKind.Null) return true;
                if (node.ValueKind == JsonValueKind.Number) return node.TryGetInt64(out _);
                if (node.ValueKind == JsonValueKind.String) return true;
                if (node.ValueKind is JsonValueKind.True or JsonValueKind.False) return false;
                if (node.ValueKind == JsonValueKind.Array)
                {
                    foreach (J item in node.EnumerateArray())
                        if (!Scan(item)) return false;
                    return true;
                }
                if (node.ValueKind != JsonValueKind.Object) return false;
                string type = NodeType(node);
                if (type is "Call" or "Method" or "TextMethod" or "FormCall" or "FormMethod" or "FormArgs"
                    or "BareFirst" or "BareTextPair" or "BorrowedIntVector" or "BorrowedTextVector" or "PrivateRef")
                    return false;
                if (type == "Slot")
                {
                    string bank = Text(node.GetProperty("bank"));
                    J indices = node.GetProperty("indices");
                    if (bank == temp)
                    {
                        if (!tempReady) return false;
                    }
                    else if (bank == "LOCAL")
                    {
                        if (!localReady || indices.GetArrayLength() != 1
                            || indices[0].ValueKind != JsonValueKind.Number
                            || !indices[0].TryGetInt64(out long axis) || axis != 0) return false;
                    }
                    else if (bank == "LOCALS")
                    {
                        if (indices.GetArrayLength() != 1
                            || indices[0].ValueKind != JsonValueKind.Number
                            || !indices[0].TryGetInt64(out long axis) || axis != 1) return false;
                    }
                    return Scan(indices);
                }
                foreach (var prop in node.EnumerateObject())
                {
                    if (prop.Name == "type") continue;
                    if (!Scan(prop.Value)) return false;
                }
                return true;
            }

            bool GetColor(J node)
            {
                string type = NodeType(node);
                if (type == "StyleRead") return Text(node.GetProperty("name")) == "GETCOLOR";
                return type == "Builtin" && Text(node.GetProperty("name")) == "GETCOLOR"
                    && node.GetProperty("args").GetArrayLength() == 0;
            }

            foreach (J op in ops.EnumerateArray())
            {
                string kind = Text(op.GetProperty("kind"));
                Require(allowed.Contains(kind), "restricted procedure op");
                J value = op.GetProperty("value");
                if (kind == "store")
                {
                    Require(NodeType(value) == "Store", "restricted procedure store");
                    J dest = value.GetProperty("dest");
                    Require(SlotZero(dest), "restricted procedure store destination");
                    string bank = Text(dest.GetProperty("bank"));
                    string oper = Text(value.GetProperty("operator"));
                    if (bank == temp)
                    {
                        if (!tempReady)
                        {
                            Require(depth == 0 && oper == "=" && Pure(value.GetProperty("value")),
                                    "restricted procedure temp init");
                            tempReady = true;
                        }
                        else Require(Scan(value.GetProperty("value")), "restricted procedure temp read");
                    }
                    else if (bank == "LOCAL")
                    {
                        Require(depth == 0 && oper == "=" && !localReady
                                && (GetColor(value.GetProperty("value")) || Pure(value.GetProperty("value"))),
                                "restricted procedure local");
                        localReady = true;
                    }
                    else
                    {
                        throw Reject("restricted procedure store target");
                    }
                }
                else
                {
                    Require(Scan(value), "restricted procedure operand");
                }
                if (kind == "if") ++depth;
                else if (kind == "end")
                {
                    --depth;
                    Require(depth >= 0, "restricted procedure branch");
                }
            }
            Require((temp == null || tempReady) && depth == 0, "restricted procedure temp/control");
        }

        private static bool ValidateRestrictedIntegerMethod(J unit, J[] declarations)
        {
            Require(Items(unit.GetProperty("params"), 0, 0).Length == 0, "restricted method params");
            Require(Nil(unit.GetProperty("localsSize")), "restricted method locals");
            J localSize = unit.GetProperty("localSize");
            Require(localSize.ValueKind == JsonValueKind.Number && localSize.TryGetInt32(out int capacity)
                    && capacity is >= 1 and <= 256, "restricted method local size");
            var names = new HashSet<string>(StringComparer.Ordinal);
            string multiName = null;
            var singleSet = new HashSet<string>(StringComparer.Ordinal);
            int singleCount = 0;
            foreach (J d in declarations)
            {
                Require(NodeType(d) == "Private"
                        && d.GetProperty("dynamic").ValueKind == JsonValueKind.False
                        && d.GetProperty("const").ValueKind == JsonValueKind.False,
                        "restricted method private");
                string name = Id(d.GetProperty("name"));
                Require(names.Add(name), "restricted method private name");
                int size = Number(d.GetProperty("size"), 1_000_000, 1);
                J initial = d.GetProperty("initial");
                Require(initial.ValueKind == JsonValueKind.Array, "restricted method private initial");
                if (size == 1)
                {
                    Require(initial.GetArrayLength() == 0 && singleCount < 2, "restricted method scalar");
                    singleSet.Add(name);
                    ++singleCount;
                }
                else
                {
                    Require(multiName == null && initial.GetArrayLength() == size, "restricted method array");
                    foreach (J item in initial.EnumerateArray())
                        Require(item.ValueKind == JsonValueKind.Number && item.TryGetInt64(out _),
                                "restricted method array initial");
                    multiName = name;
                }
            }
            Require(multiName != null && singleCount == 2, "restricted method private arity");

            J ops = unit.GetProperty("ops");
            int count = ops.GetArrayLength();
            Require(count >= 3, "restricted method ops");
            J first = ops[0];
            J fill = first.GetProperty("value");
            Require(Text(first.GetProperty("kind")) == "fill" && NodeType(fill) == "Fill"
                    && Text(fill.GetProperty("bank")) == "LOCAL"
                    && fill.GetProperty("value").ValueKind == JsonValueKind.Number
                    && fill.GetProperty("value").TryGetInt64(out long fillValue) && fillValue == 0,
                    "restricted method local clear");

            var initialized = new HashSet<string>(StringComparer.Ordinal) { multiName };
            var used = new HashSet<string>(StringComparer.Ordinal);

            bool Safe(J node)
            {
                if (node.ValueKind == JsonValueKind.Null) return true;
                if (node.ValueKind == JsonValueKind.Number) return node.TryGetInt64(out _);
                if (node.ValueKind == JsonValueKind.String)
                {
                    string text = node.GetString();
                    return text is not ("LOCALS" or "ARG" or "ARGS");
                }
                if (node.ValueKind == JsonValueKind.Array)
                {
                    foreach (J item in node.EnumerateArray())
                        if (!Safe(item)) return false;
                    return true;
                }
                if (node.ValueKind != JsonValueKind.Object) return false;
                string type = NodeType(node);
                if (type is "Call" or "FormCall" or "FormMethod" or "FormArgs"
                    or "BareFirst" or "BareTextPair" or "BorrowedIntVector" or "BorrowedTextVector"
                    or "PrivateRef" or "TextMethod" or "Builtin")
                    return false;
                if (type == "Literal") return true;
                if (type == "Method")
                {
                    J args = node.GetProperty("args");
                    foreach (J arg in args.EnumerateArray())
                        if (!Safe(arg)) return false;
                    return true;
                }
                if (type == "Slot")
                {
                    string bank = Text(node.GetProperty("bank"));
                    if (bank is "LOCALS" or "ARG" or "ARGS") return false;
                    if (singleSet.Contains(bank) && !initialized.Contains(bank)) return false;
                    return Safe(node.GetProperty("indices"));
                }
                foreach (var prop in node.EnumerateObject())
                {
                    if (prop.Name == "type") continue;
                    if (!Safe(prop.Value)) return false;
                }
                return true;
            }

            for (int i = 1; i <= 2; ++i)
            {
                J op = ops[i];
                Require(Text(op.GetProperty("kind")) == "store", "restricted method init op");
                J store = op.GetProperty("value");
                Require(NodeType(store) == "Store", "restricted method init store");
                J dest = store.GetProperty("dest");
                Require(SlotZero(dest), "restricted method init dest");
                string bank = Text(dest.GetProperty("bank"));
                Require(singleSet.Contains(bank) && !used.Contains(bank), "restricted method init target");
                Require(Text(store.GetProperty("operator")) == "=", "restricted method init operator");
                Require(Safe(store.GetProperty("value")), "restricted method init value");
                used.Add(bank);
                initialized.Add(bank);
            }
            Require(used.Count == 2, "restricted method init coverage");

            var allowed = new HashSet<string>(StringComparer.Ordinal)
            {
                "store", "if", "elseif", "else", "end", "for", "next", "while", "loop",
                "continue", "break", "select", "case", "default", "end-select", "return-method"
            };
            for (int i = 3; i < count; ++i)
            {
                J op = ops[i];
                string kind = Text(op.GetProperty("kind"));
                Require(allowed.Contains(kind), "restricted method op");
                J value = op.GetProperty("value");
                if (kind == "for")
                {
                    J counter = value.GetProperty("counter");
                    Require(SlotZero(counter) && counter.GetProperty("bank").ValueEquals("COUNT"),
                            "restricted method counter");
                }
                if (kind == "store")
                {
                    Require(NodeType(value) == "Store", "restricted method store");
                    J dest = value.GetProperty("dest");
                    Require(NodeType(dest) == "Slot", "restricted method store dest");
                    string bank = Text(dest.GetProperty("bank"));
                    string oper = Text(value.GetProperty("operator"));
                    if (singleSet.Contains(bank))
                    {
                        Require(SlotZero(dest) && (oper is "=" or "+="), "restricted method scalar store");
                    }
                    else if (bank == "LOCAL")
                    {
                        Require(oper == "=", "restricted method local store operator");
                        J indices = dest.GetProperty("indices");
                        Require(indices.GetArrayLength() == 1, "restricted method local store axis");
                        J index = indices[0];
                        Require(NodeType(index) == "Index", "restricted method local index");
                        J inner = index.GetProperty("value");
                        Require(NodeType(inner) == "Slot", "restricted method local cell");
                        string innerBank = Text(inner.GetProperty("bank"));
                        Require(singleSet.Contains(innerBank) && SlotZero(inner)
                                && initialized.Contains(innerBank), "restricted method local owner");
                    }
                    else
                    {
                        throw Reject("restricted method store target");
                    }
                    Require(Safe(value.GetProperty("value")), "restricted method store value");
                }
                else
                {
                    Require(Safe(value), "restricted method operand");
                }
            }
            return true;
        }

        // Fixed instruction-only surface shared with symbols.INSTRUCTION_METHODS.
        private static readonly HashSet<string> InstructionMethods = new(StringComparer.Ordinal)
        {
            "ADDCHARA", "ADDCOPYCHARA", "ADDDEFCHARA", "ADDSPCHARA", "ADDVOIDCHARA", "ALIGNMENT", "ARRAYSHIFT",
            "ARRAYSORT", "ASSERT", "AWAIT", "BAR", "BARL", "BEGIN", "BINPUT", "BINPUTS", "BREAKBUTTON", "CALLEVENT",
            "CALLSHARP", "CALLSTR", "CALLTRAIN", "CLEARBGIMAGE", "CLEARIMAGELAYER", "CLEARIMAGELAYER_ALL",
            "CLEARTEXTBOX", "COPYCHARA", "CUPCHECK", "CUSTOMDRAWLINE", "CVARSET", "DEBUGCLEAR", "DEBUGPRINT",
            "DEBUGPRINTL", "DELALLCHARA", "DELCHARA", "DELDATA", "DOTRAIN", "DT_COLUMN_OPTIONS", "DUMPRAND",
            "ENDFUNC", "ENDNOSKIP", "FORCEKANA", "FORCEWAIT", "FORCE_BEGIN", "FORCE_QUIT", "FORCE_QUIT_AND_RESTART",
            "FUNC", "GOTO", "GOTOFORM", "HTML_PRINT", "HTML_PRINTC", "HTML_PRINTLC", "HTML_PRINT_ISLAND",
            "HTML_PRINT_ISLAND_CLEAR", "HTML_TAGSPLIT", "INITRAND", "INPUTANY", "INPUTMOUSEKEY", "JUMPSTR",
            "LOADCHARA", "LOADGAME", "LOADGLOBAL", "LOADVAR", "NOSKIP", "ONEBINPUT", "ONEBINPUTS", "ONEINPUT",
            "ONEINPUTS", "PICKUPCHARA", "PLAYBGM", "PLAYSOUND", "PRINT_ABL", "PRINT_EXP", "PRINT_IMG", "PRINT_ITEM",
            "PRINT_MARK", "PRINT_PALAM", "PRINT_RECT", "PRINT_SHOPITEM", "PRINT_SPACE", "PRINT_TALENT", "PUTFORM",
            "QUIT_AND_RESTART", "RANDOMIZE", "REFBYNAME", "REMOVEBGIMAGE", "RESETDATA", "RESETGLOBAL",
            "RESET_STAIN", "RETURNFORM", "SAVECHARA", "SAVEGAME", "SAVEGLOBAL", "SAVEVAR", "SETBGCOLORBYNAME",
            "SETBGIMAGE", "SETBGMVOLUME", "SETCOLORBYNAME", "SETIMAGELAYER", "SETIMAGELAYERL", "SETSOUNDVOLUME",
            "SET_SKIA_QUALITY", "SET_TEXT_DRAWING_MODE", "SKIPLOG", "SORTCHARA", "STOPBGM", "STOPCALLTRAIN",
            "STOPSOUND", "STRDATA", "STRICT_FONT_FALLBACK", "STRLEN", "STRLENFORM", "STRLENFORMU", "STRLENU",
            "SWAPCHARA", "TEXT_BGC_OFF", "TEXT_BGC_ON", "TINPUT", "TINPUTNF", "TINPUTS", "TINPUTSNF", "TONEINPUT",
            "TONEINPUTNF", "TONEINPUTS", "TONEINPUTSNF", "TOOLTIP_CUSTOM", "TOOLTIP_FORMAT", "TOOLTIP_IMG",
            "TOOLTIP_SETCOLOR", "TOOLTIP_SETDELAY", "TOOLTIP_SETDURATION", "TOOLTIP_SETFONT", "TOOLTIP_SETFONTSIZE",
            "TRYCALLF", "TRYCALLFORMF", "TRYCALLLIST", "TRYCALLSTR", "TRYCCALL", "TRYCCALLSTR", "TRYCGOTO",
            "TRYCGOTOFORM", "TRYCJUMP", "TRYCJUMPSTR", "TRYGOTO", "TRYGOTOFORM", "TRYGOTOLIST", "TRYJUMPLIST",
            "TRYJUMPSTR", "UPCHECK", "UPDATECHECK", "VARI", "VARS", "WAITANYKEY"
        };

        // Only available during assembly. Native method terms keep the bound call, not the document.
        private FunctionLabelLine[] nativeLabels;
        private Dictionary<FunctionLabelLine, int> referenceExtents;
        private Dictionary<FunctionLabelLine, int[]> writerExtents;
        private HashSet<FunctionLabelLine> orderedWriters;
        private bool OrderedWriter(FunctionLabelLine label) => label != null && orderedWriters?.Contains(label) == true;
        private Dictionary<string, FunctionLabelLine> packageMethods;
        private J[] nativeUnits;
        private HashSet<string> nativeBuiltins;
        private HashSet<string> sharedNames;
        private HashSet<string> privateNames;

        private void DeclareShared(J declarations, J[] sources, HashSet<string> builtins, ref int cells)
        {
            // Only keep spelling evidence during assembly. The host owns all storage, reset and save operations.
            sharedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var locations = new HashSet<(int, int)>();
            var ids = GlobalStatic.IdentifierDictionary;
            var variables = parentProcess.VEvaluator.VariableData;
            foreach (var d in Items(declarations, 100000))
            {
                bool cube = d.TryGetProperty("third", out J third);
                bool globalSave = d.TryGetProperty("global_save", out J globalFlag);
                bool initialized = d.TryGetProperty("initial", out J initial);
                bool constant = d.TryGetProperty("const_values", out J values);
                bool textConst = d.TryGetProperty("const_strings", out J textValues);
                bool textDefaults = textConst || d.TryGetProperty("initial_strings", out textValues);
                // Each extension has exactly one extra field; Fields also rejects the pair.
                if (globalSave) Fields(d, "name", "kind", "size", "second", "save", "chara", "source", "line", "global_save");
                else if (cube) Fields(d, "name", "kind", "size", "second", "save", "chara", "source", "line", "third");
                else if (textDefaults) Fields(d, "name", "kind", "size", "second", "save", "chara", "source", "line",
                                              textConst ? "const_strings" : "initial_strings");
                else if (constant) Fields(d, "name", "kind", "size", "second", "save", "chara", "source", "line", "const_values");
                else if (initialized) Fields(d, "name", "kind", "size", "second", "save", "chara", "source", "line", "initial");
                else Fields(d, "name", "kind", "size", "second", "save", "chara", "source", "line");
                int source = Number(d.GetProperty("source"), sources.Length - 1);
                int line = Number(d.GetProperty("line"), int.MaxValue, 1);
                Require(Text(sources[source].GetProperty("path")).EndsWith(".erh", StringComparison.OrdinalIgnoreCase)
                        && locations.Add((source, line)), "shared source");
                string name = Id(d.GetProperty("name")), kind = Text(d.GetProperty("kind"));
                bool save = d.GetProperty("save").GetBoolean(), chara = d.GetProperty("chara").GetBoolean();
                J second = d.GetProperty("second");
                // CHARADATA has one declared dimension. Its owner is a live character, not a matrix row.
                Require(kind is "int" or "str" && (Nil(second) || !chara), "shared declaration");
                int size = Number(d.GetProperty("size"), cube || (chara || constant) && kind == "int" && Nil(second) ? 1_000_000 : 65536, 1);
                int[] lengths = Nil(second) ? new[] { size } : new[] { size, Number(second, cube ? 1_000_000 : 65536, 1) };
                long total = (long)size * (Nil(second) ? 1 : lengths[1]);
                if (cube)
                {
                    Require(!save && !chara && !Nil(second) && kind == "int", "shared cube");
                    lengths = new[] { size, lengths[1], Number(third, 1_000_000, 1) };
                    total *= lengths[2];
                    Require(total <= 1000000, "shared cube limits");
                }
                Require(total + cells <= 8000000, "shared limits");
                cells += (int)total;
                Require(!save || Config.SystemSaveInBinary, "shared save format");
                if (globalSave || initialized || constant)
                    Require(kind == "int" && !chara && Nil(second), "shared integer vector");
                if (globalSave)
                    Require(globalFlag.ValueKind == JsonValueKind.True && (save || orderedWriters != null && size == 1),
                            "global declaration");
                string[] strings = null;
                if (textDefaults)
                {
                    Require(kind == "str" && !chara && !save && Nil(second), "shared string defaults");
                    strings = Items(textValues, size, textConst ? size : 1).Select(Text).ToArray();
                }
                long[] defaults = null;
                if (constant)
                {
                    Require(!save, "shared constant save");
                    defaults = Items(values, size, size).Select(n => n.GetInt64()).ToArray();
                }
                else if (initialized && initial.ValueKind == JsonValueKind.Array)
                {
                    Require(orderedWriters != null && !save && size > 1, "shared mutable vector");
                    defaults = Items(initial, size, size).Select(n => n.GetInt64()).ToArray();
                    Require(defaults.All(n => n >= 0), "shared mutable initializer range");
                }
                else if (initialized)
                {
                    // Ordinary binary SAVEDATA overlays this default after SetDefaultLocalValue.
                    Require(!globalSave && size == 1 && initial.ValueKind == JsonValueKind.Number, "shared initializer");
                    long value = initial.GetInt64();
                    Require(value >= 0, "shared initializer range");
                    defaults = new[] { value };
                }
                string error = "";
                int severity = 0;
                ids.CheckUserVarName(ref error, ref severity, name.ToUpperInvariant());
                Require(severity == 0 && !Banks.Contains(name.ToUpperInvariant()) && !builtins.Contains(name)
                        && sharedNames.Add(name), "shared name conflict");
                // The factory routes globals away from normal saves and local resets. DefaultInt
                // seeds both construction and SetDefault; a one-time SET would lose the reset value.
                var data = new UserDefinedVariableData {
                    Name = Config.ICVariable ? name.ToUpper() : name, TypeIsStr = kind == "str", Dimension = lengths.Length,
                    Lengths = lengths, Save = save, CharaData = chara, Global = globalSave,
                    Const = constant || textConst, DefaultInt = defaults, DefaultStr = strings
                };
                // The character factory registers the definition for allocation and binary save/load per character.
                VariableToken token = chara ? variables.CreateUserDefCharaVariable(data) : variables.CreateUserDefVariable(data);
                Require((chara || token is UserDefinedVariableToken { IsStatic: true })
                        && token.IsConst == (constant || textConst) && token.IsCharacterData == chara && !token.IsPrivate && token.IsGlobal == globalSave && token.IsSavedata == save
                        && token.GetEraType() == (kind == "str" ? EraType.String : EraType.Integer) && token.Dimension == lengths.Length
                        && token.GetLength(0) == size && (Nil(second) || token.GetLength(1) == lengths[1])
                        && (!cube || token.GetLength(2) == lengths[2]), "shared storage");
                ids.AddUseDefinedVariable(token);
                Require(ids.GetVariableToken(name, null, false) == token, "shared registration");
            }
        }

        private int packageOpIndex = -1;
        private readonly HashSet<Argument> n01DeferredMissing = new();

        private bool LinkN01DeferredMissing(InstructionLine line)
        {
            if (!n01DeferredMissing.Contains(line.Argument)) return false;
            Require(line.FunctionCode == FunctionCode.CALL && line.Argument is SpCallArgment
            {
                IsConst: true, CallFunc: null, UDFArgument: null, SubNames.Length: 0, RowArgs.Length: 0
            } && line.JumpTo == null, "deferred CALL link shape");
            var missing = (SpCallArgment)line.Argument;
            string key = Config.ICFunction ? missing.ConstStr.ToUpper() : missing.ConstStr;
            Require(labelDic.GetNonEventLabel(key) == null && labelDic.GetEventLabels(key) == null,
                "deferred CALL target unexpectedly bound");
            // The native CALL instruction raises its missing-target error when actually reached.
            return true;
        }

        private const int N01OrderedLimit = 384 * 1024 * 1024;

        private static void RequireLocalN01(FileStream file, string path)
        {
            // Validate the filesystem of the opened packet on Linux.
            string drivePath = OperatingSystem.IsLinux()
                ? $"/proc/self/fd/{file.SafeFileHandle.DangerousGetHandle().ToInt64()}"
                : Path.GetPathRoot(path);
            Require(Environment.GetEnvironmentVariable("ERATW_N01_LOCAL_LARGE_PACK") == "384"
                    && Environment.Is64BitProcess && !new Uri(path).IsUnc
                    && new DriveInfo(drivePath).DriveType == DriveType.Fixed,
                    "large packet requires local 64-bit host");
        }

        private static J[] ReadKojoPair(J manifest, long size, JsonDocument[] documents)
        {
            Fields(manifest, "format", "tables", "count", "index_sha256", "parts");
            string index = Text(manifest.GetProperty("index_sha256"));
            Require(Text(manifest.GetProperty("format")) == "n01-kojo-pair-1" && Hex(index), "pair identity");
            var parts = Items(manifest.GetProperty("parts"), 2, 2);
            var units = new J[Number(manifest.GetProperty("count"), 2 * 100000, 2)];
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            hash.AppendData(System.Text.Encoding.UTF8.GetBytes(manifest.GetProperty("tables").GetRawText()));
            int first = 0, titles = 0;
            for (int i = 0; i < parts.Length; ++i)
            {
                J entry = parts[i];
                Fields(entry, "file", "first", "count", "size", "sha256");
                string name = i == 0 ? "native.0.json" : "native.1.json";
                string digest = Text(entry.GetProperty("sha256"));
                int length = Number(entry.GetProperty("size"), N01OrderedLimit, 1);
                int count = Number(entry.GetProperty("count"), 100000, 1);
                size += length;
                Require(Text(entry.GetProperty("file")) == name && Hex(digest) && size <= 2L * N01OrderedLimit
                        && entry.GetProperty("first").GetInt32() == first && first + count <= units.Length, "pair range");
                string path = Path.Combine(Path.GetDirectoryName(PackPath), name);
                Require((File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0, "linked part");
                using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                RequireLocalN01(file, path);
                Require(file.Length == length, "part size");
                var bytes = new byte[length];
                file.ReadExactly(bytes);
                Require(file.ReadByte() == -1 && SHA256.HashData(bytes).AsSpan().SequenceEqual(Convert.FromHexString(digest)), "part digest");
                documents[i] = JsonDocument.Parse(bytes);
                J part = documents[i].RootElement;
                Fields(part, "format", "part", "first", "index_sha256", "units");
                Require(Text(part.GetProperty("format")) == "n01-kojo-part-1" && part.GetProperty("part").GetInt32() == i
                        && part.GetProperty("first").GetInt32() == first && Text(part.GetProperty("index_sha256")) == index,
                        "part identity");
                J[] group = Items(part.GetProperty("units"), count, count);
                Require(first == 0 || units[first - 1].GetProperty("source").GetInt32() < group[0].GetProperty("source").GetInt32(),
                        "split source");
                foreach (J unit in group)
                {
                    hash.AppendData(System.Text.Encoding.UTF8.GetBytes(unit.GetRawText()));
                    if (string.Equals(Text(unit.GetProperty("name")), "SYSTEM_TITLE", StringComparison.OrdinalIgnoreCase)) ++titles;
                    units[first++] = unit;
                }
            }
            Require(first == units.Length && titles == 1 && hash.GetHashAndReset().AsSpan().SequenceEqual(Convert.FromHexString(index)),
                    "pair index");
            return units;
        }

        internal bool LoadN01(LabelDictionary dictionary)
        {
            string stage = "digest";
            int unitIndex = -1;
            const int normalLimit = 128 * 1024 * 1024;
            bool pair = KojoPair != null;
            var partDocuments = pair ? new JsonDocument[2] : null;
            try
            {
                if (BinarySelected) return InstallBinary(dictionary);
                Require(N01Selected && Hex(PackHash) && !string.IsNullOrWhiteSpace(PackPath)
                        && Path.IsPathFullyQualified(PackPath) && Path.GetExtension(PackPath).ToLowerInvariant() == ".json", "digest/path");
                if (pair)
                    Require(KojoPair == "2" && Path.GetFileName(PackPath) == "native.json"
                            && (File.GetAttributes(PackPath) & FileAttributes.ReparsePoint) == 0, "pair path");
                using var file = new FileStream(PackPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                long length = file.Length;
                Require(length is > 0 and <= N01OrderedLimit && (!pair || length <= 16 * 1024 * 1024), "packet size");
                if (pair || length > normalLimit) RequireLocalN01(file, PackPath);
                var bytes = new byte[(int)length];
                file.ReadExactly(bytes);
                Require(file.ReadByte() == -1 && SHA256.HashData(bytes).AsSpan().SequenceEqual(Convert.FromHexString(PackHash)), "digest");
                stage = "packet";
                using var document = JsonDocument.Parse(bytes);
                J root = document.RootElement;
                J[] pairedUnits = null;
                if (pair)
                {
                    pairedUnits = ReadKojoPair(root, length, partDocuments);
                    root = root.GetProperty("tables");
                }
                bool hasOrder = root.TryGetProperty("engineOrder", out J orderRoot);
                Require(length <= normalLimit || hasOrder, "packet size");
                if (pair)
                    Fields(root, "format", "compiler", "ir", "sources", "shared", "engineOrder");
                else if (hasOrder)
                    Fields(root, "format", "compiler", "ir", "sources", "units", "shared", "engineOrder");
                else
                    Fields(root, "format", "compiler", "ir", "sources", "units", "shared");
                Require(Text(root.GetProperty("format")) == "n01-native-1" && Text(root.GetProperty("compiler")) == "n01.77"
                        && root.GetProperty("ir").GetInt32() == 66, "version");
                J[] sources = Items(root.GetProperty("sources"), 100000, 1);
                var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                string mode = null;
                var executable = new HashSet<int>();
                for (int i = 0; i < sources.Length; ++i)
                {
                    J src = sources[i];
                    Fields(src, "path", "digest", "encoding");
                    string path = Text(src.GetProperty("path"));
                    Require(names.Add(path) && !path.Contains('\\') && !path.Contains(':') && !path.Any(char.IsControl)
                        && path.Split('/').All(p => p is not ("" or "." or "..") && p.TrimEnd(' ', '.') == p)
                        && Hex(Text(src.GetProperty("digest"))) && Text(src.GetProperty("encoding")) is "utf-8" or "utf-8-sig", "manifest");
                    string ext = Path.GetExtension(path).ToLowerInvariant();
                    if (ext is ".csv" or ".erh") continue;
                    Require(ext is ".erb" or ".story" && (mode ??= ext) == ext, "mixed sources");
                    executable.Add(i);
                }
                int[] orderFiles = null;
                if (hasOrder)
                {
                    Require(Config.ICFunction && Config.SearchSubdirectory, "engine order config");
                    Require(orderRoot.ValueKind == JsonValueKind.Object, "engine order");
                    Fields(orderRoot, "sorted", "files");
                    J sortedValue = orderRoot.GetProperty("sorted");
                    Require(sortedValue.ValueKind is JsonValueKind.True or JsonValueKind.False, "engine order sorted");
                    Require(Config.SortWithFilename == sortedValue.GetBoolean(), "engine order sort config");
                    J[] orderItems = Items(orderRoot.GetProperty("files"), executable.Count, executable.Count);
                    orderFiles = new int[orderItems.Length];
                    var orderSeen = new HashSet<int>();
                    for (int i = 0; i < orderItems.Length; ++i)
                    {
                        int id = Number(orderItems[i], sources.Length - 1, 0);
                        Require(executable.Contains(id) && orderSeen.Add(id), "engine order files");
                        orderFiles[i] = id;
                    }
                    Require(orderSeen.Count == executable.Count, "engine order files");
                }
                stage = "declarations";
                Require(!dictionary.Initialized && dictionary.Count == 0 && !Program.AnalysisMode, "session");
                labelDic = dictionary;
                // Both documents stay alive through one global declaration, assembly and link pass.
                var units = nativeUnits = pairedUnits ?? Items(root.GetProperty("units"), 100000, 1);
                orderedWriters = hasOrder ? new HashSet<FunctionLabelLine>() : null;
                var labels = nativeLabels = new FunctionLabelLine[units.Length];
                var builtins = new HashSet<string>(GlobalStatic.IdentifierDictionary.GetLegacyFunctionNames(), StringComparer.OrdinalIgnoreCase)
                    { "GETCOLOR", "GETSTYLE", "CSVCSTR" }; // Reserved even if hidden by the selected dialect.
                builtins.UnionWith(PureBuiltins);
                if (hasOrder)
                {
                    builtins.UnionWith(OrderedScalars.Keys);
                    builtins.UnionWith(OrderedArrays);
                }
                names.Clear();
                int previous = -1, lastOffset = -1, cells = 0;
                DeclareShared(root.GetProperty("shared"), sources, builtins, ref cells);
                packageMethods = new Dictionary<string, FunctionLabelLine>(StringComparer.Ordinal);
                var headers = new HashSet<(int, int)>();
                var cellBanks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var methodNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var unitSources = new int[units.Length];
                for (int i = 0; i < units.Length; ++i)
                {
                    unitIndex = i;
                    J u = units[i];
                    Fields(u, "source", "name", "header", "params", "private", "method", "returns", "origins", "placeholders", "localSize", "localsSize", "ops");
                    int src = Number(u.GetProperty("source"), sources.Length - 1);
                    unitSources[i] = src;
                    J header = u.GetProperty("header");
                    var pos = Position(src, header);
                    Require(executable.Contains(src) && src >= previous && (src != previous || header[1].GetInt32() > lastOffset), "source order");
                    if (!hasOrder && src != previous) labelDic.AddFilename(pos.Filename);
                    previous = src;
                    lastOffset = header[1].GetInt32();
                    J method = u.GetProperty("method"), returns = u.GetProperty("returns");
                    string name = LabelId(u.GetProperty("name"), !Nil(method), hasOrder);
                    bool duplicate = names.Contains(name);
                    Require((!sharedNames.Contains(name) || hasOrder && Nil(method))
                            && (!duplicate || hasOrder), "duplicate label");
                    if (!duplicate) names.Add(name);
                    J unitOps = u.GetProperty("ops");
                    if (unitOps.EnumerateArray().Any(o => Text(o.GetProperty("kind")) is "local-point" or "local-edge"))
                        Require(hasOrder && Config.ICVariable, "local operation order");
                    bool later = unitOps.GetArrayLength() > 0
                        && Text(unitOps[0].GetProperty("kind")) == "event-later";
                    // Assemble checks each occurrence again, rejecting misplaced markers.
                    bool priority = unitOps.GetArrayLength() > 0
                        && Text(unitOps[0].GetProperty("kind")) == "event-priority";
                    if (priority)
                        Require(hasOrder && Nil(method) && u.GetProperty("params").GetArrayLength() == 0
                                && u.GetProperty("origins").GetArrayLength() == 0
                                && u.GetProperty("placeholders").GetArrayLength() == 0, "priority event shape");
                    if (later)
                        Require(name == "EVENTEND" && Nil(method)
                                && u.GetProperty("params").GetArrayLength() == 0
                                && u.GetProperty("origins").GetArrayLength() == 0
                                && u.GetProperty("placeholders").GetArrayLength() == 0, "later event shape");
                    string key = Config.ICFunction ? name.ToUpper() : name;
                    var label = labels[i] = new FunctionLabelLine(pos, key, null) { Depth = 0 };
                    label.IsLater = later;
                    label.IsEvent = IdentifierDictionary.IsEventLabelName(key);
                    Require(!priority || label.IsEvent, "priority event name");
                    label.IsPri = priority;
                    label.IsSystem = label.IsEvent || IdentifierDictionary.IsSystemLabelName(key);
                    Require(!label.IsSystem || !name.Contains('＆'), "system label");
                    if (Nil(method)) Require(Nil(returns), "procedure return type");
                    else
                    {
                        Position(src, method);
                        // A null-argument lookup checks reference methods only; these take precedence in CALLFORMF.
                        // Only a pure instruction spelling may coexist with a method. Check the
                        // unfiltered method registry too, even when a dialect hides that handler.
                        bool instructionOnly = InstructionMethods.Contains(name) && returns.ValueEquals("int")
                            && u.GetProperty("origins").GetArrayLength() == 0
                            && !MinorShift.Emuera.GameData.Function.FunctionMethodCreator.GetLegacyHandlerMethodList().ContainsKey(name);
                        // SnakeFallenStateMethod explicitly defers to a package #FUNCTION.
                        // Respect the host's override policy when the default is visible.
                        bool fallen = name is "陥落状態" or "陷落状态";
                        bool visible = builtins.Contains(key);
                        if (fallen)
                            Require(returns.ValueEquals("int") && u.GetProperty("origins").GetArrayLength() == 0
                                    && (!visible || Config.AllowFunctionOverloading), "fallen method policy");
                        Require(!label.IsSystem && (!visible || fallen)
                                && (GlobalStatic.IdentifierDictionary.GetFunctionIdentifier(key) == null || instructionOnly || (fallen && visible))
                                && GlobalStatic.IdentifierDictionary.GetFunctionMethod(null, key, null, true) == null, "method conflict");
                        label.IsMethod = true;
                        if (!duplicate) packageMethods.Add(name, label);
                        label.MethodType = Text(returns) switch {
                            "int" => EraType.Integer, "str" => EraType.String, _ => throw Reject("method type")
                        };
                    }
                    if (label.IsMethod)
                        Require(!duplicate ? methodNames.Add(name) : hasOrder && label.MethodType == EraType.String
                                && packageMethods.TryGetValue(name, out var previousMethod)
                                && previousMethod.MethodType == EraType.String && !ReferenceMethod(previousMethod)
                                && u.GetProperty("origins").GetArrayLength() == 0, "duplicate method label");
                    else if (duplicate)
                        Require(!methodNames.Contains(name), "duplicate label");
                    CheckOrigins(u, label, executable, headers);
                    label.ParentLabelLine = label;
                    parentProcess.scaningLine = label;
                    Declare(u, label, src, ref cells, cellBanks);
                    if (duplicate && label.IsMethod) Require(!ReferenceMethod(label), "duplicate reference method");
                    if (label.IsMethod && name is ("陥落状態" or "陷落状态"))
                        Require(label.Arg.Length == 0 || (label.Arg.Length == 1 && label.Arg[0].IsInteger
                                && !ReferenceMethod(label) && label.Def[0] != null), "fallen method signature");
                    if (!hasOrder) labelDic.AddLabel(label);
                }
                if (hasOrder)
                {
                    var grouped = new Dictionary<int, List<(int Line, int Order, FunctionLabelLine Label)>>();
                    for (int i = 0; i < units.Length; ++i)
                    {
                        int source = unitSources[i];
                        if (!grouped.TryGetValue(source, out var list))
                            grouped[source] = list = new List<(int Line, int Order, FunctionLabelLine Label)>();
                        list.Add((units[i].GetProperty("header")[0].GetInt32(), i, labels[i]));
                    }
                    foreach (int source in orderFiles)
                    {
                        labelDic.AddFilename(SourceKey(source));
                        if (!grouped.TryGetValue(source, out var list)) continue;
                        foreach (var item in list.OrderBy(x => x.Line).ThenBy(x => x.Order))
                            labelDic.AddLabel(item.Label);
                    }
                }
                unitIndex = -1;
                // A later method must not shadow any bank in a fixed-cell signature.
                Require(!cellBanks.Overlaps(packageMethods.Keys) && !cellBanks.Overlaps(builtins), "parameter conflict");
                Require(names.Contains("SYSTEM_TITLE"), "missing title");
                labelDic.SortLabels();
                Require(labelDic.GetNonEventLabel("SYSTEM_TITLE") != null, "title spelling");
                stage = "instructions";
                // Check conflicts across the whole package, including later declarations.
                var permitted = hasOrder ? PureBuiltins.Concat(OrderedScalars.Keys).Concat(OrderedArrays) : PureBuiltins;
                nativeBuiltins = new HashSet<string>(permitted.Where(name => !names.Contains(name)), StringComparer.Ordinal);
                // Manifest order is not engine order. Retain every label/frame and
                // use the dictionary's sorted winner for both CALLF and CALLFORMF.
                if (hasOrder)
                    foreach (string spelling in packageMethods.Keys.ToArray())
                    {
                        var first = labelDic.GetNonEventLabel(packageMethods[spelling].LabelName);
                        Require(first != null && first.IsMethod && first.MethodType == packageMethods[spelling].MethodType,
                                "ordered method target");
                        packageMethods[spelling] = first;
                    }
                if (!names.Contains("RAND")) nativeBuiltins.Add("RAND"); // Only through the effectful RandomRange operand.
                // Seal both roles before binding any caller, independent of source order.
                referenceExtents = new Dictionary<FunctionLabelLine, int>();
                writerExtents = new Dictionary<FunctionLabelLine, int[]>();
                for (int i = 0; i < labels.Length; ++i)
                {
                    var candidate = labels[i];
                    if (candidate.IsMethod && candidate.MethodType == EraType.Integer
                            && candidate.Arg.Length == 1 && ReferenceMethod(candidate) && !OrderedReferenceMethod(candidate))
                        CheckLeafBody(units[i], candidate);
                }
                foreach (int arity in new[] { 3, 2 })
                    for (int i = 0; i < labels.Length; ++i)
                    {
                        var candidate = labels[i];
                        if (arity == 2 && !candidate.IsMethod && !OrderedWriter(candidate) && ReferenceMethod(candidate))
                            writerExtents.Add(candidate, WriterExtent(units[i], candidate));
                        if (candidate.IsMethod && candidate.MethodType == EraType.Integer && candidate.Arg.Length == arity && ReferenceMethod(candidate)
                        && !OrderedReferenceMethod(candidate))
                        {
                            if (IntegerVectorMethod(candidate))
                            {
                                Require(hasOrder, "integer vector method order");
                                CheckIntegerVectorBody(units[i], candidate);
                            }
                            else
                                referenceExtents.Add(candidate, CheckMixedBody(units[i], arity == 3));
                        }
                    }
                for (int i = 0; i < units.Length; ++i)
                {
                    unitIndex = i;
                    var label = labels[i];
                    if (label.IsEvent)
                        Require(label.IsPri ? labelDic.GetEventLabels(label.LabelName)?[1].Contains(label) == true
                            : labelDic.GetEventLabels(label.LabelName)?.Any(group => group.Contains(label)) == true, "label conflict");
                    else
                    {
                        var firstLabel = labelDic.GetNonEventLabel(label.LabelName);
                        Require(firstLabel == label || hasOrder && firstLabel != null && firstLabel.IsMethod == label.IsMethod
                                && firstLabel.CompareTo(label) < 0, "label conflict");
                    }
                    Assemble(units[i], label, hasOrder);
                    packageOpIndex = -1;
                }
                unitIndex = -1;
                stage = "link";
                bool hasDynamicCall = false;
                foreach (var label in labels)
                {
                    unitIndex++;
                    nestCheck(label);
                    // CALLF.SetJumpTo requires a complete dictionary. Do not publish it on failed validation.
                    labelDic.Initialized = true;
                    try { setJumpTo(label); }
                    finally { labelDic.Initialized = false; }
                    for (LogicalLine line = label.NextLine; line is not NullLine; line = line.NextLine)
                    {
                        if (line is GotoLabelLine) continue;
                        if (line is not InstructionLine op) throw Reject("invalid native line");
                        Require(!line.IsError && op.Argument != null, "native link");
                        if (op.FunctionCode is FunctionCode.PRINTDATA or FunctionCode.PRINTDATAL or FunctionCode.PRINTDATAW
                                or FunctionCode.PRINTDATAD or FunctionCode.PRINTDATADL or FunctionCode.PRINTDATADW)
                            Require(op.Argument is PrintDataArgument && op.JumpTo is InstructionLine { FunctionCode: FunctionCode.ENDDATA } end
                                    && end.ParentLabelLine == label && op.dataList is { Count: > 0 }
                                    && op.dataList.All(group => group.Count > 0 && group.All(row => row.ParentLabelLine == label
                                        && row.FunctionCode is FunctionCode.DATA or FunctionCode.DATAFORM
                                        && row.Argument is ExpressionArgument { Term.IsString: true })), "print data link");
                        if (op.FunctionCode == FunctionCode.STRDATA)
                            Require(op.Argument is StrDataArgument data
                                    && data.Var.Identifier is { IsString: true, IsArray1D: true, IsConst: false, IsCalc: false,
                                        IsReference: false, IsForbid: false }
                                    && op.JumpTo is InstructionLine { FunctionCode: FunctionCode.ENDDATA } stringEnd
                                    && stringEnd.ParentLabelLine == label && op.dataList is { Count: > 0 }
                                    && op.dataList.All(group => group.Count > 0 && group.All(row => row.ParentLabelLine == label
                                        && row.FunctionCode is FunctionCode.DATA or FunctionCode.DATAFORM
                                        && row.Argument is ExpressionArgument { Term.IsString: true })), "string data link");
                        if (op.FunctionCode == FunctionCode.GOTO)
                            Require(op.Argument.IsConst && op.JumpTo is GotoLabelLine anchor && anchor.ParentLabelLine == label
                                    && anchor.LabelName == op.Argument.ConstStr
                                    && (anchor.NextLine is InstructionLine || hasOrder && (anchor.NextLine is NullLine
                                        || anchor.NextLine is GotoLabelLine next && next.ParentLabelLine == label)), "forward link");
                        if (op.FunctionCode is FunctionCode.CALLFORM or FunctionCode.TRYCALLFORM
                            or FunctionCode.TRYCCALLFORM or FunctionCode.TRYCJUMPFORM)
                        {
                            bool required = op.FunctionCode == FunctionCode.CALLFORM;
                            // Only the host resolves the name; nestCheck links both boundaries of a TRYC.
                            bool jumping = op.FunctionCode == FunctionCode.TRYCJUMPFORM;
                            Require(op.Function.IsJump() == jumping && op.Function.IsTry() == !required, "dynamic transfer");
                            if (jumping || op.FunctionCode == FunctionCode.TRYCCALLFORM)
                                Require(op.JumpToEndCatch is InstructionLine { FunctionCode: FunctionCode.CATCH } handler
                                        && handler.ParentLabelLine == label && handler.JumpToEndCatch is InstructionLine
                                            { FunctionCode: FunctionCode.ENDCATCH } finish && finish.ParentLabelLine == label, "catch link");
                            Require(op.Argument is SpCallArgment form && !form.IsConst && form.SubNames.Length == 0
                                    && (!jumping || form.RowArgs.Length <= 1)
                                    && form.FuncnameTerm is PackageProcedureName procedure && procedure.Required == required
                                    && form.CallFunc == null && form.UDFArgument == null && op.JumpTo == null, "dynamic call");
                            hasDynamicCall = true;
                        }
                        else if (op.FunctionCode == FunctionCode.CALLFORMF)
                        {
                            Require(op.Argument is SpCallFArgment { IsConst: false, FuncnameTerm: PackageMethodName,
                                    FuncTerm: null, SubNames.Length: 0 } && op.JumpTo == null, "dynamic method link");
                            hasDynamicCall = true;
                        }
                        else if (op.FunctionCode == FunctionCode.CALLF)
                            Require(op.Argument is SpCallFArgment { IsConst: true } callf
                                    && callf.FuncTerm is MinorShift.Emuera.GameData.Function.UserDefinedMethodTerm bound
                                    && bound.Call.TopLabel == labelDic.GetNonEventLabel(callf.ConstStr), "method target mismatch");
                        else if (hasOrder && op.FunctionCode is (FunctionCode.TRYCALL or FunctionCode.TRYJUMP)
                                 && op.Argument is SpCallArgment { IsConst: true, CallFunc: null } missing)
                        {
                            string key = Config.ICFunction ? missing.ConstStr.ToUpper() : missing.ConstStr;
                            Require(missing.UDFArgument == null && op.JumpTo == null && labelDic.GetNonEventLabel(key) == null
                                    && labelDic.GetEventLabels(key) == null, "missing TRY target");
                        }
                        else if (LinkN01DeferredMissing(op)) { }
                        else if (op.Argument is SpCallArgment call)
                            Require(call.IsConst && call.CallFunc != null && call.UDFArgument != null && op.JumpTo == call.CallFunc.TopLabel
                                    && call.CallFunc.TopLabel.LabelName == call.ConstStr, "target mismatch");
                    }
                }
                Require(useCallForm == hasDynamicCall, "unexpected dynamic link");
                if (!noError || ParserMediator.HasWarning)
                {
                    Console.Error.WriteLine($"N01 validation flags: noError={noError}; warning={ParserMediator.HasWarning}");
                    foreach (var warning in ParserMediator.N01Warnings()) Console.Error.WriteLine($"N01 parser: {warning}");
                    throw Reject("native validation");
                }
                labelDic.Initialized = true;
                EraTW.Next.GEmuera.NativeRegion.BindVerifiedN01(executable.Select(SourceKey), PackHash);
                Console.WriteLine("N01: verified native package");
                return true;
            }
            catch (Exception e)
            {
                // A selected package is a process boundary. No interactive legacy error menu or retry.
                if (BinarySelected) Console.Error.WriteLine($"Native player could not start: file={PackPath} phase=title cause={e.Message}");
                else Console.Error.WriteLine($"N01 {stage} rejected: {(e is InvalidDataException ? e.Message : e.GetType().Name)}; unit={unitIndex}; op={packageOpIndex}");
                // The loader can run on the native worker. Only the scene owner may stop it.
                string reason = e.Message;
                Godot.Callable.From(() => NextWorkbench.RejectN01(reason)).CallDeferred();
                return false;
            }
            finally
            {
                parentProcess.scaningLine = null;
                nativeUnits = null; nativeLabels = null; nativeBuiltins = null; packageMethods = null;
                sharedNames = null; privateNames = null; referenceExtents = null; writerExtents = null; orderedWriters = null;
                if (partDocuments != null)
                    foreach (var part in partDocuments) part?.Dispose();
            }
        }

        private void Declare(J unit, FunctionLabelLine label, int source, ref int cells, HashSet<string> cellBanks)
        {
            int LocalSize(string field, string bank)
            {
                J value = unit.GetProperty(field);
                if (Nil(value)) return 0; // Let the host choose its normal default.
                Require(!label.IsEvent && !GlobalStatic.IdentifierDictionary.getLocalIsForbid(bank), "local declaration");
                return Number(value, 65536, 1);
            }
            // Local tokens are created on first lookup, so set lengths before binding any slots.
            label.LocalLength = LocalSize("localSize", "LOCAL");
            label.LocalsLength = LocalSize("localsSize", "LOCALS");
            Require((cells += label.LocalLength + label.LocalsLength) <= 8000000, "local limits");
            var locals = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var parameters = Items(unit.GetProperty("params"), 256);
            var vectors = new Dictionary<string, int>(StringComparer.Ordinal);
            privateNames = new HashSet<string>(StringComparer.Ordinal);
            var dynamicScalars = new HashSet<string>(StringComparer.Ordinal);
            var textScalar = new HashSet<string>(StringComparer.Ordinal);
            var references = new HashSet<string>(StringComparer.Ordinal);
            foreach (var d in Items(unit.GetProperty("private"), 1024))
            {
                Position(source, d.GetProperty("at"));
                var name = CellId(d.GetProperty("name"));
                Require(!sharedNames.Contains(name) && locals.Add(name), "private limits");
                string error = "";
                int severity = 0;
                GlobalStatic.IdentifierDictionary.CheckUserPrivateVarName(ref error, ref severity, name.ToUpper());
                Require(!Banks.Contains(name.ToUpperInvariant()) && severity == 0, "private declaration");
                if (d.GetProperty("type").ValueEquals("PrivateRef"))
                {
                    int rank = 1;
                    if (d.TryGetProperty("rank", out J dimension))
                    {
                        Typed(d, "PrivateRef", "name", "text", "at", "rank");
                        Require(orderedWriters != null && !label.IsMethod && !d.GetProperty("text").GetBoolean(), "matrix reference");
                        rank = Number(dimension, 2, 2);
                    }
                    else Typed(d, "PrivateRef", "name", "text", "at");
                    Require((label.IsMethod || (!label.IsSystem && !label.IsEvent))
                            && label.AddPrivateVariable(new UserDefinedVariableData {
                        Name = Config.ICVariable ? name.ToUpper() : name, TypeIsStr = d.GetProperty("text").GetBoolean(),
                        Private = true, Static = false, Reference = true, Dimension = rank, Lengths = new int[rank]
                    }), "reference declaration");
                    references.Add(name);
                    continue;
                }
                bool text = d.GetProperty("type").ValueEquals("PrivateText");
                bool matrix = d.GetProperty("type").ValueEquals("PrivateMatrix");
                if (matrix) Typed(d, "PrivateMatrix", "name", "size", "dynamic", "at", "second", "initial");
                else Typed(d, text ? "PrivateText" : "Private", "name", "size", "dynamic", "at", "initial", "const");
                int size = Number(d.GetProperty("size"), text ? 65536 : 1_000_000, 1);
                // Bound the second axis before multiplying so neither the product nor the budget can wrap.
                int second = matrix ? Number(d.GetProperty("second"), 1_000_000 / size, 1) : 1;
                Require((cells += size * second) <= 8_000_000, "private limits");
                bool isStatic = !d.GetProperty("dynamic").GetBoolean();
                bool constant = !matrix && d.GetProperty("const").GetBoolean();
                Require(!constant || isStatic, "dynamic constant");
                Require(!matrix || isStatic || orderedWriters != null, "dynamic private matrix");
                // PrivateInt1DVariableToken.In copies DefaultInt into each new frame.
                var initial = Items(d.GetProperty("initial"), !matrix && (isStatic || !text || orderedWriters != null) ? size : 0, constant ? size : 0);
                if (orderedWriters != null && !matrix && !constant)
                {
                    privateNames.Add(name);
                    if (size > 1) vectors.Add(name, size);
                    if (text) textScalar.Add(name);
                }
                else if (!text && !matrix && !constant && initial.Length == 0 && (isStatic || size == 1))
                {
                    if (size == 1)
                    {
                        privateNames.Add(name);
                        if (!isStatic) dynamicScalars.Add(name);
                    }
                    else vectors.Add(name, size);
                }
                if (text && !constant && size == 1 && initial.Length == 0) textScalar.Add(name);
                Require(label.AddPrivateVariable(new UserDefinedVariableData {
                    Name = Config.ICVariable ? name.ToUpper() : name, Private = true, Static = isStatic,
                    Dimension = matrix ? 2 : 1, Lengths = matrix ? new[] { size, second } : new[] { size },
                    TypeIsStr = text, Const = constant,
                    DefaultStr = text && initial.Length > 0 ? initial.Select(Text).ToArray() : null,
                    DefaultInt = !text && initial.Length > 0 ? initial.Select(n => n.GetInt64()).ToArray() : null
                }), "private declaration");
                if (constant) Require(label.GetPrivateVariable(Config.ICVariable ? name.ToUpper() : name)
                    is { IsStatic: true, IsConst: true, IsArray1D: true } token
                    && (text ? token.IsString : token.IsInteger), "private constant");
            }
            if (orderedWriters == null && vectors.Count != 0 && parameters.Any(p => vectors.ContainsKey(Id(p.GetProperty("dest").GetProperty("bank")))))
            {
                Require(references.Count == 0 && parameters.Length is >= 2 and <= 17, "fixed cell arity");
                // Before adding text scalars, privateNames contains only eligible integer scalars.
                foreach (J p in parameters)
                {
                    string bank = Id(p.GetProperty("dest").GetProperty("bank"));
                    Require(privateNames.Contains(bank) || vectors.ContainsKey(bank), "fixed cell declaration");
                    privateNames.Add(bank);
                    cellBanks.Add(bank);
                }
            }
            privateNames.UnionWith(textScalar);
            string firstParamBank = parameters.Length == 2
                ? CellId(parameters[0].GetProperty("dest").GetProperty("bank")) : null;
            string secondParamBank = parameters.Length == 2
                ? CellId(parameters[1].GetProperty("dest").GetProperty("bank")) : null;
            bool integerVectorRef = label.IsMethod && label.MethodType == EraType.Integer
                && parameters.Length == 2 && references.Count == 1
                && firstParamBank != null && references.Contains(firstParamBank)
                && Nil(parameters[0].GetProperty("default"))
                && parameters[1].GetProperty("default").ValueKind == JsonValueKind.Number
                && privateNames.Contains(secondParamBank) && !textScalar.Contains(secondParamBank)
                && !vectors.ContainsKey(secondParamBank);
            foreach (J declaration in Items(unit.GetProperty("private"), 1024))
                if (NodeType(declaration) == "PrivateRef" && CellId(declaration.GetProperty("name")) == firstParamBank)
                    integerVectorRef &= !declaration.GetProperty("text").GetBoolean();
            bool leafRef = orderedWriters == null && references.Count == 1 && label.IsMethod
                && label.MethodType == EraType.Integer && parameters.Length == 1;
            bool writer = references.Count != 0 && !label.IsMethod;
            bool mixed = orderedWriters == null && references.Count != 0 && label.IsMethod
                && label.MethodType == EraType.Integer && !leafRef;
            bool ordered = orderedWriters != null && references.Count != 0
                && (writer || label.IsMethod && label.MethodType == EraType.Integer);
            bool textPair = writer && !ordered && references.Count == 2;
            if (leafRef)
                Require(locals.Count == 1 && label.LocalLength == 0 && label.LocalsLength == 0,
                        "leaf reference private");
            else if (ordered)
            {
                Require(parameters.Length is >= 1 and <= 256 && references.IsSubsetOf(parameters.Select(p =>
                    CellId(p.GetProperty("dest").GetProperty("bank")))), "unbound procedure reference");
                if (writer) orderedWriters.Add(label);
            }
            else if (writer)
                Require((textPair ? parameters.Length == 2 : references.Count == 1 && parameters.Length is 1 or 2)
                        && label.LocalLength == 0 && label.LocalsLength == 0
                        && locals.Count == (parameters.Length == 2 && !parameters[1].GetProperty("dest").GetProperty("bank").ValueEquals("ARG") ? 2 : 1),
                        "reference writer signature");
            else if (mixed)
                Require(parameters.Length is 2 or 3 && references.Count == parameters.Length - 1, "mixed reference arity");
            else
                Require(references.Count == 0 || references.Count == parameters.Length && parameters.Length <= 17, "reference arity");
            Require(parameters.Length == 0 || (!label.IsEvent && label.LabelName is not ("SYSTEM_TITLE" or "SYSTEM_LOADEND")), "system arity");
            label.Arg = new VariableTerm[parameters.Length];
            label.Def = new SingleTerm[parameters.Length];
            var seen = new HashSet<(string, int)>();
            for (int i = 0; i < parameters.Length; ++i)
            {
                J p = parameters[i];
                Typed(p, "Parameter", "dest", "default");
                J dest = p.GetProperty("dest"), value = p.GetProperty("default");
                string bank = CellId(dest.GetProperty("bank"));
                int idx = Number(Items(dest.GetProperty("indices"), 1, 1)[0], 65535);
                Require(seen.Add((bank, idx)), "duplicate parameter");
                // Mixed signatures: (str[] REF, int) and (str[] REF, int, int[] REF).
                if (writer && !ordered && !textPair && i == 1)
                    Require(idx == 0 && value.GetInt64() == 0 && (bank == "ARG" || privateNames.Contains(bank) && !textScalar.Contains(bank)),
                            "reference writer scalar");
                if (ordered ? references.Contains(bank) : references.Count != 0 && (writer ? textPair || i == 0 : !mixed || i != 1))
                {
                    Typed(dest, "Slot", "bank", "indices");
                    Require(references.Contains(bank) && idx == 0 && Nil(value), "reference parameter");
                    var token = label.GetPrivateVariable(Config.ICVariable ? bank.ToUpper() : bank);
                    Require(token is ReferenceToken { IsPrivate: true, IsOut: false }
                            && (token.Dimension == 1 || ordered && token.Dimension == 2 && token.IsInteger)
                            && (leafRef ? token.IsInteger && !token.IsString : true)
                            && (!textPair || token.IsString && (i == 0 || token != label.Arg[0].Identifier))
                            && (!mixed || (i == 0 ? integerVectorRef ? token.IsInteger : token.IsString : token.IsInteger)), "reference identity");
                    label.Arg[i] = new VariableTerm(token, Enumerable.Repeat<IOperandTerm>(new SingleTerm(0), token.Dimension).ToArray());
                    // Def[i] stays null. ConvertArg must receive an actual array for every REF.
                    continue;
                }
                if (bank is "TARGET" or "PLAYER")
                {
                    // Unlike ARG this global cell is not restored on return. Def stays null.
                    bool playerProcedure = (bank == "PLAYER" || orderedWriters != null) && !label.IsMethod && !label.IsSystem && !label.IsEvent;
                    Require(parameters.Length == 1 && idx == 0 && Nil(value) && locals.Count == 0
                            && (playerProcedure || label.IsMethod && label.MethodType == EraType.Integer)
                            && label.LocalLength == 0 && label.LocalsLength == 0,
                            "global role parameter");
                    var cell = Slot(dest, write: true);
                    Require(cell.Identifier.Code == (bank == "TARGET" ? VariableCode.TARGET : VariableCode.PLAYER)
                            && !cell.Identifier.IsPrivate, "global role identity");
                    label.Arg[i] = cell;
                    continue;
                }
                if (orderedWriters != null && sharedNames.TryGetValue(bank, out var spelling))
                {
                    Require(!label.IsSystem && !label.IsEvent && spelling == bank && idx == 0,
                        "shared parameter spelling");
                    var cell = Slot(dest, write: true);
                    Require(cell.Identifier is UserDefinedVariableToken { IsStatic: true, IsInteger: true,
                        IsPrivate: false, IsCharacterData: false, IsArray1D: true, IsReference: false,
                        IsConst: false, IsForbid: false } && cell.Identifier.GetLength() == 1, "shared parameter");
                    label.Arg[i] = cell;
                    label.Def[i] = new SingleTerm(value.GetInt64());
                    continue;
                }
                bool text = bank == "ARGS" || textScalar.Contains(bank);
                if (mixed) Require(!text && value.ValueKind == JsonValueKind.Number && idx == 0
                        && privateNames.Contains(bank), "mixed value parameter");
                label.Def[i] = text ? Literal(value) : new SingleTerm(value.GetInt64());
                if (bank == "ARG") label.ArgLength = Math.Max(label.ArgLength, idx + 1);
                else if (bank == "ARGS") label.ArgsLength = Math.Max(label.ArgsLength, idx + 1);
                else Require(!label.IsSystem && (orderedWriters != null || parameters.Length <= 17) && privateNames.Contains(bank)
                             && (vectors.TryGetValue(bank, out int size) ? idx < size : idx == 0), "private parameter");
                if (dynamicScalars.Contains(bank))
                {
                    bool scalarParameters = parameters.All(p =>
                    {
                        string b = Id(p.GetProperty("dest").GetProperty("bank"));
                        return privateNames.Contains(b) && !vectors.ContainsKey(b)
                            && !cellBanks.Contains(b) && !references.Contains(b);
                    });
                    bool allowedDynamic = label.IsMethod
                        ? label.MethodType == EraType.Integer
                        : !label.IsSystem && !label.IsEvent && scalarParameters;
                    Require(ordered || allowedDynamic && references.Count == 0, "dynamic parameter");
                }
                // Bind to the actual private token, not a snapshot. The host calls In before
                // assigning parameters and Out on return, including recursive dynamic strings.
                var arg = label.Arg[i] = Slot(dest, !text, parameter: true);
                Require(arg.GetEraType() == label.Def[i].GetEraType() && !arg.Identifier.IsConst && !arg.Identifier.IsCalc,
                        "parameter type");
                if (bank is not ("ARG" or "ARGS"))
                    Require(arg.Identifier == label.GetPrivateVariable(Config.ICVariable ? bank.ToUpper() : bank), "parameter identity");
            }
        }
    }
}
