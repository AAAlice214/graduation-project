// File: Assets/_Project/Editor/DemoValidator.cs
// 场景与预制体引用完整性检查。防止"点 Play 就 NullReference"。
// 用法（GUI）：菜单 Tools/BrotatoLike/3. 检查 M1 demo 完整性
// 用法（CLI）：-executeMethod BrotatoLike.EditorTools.DemoValidator.Validate
#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using BrotatoLike.Combat;
using BrotatoLike.Core;
using BrotatoLike.Data;
using BrotatoLike.Player;
using BrotatoLike.UI;

namespace BrotatoLike.EditorTools
{
    public static class DemoValidator
    {
        const string SCENE_PATH = "Assets/_Project/Scenes/M1_Demo.unity";
        const string DATA_DIR = "Assets/_Project/ScriptableObjects";
        const string PREFAB_DIR = "Assets/_Project/Prefabs";

        static readonly List<string> _errors = new();
        static readonly List<string> _warns = new();

        [MenuItem("Tools/BrotatoLike/3. 检查 M1 demo 完整性")]
        public static void Validate()
        {
            _errors.Clear();
            _warns.Clear();

            CheckDataAssets();
            CheckFxLibrary();
            CheckItems();
            CheckPlayerPrefab();
            CheckSummonSystem();
            CheckEnemyPrefab();
            CheckBossPrefab();
            CheckXpGemPrefab();
            CheckScene();

            foreach (var w in _warns) Debug.LogWarning($"[Validate] ⚠️ {w}");
            foreach (var e in _errors) Debug.LogError($"[Validate] ❌ {e}");

            if (_errors.Count == 0)
                Debug.Log($"[Validate] ✅ 全部通过（{_warns.Count} 个警告）。可以按 Play。");
            else
                Debug.LogError($"[Validate] 共 {_errors.Count} 处错误，{_warns.Count} 个警告。");

            if (_errors.Count > 0 && Application.isBatchMode) EditorApplication.Exit(1);
        }

