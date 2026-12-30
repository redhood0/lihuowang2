# Project Instructions

## Overview

This file is for project-specific instructions that DodWork and AI agents should follow when working in this workspace.

## Notes

- Add coding standards, commands, architecture notes, and workflow rules here.
- Keep instructions concise and update them when project conventions change.

## 模组约定：随从（`lihuowang2/lihuowang2Code/Minions/`）

**新增随从时，必须同时给出「血条可调」与「站位可调」，两者都要做成"改一个常量就能调"的形式。**

1. **血条长度**：在随从类里覆写 `HpBarSizeReduction`，**参数写成"目标血条宽度"再按公式反推**，
   不要写死缩减像素（写死的话，419 宽的立绘和 167 宽的立绘效果完全不同）：
   ```csharp
   private const float TargetHpBarWidth = 140f;   // 只调这个：想要的血条最终宽度（像素）
   public override float HpBarSizeReduction =>      // 引擎公式：血条宽 = hitbox 宽 + (24 − 本值)
       Math.Max(0f, SpritePixelWidth * BoundsWidthFactor + 24f - TargetHpBarWidth);
   ```
   （`SpritePixelWidth` = `GD.Load<Texture2D>(SpritePath)?.GetWidth() ?? 0f`，静态缓存；
   `BoundsWidthFactor = 1.1f` —— RitsuLib 贴图工厂把 `%Bounds` 设成"贴图尺寸 × 1.1"，所以默认 hitbox 宽 = 贴图宽 × 1.1，
   不是贴图宽本身。参考：`Minions/PengLongTeng.cs`。）
  - **hitbox / 血条 / power 行 / 名字条同源**，都从 `visuals/%Bounds` 推导
    （`NCreature.UpdateBounds` → `_stateDisplay.SetCreatureBounds`：血条以 hitbox 为中心、宽 = hitbox 宽 + (24 − 本值)；
    power 行宽 = hitbox 宽 + 25）。所以**只缩血条会让 power 行与血条错位**，要两者对齐就得收窄 `%Bounds`。
  - ⚠ **收窄 `%Bounds` 时必须同时把矩形中心补回来**（踩过坑）：
    RitsuLib 贴图工厂给的是 `Size = 贴图×1.1`、`Position.X = −宽/2`（以 x=0 居中），
    而引擎只取"矩形**左边缘** + 尺寸"当 hitbox，只改 `Size` 不动 `Position` → 中心左移 (原宽−新宽)/2，
    **hitbox/血条整体偏左、与立绘不居中**。正确写法：
    ```csharp
    float w0 = uiBounds.Size.X;
    float w1 = Math.Min(TargetHpBarWidth, w0);
    uiBounds.Size = new Vector2(w1, uiBounds.Size.Y);
    uiBounds.Position += new Vector2((w0 - w1) * 0.5f, 0f);   // 左边缘右移半个差值 ⇒ 中心原地不动
    ```
    （收窄会同时缩小可点/悬浮区域；若立绘左右透明边距不对称可再加一个 ±nudge 常量微调。）
    参考：`Minions/PengLongTeng.cs` 的 `StretchUiBounds`。



2. **站位距离**：新建 `<随从名>Layout.cs`（实现 `MinionLib.Layout.IMinionLayout`），注册**必须幂等且保证早于 `Rearrange`**：
   - 写 `EnsureLayoutRegistered()`（静态 bool 守卫 + `MinionLayoutManager.Register(new XxxLayout(), priority: 20)`），
     在**静态构造**（最早时机）与 **`OnSummon`**（`MinionCmd.AddMinion` 的顺序是
     `AddPet → OnSummon → MinionAnimCmd.Rearrange()`，所以这里一定早于摆位）各调一次；
     **只靠静态构造不可靠** —— 不保证在 `Rearrange` 之前跑过，摆位会静默不生效；
   - priority 必须是 20：`TestMinionLayout`(10) 会认领"所有随从"，本布局必须先跑
     （已写入 `context.Positions` 的节点不会被后续布局处理）；
   - 布局里用 `DefaultMinionLayout.CalculateMinionPositions` 取基准坐标，再推 `ExtraDistance` 像素；
     **方向必须相对玩家节点判断**（`ownerNode.Position.X` 比较：`position.X < ownerX ? -1 : +1`），
     **不要用 `position.X >= 0`** —— 玩家在房间坐标系里是负 X（本作如此），
     用正负号会把"玩家前方"的随从误判成后方，于是往玩家那侧推（方向反了）；
   - **只把本随从的节点写进 `context.Positions`**，其它随从留给后续布局。
   参考：`Minions/PengLongTengLayout.cs`、`Minions/QiuChiBaoLayout.cs`。

