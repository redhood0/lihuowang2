using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using lihuowang2.Characters;
using STS2RitsuLib.Interop.AutoRegistration;
using STS2RitsuLib.Scaffolding.Content;

namespace lihuowang2.Cards;

// 馒头先吃：所有友方角色（多人模式下包括其他玩家）获得人工制品；但馒头可能会"死"（概率自我消耗）。
[RegisterCard(typeof(lihuowang2CardPool))]
public class lihuowang2ManTouEat : ModCardTemplate
{
    private const int energyCost = 1;
    private const CardType type = CardType.Skill;
    private const CardRarity rarity = CardRarity.Uncommon;
    private const TargetType targetType = TargetType.Self;
    private const bool shouldShowInCardLibrary = true;

    public override CardAssetProfile AssetProfile => new(
        PortraitPath: $"{Entry.ResPath}/images/cards/{GetType().Name}.png");

    // Magic = 人工制品层数（1，升级 +1）
    protected override IEnumerable<DynamicVar> CanonicalVars => [
        new DynamicVar("Magic", 1m)
    ];

    public lihuowang2ManTouEat() : base(energyCost, type, rarity, targetType, shouldShowInCardLibrary)
    {
    }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        // 1. 给所有友方玩家（PlayerCreatures 只含 IsPlayer，随从不算）获得人工制品。
        //    遍历顺序与联机两端一致，施加能力由引擎同步，不会有"只给宿主"的问题。
        foreach (Creature ally in Owner.Creature.CombatState!.PlayerCreatures)
        {
            if (!ally.IsAlive)
                continue;

            await PowerCmd.Apply<ArtifactPower>(choiceContext, ally,
                DynamicVars["Magic"].BaseValue, Owner.Creature, this);
        }

        // 2. 馒头可能"死掉"：未升级 65% 概率自我消耗；升级后只有 20%
        // 多人同步：概率判定要走引擎的确定性随机流（Niche 是官方留给一次性杂项随机的流，隔离不扰动官方流）
        int roll = Owner.RunState.Rng.Niche.NextInt(100);
        bool willExplode = IsUpgraded ? roll <= 20 : roll <= 85;
        if (willExplode)
            ExhaustOnNextPlay = true;
    }

    // 升级：人工制品 1 → 2（且死亡概率大幅降低，见本地化/OnPlay）
    protected override void OnUpgrade()
    {
        // DynamicVars["Magic"].UpgradeValueBy(1);
    }
}