        static void CheckDataAssets()
        {
            // ---- 波次：最容易漏、且漏了只是"不刷怪"，不报错 ----
            int waveCount = 0;
            int rangedSpawnTotal = 0;   // 全流程一共刷多少只远程怪（为 0 = 远程系统白做了）
            foreach (var guid in AssetDatabase.FindAssets("t:WaveData", new[] { DATA_DIR }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var wave = AssetDatabase.LoadAssetAtPath<WaveData>(path);
                if (wave == null) continue;
                waveCount++;
                if (wave.spawns == null || wave.spawns.Count == 0)
                    _errors.Add($"{System.IO.Path.GetFileName(path)} 没有 spawns（该波不刷怪）");
                else
                {
                    int total = 0;
                    foreach (var entry in wave.spawns)
                    {
                        if (entry == null || entry.enemy == null) { _errors.Add($"{System.IO.Path.GetFileName(path)} 有空的 enemy 引用"); continue; }
                        total += entry.count;
                        if (entry.enemy.behavior == EnemyBehavior.Ranged) rangedSpawnTotal += entry.count;
                    }
                    if (total <= 0) _errors.Add($"{System.IO.Path.GetFileName(path)} 总刷怪数为 0");
                }
                if (wave.duration <= 0f) _errors.Add($"{System.IO.Path.GetFileName(path)} duration<=0");
            }
            if (waveCount == 0) _errors.Add("没有任何 WaveData（WaveManager.waves 会是空的，Play 后不刷怪）");
            if (waveCount > 0 && rangedSpawnTotal == 0)
                _warns.Add("20 波里没有一只远程敌人（萨满不会出现，玩家没有\"必须换位\"的理由）");

            // 4 角色
            foreach (var id in Enum.GetValues(typeof(CharacterId)))
            {
                var c = Load<CharacterData>($"{DATA_DIR}/Char_{id}.asset");
                if (c == null) { _errors.Add($"缺少 Char_{id}.asset"); continue; }
                if (c.maxHp <= 0) _errors.Add($"{c.displayName}: maxHp={c.maxHp}");
                if (c.moveSpeed <= 0.1f) _errors.Add($"{c.displayName}: moveSpeed={c.moveSpeed}");
                if (c.startingWeapon == null) _errors.Add($"{c.displayName}: startingWeapon 为空");
                if (c.portrait == null) _warns.Add($"{c.displayName}: portrait 为空（不影响运行）");
                // 【12-17】受击/死亡音（漏了就是角色挨打/阵亡静音，不报错但体验像 bug）
                if (c.hurtSfx == null) _warns.Add($"{c.displayName}: hurtSfx 为空（受击静音，重跑菜单 2）");
                if (c.deathSfx == null) _warns.Add($"{c.displayName}: deathSfx 为空（死亡静音，重跑菜单 2）");
            }

            // 4 武器
            foreach (var name in new[] { "Wpn_Sword", "Wpn_Bow", "Wpn_Staff", "Wpn_NecroStaff" })
            {
                var w = Load<WeaponData>($"{DATA_DIR}/{name}.asset");
                if (w == null) { _errors.Add($"缺少 {name}.asset"); continue; }
                if (w.attackSpeed <= 0.01f) _errors.Add($"{w.weaponName}: attackSpeed={w.attackSpeed}（会除零）");
                if (w.damage <= 0f) _errors.Add($"{w.weaponName}: damage={w.damage}");
                if (w.range <= 0f) _errors.Add($"{w.weaponName}: range={w.range}");
                if (w.hitCount < 1) _errors.Add($"{w.weaponName}: hitCount={w.hitCount}");
                if (w.icon == null) _warns.Add($"{w.weaponName}: icon 为空");

                // 【12-17】音效接线：任何一项为空都是"某个动作静音"，不报错但听着像 bug。
                // 投射物武器必须有落点音：explodeSfx（范围爆炸）或 hitSfx（单体命中）二选一。
                if (w.fireSfx == null) _warns.Add($"{w.weaponName}: fireSfx 为空（出手静音，重跑菜单 2）");
                if (w.hitSfx == null && w.explodeSfx == null)
                    _warns.Add($"{w.weaponName}: hitSfx 与 explodeSfx 都为空（命中静音）");
                if (w.hitShape == HitShape.Projectile && w.type == WeaponType.Staff && w.explodeSfx == null)
                    _warns.Add($"{w.weaponName}: 法师是范围爆炸但 explodeSfx 为空（爆炸会错播 hitSfx）");
                if (w.hitShape == HitShape.Projectile && w.type == WeaponType.NecroStaff && w.explodeSfx != null)
                    _warns.Add($"{w.weaponName}: 死灵是单体弹，explodeSfx 不应有值（会放出范围爆炸尾音）");
                if (w.fireSfx != null && w.fireSfx2 != null && w.fireSfx2 == w.fireSfx)
                    _warns.Add($"{w.weaponName}: fireSfx2 与 fireSfx 是同一个文件（两层完全同响 = 只加音量不加质感）");

                if (w.slashFx == null) _warns.Add($"{w.weaponName}: slashFx 为空（没有刀光）");
                else
                {
                    for (int i = 0; i < w.slashFx.Length; i++)
                        if (w.slashFx[i] == null) { _warns.Add($"{w.weaponName}: slashFx[{i}] 为空（贴图还没导入完？）"); break; }
                }
            }

            // 敌人（含两个 Boss 与召唤/分裂产物；slimeSmall / tinyZombie 不进波次表但被引用）
            foreach (var name in new[] { "Enm_Slime", "Enm_Bat", "Enm_Orc", "Enm_Shaman", "Enm_SlimeSmall",
                                          "Enm_Splitter", "Enm_Bomber", "Enm_Ghost", "Enm_EnemyNecro",
                                          "Enm_Heavy", "Enm_TinyZombie", "Enm_OgreChief", "Enm_NecroKing" })
            {
                var e = Load<EnemyData>($"{DATA_DIR}/{name}.asset");
                if (e == null) { _errors.Add($"缺少 {name}.asset"); continue; }
                if (e.hpFactor <= 0f) _errors.Add($"{e.displayName}: hpFactor={e.hpFactor}");
                if (e.sprite == null) _errors.Add($"{e.displayName}: sprite 为空（会看不见）");
                if (e.deathSfx == null) _warns.Add($"{e.displayName}: deathSfx 为空（死亡静音，重跑菜单 2）");
                if (e.hurtSfx == null) _warns.Add($"{e.displayName}: hurtSfx 为空（受击静音，重跑菜单 2）");
                if (e.hurtPitch < 0.3f || e.hurtPitch > 2.5f)
                    _warns.Add($"{e.displayName}: hurtPitch={e.hurtPitch}（超出 0.3~2.5，受击音会变形）");

                // 远程单位的专属参数：漏一个就是"这只怪站着不动/不开火"，但游戏不会报错
                if (e.behavior == EnemyBehavior.Ranged)
                {
                    if (e.projectilePrefab == null)
                        _errors.Add($"{e.displayName}: projectilePrefab 为空（远程单位不会放弹，只会走过来站着）");
                    else if (e.projectilePrefab.GetComponent<BrotatoLike.Enemy.EnemyProjectile>() == null)
                        _errors.Add($"{e.displayName}: projectilePrefab 上没有 EnemyProjectile 组件");
                    if (e.preferredRange <= e.retreatRange)
                        _errors.Add($"{e.displayName}: preferredRange({e.preferredRange}) 必须 > retreatRange({e.retreatRange})，否则它会原地抽搐");
                    if (e.attackCooldown <= 0.05f)
                        _errors.Add($"{e.displayName}: attackCooldown={e.attackCooldown}（会每帧开火）");
                    if (e.attackWindup < 0.2f)
                        _warns.Add($"{e.displayName}: 开火前摇只有 {e.attackWindup}s（玩家来不及看到紫色预警）");
                    if (e.projectileDamage <= 0f)
                        _warns.Add($"{e.displayName}: projectileDamage=0（弹打在身上不掉血）");
                }

                // 召唤师：没有召唤物数据就是一只会站着的普通怪
                if (e.behavior == EnemyBehavior.Summoner)
                {
                    if (e.summons == null)
                        _errors.Add($"{e.displayName}: summons 为空（召唤师召不出任何东西）");
                    if (e.summonCooldown < 1f)
                        _warns.Add($"{e.displayName}: summonCooldown={e.summonCooldown}s（召得太勤，屏幕会塞满）");
                    if (e.summonCap < 1 || e.summonCap > 15)
                        _warns.Add($"{e.displayName}: summonCap={e.summonCap}（建议 1~15）");
                }

                // 分裂怪：splitInto 必须指向另一个数据，且不能自引用（否则无限分裂）
                if (e.behavior == EnemyBehavior.Splitter)
                {
                    if (e.splitInto == null || e.splitCount < 1)
                        _errors.Add($"{e.displayName}: splitInto/splitCount 为空（分裂怪死后什么都不发生）");
                    else if (e.splitInto == e)
                        _errors.Add($"{e.displayName}: splitInto 指向自己（无限分裂，帧率直接爆炸）");
                    else if (e.splitInto.splitInto != null && e.splitInto.splitInto.splitInto != null)
                        _errors.Add($"{e.displayName}: 分裂链超过 2 层（孙怪又分裂 → 数量指数增长）");
                }

                // 自爆虫：引信太短 = 没有反应窗口，等于碰瓷
                if (e.behavior == EnemyBehavior.Exploder)
                {
                    if (e.fuseTime < 0.25f)
                        _warns.Add($"{e.displayName}: 引信只有 {e.fuseTime}s（玩家来不及反应，建议 ≥0.35）");
                    if (e.explodeDamage <= 0f)
                        _errors.Add($"{e.displayName}: explodeDamage={e.explodeDamage}（炸了不掉血）");
                    if (e.explodeRange >= e.explodeRadius)
                        _warns.Add($"{e.displayName}: 引爆距离({e.explodeRange}) ≥ 爆炸半径({e.explodeRadius})，引信永远白点");
                }
            }

            var boss = Load<EnemyData>($"{DATA_DIR}/Enm_NecroKing.asset");
            if (boss != null)
            {
                if (boss.behavior != EnemyBehavior.Boss)
                    _errors.Add($"死灵王 behavior={boss.behavior}（应为 Boss，否则不会放技能）");
                if (!boss.isBoss) _warns.Add("死灵王 isBoss=false（HUD 靠 BossController 显示血条，不影响但语义不对）");
                if (boss.knockbackResistance < 0.5f)
                    _warns.Add($"死灵王 击退抗性只有 {boss.knockbackResistance}（会被推着走，技能循环立不住）");
            }

            // 第 20 波必须是 Boss 波
            var w20 = Load<WaveData>($"{DATA_DIR}/Wave_20.asset");
            if (w20 != null)
            {
                bool hasBoss = false;
                if (w20.spawns != null)
                    foreach (var entry in w20.spawns)
                        if (entry != null && entry.enemy != null && entry.enemy.behavior == EnemyBehavior.Boss) hasBoss = true;
                if (!hasBoss) _errors.Add("Wave_20 里没有 Boss（最后一波必须有死灵王，否则没有「通关」这件事）");
            }

            // 【12-04】第 10 波也必须是 Boss 波（食人魔首领 = 中期高潮）
            var w10 = Load<WaveData>($"{DATA_DIR}/Wave_10.asset");
            if (w10 != null)
            {
                bool hasBoss = false;
                if (w10.spawns != null)
                    foreach (var entry in w10.spawns)
                        if (entry != null && entry.enemy != null && entry.enemy.behavior == EnemyBehavior.Boss) hasBoss = true;
                if (!hasBoss) _errors.Add("Wave_10 里没有 Boss（中期高潮缺失：食人魔首领没进波次表）");
            }

            // 食人魔的 prefab 覆盖必须指向 Boss_Ogre.prefab
            var ogre = Load<EnemyData>($"{DATA_DIR}/Enm_OgreChief.asset");
            if (ogre != null && ogre.bossPrefabOverride == null)
                _errors.Add("Enm_OgreChief.bossPrefabOverride 为空（W10 会刷成普通杂兵，不会放技能）");

            var s = Load<SummonData>($"{DATA_DIR}/Sum_Skeleton.asset");
            if (s == null) _warns.Add("Sum_Skeleton 缺失（死灵法师暂不能召唤）");

            // Boss_Ogre.prefab：食人魔首领的载体（与死灵王同组件不同参数）
            var ogreGo = Load<GameObject>($"{PREFAB_DIR}/Boss_Ogre.prefab");
            if (ogreGo == null) _errors.Add("Boss_Ogre.prefab 不存在（W10 不会刷食人魔首领）");
            else
            {
                var ogreBc = ogreGo.GetComponent<BrotatoLike.Enemy.BossController>();
                if (ogreBc == null) _errors.Add("Boss_Ogre 缺 BossController（不会移动不会放技能）");
                else
                {
                    if (!ogreBc.sweepEnabled)
                        _errors.Add("Boss_Ogre.sweepEnabled=false（食人魔没有近身技，只剩冲锋）");
                    if (ogreBc.orbPrefab != null)
                        _warns.Add("Boss_Ogre 配了 orbPrefab（它是纯近战 Boss，弹幕会和设计意图打架）");
                }
            }
        }

        /// <summary>
        /// 特效帧库：缺了不会报错，只是"打了没反馈"，所以必须靠校验器喊出来。
        /// 注意用 AssetDatabase 而不是 Resources.Load —— 校验器跑在编辑器里，不需要走 Resources。
        /// </summary>
        static void CheckFxLibrary()
        {
            const string path = "Assets/_Project/Resources/FxLibrary.asset";
            var lib = AssetDatabase.LoadAssetAtPath<BrotatoLike.Combat.FxLibrary>(path);
            if (lib == null)
            {
                _warns.Add("没有 Resources/FxLibrary.asset（受击/死亡特效全部不显示，跑菜单 2 生成）");
                return;
            }

            void Check(string label, Sprite[] arr, int expect)
            {
                if (arr == null || arr.Length == 0) { _warns.Add($"FxLibrary.{label} 为空"); return; }
                if (arr.Length != expect) _warns.Add($"FxLibrary.{label} 有 {arr.Length} 帧（预期 {expect}）");
                for (int i = 0; i < arr.Length; i++)
                    if (arr[i] == null) { _warns.Add($"FxLibrary.{label}[{i}] 为空（贴图没导入完？）"); break; }
            }

            Check("hitSpark", lib.hitSpark, 5);
            Check("deathBurst", lib.deathBurst, 9);
            Check("deathSmoke", lib.deathSmoke, 6);
            Check("playerDeathBurst", lib.playerDeathBurst, 9);
        }

        /// <summary>
        /// 道具池：漏了不会报错，只会让三选一永远弹"金币袋"，很难发现。
        /// </summary>
        static void CheckItems()
        {
            const string dir = DATA_DIR + "/Items";
            if (!AssetDatabase.IsValidFolder(dir))
            {
                _errors.Add("没有 ScriptableObjects/Items 目录（三选一永远走金币兜底）");
                return;
            }

            var guids = AssetDatabase.FindAssets("t:ItemData", new[] { dir });
            if (guids.Length == 0) { _errors.Add("Items 目录里没有 ItemData"); return; }
            // 24 件 / 约 60 个叠层：升级一局吃掉约 26 个，剩下的才够商店卖到 W15 之后。
            // 少于 20 件时商店中期就会开始"暂无货品"（这是 11-28 补道具的直接原因）。
            if (guids.Length < 20)
                _warns.Add($"道具只有 {guids.Length} 件（M1 目标 24 件）——商店中期会出现\"暂无货品\"");
            else if (guids.Length < 24)
                _warns.Add($"道具 {guids.Length} 件，距 M1 目标 24 件还差 {24 - guids.Length} 件");

            foreach (var guid in guids)
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var it = AssetDatabase.LoadAssetAtPath<ItemData>(path);
                if (it == null) continue;

                string file = System.IO.Path.GetFileName(path);
                if (it.modifiers == null || it.modifiers.Length == 0)
                    _errors.Add($"{file}: modifiers 为空（拿了也不生效）");
                if (it.icon == null) _warns.Add($"{file}: icon 为空（卡上没图）");
                if (it.maxStack < 1) _errors.Add($"{file}: maxStack={it.maxStack}");
                if (string.IsNullOrWhiteSpace(it.description)) _warns.Add($"{file}: description 为空（卡是空的）");
            }
        }