3. **召唤血量做成参数**：血量写在**召唤牌**上（`private const int MinionHp = 20;`），通过
   `MinionSummonOptions(MaxHp: MinionHp, ...)` 传进召唤流程；卡面文字用动态变量 `{MinionHp}` 显示
   （`CanonicalVars => [new DynamicVar("MinionHp", MinionHp)]`），这样改一个数字，行为与卡面一起变。
   - ⚠ **MinionLib 不会自动应用 `MaxHp`**：`MinionSummonOptions` 的 `MaxHp`/`PrimaryStatAmount` 等字段
     只是透传给 `OnSummon`，库里没有任何消费点 —— 必须在随从的 `OnSummon` 里自己落地：
     `decimal gained = await CreatureCmd.SetMaxHp(Creature, maxHp); if (gained > 0m) await CreatureCmd.Heal(Creature, gained);`
     （= 官方 `OstyCmd` 用的 `CreatureCmd.GainMaxHp` 的语义：加最大生命并回等量血）。
   - 随从类仍必须有 `MinInitialHp/MaxInitialHp`（`MonsterModel` 的抽象成员，建怪时用），
     把它们设成与召唤牌一致的**兜底默认值**即可（召唤牌的参数会覆盖它）。
   - 手写的 `LocString`（例如卡牌自己 new 出来的随从 hover 文案）**不会**自动拿到动态变量，
     要用 `loc.Add("MinionHp", MinionHp)` 手动塞，否则卡面会原样显示 `{MinionHp}`。
   参考：`Cards/lihuowang2XiuZhenPengLongTeng.cs`、`Minions/PengLongTeng.cs` 的 `OnSummon`。

4. 承伤型随从（守护）：召唤时须指定 `MinionPosition.Front` 并挂 `MinionLib.Powers.MinionGuardianPower`
   （该能力内部要求 `Position == Front` 才生效）；同时应把血条接到主人的格挡上，与奥斯提一致：
   `NCombatRoom.Instance?.GetCreatureNode(Creature)?.TrackBlockStatus(owner.Creature);`
   （打向宠物的伤害由主人的格挡池吸收，所以血条要显示共享格挡）。参考：`Minions/PengLongTeng.cs` 的 `OnSummon`。

## 模组约定：新增卡牌（`lihuowang2/lihuowang2Code/Cards/`）

1. **注册**：`[RegisterCard(typeof(lihuowang2CardPool))]` + `ModCardTemplate(费用, 类型, 稀有度, 目标类型, 显示在卡池)`；
   卡池是 `TypeListCardPoolModel`，按特性自动收录，不需要改别处。卡图按类名取
   `images/cards/<类名>.png`（`CardAssetProfile`，缺图会回落占位图）。
2. **本地化**：键 = `LIHUOWANG2_CARD_` + 类名的 SCREAMING_SNAKE
   （`lihuowang2DingShenFu` → `LIHUOWANG2_CARD_LIHUOWANG2_DING_SHEN_FU`），
   `zhs/cards.json` 与 `eng/cards.json` 各写 3 条：`title` / `description` / `smartDescription`（后两者内容一致）。
   - ⚠ **描述里的换行必须在 JSON 里是转义 `\n`（单个反斜杠）**：用编辑工具时若写成双反斜杠，
     游戏会把 `\n` 原样显示出来。改完务必复核：
     `$j.'<key>.description'.Contains([char]10)` 应为 True、`.Contains([char]92)` 应为 False。
