using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.ValueProps;
using lihuowang2.Characters;
using lihuowang2.Powers;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace lihuowang2.Cards;

// 回娘家：点燃 4 层；若敌人点燃 ≥6 层则打出重击（伤害 = 点燃层数 × 4）；杀死目标时把悔恨加入牌组。
// 升级：点燃 5 层，倍率 5。
// 类型是**攻击牌**（虽然只在点燃≥6 层时才真的造成伤害）：这样"攻击牌"相关的联动才认它
// （例如修假能摇到只进攻击牌的附魔、按类型筛选的效果等），目标类型是单体敌人。
[RegisterCard(typeof(lihuowang2CardPool))]
public class lihuowang2Huiniangjia : ModCardTemplate
{
    private const int energyCost = 1;
    private const CardType type = CardType.Attack;
    private const CardRarity rarity = CardRarity.Rare;
    private const TargetType targetType = TargetType.AnyEnemy;
    private const bool shouldShowInCardLibrary = true;

    protected override IEnumerable<IHoverTip> AdditionalHoverTips =>
    [
        HoverTipFactory.FromPower<DianranPower>(),
        HoverTipFactory.FromCard<Regret>()
    ];

    public override CardAssetProfile AssetProfile => new(
        PortraitPath: $"{Entry.ResPath}/images/cards/{GetType().Name}.png");

    // Ignite     = 给予的点燃层数（4，升级 +1 → 5）
    // Multiplier = 点燃 ≥6 层时的伤害倍率（伤害 = 点燃层数 × 本值；4，升级 +1 → 5）
    protected override IEnumerable<DynamicVar> CanonicalVars => [
        new DynamicVar("Ignite", 4m),
        new DynamicVar("Multiplier", 4m)
    ];

    public lihuowang2Huiniangjia() : base(energyCost, type, rarity, targetType, shouldShowInCardLibrary)
    {
    }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        Creature target = cardPlay.Target!;
        Player? player = Owner.Creature.Player;

        

        // 1. 点燃 Ignite 层（黑手遗物加成已由 DianranPower 内部处理）
        await DianranPower.ApplyIgnite(choiceContext, [target], DynamicVars["Ignite"].BaseValue,
            Owner.Creature, this);

        // 2. 点燃 ≥6 层：打出一记重击（点燃层数 × Multiplier）
        DianranPower? ignite = target.GetPower<DianranPower>();
        if (ignite == null || ignite.Amount < 6m)
            return;

        decimal damage = ignite.Amount * DynamicVars["Multiplier"].BaseValue;
        await DamageCmd.Attack(damage)
            .FromCard(this, cardPlay)
            .Targeting(target)
            .WithHitFx("vfx/vfx_fire_burst")   // 命中特效：火焰爆燃（点燃叠满后的爆发）
            .Execute(choiceContext);
        
        // 3. 若因此击杀：把一张「悔恨」加入牌组，并播"回娘家（离火）"BGM
        if (target.IsDead && player != null)
        {
            await CardPileCmd.AddCursesToDeck([ModelDb.Card<Regret>()], player);

            // BGM 放在"击杀得悔恨"这里：之前写在伤害之后、击杀判定之前，等于"只要打出就放"，
            // 而且击杀即战斗结束，Combat 作用域的清理在那一刻已经跑过 → 音乐挂不上清理、会一直响。
            // 改用 Room 作用域：离开战斗房（= 战斗结束 / 回事件房）或离开事件房时由引擎自动停掉，不会漏。
            Lihuowang2MusicUtil.PlayRoomMusic("lihuo.mp3");
        }
    }

    // 升级：点燃 4 → 5 层；伤害倍率 4 → 5
    protected override void OnUpgrade()
    {
        DynamicVars["Ignite"].UpgradeValueBy(1);
        DynamicVars["Multiplier"].UpgradeValueBy(1);
    }
}