        static void CheckPlayerPrefab()
        {
            // 【11-28】4 个角色各一份 Prefab（选角色时实例化对应那份）
            foreach (var id in new[] { "Knight", "Ranger", "Mage", "Necromancer" })
                CheckOnePlayerPrefab($"{PREFAB_DIR}/Player_{id}.prefab", id);
        }

        static void CheckOnePlayerPrefab(string path, string label)
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (go == null) { _errors.Add($"{path} 不存在（{label} 没有预制体，选角色会空）"); return; }

            if (go.GetComponent<PlayerController>() == null) _errors.Add("Player 缺 PlayerController");
            if (go.GetComponent<Rigidbody2D>() == null) _errors.Add("Player 缺 Rigidbody2D（MovePosition 需要）");
            if (go.GetComponent<HealthComponent>() == null) _errors.Add("Player 缺 HealthComponent");
            if (go.GetComponent<CircleCollider2D>() == null) _errors.Add("Player 缺 Collider2D（敌人 trigger 打不到）");
            if (go.GetComponent<SpriteRenderer>()?.sprite == null) _errors.Add("Player SpriteRenderer 无图");

            var pc = go.GetComponent<PlayerController>();
            if (pc != null)
            {
                if (pc.character == null) _errors.Add("Player.character 为空（运行必 NRE）");
                if (pc.weapon == null) _warns.Add("Player.weapon 为空（不会攻击）");
            }