3. **悬停**：描述里出现的概念都要给 hover —— 官方能力 `HoverTipFactory.FromPower<T>()`、
   官方卡 `FromCard<T>()` / `FromCardWithCardHoverTips<T>()`、遗物 `FromRelic<T>()`、
   非模型概念 `HoverTipFactory.Static(StaticHoverTip.X)`；
   「击晕」用 `StunIntent.GetStaticHoverTip()`（官方 `Whistle` 同款，图标走常驻 intent_atlas，
   不要自己用 PreloadManager 取图，否则换房间时会被卸载）。
4. **「非 BOSS 单位」要用两条信号判，不能只看房间**：引擎没有"某只怪是 boss"的标记
   （`MonsterModel` 没这个字段，`Creature.StunInternal` 也不拦 BOSS —— 官方 `Whistle` 就是无条件击晕）。
   实测**只按房间判会漏**（BOSS 出现在非 BOSS 房——调试命令直接生成、事件里刷出来——就会把 BOSS 晕住）。
   两条信号满足任一条即算 BOSS：
   - **A 房间**：`Owner.Creature.CombatState?.Encounter?.RoomType == RoomType.Boss`
     （`MegaCrit.Sts2.Core.Rooms`；`CombatRoom.RoomType => Encounter.RoomType`，「监天司令牌」判 BOSS 档赏金同理）；
   - **B 怪本身**：目标是本幕 BOSS 的那几只怪 ——
     `Owner.RunState?.Act` 的 `BossEncounter` / `SecondBossEncounter` 的 `AllPossibleMonsters`
     按怪物 `Id`（`ModelId`，用 `.Equals` 走值比较）比对。
     已核对官方数据：真实 BOSS 的怪都只出现在 BOSS 遭遇里，不会误伤普通怪（只有测试用的 `MockBossEncounter`/`BigDummy` 复用）。
   代价：BOSS 房里的杂兵也判成 BOSS（宁可少晕，不可晕错）。参考：`Cards/lihuowang2DingShenFu.cs`（定身符）。
5. **保留/消耗等关键字**只写进 `CanonicalKeywords` 即可：引擎的 `ShouldRetainThisTurn`、卡面文字
   （`CardKeywordOrder.beforeDescription/afterDescription`）都自动读它，不需要额外代码或本地化文本。
6. **复用官方能力图标**（模组能力还没画专属图时）：别手写/猜资源名，直接从官方模型取路径 ——
   `ModelDb.Power<官方能力>().IconPath`（图标行小图）+ `.ResolvedBigIconPath`（大图），塞进 `PowerAssetProfile`。
   参考 `Powers/UniquePower.cs`（借用「爪牙」MinionPower）、`Powers/Lihuowang2DaqianSkinStrengthDown.cs`（借用「尖啸」PiercingWailPower）。
7. **卡面自定义文本**（要显示"剩余/总"、"随状态变化的一句话"这类内容）：别打补丁 —— 写个 `DynamicVar` 子类并
   `override string ToString()`（引擎渲染卡面/遗物文本读的就是 `ToString()`，官方 `StringVar` 同款），
   描述里用 `{变量名}` 引用。参考 `Relics/lihuowang2Relic_Dice18.cs`（`RelicTextVar`）、
   `Cards/Lihuowang2Durability.cs`（`DurabilityVar` 渲染 "X/Y"）。
8. **耐久（Durability）机制**（`Cards/Lihuowang2Durability.cs`）：卡牌继承 `DurabilityCardTemplate` + 覆写
   `MaxDurability`（自己的数值变量覆写 `ExtraVars`，别覆写 `CanonicalVars`）即可自动获得：
   每次打出耐久 -1、归零即被消耗、进入战斗补满（按场计）；关键字「耐久」与 hover 文本在
   `Keywords/Lihuowang2Keywords.cs` + `card_keywords.json`。卡面描述里写 `耐久（{Durability}）` 会自动显示 X/Y。

