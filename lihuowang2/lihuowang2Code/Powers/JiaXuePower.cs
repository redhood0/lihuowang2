using System;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace lihuowang2.Powers;

// 假血（增益）：虚拟生命值池。剩余假血 = 层数 - 已消耗，1 层挡 1 点生命损失。
//
// 结算顺序（引擎 CreatureCmd.Damage 内部）：
//   ① 增伤/减伤修正 → ② 扣格挡（DamageBlockInternal）→ ③ ModifyHpLost(BeforeOsty)
//   → ④ 伤害转移（Osty）→ ⑤ ModifyHpLost(AfterOsty) ← 本能力在这里动手
//   → ⑥ ModifyHpLost(AfterOstyLate) → ⑦ 真正 LoseHpInternal
//
// 所以"格挡优先于假血"是**引擎顺序天然保证**的：走到我们的钩子时格挡已经扣完了；
// 假血挡完还有剩的伤害，才会继续走后面的减免、最后才扣真实生命。
//
// ⚠ 是按「每次伤害实例」结算的，不是按"每次出牌/每个效果"：
//   · 多段攻击打带荆棘的敌人 → 每段各反伤一次，各扣一次假血；
//   · 回合结束时，「支配」结算一次、手里每张「毒素」各结算一次 —— 同一瞬间多次累加。
//   想要"整回合只吃一次"就得改玩法语义，这里保持与官方（缓冲/硬化外壳）一致。
//
// ⚠ 实现要点：**不留任何跨事件的记账状态**（旧版用 _pendingAbsorbed 累加，如果某个效果只调
//   ModifyHpLost、却没走 After 钩子——第三方 mod 自己算 HP 损失或做预览时会这样——欠账会攒到
//   下一次真实伤害一次性扣光，表现就是"假血莫名全没了"）。现在改成官方「硬化外壳」
//   (HardenedShellPower) 的写法：已消耗量放 internal data，钩子里当场结算，Amount 不动。
[RegisterPower]
public class JiaXuePower : ModPowerTemplate
{
    private sealed class Data
    {
        // 已经替主人吃掉的生命损失总量（Amount 会不会被外部改都跟着它算剩余）
        public decimal consumed;
    }

    protected override object InitInternalData()
    {
        return new Data();
    }

    // 类型：增益
    public override PowerType Type => PowerType.Buff;

    // Counter：层数 = 假血总量，图标上显示的是「剩余」（见 DisplayAmount）。
    public override PowerStackType StackType => PowerStackType.Counter;

    // 图标显示的剩余假血 = 层数 - 已消耗。
    public override int DisplayAmount
        => Math.Max(0, base.Amount - (int)GetInternalData<Data>().consumed);

    // 图标：复用官方能力「吞噬暗影」(ConsumingShadowPower) 的图标（模组还没画专属图）。
    public override PowerAssetProfile AssetProfile
    {
        get
        {
            PowerModel devourShadow = ModelDb.Power<ConsumingShadowPower>();
            return new PowerAssetProfile(
                IconPath: devourShadow.IconPath,
                BigIconPath: devourShadow.ResolvedBigIconPath);
        }
    }

    // 即将失去生命时（格挡已扣完、伤转已结算），用假血顶掉尽可能多的部分。
    //
    // 用 AfterOsty 而不是更早的 BeforeOsty：BeforeOsty 在"伤害转移（死为你 Osty 之类的守卫）"
    // 之前，那段伤害本来就不该由本人承担；AfterOsty 才是"确实要掉自己的血"的位置。
    // 也不用 AfterOstyLate（官方「缓冲」用的那个）：那是"别的减伤都算完再兜底"的语义。
    public override decimal ModifyHpLostAfterOsty(Creature target, decimal amount, ValueProp props, Creature? dealer,
        CardModel? cardSource)
    {
        // 只替「挂着这个能力的单位」挡，其它人的生命损失不管。
        if (target != Owner)
        {
            return amount;
        }

        int left = DisplayAmount;
        if (left <= 0 || amount <= 0m)
        {
            return amount;
        }

        // 只吸收整数点（生命/伤害都是整数；不足 1 点的零头留给真实生命，避免层数被小数啃掉半层）。
        int absorbed = (int)Math.Min(decimal.Floor(amount), left);
        if (absorbed <= 0)
        {
            return amount;
        }

        // 当场结算：不留跨事件状态，所以不可能"攒着一次扣光"。
        Data data = GetInternalData<Data>();
        data.consumed += absorbed;
        InvokeDisplayAmountChanged();

        // 诊断日志：每次假血挡伤输出一行（吸收量 / 本次伤害 / 剩余）。
        // 以后若再出现"假血莫名见底"，把这几行发出来就能直接看是不是多次伤害累加造成的。
        Entry.Logger.Info($"[JiaXue] 挡下 {absorbed} 点 / 本次伤害 {amount} / 剩余 {DisplayAmount}");

        return amount - absorbed;
    }

    // 挡到 0 就把能力移除（图标一起消失）。这里只负责"闪一下 + 收尸"，
    // 不再承担扣层数（扣层已经在上面同步做完，避免跨事件记账）。
    public override async Task AfterModifyingHpLostAfterOsty()
    {
        if (DisplayAmount > 0)
        {
            return;
        }

        Flash();

        if (Owner != null && Owner.Powers.Contains(this))
        {
            await PowerCmd.Remove(this);
        }
    }

    // ---------- 统一施加假血的入口 ----------
    // 与 DianranPower.ApplyIgnite 同款：以后卡牌/遗物要给假血，统一走这里，方便加全局修正。
    public static async Task Apply(PlayerChoiceContext choiceContext, Creature target, decimal amount,
        Creature? applier, CardModel? cardSource)
    {
        await PowerCmd.Apply<JiaXuePower>(choiceContext, target, amount, applier, cardSource);
    }
}