            var wb = go.GetComponentInChildren<WeaponBase>();
            if (wb == null) _errors.Add("Player 子物体没有 WeaponBase");
            else if (wb.data == null) _errors.Add("WeaponBase.data 为空（不会攻击）");

            var ri = go.GetComponentInChildren<RangeIndicator>();
            if (ri == null) _warns.Add("Player 没有 RangeIndicator（看不到攻击范围，跑菜单 2 重新生成 Prefab）");
            else if (ri.weapon == null) _warns.Add("RangeIndicator.weapon 未赋值（范围不会显示）");

            var rb = go.GetComponent<Rigidbody2D>();
            if (rb != null && rb.bodyType != RigidbodyType2D.Kinematic)
                _warns.Add($"Player Rigidbody2D.bodyType={rb.bodyType}，MovePosition 建议 Kinematic");
        }

        static void CheckBossPrefab()
        {
            var path = $"{PREFAB_DIR}/Boss.prefab";
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (go == null) { _errors.Add($"{path} 不存在（第 20 波不会刷 Boss）"); return; }

            var en = go.GetComponent<BrotatoLike.Enemy.Enemy>();
            if (en == null) _errors.Add("Boss 缺 Enemy 组件（没有 HP/掉落）");
            var bc = go.GetComponent<BrotatoLike.Enemy.BossController>();
            if (bc == null) { _errors.Add("Boss 缺 BossController（不会移动、不会放技能）"); return; }

            if (bc.self == null) _errors.Add("BossController.self 未赋值");
            if (bc.minionPrefab == null) _warns.Add("BossController.minionPrefab 未赋值（Boss 不会召唤）");
            if (bc.minionData == null) _warns.Add("BossController.minionData 未赋值（召唤出来的小怪没有数据）");
            if (bc.orbPrefab == null)
                _warns.Add("BossController.orbPrefab 未赋值（Boss 只有冲锋，玩家躲远了它就一直冲空）");
            else if (bc.orbPrefab.GetComponent<BrotatoLike.Enemy.EnemyProjectile>() == null)
                _errors.Add("BossController.orbPrefab 上没有 EnemyProjectile 组件（弹幕不会造成伤害）");
            if (bc.windupTime < 0.3f)
                _warns.Add($"Boss 冲锋前摇只有 {bc.windupTime}s（玩家来不及躲，会变成“必中”掉血）");
            if (go.GetComponent<Rigidbody2D>() == null) _errors.Add("Boss 缺 Rigidbody2D（无法移动）");
        }