## 备忘：随机附魔（enchantment）必须自己兜住"官方附魔会崩的组合"

> ⚠ 现状（2026-12-21）：「修假」是"0 费，从其他角色的卡牌里选 1 张加入手牌（未升级 2 选 1，升级后 3 选 1）"，**随机附魔那套代码已经删除**
> （`Cards/lihuowang2XiuJia.cs` 现在只剩取池 + 二/三选一 + 加手牌）。下面的经验保留，供以后再做"随机附魔"时参考。

随机给卡牌附魔时，**官方 `CanEnchant` 只判"能不能附"，
不判"附了之后打出去会不会崩"**，必须自己加安全过滤。逐个扫过官方 21 个正常附魔后，确认只有两个雷：

| 附魔 | 崩因 | 屏蔽条件 |
|---|---|---|
| `Inky`（打出给目标上虚弱） | `OnPlay` 把 `cardPlay.Target` 直接塞进 `PowerCmd.Apply`；`CardPlay.Target` 官方注释就是 "Null for un-targeted cards"，防御牌是 `TargetType.Self` → 塞进 null → `target.CanReceivePowers` 空引用（实测崩过：打出带 Inky 的防御牌 → NRE at `PowerCmd.Apply` ← `Inky.OnPlay`），整局卡死 | 只允许附到 `TargetType.AnyEnemy` / `AllEnemies` 的牌上 |
| `Goopy`（防御牌加【消耗】、格挡随打出增长） | `AfterCardPlayed` 里 `if (Card.DeckVersion != null) Card.DeckVersion.Enchantment.Amount++` —— 战斗内手牌都有"牌组本体"而本体没这个附魔 → `Enchantment` 为 null → 一打出就 NRE（该附魔**已按需求移出随机池**，`IsRandomSafe` 里的守卫保留作双保险） | 只允许附到 `DeckVersion == null` 的牌上（战斗中生成的牌：飞刀/灼烧/破碎虚空斩等） |

当前随机池**主动排除**的附魔：`Clone`（本身不做事）、`DeprecatedEnchantment`、`Mocks` 测试附魔、
`Imbued`（注能：第 1 回合自动打出这张牌，随机附到手牌上体验怪）、`Goopy`（黏糊：体验怪 + 上表崩点）、
`RoyallyApproved`（王室认证）、`TezcatarasEmber`（特兹卡塔拉的余烬）——后两个为策划指定的排除项。

- 附带结论：**只有 `Goopy` 会写 `Card.DeckVersion`**，所以别的附魔都不会"漏"到牌组本体上（战斗结束就没了）。
- 其余 19 个（Adroit/Corrupted/Glam/Imbued/Instinct/Momentum/Nimble/PerfectFit/RoyallyApproved/Sharp/
  Slither/SlumberingEssence/SoulsPower/Sown/Spiral/Steady/Swift/TezcatarasEmber/Vigorous）已逐个核对：
  只用 `Card.Owner`（打出时必非空）、`Card.Pile`（Slither，抽到时必有）、`PlayerCombatState`（Imbued，战斗中必非空），
  或纯数值钩子，不会空引用。
- 以后再往随机池里加附魔：先看它的 `OnPlay` / `AfterCardPlayed` 有没有直接解引用
  `cardPlay.Target`、`Card.DeckVersion.Enchantment`、`Card.CombatState`、`Card.Pile` 这类可能为 null 的东西。
- **区分「战斗内临时附魔」与「永久附魔」**（修假会先清临时附魔、再重摇）：本体 `Card.DeckVersion` 上没有同类型附魔 ⇒ 临时；
  本体上有 ⇒ 永久（尘封古籍/事件给的），不要动。战斗中生成的牌（`DeckVersion == null`）身上的附魔一律算临时。
