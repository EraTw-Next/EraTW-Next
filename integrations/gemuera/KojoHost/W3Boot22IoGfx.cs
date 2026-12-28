using System;
using System.Text;
using System.Text.RegularExpressions;
using EraTW.Next.KojoCore;
using MinorShift.Emuera.GameData;
using MinorShift.Emuera.GameData.Expression;
using MinorShift.Emuera.GameData.Function;
using MinorShift.Emuera.GameView;
using MinorShift.Emuera.Sub;
using Host = EraTW.Next.GEmuera;
namespace MinorShift.Emuera.GameProc;
internal sealed partial class ErbLoader
{
    private static bool Boot22Allows(Binding b, string n, Signature s) {
        if (b.Owner != 0 || b.Limit != 0 || b.Scope != 1 || b.Permission != 4 || s.Role != 8 || s.Id != b.SignatureId) return false;
        if (n == "GETANIMETIMER") return b.Mode == 1 && s.Result == 1 && s.Parameters.IsEmpty;
        return b.Mode == 6 && (Boot22Pattern(n) != null ? s.Result == 1 && s.Parameters is [2] :
            n is ("host.boot22.left" or "host.boot22.center" or "host.boot22.right" or "host.boot22.resetbg" or "host.boot22.clearbox") && s.Result == 0 && s.Parameters.IsEmpty);
    }
    private static string Boot22Pattern(string n) => n switch {
        "qol.w52.boot22_sprite.child" => @"\Amob_appearance_-?[0-9]{1,19}_-?[0-9]{1,19}\z",
        "qol.w52.boot22_sprite.mob" => @"\A(立絵|顔絵)_(服|裸)_(通常|笑顔|憤怒)_-?[0-9]{1,19}\z",
        "qol.w52.boot22_sprite.shop" => @"\A(顔絵|立絵)_(服|裸)_(通常|笑顔|憤怒)_MOB_-?[0-9]{1,19}\z",
        "qol.w52.boot22_sprite.cache" => @"\ADAIRICN_((立絵|顔絵)_(服|裸)_[0-5]|(底|前)_(服|裸)|脸_[0-5])\z",
        _ => null
    };
    private static IAtomicHost Boot22Endpoint(string n) => n == "GETANIMETIMER" ? new Boot22Read() :
        n.StartsWith("host.boot22.", StringComparison.Ordinal) || Boot22Pattern(n) != null ? new Boot22Ui(n) : null;
    private sealed class Boot22Read : IAtomicHost {
        public ServiceResult Invoke(uint c, ReadOnlySpan<Value> a, ulong call) => a.IsEmpty ?
            new(0, Value.I64(GlobalStatic.Console.AnimeTimer), "OK") : new(1, default, "CAPABILITY_DENIED");
    }
    private sealed class Boot22Ui(string n) : IAtomicHost, Host.IPinnedEffect {
        public bool Allows(DataRef src) {
            bool pin(string path, string hash, params (uint row, ulong start, ulong stop)[] spans) {
                foreach (var (r,a,b) in spans)
                    if (BinarySource(src,r,a,b,hash,Encoding.UTF8.GetBytes(path))) return true;
                return false;
            }
            return n switch {
                "qol.w52.boot22_sprite.child" => pin("ERB/DLC/CHILD_ACTOR/CHILD_ACTOR_APPEARANCE.ERB","0B58BA623F9020FE868C964094FB1AEE271ABCD82FDA77C14C50675E5D246B4D",(206,6684,6736)),
                "host.boot22.center" => pin("ERB/DLC/SEX_TATTOO/SEX_TATTOO.ERB","F8CBD0782E2512F5D752F3AE064A9EE4024AF27DA8AE671B5634333F333617EF",(741,19339,19357)),
                "host.boot22.left" => pin("ERB/DLC/SEX_TATTOO/SEX_TATTOO.ERB","F8CBD0782E2512F5D752F3AE064A9EE4024AF27DA8AE671B5634333F333617EF",(745,19440,19456)) || pin("ERB/fromEN/MISC.ERB","A49AB9A582FC16A9574FD2984F2E5479DC5C7E080EACE77EC3C30EC285E47B33",(199,6165,6180)),
                "host.boot22.clearbox" => pin("ERB/DLC/开锁系统.ERB","C4998D8834EF6EF7554681060A732F2D91ABE468973CE84C3058F4AA0486A722",(230,10803,10817)),
                "host.boot22.resetbg" => pin("ERB/SHOP関連/TUTORIAL.ERB","347FB282609423AE6AC9C19A55E371741DF3750557A7CAB53E04EFD3161ACDDF",(901,78464,78476)),
                "host.boot22.right" => pin("ERB/fromEN/MISC.ERB","A49AB9A582FC16A9574FD2984F2E5479DC5C7E080EACE77EC3C30EC285E47B33",(183,5608,5625)),
                "qol.w52.boot22_sprite.mob" => pin("ERB/ステータス表示関連/モブ子表示.ERB","BBEF87154FAEDA98D7FD83615CDC779BA0C7DD4A0A9CC45E3D32E085A720082D",(159,6714,6764),(160,6766,6816),(161,6818,6868),(162,6870,6920),(163,6922,6972),(164,6974,7024),(165,7026,7076),(166,7078,7128),(167,7130,7180),(168,7182,7232),(169,7234,7284),(170,7286,7336)),
                "qol.w52.boot22_sprite.shop" => pin("ERB/ステータス表示関連/モブ店員関連.ERB","52D7D2912E27802FDFAFBDF38B13931731C1DC61E5277BE3FAA8E9FC6C01DB24",(568,21701,21749),(569,21751,21799),(570,21801,21849),(571,21851,21899),(572,21901,21949),(573,21951,21999)),
                "qol.w52.boot22_sprite.cache" => pin("ERB/魔改内容/DAIRICN_PLAYER_SPRITE.ERB","91D22A4A21F5061B91EB97F404954DE64B7CD7977381552F1E480B0D36556BB5",(70,3644,3715),(79,3836,3884),(84,3962,4010),(91,4111,4148)),
                _ => false
            };
        }
        public ServiceResult Invoke(uint c, ReadOnlySpan<Value> a, ulong call) {
            ServiceResult denied = new(1,default,"CAPABILITY_DENIED");
            if (Boot22Pattern(n) is {} pattern) {
                if (a is not [{ Kind: 2 }] || a[0].Text is not {} name || name.Length > 80 || !Regex.IsMatch(name, pattern)) return denied;
                if (!FunctionMethodCreator.GetMethodList(Program.Compatibility).TryGetValue("SPRITEDISPOSE",out var f) ||
                    f.ReturnType != EraType.Integer) return denied;
                return new(0, Value.I64(f.GetIntValue(GlobalStatic.EMediator, [new SingleTerm(name)])), "OK");
            }
            if (!a.IsEmpty) return denied;
            switch (n) {
                case "host.boot22.left": GlobalStatic.Console.Alignment = DisplayLineAlignment.LEFT; break;
                case "host.boot22.center": GlobalStatic.Console.Alignment = DisplayLineAlignment.CENTER; break;
                case "host.boot22.right": GlobalStatic.Console.Alignment = DisplayLineAlignment.RIGHT; break;
                case "host.boot22.clearbox": GlobalStatic.MainWindow.clear_richText(); break;
                case "host.boot22.resetbg": GlobalStatic.Console.SetBgColor(Config.BackColor); break;
                default: return denied;
            }
            return new(0,default,"OK");
        }
    }
}