        /// <summary>
        /// 死灵召唤链：数据 → 角色引用 → 玩家 prefab 上的系统 → 召唤物 prefab。
        /// 断任何一环都表现为"召唤不出来"，但游戏不会报错 —— 必须靠校验器喊。
        /// </summary>
        static void CheckSummonSystem()
        {
            var data = Load<SummonData>($"{DATA_DIR}/Sum_Skeleton.asset");
            if (data == null) { _errors.Add("缺少 Sum_Skeleton.asset（死灵法师不能召唤）"); }
            else
            {
                if (data.maxCount < 1) _errors.Add("Sum_Skeleton.maxCount < 1（永远召不出东西）");
                if (data.damage <= 0f) _errors.Add("Sum_Skeleton.damage=0（骷髅咬了不掉血）");
                if (data.summonSfx == null) _warns.Add("Sum_Skeleton.summonSfx 为空（召唤静音，重跑菜单 2）");
                if (data.dismissSfx == null) _warns.Add("Sum_Skeleton.dismissSfx 为空（骷髅消散静音）");
                if (data.lifetime < 2f) _warns.Add($"Sum_Skeleton.lifetime={data.lifetime}s（太短，召唤完立刻消失）");
                if (data.attackRange < 0.3f) _warns.Add("Sum_Skeleton.attackRange 过小（骷髅贴不上就永远打不到）");

                // 成长曲线：< 1 会让骷髅**越玩越弱**（后期伤害低于 W1），不报错但极难查
                if (data.damageGrowthPerWave < 1f)
                    _errors.Add($"Sum_Skeleton.damageGrowthPerWave={data.damageGrowthPerWave}（< 1 = 越玩越弱，后期伤害低于 W1）");
                if (data.attackSpeedGrowthPerWave < 1f)
                    _errors.Add($"Sum_Skeleton.attackSpeedGrowthPerWave={data.attackSpeedGrowthPerWave}（< 1 = 后期比 W1 还慢）");
                if (data.maxDamageMultiplier < 1f)
                    _errors.Add("Sum_Skeleton.maxDamageMultiplier < 1（伤害成长被直接截断到 0）");

                // 成长是否跟得上敌人血量：W19 的史莱姆 HP 必须能被"寿命内几口"咬死
                // 这里只做数量级提示，不卡死（数值手感要实测）
                int w19Dmg = data.DamageAt(19);
                float w19Interval = data.AttackIntervalAt(19);
                int w19Bites = Mathf.FloorToInt(data.lifetime / Mathf.Max(0.1f, w19Interval));
                int w19Total = w19Dmg * w19Bites;
                if (w19Total < 30)
                    _warns.Add($"骷髅 W19 总输出约 {w19Total}（{w19Dmg} 伤 × {w19Bites} 口），"
                               + "低于 W19 史莱姆 16 HP 的 2 倍 —— 后期大概率仍是摆设，调 damageGrowthPerWave");
            }

            var prefab = Load<GameObject>($"{PREFAB_DIR}/Summon_Skeleton.prefab");
            if (prefab == null) _errors.Add("Summon_Skeleton.prefab 不存在（召唤系统召不出东西）");
            else
            {
                if (prefab.GetComponent<BrotatoLike.Summon.SummonController>() == null)
                    _errors.Add("Summon_Skeleton 缺 SummonController（召出来不会动）");
                if (prefab.GetComponent<Rigidbody2D>() == null)
                    _errors.Add("Summon_Skeleton 缺 Rigidbody2D（MovePosition 需要）");
                if (prefab.GetComponent<SpriteRenderer>()?.sprite == null)
                    _warns.Add("Summon_Skeleton 没有贴图（看不见骷髅）");
            }

            var necro = Load<CharacterData>($"{DATA_DIR}/Char_Necromancer.asset");
            if (necro != null && necro.startingSummon == null)
                _errors.Add("死灵法师 startingSummon 为空（SummonSystem 不知道该召什么）");

            var playerPrefab = Load<GameObject>($"{PREFAB_DIR}/Player_Necromancer.prefab");
            if (playerPrefab != null)
            {
                var ss = playerPrefab.GetComponent<BrotatoLike.Summon.SummonSystem>();
                if (ss == null) _warns.Add("Player_Necromancer 没有 SummonSystem（重跑菜单 2，死灵不能召唤）");
                else
                {
                    if (ss.data == null) _errors.Add("Player_Necromancer.SummonSystem.data 为空");
                    if (ss.summonPrefab == null) _errors.Add("Player_Necromancer.SummonSystem.summonPrefab 为空");
                    if (ss.soulCost < 1) _errors.Add("SummonSystem.soulCost < 1（每帧都能召）");
                }
            }
        }