- ⚠ **`CardCmd.ClearEnchantment` 只置空附魔，不还原 `OnEnchant` 改过的关键字**（官方实现 = `Enchantment.ClearInternal()` + `Enchantment = null`）。
  池子里会动关键字的是 `Steady`（加【保留】）与 `SoulsPower`（删【消耗】），清理后要按"本体/模型原本有没有这个关键字"手工对齐
  （见 `Cards/lihuowang2XiuJia.cs` 的 `RestoreKeywordsClearedBy` / `BaseHasKeyword`）；以后新增会改关键字的附魔同样要处理。

## 模组约定：新增遗物（`lihuowang2/lihuowang2Code/Relics/`）

1. **注册**：`[RegisterRelic(typeof(lihuowang2RelicPool))]` + `ModRelicTemplate`（`lihuowang2RelicPool` 自动收录，不需要手动登记）；
   稀有度 `RelicRarity`（Rare / Uncommon / Common / Boss / Shop / Event / Ancient）。
2. **图标**：三个路径都写 `$"{Entry.ResPath}/images/relics/{GetType().Name}.png"`（小图/轮廓/大图同一张），
   所以**类名 = 图片名**（`lihuowang2Relic_XiuMuRuYi.png`）；缺图时引擎按原版规则回落占位图。
   新增 PNG 后要用 Godot 打开一次工程生成 `.import`，否则导出 PCK 时不会被导入。
3. **本地化**：键 = `LIHUOWANG2_RELIC_` + 类名 SCREAMING_SNAKE，`zhs/relics.json` 与 `eng/relics.json` 各写
   `title` / `description` / `flavor`（遗物多一条 flavor）。
4. **回合类效果**：用 `AfterPlayerTurnStart(choiceContext, player)`（或 `AfterPlayerTurnStartEarly` / `AfterPlayerTurnStartLate`）
   + `Owner.PlayerCombatState.TurnNumber` 判回合（引擎在该钩子前已把 TurnNumber 指到当前回合）。
   ⚠ **必须判 `player == Owner`**：`Hook.PlayerTurnStart` 会把"每个玩家的回合开始"通知给场上所有遗物，
   不筛就会替队友触发。战斗内一次性效果要自己用 bool 标记 + `BeforeCombatStart` 里重置。
5. **随机目标**走引擎的确定性随机流：`Owner.RunState.Rng.CombatTargets.NextItem(Owner.Creature.CombatState!.HittableEnemies)`
   （联机两端一致；`CombatTargets` 就是官方随机选目标用的流）。参考 `Relics/lihuowang2Relic_XiuMuRuYi.cs`（朽木如意）。

## 模组约定：先祖（Ancient）映射 —— 古老牙齿 / 欧洛巴斯之触 / 尘封古籍（**踩过坑**）

**初始卡/初始遗物的"先祖版本"必须显式注册映射**；不注册时引擎会走原版回退，
把玩家的东西换成**原版的**先祖内容（卡为官方先祖卡，遗物为官方先祖遗物）。

| 获得途径 | 注册方式 | 标在哪 |
|---|---|---|
| 古老牙齿 `ArchaicTooth`（初始卡 → 先祖卡） | `[RegisterArchaicToothTranscendence(typeof(先祖卡))]` | **初始卡**类上 |
| 欧洛巴斯之触 `TouchOfOrobas`（初始遗物 → 先祖遗物） | `[RegisterTouchOfOrobasRefinement(typeof(先祖遗物))]` | **初始遗物**类上 |
| 尘封古籍 `DustyTome`（先古卡候选） | `[RegisterDustyTomeCard(typeof(角色))]` | 先祖卡上（不登记会让候选池为空 → 进该事件 NullReferenceException 卡住） |

- ⚠ 实测坑（2026-10-03）：**没注册 `TouchOfOrobas` 映射时，欧洛巴斯之触会把初始遗物「心素」直接换成原版的先祖遗物（头环）**，
  而不是模组自己的先祖遗物。加上 `[RegisterTouchOfOrobasRefinement(typeof(lihuowang2Relic_YijiXinsu))]` 后正常。
