using System;
using System.Linq;
using ScrapGo.Battle;
using static ScrapGo.Battle.EffectKind;

namespace ScrapGo.Client
{
    public sealed partial class MatchTable
    {
        private static readonly string[] Names = { "系统", "砾锋", "澄潮", "岚叶", "响砧", "赤隼", "晨弦" };
        private static string NameOf(int id) => Names[id];

        private static string PowerName(int id) => id switch
        {
            11 => "振奋", 12 => "熔锋", 13 => "封锁", 14 => "破阵斩",
            21 => "净流", 22 => "蓄势", 23 => "回澜", 24 => "潮汐环", 25 => "回澜余波",
            31 => "列盾", 32 => "追风", 33 => "充能", 34 => "穿云矢", 35 => "风痕",
            41 => "坚守", 42 => "虹吸", 43 => "回响", 44 => "震山击", 45 => "回响护甲",
            51 => "鼓舞", 52 => "驱散", 53 => "浴火", 54 => "烈羽阵",
            61 => "协奏", 62 => "疗愈", 63 => "余音", 64 => "星弦箭", 65 => "余音回荡",
            _ => "技能 " + id
        };

        private static string Short(EffectKind kind) => kind switch
        {
            Attack => "攻击", Defense => "防御", NPDamage => "宝具威力", NPGain => "NP获取",
            NPCharge => "NP", Guts => "复活", Trigger => "触发", DebuffResist => "弱化耐性",
            Stun => "眩晕", NPSeal => "宝具封印", BusterPerformance => "红牌威力",
            ArtsCorrection => "蓝牌易伤", QuickCorrection => "绿牌易伤", ImmediateHurt => "伤害",
            StarGen2 => "暴击星", HPRecovery => "治疗", DebuffCleanse => "净化", BuffRemoval => "驱散",
            _ => kind.ToString()
        };

        private string PowerHint(Power power)
        {
            string Description(Effect e)
            {
                string who = e.Target switch
                {
                    Target.Self => "自身", Target.Allies => "友方全体", Target.Ally => "友方单体",
                    Target.Enemies => "敌方全体", _ => "敌方单体"
                };
                string what = Short(e.Kind);
                if (e.Kind == Trigger)
                {
                    what = e.When switch
                    {
                        Timing.Revived => "复活时", Timing.MainEnd => "回合末",
                        Timing.AfterDamage => "受伤后", _ => "绿牌攻击前"
                    };
                    var child = match.State.Rules.Get(e.Value);
                    what += string.Join("、", child.Effects.Select(s => Short(s.Kind)));
                }
                else if (e.Value != 0)
                {
                    bool flat = e.Kind == HPRecovery || e.Kind == StarGen2 || e.Kind == Guts;
                    what += (e.Value > 0 ? "+" : "") + (flat ? e.Value.ToString() : (e.Value / 100f).ToString("0.#") + "%");
                }
                return who + " " + (e.Chance < 10000 ? e.Chance / 100 + "%概率 " : "") + what +
                    (e.Turns == 0 ? "" : " " + e.Turns + "轮") + (e.Uses == 0 ? "" : " " + e.Uses + "次") +
                    (e.Tag == 0 ? "" : "（特性 " + e.Tag + "）");
            }
            return PowerName(power.Id) + "   /   " + string.Join("   ·   ", power.Effects.Select(Description)) +
                (power.Cooldown > 0 ? "   /   冷却 " + power.Cooldown + " 轮" : "");
        }

        private static string ActionName(BattleAction a) => a.Kind switch
        {
            ActionKind.Release => "宝具", ActionKind.Draw => "平局", ActionKind.Prepare => "准备",
            ActionKind.Extra => "追击", _ => a.Weak ? "弱化普攻" : "普攻"
        };

        private static string Why(BlockedBy reason) => reason switch
        {
            BlockedBy.Dead => "已退场", BlockedBy.Stunned => "被眩晕", BlockedBy.Sealed => "被封印",
            BlockedBy.LowNp => "NP不足", BlockedBy.NoTarget => "目标已退场", _ => "冷却中"
        };

        private static string Describe(BattleEvent e)
        {
            string phase = e.Slot < 0 ? "前置" : e.Slot == 6 ? "结束" : "格 " + (e.Slot + 1);
            string who = NameOf(e.Source), to = NameOf(e.Target);
            string result = e.Kind switch
            {
                EventKind.Skill => who + "  使用  " + PowerName(e.PowerId),
                EventKind.Action => e.Action.Value.Kind == ActionKind.Draw ? "同色平局" :
                    who + "  " + ActionName(e.Action.Value) + "  /  " + to,
                EventKind.Blocked => who + "  " + Why(e.Reason) + "，取消" +
                    (e.Action.HasValue ? ActionName(e.Action.Value) : PowerName(e.PowerId)),
                EventKind.Damage => to + "  受到 " + e.Value + " 伤害，剩余 HP " + e.Detail,
                EventKind.Heal => to + "  恢复 " + e.Value + " HP",
                EventKind.Np => to + "  NP " + (e.Value / 100f).ToString("+0.##;-0.##;0") + "%，现有 " +
                    (e.Detail / 100f).ToString("0.##") + "%",
                EventKind.Stars => who + (e.Value < 0 ? "  分配暴击星 " : "  获得暴击星 ") + Math.Abs(e.Value),
                EventKind.Critical => who + "  暴击",
                EventKind.Applied => to + "  获得状态  " + Short((EffectKind)e.Detail),
                EventKind.Expired => to + "  状态结束  " + Short((EffectKind)e.Detail),
                EventKind.Removed => to + "  解除状态  " + Short((EffectKind)e.Detail),
                EventKind.Failed => who + "  效果未命中  " + to,
                EventKind.Died => to + "  HP 归零",
                EventKind.Revived => to + "  复活，恢复 " + e.Value + " HP",
                EventKind.Triggered => who + "  触发  " + PowerName(e.Value),
                _ => null
            };
            return result == null ? null : phase + "      " + result;
        }
    }
}