        static void CheckEnemyPrefab()
        {
            var path = $"{PREFAB_DIR}/Enemy.prefab";
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (go == null) { _errors.Add($"{path} 不存在"); return; }

            var en = go.GetComponent<BrotatoLike.Enemy.Enemy>();
            if (en == null) { _errors.Add("Enemy 缺 Enemy 组件"); return; }
            if (en.data == null) _errors.Add("Enemy.data 为空（不会移动）");
            if (en.health == null) { _warns.Add("Enemy.health 为空，Awake 会自动补"); }
            if (go.GetComponent<Rigidbody2D>() == null) _errors.Add("Enemy 缺 Rigidbody2D");
            if (go.GetComponent<Collider2D>() == null) _warns.Add("Enemy 缺 Collider2D（M1 接触伤害已改距离判定，不影响）");
            if (go.GetComponent<SpriteRenderer>()?.sprite == null) _errors.Add("Enemy SpriteRenderer 无图");
            if (en.xpGemPrefab == null) _warns.Add("Enemy.xpGemPrefab 未赋值（击杀不掉经验，等级会一直停在 1）");
        }

        static void CheckXpGemPrefab()
        {
            var path = $"{PREFAB_DIR}/XpGem.prefab";
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (go == null) { _errors.Add($"{path} 不存在（击杀不掉经验）"); return; }
            if (go.GetComponent<XpGem>() == null) _errors.Add("XpGem 预制体缺 XpGem 组件");
            if (go.GetComponent<SpriteRenderer>()?.sprite == null) _warns.Add("XpGem 预制体没有贴图（看不见宝石）");
        }