- ⚠ 实测坑（2026-12-24）：**初始卡带「永恒」附魔（如官方 `TezcatarasEmber` 会给卡加 `CardKeyword.Eternal`）时，`CardModel.IsRemovable` 为 false → `IsTransformable` 为 false → `ArchaicTooth.AfterObtained` 调 `CardCmd.Transform` 直接抛异常，黑太岁无法超越成岁岁公主**；此外附魔若对先古卡不满足 `CanEnchant`，RitsuLib 复制附魔时 `CardCmd.Enchant` 也会抛。
  已在 `Patches/ArchaicToothEnchantedHeitaisuiPatch.cs` 里给 `ArchaicTooth.AfterObtained` / `SetupForPlayer` 打前缀：针对本模组初始卡先摘掉 `Eternal`、再清掉不兼容的附魔，保证超越完成（兼容的附魔仍由 RitsuLib 带过去）。
- 先祖稀有度不进普通掉落池：卡 `CardRarity.Ancient`、遗物 `RelicRarity.Ancient`；
  先祖遗物的 `MerchantCost` 是 `999999999`（商店按 Common/Rare/Shop 取，所以也不会进商店）。
- 参考：`Cards/Lihuowang2Heitaisui.cs`（黑太岁 → 岁岁公主）、`Relics/lihuowang2Relic_Xinsu.cs`（心素 → 一炁·心素）。

## 备忘：改官方（vanilla）行为要用补丁（**当前未启用**，相关代码已按需求回退）

**只要需求涉及"官方卡/官方模型的既有字段"，就必须打补丁** —— 模组自己的类改不了它们。
（曾经用 6 个补丁把官方 `Burn`（灼烧）在「怜悯」生效期间改成"可指定自己/随从/队友并给目标回血"，
后按需求回退：补丁文件已删除、`HuoWoPower` 回到"打出回自己 3 血"、文案也改回原版。
下面是当时的做法与踩到的坑，需要重做时照这个来。）

1. **写法（走 RitsuLib，不手写 Harmony 样板）**：
   - 补丁类实现 `STS2RitsuLib.Patching.Models.IPatchMethod`：`PatchId` / `Description` / `IsCritical` + `GetTargets()`；
     彼此**有依赖**的补丁组（少一个会留下坏状态）标 `IsCritical = true` → 任一处失败会**整体回滚**；
     彼此独立的可选补丁标 `false`。只要不用 `ApplyRequiredPatcher`，失败就只记日志、**不会禁用整个模组**
     （`PatchAll()` 的返回值只反映"关键补丁是否失败"，全是可选补丁时即使有失败也返回 true，别拿它当成功判据）；
   - 目标用 `STS2RitsuLib.Patching.Models.PatchTarget`（是 `PatchTarget` 这个静态类，不是 `ModPatchTarget`！）：
     `PatchTarget.Getter<CardModel>("TargetType")`、`PatchTarget.Method<CardModel>("IsValidTarget", typeof(Creature))`；
     **重载方法必须给参数类型**（by-ref 参数要 `.MakeByRefType()`），否则解析歧义；
   - 补丁方法名必须是 `Prefix` / `Postfix` / `Transpiler` / `Finalizer`（不用写 Harmony 特性），
     参数用 Harmony 的魔法名：`__instance`、`ref __result`、原参数名（out/ref 参数要写成 `ref`）；
   - 在 `Entry.Initialize()` 里 `new ModPatcher($"{ModId}.<name>", Logger, "<name>")` →
     `patcher.RegisterPatch<T>()` → `if (!patcher.PatchAll()) Logger.Warn(...)`。
