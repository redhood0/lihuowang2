using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace lihuowang2.Powers;

// 魍魉形态：每有 2 张诅咒牌进入自己的手牌，获得力量与拉伸（分别由卡牌的 Power / Stretch 决定）。
[RegisterPower]
public class WangLiangBodyPower : ModPowerTemplate
{
    // 类型：Buff
    public override PowerType Type => PowerType.Buff;
    // 叠加：Counter，层数 = 每 2 张诅咒给予的力量（卡牌侧 1，升级 2）。
    // 拉伸不能像力量那样直接塞额外字段进 Power（战斗内快照只存 {id, amount}，其它字段不同步），
    // 所以按层数确定性推导：1 层 → 3 点拉伸，2 层 → 5 点拉伸（升级），联机两端一致。
    public override PowerStackType StackType => PowerStackType.Counter;

    private const decimal StretchBase = 3m;
    private const decimal StretchPerUpgrade = 2m;

    private decimal StretchAmount => Amount <= 1m
        ? StretchBase
        : StretchBase + (Amount - 1m) * StretchPerUpgrade;

    // 描述里用 {Stretch} 显示当前拉伸值；dumb 悬停只注入 Amount 等通用变量，
    // 所以覆写 Description 把本能力的 DynamicVars 也加进去（同 CrazyPower）。
    protected override IEnumerable<DynamicVar> CanonicalVars =>
    [
        new IntVar("Stretch", StretchBase)
    ];

    public override LocString Description
    {
        get
        {
            LocString description = base.Description;
            DynamicVars["Stretch"].BaseValue = StretchAmount;
            DynamicVars.AddTo(description);
            return description;
        }
    }

    // 已「进入手牌」的诅咒计数（满 2 张结算一次并清零）。
    // 故意不加 [SavedProperty]：该特性只对遗物生效（战斗内 Power 只有 {id, amount} 进快照），
    // 加了也不会被存档或同步，反而误导后人。详见 DanLuPower 里同一条注释。
    private int _curseEnteredHand;

    // 悬停提示：描述里点名的官方能力「力量」「拉伸」
    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        HoverTipFactory.FromPower<StrengthPower>(),
        HoverTipFactory.FromPower<StretchPower>()
    ];

    // 图标先用现成 Heitaisui 占位，有正式图后替换路径
    public override PowerAssetProfile AssetProfile => new(
        IconPath: $"{Entry.ResPath}/images/powers/wangliang32.png",
        BigIconPath: $"{Entry.ResPath}/images/powers/wangliang84.png");

    // 用「换堆」钩子而不是「抽牌」钩子：抽到只是诅咒进入手牌的其中一条路径，
    // 效果直接把诅咒塞进手牌（疑虑、丹炉炸炉的诅咒、大千录系列等）不会触发抽牌钩子，
    // 那样统计就会漏。
    // 判定条件：这张牌是诅咒 + 此刻在手牌里 + 之前不在手牌。
    // 后两条一起用可以排除两类干扰：手牌内部重排（旧堆也是手牌），
    // 以及卡牌离开手牌/被消耗时那次换堆通知（那时 card.Pile 仍是旧堆或为空）。
    public override async Task AfterCardChangedPiles(CardModel card, PileType oldPileType, AbstractModel? clonedBy)
    {
        if (card.Type != CardType.Curse)
            return;
        if (card.Pile?.Type != PileType.Hand)
            return;
        if (oldPileType == PileType.Hand)
            return;
        // 只统计自己的能力主人（多人/宠物持有手牌的情况）
        if (card.Owner.Creature != Owner)
            return;

        _curseEnteredHand++;
        if (_curseEnteredHand < 2)
            return;

        _curseEnteredHand = 0;
        Flash();
        // 该钩子没有 PlayerChoiceContext，施加力量/拉伸本身也不会产生玩家选择，
        // 所以用 ThrowingPlayerChoiceContext（模组里其他无上下文钩子也是这么写的）。
        // 力量给 Amount 点（层数，卡牌侧 1 / 升级 2），拉伸给推导出的 3 / 5 点。
        await PowerCmd.Apply<StrengthPower>(new ThrowingPlayerChoiceContext(), Owner, base.Amount, Owner, null);
        await PowerCmd.Apply<StretchPower>(new ThrowingPlayerChoiceContext(), Owner, StretchAmount, Owner, null);
    }
}