        static void CheckScene()
        {
            if (!System.IO.File.Exists(SCENE_PATH))
            {
                _errors.Add($"{SCENE_PATH} 不存在");
                return;
            }

            var scene = EditorSceneManager.OpenScene(SCENE_PATH, OpenSceneMode.Additive);

            Camera cam = null;
            GameManager gm = null;
            WaveManager wm = null;
            PlayerController pc = null;

            foreach (var root in scene.GetRootGameObjects())
            {
                if (cam == null) cam = root.GetComponentInChildren<Camera>();
                if (gm == null) gm = root.GetComponentInChildren<GameManager>();
                if (wm == null) wm = root.GetComponentInChildren<WaveManager>();
                if (pc == null) pc = root.GetComponentInChildren<PlayerController>();
            }

            if (cam == null) _errors.Add("场景没有 Camera");
            else
            {
                if (!cam.orthographic) _warns.Add("Camera 不是 orthographic（2D 游戏应为 true）");
                else if (Mathf.Abs(cam.orthographicSize - 5.6f) > 0.05f)
                    _warns.Add($"Camera.orthographicSize={cam.orthographicSize}，设计值 5.6");
            }

            // 【11-28】场景里**故意没有** Player 实例：选完角色才由 GameFlow 实例化。
            if (pc != null) _warns.Add("场景里预放了 Player 实例（现在应在选角色后由 GameFlow 生成，预放会多出一个）");
            if (gm == null) _errors.Add("场景没有 GameManager（不会开始波次）");
            else
            {
                if (gm.player == null) _warns.Add("GameManager.player 为空（正常：开局由 GameFlow 赋值）");
                if (gm.waveManager == null) _errors.Add("GameManager.waveManager 未赋值");
            }

            if (wm == null) _errors.Add("场景没有 WaveManager");
            else
            {
                if (wm.player == null) _warns.Add("WaveManager.player 为空（正常：开局由 GameFlow 赋值）");
                if (wm.bossPrefab == null) _errors.Add("WaveManager.bossPrefab 未赋值（第 20 波会刷成普通杂兵）");
                if (wm.enemyPrefab == null) _errors.Add("WaveManager.enemyPrefab 未赋值（不刷怪）");
                if (wm.waves == null || wm.waves.Count == 0)
                    _errors.Add("WaveManager.waves 为空（Play 后只报 warning 不刷怪）");
                else
                {
                    for (int i = 0; i < wm.waves.Count; i++)
                        if (wm.waves[i] == null) _errors.Add($"WaveManager.waves[{i}] 是空引用");
                }
            }

            // 地面 + 相机跟随
            bool hasGround = false;
            bool hasFollow = false;
            foreach (var root in scene.GetRootGameObjects())
            {
                var srs = root.GetComponentsInChildren<SpriteRenderer>();
                foreach (var sr in srs)
                    if (sr.sortingOrder <= -50 && sr.sprite != null) hasGround = true;
                if (root.GetComponent<CameraFollow>() != null) hasFollow = true;
            }
            if (!hasGround) _warns.Add("场景没有地面（sortingOrder <= -50 的 SpriteRenderer），背景会是纯色");
            if (!hasFollow) _warns.Add("相机没有挂 CameraFollow（玩家走远就出画面）");

            // HUD：没有它，波次按时间清场时玩家会以为"怪被 bug 吃了"
            var hud = UnityEngine.Object.FindFirstObjectByType<HudOverlay>(FindObjectsInactive.Include);
            if (hud == null) _warns.Add("场景没有 HUD（看不到波次/倒计时/血量）");
            else
            {
                if (hud.wave == null) _warns.Add("HUD.wave 未赋值（不显示波次）");
                // HUD.player 现在是 GameFlow 在开局时赋值的（场景里故意留空），不校验
                if (hud.uiFont == null) _warns.Add("HUD.uiFont 未赋值（中文会变方块）");
                if (hud.coinIcon == null) _warns.Add("HUD.coinIcon 未赋值（金币条只有数字没有图标）");
            }

            // 三选一：缺了只是"波末不弹卡"，玩家不会知道少了功能
            var choice = UnityEngine.Object.FindFirstObjectByType<ItemChoiceUI>(FindObjectsInactive.Include);
            if (choice == null) _warns.Add("场景没有 ItemChoiceUI（波末不会弹三选一）");
            else
            {
                // choice.player 同理，开局由 GameFlow 赋值
                if (choice.pool == null || choice.pool.Count == 0)
                    _errors.Add("ItemChoiceUI.pool 为空（永远弹金币袋）");
                if (choice.uiFont == null) _warns.Add("ItemChoiceUI.uiFont 未赋值（中文会变方块）");
                if (choice.coinIcon == null) _warns.Add("ItemChoiceUI.coinIcon 未赋值（兜底卡没图）");
            }
            if (wm != null && wm.itemChoice == null) _warns.Add("WaveManager.itemChoice 未赋值（靠 Instance 兜底）");

            // 波末商店（§8）：缺了金币就没有出口，经济系统空转
            var shop = UnityEngine.Object.FindFirstObjectByType<ShopUI>(FindObjectsInactive.Include);
            if (shop == null) _errors.Add("场景没有 ShopUI（波末不会开商店，金币无处可花）");
            else
            {
                if (shop.pool == null || shop.pool.Count == 0)
                    _errors.Add("ShopUI.pool 为空（货架永远空着）");
                if (shop.slotCount < 1) _errors.Add("ShopUI.slotCount 必须 ≥ 1");
                if (shop.priceByRarity == null || shop.priceByRarity.Length == 0)
                    _errors.Add("ShopUI.priceByRarity 为空（所有道具都会按 10 金卖）");
                if (shop.uiFont == null) _warns.Add("ShopUI.uiFont 未赋值（中文会变方块）");
                if (shop.coinIcon == null) _warns.Add("ShopUI.coinIcon 未赋值（右上角金币没图）");
                if (shop.healIcon == null) _warns.Add("ShopUI.healIcon 未赋值（补给按钮没图标）");

                // 定价必须单调不减，否则"稀有比普通便宜"会直接毁掉经济
                if (shop.priceByRarity != null)
                    for (int i = 1; i < shop.priceByRarity.Length; i++)
                        if (shop.priceByRarity[i] < shop.priceByRarity[i - 1])
                        {
                            _errors.Add($"ShopUI.priceByRarity 第 {i} 档比前一档便宜（{shop.priceByRarity[i - 1]} → {shop.priceByRarity[i]}）");
                            break;
                        }
            }
            if (wm != null && wm.shop == null) _warns.Add("WaveManager.shop 未赋值（靠 Instance 兜底）");

            // 流程控制（主菜单/选角色/暂停/结算）：缺了就只能进场景直接打，且死了没法重开
            var flow = UnityEngine.Object.FindFirstObjectByType<GameFlow>(FindObjectsInactive.Include);
            if (flow == null)
                _warns.Add("场景没有 GameFlow（没有主菜单/选角色/结算/重开，跑菜单 2 生成）");
            else
            {
                if (flow.playerPrefabs == null || flow.playerPrefabs.Length != 4)
                    _errors.Add($"GameFlow.playerPrefabs 应为 4 份，实际 {(flow.playerPrefabs?.Length ?? 0)}");
                else
                    for (int i = 0; i < flow.playerPrefabs.Length; i++)
                        if (flow.playerPrefabs[i] == null) _errors.Add($"GameFlow.playerPrefabs[{i}] 为空");

                if (flow.characters == null || flow.characters.Length != 4)
                    _errors.Add($"GameFlow.characters 应为 4 个，实际 {(flow.characters?.Length ?? 0)}");
                if (flow.wave == null) _errors.Add("GameFlow.wave 未赋值（选完角色不会开打）");
                if (flow.gm == null) _errors.Add("GameFlow.gm 未赋值（结算数据全 0）");
                if (flow.hud == null) _warns.Add("GameFlow.hud 未赋值（结算后 HUD 不会隐藏）");
                if (flow.cam == null) _warns.Add("GameFlow.cam 未赋值（开局镜头不会跟随）");
                if (flow.choice == null) _warns.Add("GameFlow.choice 未赋值（三选一拿不到玩家，选了不生效）");
                if (flow.shop == null) _warns.Add("GameFlow.shop 未赋值（商店拿不到玩家，买了不生效）");
                if (flow.uiFont == null) _warns.Add("GameFlow.uiFont 未赋值（菜单中文会变方块）");

                // 与 characters 的顺序必须一一对应，否则会出现"选骑士给你游侠的贴图"
                for (int i = 0; flow.playerPrefabs != null && flow.characters != null
                                && i < flow.playerPrefabs.Length && i < flow.characters.Length; i++)
                {
                    var prefab = flow.playerPrefabs[i];
                    var cd = flow.characters[i];
                    if (prefab == null || cd == null) continue;
                    // 名字不能叫 pc：方法开头已经有一个场景级的 pc 变量（CS0136）
                    var prefabPc = prefab.GetComponent<PlayerController>();
                    if (prefabPc != null && prefabPc.character != cd)
                        _errors.Add($"GameFlow 第 {i} 格错位：Prefab 是 {prefabPc.character?.displayName}，角色数据是 {cd.displayName}");
                }
            }

            // 只关闭，不保存（避免污染用户的场景文件）
            EditorSceneManager.CloseScene(scene, true);
        }

        static T Load<T>(string path) where T : UnityEngine.Object
            => AssetDatabase.LoadAssetAtPath<T>(path);
    }
}
#endif
