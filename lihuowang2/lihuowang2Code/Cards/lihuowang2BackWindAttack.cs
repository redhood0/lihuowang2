using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using lihuowang2.Characters;
using lihuowang2.Powers;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace lihuowang2.Cards;

// RegisterCard 会把这张牌交给 RitsuLib 自动注册。
[RegisterCard(typeof(lihuowang2CardPool))]
public class lihuowang2BackWindAttack : ModCardTemplate
{
    private const int energyCost = 1;
    private const CardType type = CardType.Attack;
    private const CardRarity rarity = CardRarity.Common;
    private const TargetType targetType = TargetType.AnyEnemy;
    private const bool shouldShowInCardLibrary = true;

    public override CardAssetProfile AssetProfile => new(
        PortraitPath: $"{Entry.ResPath}/images/cards/{GetType().Name}.png");

    // Damage = 每段伤害（4，升级 +1 → 5），共攻击 3 次
    protected override IEnumerable<DynamicVar> CanonicalVars => [
        new DamageVar(4m, ValueProp.Move)
    ];

    public lihuowang2BackWindAttack() : base(energyCost, type, rarity, targetType, shouldShowInCardLibrary)
    {
    }

    // 处于疯癫时无法打出
    protected override bool IsPlayable
    {
        get
        {
            if (Owner?.Creature == null)
                return true; // 图鉴/预览场景不做限制
            return Owner.Creature.GetPower<CrazyPower>() == null;
        }
    }

    // 造成 3 次伤害
    //
    // ⚠ 必须用「一次 Attack + WithHitCount(3)」这种官方写法（官方旋风斩 Whirlwind 同款），
    //   不要写成循环里连打 3 次 Execute()：那样引擎会当成**3 次独立攻击**，
    //   每次攻击都走一遍 BeforeAttack / AfterAttack —— 敌人在 AfterAttack 里加格挡的效果
    //   就会插在段与段之间，后面的段被新加的格挡吃掉（实测：打深海鳗鱼时第二、三段不造成伤害）。
    //   一次 Attack 带 3 段 = 三段伤害连续结算完，敌人才在攻击结束后触发一次加格挡。
    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await DamageCmd.Attack(DynamicVars.Damage.BaseValue)
            .WithHitCount(3)
            .FromCard(this, cardPlay)
            .Targeting(cardPlay.Target!)
            .WithHitFx("vfx/vfx_flying_slash")   // 命中特效：飞斩（回风）
            .Execute(choiceContext);
    }

    // 升级：费用 1 → 0；伤害 4 → 5
    protected override void OnUpgrade()
    {
        // EnergyCost.UpgradeBy(-1);
        DynamicVars.Damage.UpgradeValueBy(2);
    }
}