2. **引擎的"友方目标"只面向其他玩家**（想给"自己/随从"回血必须绕）。**共有三道闸，缺一道就"选不中任何单位"**：
  - 闸 1 `CardModel.CanPlay`：`TargetType == AnyAlly && PlayerCreatures.Count(alive) <= 1` → `NoLivingAllies`
    （`PlayerCreatures = Creatures.Where(c => c.IsPlayer)`；**单人**因此打不出任何友方目标牌，
    官方友方牌都是 `MultiplayerConstraint.MultiplayerOnly`）；
  - 闸 2 **目标选择时真正决定"能不能选中"的是 `NTargetManager.AllowedToTargetCreature`**
    （`MegaCrit.Sts2.Core.Nodes.Combat`，**private**）：AnyAlly 分支要求 `creature.IsPlayer`（随从 `IsPlayer == false` → 挡掉）
    且 `!LocalContext.IsMe(creature.Player)`（自己 → 挡掉）。⚠ **只改了 TargetType + CanPlay 会出现"能进选目标模式但谁都不让选"**；
  - 闸 3 控制器/键盘那条路径（`NCardPlay` 子类的 `SingleCreatureTargeting`）另有一份候选列表
    `PlayerCreatures.Where(c => c.IsHittable && c != owner)`，列表为空会直接 `CancelPlayCard()`。
  - 好消息：`CardModel.IsValidTarget` 的 AnyAlly 分支只是 `target.Side == Owner.Creature.Side` → **同侧即可**；
    `NTargetManager.AllowedToTargetCreature` 可以整体接管（PatchTarget 能解析 private），所以"自己/随从/队友"都能合法选中。
  - 当时的 6 刀（全标 `IsCritical = true` 保证全有或全无）：
    ① `CardModel.TargetType`（None → AnyAlly）② `CardModel.CanPlay`（清 `NoLivingAllies` + `__result = true`）
    ③ `CardModel.IsValidTarget`（允许"无目标"，保住自动打出/直接点击）
    ④ `NTargetManager.StartTargeting(TargetType, Control, ...)`（记住"正在为哪张牌选目标"：
    `(control as NCard)?.Model`，因为过滤函数拿不到卡牌）
    ⑤ `NTargetManager.FinishTargeting(bool)`（清掉记录）⑥ `NTargetManager.AllowedToTargetCreature(Creature)`
    （Prefix 里 `__result = 同侧 && IsAlive; return false;` 跳过原逻辑，仅对 ④ 记下的牌生效）。
3. **被补丁影响的牌要同步改文案**（中英各 `description` + `smartDescription`）：例如当时改的是
   `powers.json` 的「怜悯」与 `cards.json` 的「火袄真经」；**回退时同样要改回官方措辞**。

## 备忘：依赖版本必须跟游戏版本同步（**0.113.0 踩过**）

RitsuLib / MinionLib **都是按游戏版本分支编译的**，游戏升级后必须同步升 NuGet 包与 manifest，
否则会出现"特效、事件莫名其妙坏了"这类**运行期**问题（编译照样能过，因为符号都在）。

1. **查包对应哪个游戏版本**：包里 `contentFiles/any/any/mod_manifest.json` 的 `min_game_version` 就是目标版本。
   实测对照：RitsuLib `0.5.17`→`0.111.0`、`0.6.10`→多版本包（`compat/0.107.1|0.109.0|0.110.0|0.111.0`）、
   `0.6.13`→`0.113.0`、`0.6.23`→`0.114.0`；MinionLib `0.6.3`→`0.110.1`、`0.7.0`→`0.113.0`、`0.7.1`→`0.114.0`。
   查最新版：`https://api.nuget.org/v3-flatcontainer/<包id小写>/index.json`，再下 `.nupkg` 解开看上面那个 json。
2. **要同步改三处**：`.csproj` 的 `PackageReference` 版本、`lihuowang2.json` 的
   `dependencies[STS2-RitsuLib].version`（构建 target 会自动同步）与 `MinionLib.min_version`（要手改）、
   以及 `min_game_version`。
3. **RitsuLib 0.6.x 起是 loader + 变体结构**：`mods/STS2-RitsuLib/{STS2-RitsuLib.dll(loader), compat/<游戏版本>/, shared/, assets.zip}`。
   构建 target 会先 `RemoveDir compat/shared/assets` 再重装，**别手工只拷根 DLL**（缺 `compat/<版本>` 或
   `assets.zip` 会导致特效/图标/多语言缺失）。本地 `mods/` 版本优先于 Steam Workshop 版本（ID 相同时版本高者胜）。
4. **先看日志再猜**：`%APPDATA%\SlayTheSpire2\logs\godot.log` 是**最新一次**运行（带时间戳的 `.log` 是上一次的归档，别看错）。
   重点看 `Release Version:` / `Host Version:` / `RitsuLib Version: x [compat branch: y]`（y 必须等于游戏版本）、
   各 `Patcher - * Patch application complete: ... failed`、`[AutoRegister] Processed assembly 'lihuowang2': N succeeded, M failed`。
5. **别把别人的 mod 故障当成自己的**：`BaseLib` v3.4.7/v3.4.8 引用了 STS2 0.113.0 已删除的
   `MegaCrit.Sts2.Core.Models.SingletonModel`（0.113 的 `sts2.dll` 里搜不到该类型名，改成了 `RunModel`），
   整包 `TypeLoadException` → 依赖它的 mod（QuickRestart 等）全挂；本模组不依赖 BaseLib，manifest 里也没写。
6. ⚠ **RitsuLib `0.6.13` 有联机托管动作回归，绝不能再用**（Issue #126，`0.6.14` 修复，`0.6.23` 已包含）：
   `RitsuLibManagedNetActions` 走的 `SendMessage<ManagedNetActionCarrier>` 补丁在 JIT 分层编译内联后不再命中，联机玩几百条动作后
   请求会抛 `KeyNotFoundException: 'STS2-RitsuLib.Runtime.ManagedNetActionCarrier'` 静默失败；**单人不受影响**（不序列化动作），
   表现为"右键遗物/右键能力联机用不了、重启游戏短暂恢复"。所以 RitsuLib 版本必须 ≥ `0.6.14`（当前 `0.6.23`）。
   RitsuLib 的 `affects_gameplay = false`，游戏联机握手只校验它的 ID 不校验版本，两端版本不一致不会拦连接，只会让 sidecar 能力同步静默失效。

## 备忘：回合制的"结算型能力"必须用 `AfterSideTurnStart`，不能用 `BeforeSideTurnStart`（**踩过坑**）

「在某个侧回合开始时结算并造成伤害」的能力（中毒、点燃这类 DoT），**必须挂 `AfterSideTurnStart`**：

```csharp
public override async Task AfterSideTurnStart(CombatSide side, IReadOnlyList<Creature> participants,
    ICombatState combatState)
{
    if (!participants.Contains(Owner) || Owner.IsDead) return;   // 只处理"自己那一侧"开始
    ...
    if (Owner.IsAlive) await PowerCmd.Remove(this);
    else await Cmd.CustomScaledWait(0.1f, 0.25f);                // 被烧死：留死亡结算时间
}
```

- **崩点**：用 `BeforeSideTurnStart` 时引擎还没走完死亡结算，该能力在"回合真正开始之前"把单位打死，
  敌方回合的行动队列就卡住不推进（实测：点燃烧死一只敌人，同侧另一只怪还挂着攻击意图，
  战斗就停在那里不动）。官方 `PoisonPower`（中毒）也是用 `AfterSideTurnStart` 结算。
- 结算致死时**额外等一小段死亡动画**（`Cmd.CustomScaledWait(0.1f, 0.25f)`，官方中毒同款），
  否则同侧其它敌人的行动会卡在那一帧。
- 该钩子会通知场上所有能力，**必须用 `participants.Contains(Owner)` 筛"自己的侧"**，
  否则敌人回合也会替玩家结算一次。
- 参考：`Powers/DianranPower.cs`（点燃）。
