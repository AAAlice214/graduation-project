// File: Assets/_Project/Editor/DemoSceneBuilder.cs
// 一键生成 M1 可跑 demo：4 角色 + 4 武器 + 2 敌人 + 1 召唤物 的 SO 实例、
// Player / Enemy 预制体、以及一个能直接按 Play 的场景。
// 数值全部来自《设计总纲 v1.0》§4.1 / §4.2 / §4.3 / §6，不在这里凭空填。
// 用法（GUI）：菜单 Tools/BrotatoLike/2. 生成数据 + Prefab + M1 场景
// 用法（CLI）：-executeMethod BrotatoLike.EditorTools.DemoSceneBuilder.BuildAll
// 注意：本脚本只创建资产，不删除任何已有文件；同名资产会覆盖（CreateAsset 语义），
//       所以重复执行是幂等的，不会产生 Char_Knight 1.asset 这类垃圾。
#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using BrotatoLike.Combat;
using BrotatoLike.Core;
using BrotatoLike.Data;
using BrotatoLike.Player;

namespace BrotatoLike.EditorTools
{
    public static class DemoSceneBuilder
    {
        const string ART = "Assets/_Project/Art/";
        const string DATA_DIR = "Assets/_Project/ScriptableObjects";
        const string PREFAB_DIR = "Assets/_Project/Prefabs";
        const string SCENE_DIR = "Assets/_Project/Scenes";
        const string SCENE_PATH = SCENE_DIR + "/M1_Demo.unity";
        // 武器贴图缩放：剑原图 1.81m，比 1.75m 的骑士还高，缩到 0.6 才是"大剑"该有的比例
        const float WEAPON_VISUAL_SCALE = 0.6f;

        [MenuItem("Tools/BrotatoLike/2. 生成数据 + Prefab + M1 场景")]
        public static void BuildAll()
        {
            bool ok = true;
            try
            {
                EnsureFolder(DATA_DIR);
                EnsureFolder(PREFAB_DIR);
                EnsureFolder(SCENE_DIR);

                // ---------- 1. 数据 ----------
                var weapons = CreateWeapons();

                // 【11-28】敌方弹体：萨满的暗影飞镖（绿，自转）和死灵王的诅咒球（紫，慢转）。
                // 为什么在这里创建而不是在 CreateEnemies 里：它是 Prefab，而 Prefab 依赖 PREFAB_DIR，
                // 且 Boss/萨满两个数据都要引用它 —— 在数据阶段之前建好，两边都能直接赋值。
                var shamanOrb = CreateProjectilePrefab("Proj_ShamanOrb",
                    ART + "08_FX/Projectile/ShurikenMagic.png", new Color(0.78f, 1f, 0.82f),
                    enemy: true, scale: 0.7f, spin: 540f);
                var bossOrb = CreateProjectilePrefab("Proj_BossOrb",
                    ART + "08_FX/Projectile/BigEnergyBall.png", new Color(0.82f, 0.62f, 1f),
                    enemy: true, scale: 0.6f, spin: 90f);

                var chars = CreateCharacters(weapons);
                var enemies = CreateEnemies(shamanOrb);
                var summon = CreateSummon();
                // 【12-06】骷髅预制体：死灵法师的召唤物，挂在玩家身上的 SummonSystem 生成
                var summonPrefab = CreateSummonPrefab(summon);
                // 死灵的起始召唤物必须写在角色数据里 —— SummonSystem 读的就是这个字段，
                // 没有它，玩家 prefab 上的组件不知道该召什么
                chars[3].startingSummon = summon;
                Save(chars[3], $"{DATA_DIR}/Char_Necromancer.asset");
                var waves = CreateWaves(enemies);   // ← 11-26 补：之前漏了，导致 waves 为空不刷怪
                var items = CreateItems();          // ← 11-27 三选一道具池（9 件纯属性道具）
                CreateFxLibrary();                  // 受击/死亡特效帧库（放 Resources，运行时按名加载）

                AssetDatabase.SaveAssets();

                // ---------- 2. 预制体 ----------
                // 【11-28】4 个角色各一份 Player Prefab（贴图/帧动画/起始武器都不同），
                // 选角色 = 实例化对应那份。顺序必须与 chars 一致（GameFlow.playerPrefabs[i] ↔ characters[i]）
                var playerPrefabs = new GameObject[chars.Length];
                for (int i = 0; i < chars.Length; i++)
                    playerPrefabs[i] = CreatePlayerPrefab(chars[i], weapons[i], summonPrefab);
                var gemPrefab = CreateXpGemPrefab();
                var enemyPrefab = CreateEnemyPrefab(enemies[0], gemPrefab);
                // Boss 用独立 prefab：体积、层级、BossController 都不一样；
                // 召唤的小怪直接复用普通 enemyPrefab + 史莱姆数据
                var bossPrefab = CreateEnemyPrefab(enemies[3], gemPrefab,
                    isBoss: true, minionPrefab: enemyPrefab, minionData: enemies[0], orb: bossOrb);

                // 【12-04】第二个 Boss：食人魔首领（近战型：横扫开、弹幕关、冲锋更快）。
                // 死灵王的远程靠 orbPrefab，食人魔的近身靠 sweepEnabled —— 两份 prefab 同一套
                // BossController，技能组合不同。bossPrefabOverride 挂回数据上，WaveManager 零改动。
                var ogrePrefab = CreateEnemyPrefab(enemies[12], gemPrefab,
                    isBoss: true, bossName: "Boss_Ogre", sweep: true,
                    minionPrefab: enemyPrefab, minionData: enemies[0], orb: null);
                enemies[12].bossPrefabOverride = ogrePrefab;
                Save(enemies[12], $"{DATA_DIR}/Enm_OgreChief.asset");

                // ---------- 3. 场景 ----------
                CreateScene(playerPrefabs, chars, enemyPrefab, bossPrefab, waves, items);

                Debug.Log("[Demo] ✅ 数据 + Prefab + 场景 全部生成完成。打开 Assets/_Project/Scenes/M1_Demo.unity 按 Play。");
            }
            catch (Exception e)
            {
                ok = false;
                Debug.LogError($"[Demo] ❌ 失败: {e.GetType().Name}: {e.Message}\n{e.StackTrace}");
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            if (!ok && Application.isBatchMode) EditorApplication.Exit(1);
        }

        // ==================== 数据 ====================

        // 命中特效帧（08_FX 的条带已预切成 32×32/48×48 独立帧；Unity 6 移除 TextureImporter.spritesheet，
        // 运行时没法把一张条带裁成 Sprite，所以切片这一步放在素材侧完成）
        const string FX_SWORD = ART + "08_FX/Slash/Custom_Slash_f";   // 自绘 48×48 白色刀光
        const string FX_CUT = ART + "08_FX/Slash/Cut_f";              // Ninja FX 小斩痕
        const string FX_RING = ART + "08_FX/Slash/Circular_f";        // Ninja FX 环形冲击

        static WeaponData[] CreateWeapons()
        {
            // 投射物预制体：素材是 64×16 的 4 帧条带，已由 slice_strips.py 预切成 16×16 独立帧
            // （Unity 6 不能在导入器里切片，详见设计总纲 §10 的"素材侧预切"）
            var fireball = CreateProjectilePrefab("Proj_Fireball",
                ART + "08_FX/Projectile/Fireball_f0.png", Color.white);
            var deathOrb = CreateProjectilePrefab("Proj_DeathOrb",
                ART + "08_FX/Projectile/EnergyBall_f0.png", new Color(0.85f, 0.7f, 1f));

            // 参数出处：设计总纲 §4.2 武器总表
            // 【11-27 第八次】hitCount 3→4、atkSpeed 1.15→1.30。
            // 依据是实测清场率曲线：W1~W3 100%，W10 只有 48%，而**击杀数始终卡在 28~33/波**。
            // 逐帧算一遍就明白了：命中次数/秒 = hitCount × atkSpeed = 3 × 1.15 = 3.45，
            // 史莱姆 W10 有 11 点血 / 7.4 伤害 = 2 刀，所以击杀上限 = 1.7 只/秒，
            // 实际（要走位、要转身）约 1.1 只/秒 —— 25 秒最多 28 只，和 Console 完全对上。
            // 现在 4 × 1.30 = 5.2 命中/秒 → 2.6 只/秒上限、实际约 1.7 只/秒，
            // W10 能清到 74%，W20 约 80%。改的是"每秒能打几下"，不是"每下多疼"——
            // 后者会让 W1~W5 变得毫无手感（一刀两命），前者只让挥砍更密，割草感更顺。
            var sword = MakeWeapon("Wpn_Sword", WeaponType.Sword, "大剑", HitShape.Cone,
                range: 2.4f, coneAngle: 110f, hitCount: 4, atkSpeed: 1.30f, windup: 0.12f,
                // 【11-27 第九次】击退 2.5 → 1.2。2.5 是按"攻速 1.15、一刀一次"定的；
                // 攻速提到 1.30 之后，同样 2.5 m 的打飞频率高了 13%，再叠冲击锤 1.5²（×2.25）
                // 单刀能推 5.6 m —— 怪被推到场边又走回来，玩家等于永远打不到人，只能看它飞。
                // 1.2 m × 2.25 = 2.7 m 上限，仍然"推得开"，但不再"踢出场"。
                damage: 7.4f, secondary: 0.55f, knockback: 1.2f, projSpeed: 0f,
                sprite: ART + "06_Weapons/Knight/weapon_knight_sword.png",
                fxPrefix: FX_SWORD, fxScale: 0.9f);

            var bow = MakeWeapon("Wpn_Bow", WeaponType.Bow, "长弓", HitShape.LinePiercing,
                range: 9.0f, coneAngle: 0f, hitCount: 2, atkSpeed: 1.50f, windup: 0f,
                damage: 6.2f, secondary: 0.70f, knockback: 0f, projSpeed: 14f,
                sprite: ART + "06_Weapons/Ranger/weapon_bow.png",
                fxPrefix: FX_CUT, fxScale: 0.9f);

            // 【11-28】法杖从"以自身为圆心的圈"改成"朝瞄准方向扔火球，落点爆炸 r1.8"。
            // 原来 HitShape.Circle 让命中查询以玩家为圆心，等于"原地放一圈 AoE"——
            // 那是自爆技能的手感，不是法师。设计总纲 §4.2 写的是"6 m / 爆炸 r1.8 / 弹速 8"，
            // 本来就是一枚飞到 6 m 才炸的弹体。
            var staff = MakeWeapon("Wpn_Staff", WeaponType.Staff, "法杖", HitShape.Projectile,
                range: 6.0f, coneAngle: 0f, hitCount: 8, atkSpeed: 0.70f, windup: 0.30f,
                damage: 9.0f, secondary: 0.50f, knockback: 1.0f, projSpeed: 8f,
                sprite: ART + "06_Weapons/Mage/weapon_green_magic_staff.png",
                fxPrefix: FX_RING, fxScale: 1.8f, projectile: fireball);
            staff.explosionRadius = 1.8f;

            var necro = MakeWeapon("Wpn_NecroStaff", WeaponType.NecroStaff, "腐朽法杖", HitShape.Projectile,
                range: 5.0f, coneAngle: 0f, hitCount: 1, atkSpeed: 1.00f, windup: 0f,
                damage: 3.5f, secondary: 1f, knockback: 0.5f, projSpeed: 9f,
                sprite: ART + "06_Weapons/Necromancer/weapon_red_magic_staff.png",
                fxPrefix: FX_CUT, fxScale: 0.7f, projectile: deathOrb);
            necro.explosionRadius = 0.6f;   // 单体武器：爆炸半径很小，只是"命中有个爆点"

            // 【12-17 音效重做】按"动作 = 复合声"重新配，全部走 Sfx 池（Core/Sfx.cs）。
            // 每次改动前先用 docs/audio_analysis.py 实测候选素材的质心 / 低频占比 / 起音，再决定，
            // 结果记在 docs/07_角色音效方案.md。
            //
            // 大剑：
            //   · 出手 Sword2（0.21s，7183Hz 是挥砍本身）pitch 0.92，vol 0.30
            //   · 命中 Hit1（4246Hz，低频 28%，中段起能量 = "噗"的肉体感）pitch 0.95，vol 0.20
            //     （Hit/Slash 6709Hz / 过零 20289 的金属刮擦已弃用）
            // 长弓【12-17 第四版：用户反馈"游侠发射音盖住了怪物死亡音"】：
            //   旧：Launch 0.90（有效 0.90×391=352）+ Whoosh2 0.55（0.55×1428=785）→ 合成 ≈1137，
            //       而普通死亡音 0.34×Bubble2(2474)=841，且 Whoosh2 是 0.44s 持续中频噪声
            //       （0.5-1.5k 占 52%），在时间上整段盖住 0.43s 的 Bubble2 → 必然听不到死亡音。
            //   今：Launch 0.65（254）+ Whoosh2 0.20（286）→ 合成 ≈382，降到死亡音 841 的 45%，
            //       弓弦瞬态仍清楚，箭风退为点缀。
            // 法杖【12-17 第四版：用户反馈"还是刺耳 + 沉闷不够清脆"】：
            //   实测 Fire3 有 91% 能量在 500Hz 以下（0-150Hz 60.8%，1.5k 以上不到 3%），
            //   Explosion3 是 RMS 7940 的全频轰鸣 × 0.5 = 3970（死亡音 4.7 倍），Fire2 尾音 76.5% 在 150Hz 以下。
            //   这类素材任何低通都救不回"清脆"——改用 docs/audio_synth.py 专门合成的 3 个新素材：
            //   · 出手 = MageFireCast（0.42s，0.5-3k 占 61%：火焰带通扫频 + 噼啪 + 少量体感）vol 0.42
            //   · 爆炸 = MageFireBoom（0.55s，RMS 5000，0-500Hz 32% 保留"轰"但不糊，1.5k 以上 21% 给清脆 crack）
            //            vol 0.42（有效 ≈2100，旧版 3970 的近一半）+ 延迟 50ms MageFireTail
            //            （0.70s 空气/余烬尾，几乎无低频）vol 0.30
            //   · 去掉 fireLowPass / explodeLowPass（低通是上一版"闷"的来源），素材本身已按频段平衡
            // 死灵【12-17 第四版：用户反馈"还是刺耳沉闷，不够清脆"】：
            //   · 出手 = NecroCast（0.26s 专用合音：中频空洞扫频 + 短瞬态 + 极轻低频；0.5-1.5k 占 33.5%，
            //     无低频轰鸣、无爆炸尾音，比法师短 0.16s、暗约一个八度，但起音快 = 清脆）vol 0.42
            //   · 命中仍 Hit6（骨裂），explodeSfx 留空 = 单体，无范围尾音
            sword.fireSfx = LoadClip(ART + "10_SFX/Shoot/Sword2.wav");
            sword.firePitch = 0.92f;
            sword.fireSfxVolume = 0.30f;
            sword.hitSfx = LoadClip(ART + "10_SFX/Hit/Hit1.wav");
            sword.hitPitch = 0.95f;
            sword.hitSfxVolume = 0.20f;

            bow.fireSfx = LoadClip(ART + "10_SFX/Shoot/Launch.wav");
            bow.fireSfxVolume = 0.65f;
            bow.fireSfx2 = LoadClip(ART + "10_SFX/Shoot/Whoosh2.wav");
            bow.fireSfx2Delay = 0.02f;
            bow.fireSfx2Volume = 0.20f;
            bow.hitSfx = LoadClip(ART + "10_SFX/Hit/Impact.wav");
            bow.hitSfxVolume = 0.42f;

            staff.fireSfx = LoadClip(ART + "10_SFX/Skill/MageFireCast.wav");
            staff.firePitch = 1.0f;
            staff.fireSfxVolume = 0.42f;
            staff.fireLowPass = 0f;
            staff.fireSfx2 = null;        // 新素材本身已是复合音（火焰+噼啪），不再叠 Whoosh2
            staff.fireSfx2Volume = 0f;
            staff.explodeSfx = LoadClip(ART + "10_SFX/Skill/MageFireBoom.wav");
            staff.explodePitch = 1.0f;
            staff.explodeSfxVolume = 0.42f;
            staff.explodeLowPass = 0f;
            staff.explodeSfx2 = LoadClip(ART + "10_SFX/Skill/MageFireTail.wav");
            staff.explodeSfx2Delay = 0.05f;
            staff.explodeSfx2Volume = 0.30f;
            staff.hitSfx = null;          // 爆炸型不用通用 hitSfx（ExplodeAt 按 explodeSfx 分路）

            necro.fireSfx = LoadClip(ART + "10_SFX/Skill/NecroCast.wav");
            necro.firePitch = 1.0f;       // 素材本身已暗（中频空洞扫频），不需要再压 pitch
            necro.fireSfxVolume = 0.42f;
            necro.fireLowPass = 0f;
            necro.fireSfx2 = null;
            necro.hitSfx = LoadClip(ART + "10_SFX/Hit/Hit6.wav");
            necro.hitSfxVolume = 0.40f;
            necro.explodeSfx = null;      // 留空 = 单体弹命中走 hitSfx，不会出现范围爆炸尾音
            necro.explodeSfx2 = null;

            return new[] { sword, bow, staff, necro };
        }

        static WeaponData MakeWeapon(string file, WeaponType type, string name, HitShape shape,
            float range, float coneAngle, int hitCount, float atkSpeed, float windup,
            float damage, float secondary, float knockback, float projSpeed, string sprite,
            string fxPrefix = null, float fxScale = 1f, GameObject projectile = null)
        {
            var w = LoadOrNew<WeaponData>($"{DATA_DIR}/{file}.asset");
            w.type = type;
            w.weaponName = name;
            w.hitShape = shape;
            w.range = range;
            w.coneAngle = coneAngle;
            w.hitCount = hitCount;
            w.attackSpeed = atkSpeed;
            w.windup = windup;
            w.damage = damage;
            w.secondaryHitFactor = secondary;
            w.knockback = knockback;
            w.projectileSpeed = projSpeed;
            w.projectilePrefab = projectile;
            w.icon = LoadSprite(sprite);
            w.slashFx = string.IsNullOrEmpty(fxPrefix) ? null : LoadFrames(fxPrefix, 4);
            w.slashFxScale = fxScale;
            Save(w, $"{DATA_DIR}/{file}.asset");
            return w;
        }

        static CharacterData[] CreateCharacters(WeaponData[] weapons)
        {
            // 参数出处：设计总纲 §4.1 角色总表
            // 数值分配原则：表里的基础值 + 被动加成 = §4.1 的最终值。
            // 所以游侠的基础移速写 5.0 而不是 5.25（5.0 × 1.05 = 5.25），
            // 这样"被动真的在 Stats 里"，Console 的 StatLine 能看到它，而不是只写在卡片上。

            var knight = MakeChar("Char_Knight", CharacterId.Knight, "骑士",
                hp: 130, speed: 4.8f, crit: 0.05f, armor: 3,
                passive: "近战射程 +15%；受伤后 2s 攻速 +10%（后者待 M2 事件系统）",
                portrait: ART + "01_Characters/Knight/knight_m_idle_anim_f0.png",
                weapon: weapons[0],
                new Modifier(StatType.Range, ModifierOp.Multiply, 1.15f));

            var ranger = MakeChar("Char_Ranger", CharacterId.Ranger, "游侠",
                hp: 100, speed: 5.0f, crit: 0.05f, armor: 0,
                passive: "暴击 +5%；移速 +5%（已计入 10% / 5.25）",
                portrait: ART + "01_Characters/Ranger/elf_m_idle_anim_f0.png",
                weapon: weapons[1],
                new Modifier(StatType.CritChance, ModifierOp.Add, 0.05f),
                new Modifier(StatType.MoveSpeed, ModifierOp.Multiply, 1.05f));

            var mage = MakeChar("Char_Mage", CharacterId.Mage, "法师",
                hp: 85, speed: 5.0f, crit: 0.05f, armor: 0,
                passive: "冷却缩减 +10%（M1 用攻速实现）；最大生命 −15%（已计入 85）",
                portrait: ART + "01_Characters/Mage/wizzard_m_idle_anim_f0.png",
                weapon: weapons[2],
                new Modifier(StatType.AttackSpeed, ModifierOp.Multiply, 1.10f));

            var necro = MakeChar("Char_Necromancer", CharacterId.Necromancer, "死灵法师",
                hp: 75, speed: 5.0f, crit: 0.05f, armor: 0,
                passive: "每只存活骷髅 +8% 本体攻速（已实现：击杀掉灵魂，满 3 个自动召唤，上限 3 只）",
                portrait: ART + "01_Characters/Necromancer/necromancer_anim_f0.png",
                weapon: weapons[3]);
            // 死灵被动依赖召唤物存活数，StatBlock 是静态全量重算，表达不了"随场上数量变化"。
            // 留空并在描述里说明，好过写一个永远不生效的假 Modifier。

            // 【12-17】受击 / 死亡音（此前四个角色一个都没有）。
            // 受击音【第五版】：用户要求四个角色统一成骑士那一个 → 全部 Hurt/Hit8（厚实的一声，不尖）。
            // 之前轻甲用 Hit9（更尖），但听感上四个角色受击不一致反而削弱"我是同一个玩家"的识别，
            // 所以统一 Hit8。死亡仍按体型：骑士/游侠 Bubble2（短促），法师/死灵 Bubble（更暗更长）。
            SetCharVoice(knight, "Hurt/Hit8.wav", "Death/Bubble2.wav");
            SetCharVoice(ranger, "Hurt/Hit8.wav", "Death/Bubble2.wav");
            SetCharVoice(mage, "Hurt/Hit8.wav", "Death/Bubble.wav");
            SetCharVoice(necro, "Hurt/Hit8.wav", "Death/Bubble.wav");

            return new[] { knight, ranger, mage, necro };
        }

        /// <summary>角色受击/死亡音（12-17 补）。MakeChar 已经保存过一次，这里改完再存。</summary>
        static void SetCharVoice(CharacterData c, string hurtFile, string deathFile)
        {
            c.hurtSfx = LoadClip(ART + "10_SFX/" + hurtFile);
            c.deathSfx = LoadClip(ART + "10_SFX/" + deathFile);
            Save(c, $"{DATA_DIR}/{c.name}.asset");
        }

        static CharacterData MakeChar(string file, CharacterId id, string name,
            int hp, float speed, float crit, int armor, string passive, string portrait, WeaponData weapon,
            params Modifier[] passives)
        {
            var c = LoadOrNew<CharacterData>($"{DATA_DIR}/{file}.asset");
            c.id = id;
            c.displayName = name;
            c.maxHp = hp;
            c.moveSpeed = speed;
            c.critChance = crit;
            c.armor = armor;
            c.passiveDesc = passive;
            c.startingWeapon = weapon;
            c.portrait = LoadSprite(portrait);
            // 【11-28】被动落地：走和道具同一条 Modifier 通路（StatBlock 全量重算），
            // 不再只是卡片上的一行文字。做不到的部分（受伤触发、召唤联动）在描述里标注。
            c.passiveModifiers = passives != null ? passives : System.Array.Empty<Modifier>();
            Save(c, $"{DATA_DIR}/{file}.asset");
            return c;
        }

        /// <summary>
        /// 9 件道具 → ScriptableObjects/Items。
        /// 参数出处：设计总纲 §7.2 二十四道具表。
        /// ⚠️ M1 只落地"纯属性"的那 9 件：它们全部能用一个 Modifier 表达，
        /// 不需要新机制。荆棘甲（受击反弹）、钱袋（每波 +1 金）、血瓶（每波回血）、
        /// 猎手徽章/处刑者（条件伤害）、连击手套（命中计时）、引信延长/稳定剂/余烬（爆炸参数）
        /// 都要么给 ItemData 加特判字段、要么改 WeaponBase，留给 M2 —— 拒绝过度设计。
        /// </summary>
        static System.Collections.Generic.List<ItemData> CreateItems()
        {
            const string dir = DATA_DIR + "/Items";
            EnsureFolder(dir);

            var list = new System.Collections.Generic.List<ItemData>();

            // ---- 通用 11 件 ----
            list.Add(MakeItem("Itm_IronBracer", 1, "铁护腕", Rarity.Common, ItemLayer.General, 3,
                "最大生命 +8", "07_Items/NinjaIcons/Resource/BarIron.png",
                new Modifier(StatType.MaxHp, ModifierOp.Add, 8f)));

            list.Add(MakeItem("Itm_GaleBoots", 2, "疾风靴", Rarity.Common, ItemLayer.General, 3,
                "移速 +6%", "07_Items/NinjaIcons/Resource/feather.png",
                new Modifier(StatType.MoveSpeed, ModifierOp.Multiply, 1.06f)));

            // 叠 5 层：M1 只有 1 把武器，伤害成长全靠道具，层数不够就会出现"W10 后打不动"
            list.Add(MakeItem("Itm_Whetstone", 3, "磨刀石", Rarity.Common, ItemLayer.General, 5,
                "伤害 +5%", "07_Items/NinjaIcons/Resource/Rock.png",
                new Modifier(StatType.Damage, ModifierOp.Multiply, 1.05f)));

            list.Add(MakeItem("Itm_QuickReload", 4, "快速装填", Rarity.Common, ItemLayer.General, 5,
                "攻速 +6%", "07_Items/NinjaIcons/Object/Hourglass.png",
                new Modifier(StatType.AttackSpeed, ModifierOp.Multiply, 1.06f)));

            list.Add(MakeItem("Itm_LuckyCoin", 5, "幸运硬币", Rarity.Rare, ItemLayer.General, 3,
                "暴击率 +4%", "07_Items/NinjaIcons/Treasure/GoldCoin.png",
                new Modifier(StatType.CritChance, ModifierOp.Add, 0.04f)));

            list.Add(MakeItem("Itm_Spyglass", 6, "望远镜", Rarity.Rare, ItemLayer.General, 2,
                "射程 +10%", "07_Items/NinjaIcons/Resource/GemYellow.png",
                new Modifier(StatType.Range, ModifierOp.Multiply, 1.10f)));

            // ---- 11-27 补的 5 件伤害向道具 ----
            // 为什么要有：M1 的三选一 20 次里，原来的 9 件只有 2 件加输出（磨刀石、快速装填），
            // 20 次抽下来伤害只涨 1.5 倍，而敌人血量涨 8 倍 —— 后期必然"砍不动"。
            // 这 5 件把"全点输出"的天花板拉到约 4~5 倍，才配得上 1.12 的血量曲线。
            list.Add(MakeItem("Itm_PowerRing", 10, "巨力指环", Rarity.Rare, ItemLayer.General, 3,
                "伤害 +10%", "07_Items/NinjaIcons/Resource/GemRed.png",
                new Modifier(StatType.Damage, ModifierOp.Multiply, 1.10f)));

            list.Add(MakeItem("Itm_BattleFury", 11, "战意", Rarity.Rare, ItemLayer.General, 3,
                "攻速 +10%", "07_Items/NinjaIcons/Action/Hit.png",
                new Modifier(StatType.AttackSpeed, ModifierOp.Multiply, 1.10f)));

            list.Add(MakeItem("Itm_PoisonDagger", 12, "淬毒匕首", Rarity.Rare, ItemLayer.General, 2,
                "暴击伤害 +40%", "07_Items/NinjaIcons/Weapons/Sai/Sprite.png",
                new Modifier(StatType.CritMultiplier, ModifierOp.Add, 0.4f)));

            list.Add(MakeItem("Itm_HunterInstinct", 13, "猎人直觉", Rarity.Rare, ItemLayer.General, 2,
                "暴击率 +8%", "07_Items/NinjaIcons/Treasure/GoldKey.png",
                new Modifier(StatType.CritChance, ModifierOp.Add, 0.08f)));

            list.Add(MakeItem("Itm_PowerCharm", 14, "力量护符", Rarity.Legendary, ItemLayer.General, 2,
                "伤害 +15%（传说：抽到就是这局的转折点）", "07_Items/NinjaIcons/Treasure/GoldCup.png",
                new Modifier(StatType.Damage, ModifierOp.Multiply, 1.15f)));

            // ==================== 11-28 补到 24 件 ====================
            // 起因：商店上线后中期开始"暂无货品"。
            // 14 件 / 39 个叠层，被升级（一局约 26 次）吃掉后，商店只剩十几件可卖，
            // 一波开 4 格、七八波就见底。补 10 件后 60 个叠层，能撑到 W15 之后。
            //
            // 这 10 件刻意选了"能落地"的：设计总纲 §7.2 里有 5 件依赖 M1 还没有的机制
            // （武器槽 +1 / 爆炸延迟 / 灼烧地面 / 召唤 / 穿透计数），M1 用等价物替换，
            // 总数仍对齐 24 件。替换关系写在 §7.2 的表注里。

            // ---- 通用 +7 ----
            // 磁石：拾取半径。数值本身不起眼，但它直接影响"要不要为了捡宝石离开安全位"，
            // 是唯一能把"走位"和"收益"绑在一起的道具。
            list.Add(MakeItem("Itm_Magnet", 15, "磁石", Rarity.Common, ItemLayer.General, 2,
                "拾取半径 +25%", "07_Items/NinjaIcons/Resource/BarPurple.png",
                new Modifier(StatType.PickupRadius, ModifierOp.Multiply, 1.25f)));

            // 钱袋：金币是商店的燃料，它让"这一波要不要冒险多清几只"有了直接回报
            list.Add(MakeItem("Itm_CoinPurse", 16, "钱袋", Rarity.Common, ItemLayer.General, 3,
                "每波结束 +1 金", "07_Items/NinjaIcons/Object/MoneyBag.png",
                new Modifier(StatType.GoldPerWave, ModifierOp.Add, 1f)));

            // 血瓶：M1 唯一的"续航类"道具，配合商店补给构成第二条命
            list.Add(MakeItem("Itm_HealthFlask", 17, "血瓶", Rarity.Common, ItemLayer.General, 2,
                "每波结束回复 8 生命", "07_Items/NinjaIcons/Potion/Medipack.png",
                new Modifier(StatType.WaveEndHeal, ModifierOp.Add, 8f)));

            // 荆棘甲：被围住时的反击。注意它受无敌帧约束（每 0.6s 只反弹 1 次），
            // 否则"怪越多我越强"，和"围住 = 危险"的设计意图直接冲突。
            list.Add(MakeItem("Itm_ThornMail", 18, "荆棘甲", Rarity.Rare, ItemLayer.General, 2,
                "被咬时反弹 3 点伤害", "07_Items/NinjaIcons/Resource/Branch.png",
                new Modifier(StatType.Thorns, ModifierOp.Add, 3f)));

            // 猎手徽章 / 处刑者：一对"看目标血量"的条件增伤。
            // 两者互补（一个打第一下、一个收残血），一起拿才是完整的收割流。
            list.Add(MakeItem("Itm_HunterBadge", 19, "猎手徽章", Rarity.Rare, ItemLayer.General, 2,
                "对满血敌人伤害 +15%", "07_Items/NinjaIcons/Treasure/SilverCup.png",
                new Modifier(StatType.DamageVsFull, ModifierOp.Multiply, 1.15f)));

            list.Add(MakeItem("Itm_Executioner", 20, "处刑者", Rarity.Rare, ItemLayer.General, 2,
                "对 30% 以下敌人伤害 +25%", "07_Items/NinjaIcons/Tool/Axe.png",
                new Modifier(StatType.DamageVsLow, ModifierOp.Multiply, 1.25f)));

            // 连击手套：§7.3 点名的"磨刀石 + 快速装填 + 连击手套"协同之一。
            // 它和另外两件的区别是"奖励专注"——打同一只越打越疼，换目标就归零。
            list.Add(MakeItem("Itm_ComboGlove", 21, "连击手套", Rarity.Rare, ItemLayer.General, 2,
                "连续打同一目标，每下 +2%（上限 10 层）", "07_Items/NinjaIcons/Action/Interact.png",
                new Modifier(StatType.ComboDamage, ModifierOp.Add, 0.02f)));

            // ---- 近战专属 2 件（只有大剑才进池，§7.1）----
            list.Add(MakeItem("Itm_HeavyBlade", 7, "重刃", Rarity.Rare, ItemLayer.Melee, 2,
                "近战射程 +20%", "07_Items/NinjaIcons/Weapons/Sword/Sprite.png",
                new Modifier(StatType.Range, ModifierOp.Multiply, 1.20f)));

            // 击退 +30%（原 +50%）：×2 叠满 1.69，配合大剑 1.2 m = 2.0 m，
            // 刚好是"推开一步、还能立刻砍到"的距离。再高就变成打空气。
            list.Add(MakeItem("Itm_ImpactHammer", 8, "冲击锤", Rarity.Rare, ItemLayer.Melee, 2,
                "击退 +30%（推开再打，骑士的保命件）", "07_Items/NinjaIcons/Weapons/Hammer/Sprite.png",
                new Modifier(StatType.Knockback, ModifierOp.Multiply, 1.30f)));

            // 阔剑：§7.3 明确写的"冲击锤 + 阔剑"是骑士能否成立的组合。
            // 扇形 110° → 160°（叠满），一次挥砍能扫到侧面的怪，是纯群伤路线。
            list.Add(MakeItem("Itm_Broadsword", 22, "阔剑", Rarity.Rare, ItemLayer.Melee, 2,
                "扇形角度 +25°（配冲击锤 = 骑士成型路线）", "07_Items/NinjaIcons/Weapons/BigSword/Sprite.png",
                new Modifier(StatType.ConeAngle, ModifierOp.Add, 25f)));

            // ---- 远程专属 1 件（只有长弓才进池）----
            list.Add(MakeItem("Itm_HawkEye", 9, "鹰眼", Rarity.Rare, ItemLayer.Ranged, 2,
                "射程 +15%", "07_Items/NinjaIcons/Weapons/Bow/Arrow.png",
                new Modifier(StatType.Range, ModifierOp.Multiply, 1.15f)));

            // 穿甲箭头：穿透 +1 = 命中上限 +1（长弓基础 2 → 最多 4）
            list.Add(MakeItem("Itm_PierceArrow", 23, "穿甲箭头", Rarity.Rare, ItemLayer.Ranged, 2,
                "穿透 +1（多打一个目标）", "07_Items/NinjaIcons/Weapons/Bow2/Arrow.png",
                new Modifier(StatType.HitCount, ModifierOp.Add, 1f)));

            // ---- 范围专属 1 件（只有法师/死灵进池）----
            // 引信延长：火球落点爆炸半径 +25%。法师唯一的"覆盖面"成长路线（§7.3）。
            list.Add(MakeItem("Itm_FuseExtender", 24, "引信延长", Rarity.Rare, ItemLayer.Area, 2,
                "爆炸半径 +25%", "07_Items/NinjaIcons/Resource/BarCopper.png",
                new Modifier(StatType.ExplosionRadius, ModifierOp.Multiply, 1.25f)));

            return list;
        }

        static ItemData MakeItem(string file, int id, string name, Rarity rarity, ItemLayer layer,
            int maxStack, string desc, string iconPath, params Modifier[] mods)
        {
            string path = $"{DATA_DIR}/Items/{file}.asset";
            var it = LoadOrNew<ItemData>(path);
            it.id = id;
            it.itemName = name;
            it.rarity = rarity;
            it.layer = layer;
            it.maxStack = Mathf.Max(1, maxStack);
            // 叠层道具每层都要再吃一次效果，否则叠到 3 层只有 1 层的收益（玩家会觉得是 bug）
            it.modifiersPerStack = it.maxStack > 1;
            it.description = desc;
            it.icon = LoadSprite(ART + iconPath);
            it.modifiers = mods;
            Save(it, path);
            return it;
        }

        static EnemyData[] CreateEnemies(GameObject shamanOrb)
        {
            // 参数出处：设计总纲 §6 敌人表 + §2.8 素材映射
            //
            // 【11-27 第六次定档：回到 Brotato 档位】玩家 4.8。
            // 前五轮我把移速从 3.6 一路加到 5.0（1.04×），理由是"玩家能无伤绕圈 = 战斗没发生"。
            // 到第六轮才发现因果搞反了：**"多快被围"由「刷怪距离 ÷ 刷新间隔」决定，
            // 移速只决定「被围之后能不能脱身」**。原来所有怪都在玩家周围 8.5 m 的整圈刷新、
            // 1.8 只/秒，哪怕移速只有 3.0 也是 2~3 秒贴满脸 —— 加移速只是让"贴脸后的推挤"变快，
            // 开局被围的体感一点没变。
            //
            // 所以这一轮是"降移速 + 拉远刷怪"两件事一起做（只改一处没用）：
            //   ① 移速降到 Brotato 档位：绝大多数敌人明显慢于玩家，压迫感来自"数量不断叠上来"
            //   ② 刷怪半径 8.5 → 11.5 m（WaveManager.edgeSpawnRadius）+ 开局 0.8 s 宽限
            // 最终档位（玩家 4.8）：
            //   史莱姆 3.2（0.67×）：慢悠悠地围，绕圈就能拉开，但数量补位不给你彻底脱身
            //   蝙蝠   4.4（0.92×）：全场最快，追不上全速移动的玩家，但会咬住"停下挥砍"的你
            //   兽人   2.6（0.54×）：慢墙，靠血量和体积堵路
            var slime = MakeEnemy("Enm_Slime", "史莱姆", EnemyBehavior.Chase,
                hpFactor: 0.8f, speed: 3.2f, contact: 8f, kbResist: 0f, gold: 1,
                sprite: ART + "02_Enemies/Slime/muddy_anim_f0.png",
                framePrefix: ART + "02_Enemies/Slime/muddy_anim_f", frameCount: 4);

            var bat = MakeEnemy("Enm_Bat", "蝙蝠", EnemyBehavior.Chase,
                hpFactor: 0.6f, speed: 4.4f, contact: 6f, kbResist: 0f, gold: 1,
                sprite: ART + "02_Enemies/Imp/imp_idle_anim_f0.png",
                framePrefix: ART + "02_Enemies/Imp/imp_run_anim_f", frameCount: 4);

            // 兽人（§6.1 #4）：血量墙，慢但硬。
            // 击退抗性 0.3 是给"击退流"留的一道刹车——不是所有怪都能推飞，
            // 3.75 m 的冲击锤打在它身上只有 2.6 m，逼玩家换目标而不是无脑推。
            var orc = MakeEnemy("Enm_Orc", "兽人", EnemyBehavior.Chase,
                hpFactor: 1.8f, speed: 2.6f, contact: 12f, kbResist: 0.3f, gold: 2,
                sprite: ART + "02_Enemies/HeavyArmor/masked_orc_idle_anim_f0.png",
                framePrefix: ART + "02_Enemies/HeavyArmor/masked_orc_run_anim_f", frameCount: 4,
                xp: 3, deathSfx: "Death/Bubble.wav");   // 血量墙 = M1 的"精英"，经验按 3 倍给；死亡更沉

            // ---- 兽人萨满（§6.1 #5）：第一个远程单位 ----
            //
            // 为什么必须加它：在此之前**所有敌人都是"贴脸才能伤害你"**，
            // 于是玩家的最优解永远是"绕圈贴砍"，走位在战斗里没有意义（只有刷怪密度在逼你动）。
            // 远程弹幕把"站桩"从"安全"变成"会掉血"——这是玩家第一次有"必须换位"的理由。
            //
            // 数值推导：
            //   HP ×0.7：W19 基准 20 → 14 HP ≈ 2 刀。远程单位必须脆，否则玩家没有"优先击杀"的动机，
            //            它就会退化成一根永远在射你的柱子。
            //   移速 3.0（0.63×）：它不需要追上你，只需要站在 6.5m 外。跑得快反而会让"拉开距离"失效。
            //   射程 6.5 / 弹速 8：飞行 0.81s，玩家 4.8 m/s 侧移能横移 3.9m —— 一定躲得掉。
            //   冷却 3.0s：10 只萨满 ≈ 3.3 发/秒，但玩家无敌帧 0.6s，实际最多吃 1.67 发/秒，
            //              所以"数量堆上去"不会变成无限 DPS，只会让屏幕上更挤。
            var shaman = MakeEnemy("Enm_Shaman", "兽人萨满", EnemyBehavior.Ranged,
                hpFactor: 0.7f, speed: 3.0f, contact: 6f, kbResist: 0f, gold: 2,
                sprite: ART + "02_Enemies/OrcShaman/orc_shaman_idle_anim_f0.png",
                framePrefix: ART + "02_Enemies/OrcShaman/orc_shaman_idle_anim_f", frameCount: 4, xp: 2);

            // MakeEnemy 只写通用字段，远程专属参数在这里补（然后必须再 Save 一次）
            shaman.projectilePrefab = shamanOrb;
            shaman.preferredRange = 6.5f;
            shaman.retreatRange = 2.8f;
            shaman.retreatSpeedFactor = 0.8f;
            shaman.attackCooldown = 3.0f;
            shaman.attackWindup = 0.45f;
            shaman.projectileDamage = 10f;
            shaman.projectileSpeed = 8f;
            Save(shaman, $"{DATA_DIR}/Enm_Shaman.asset");

            // ---- 第 5~10 号：把 §6.1 敌人表补到 10/10（12-04） ----

            // 小史莱姆（分裂史莱姆的产物，不进波次表，只被 splitInto 引用）
            // spriteScale 0.7：不是换个更小的贴图，而是同一个贴图缩一圈 —— 分裂的"血缘感"更强
            var slimeSmall = MakeEnemy("Enm_SlimeSmall", "小史莱姆", EnemyBehavior.Chase,
                hpFactor: 0.5f, speed: 3.4f, contact: 4f, kbResist: 0f, gold: 1,
                sprite: ART + "02_Enemies/Slime/muddy_anim_f0.png",
                framePrefix: ART + "02_Enemies/Slime/muddy_anim_f", frameCount: 4);
            slimeSmall.spriteScale = 0.7f;
            slimeSmall.tint = new Color(0.88f, 1f, 0.86f);   // 略偏嫩绿，一眼分得出是"碎出来的"
            Save(slimeSmall, $"{DATA_DIR}/Enm_SlimeSmall.asset");

            // 分裂史莱姆（§6.1 #10，W17+）：生前就是普通直冲，死亡时 DoSplit 生成 2 只小史莱姆。
            // 数量压力最后一段的来源：13 只怪实际要打 13+26 只的输出量
            var splitter = MakeEnemy("Enm_Splitter", "分裂史莱姆", EnemyBehavior.Splitter,
                hpFactor: 1.4f, speed: 3.0f, contact: 8f, kbResist: 0f, gold: 2,
                sprite: ART + "02_Enemies/SplitSlime/swampy_anim_f0.png",
                framePrefix: ART + "02_Enemies/SplitSlime/swampy_anim_f", frameCount: 4, xp: 2);
            splitter.splitInto = slimeSmall;
            splitter.splitCount = 2;
            Save(splitter, $"{DATA_DIR}/Enm_Splitter.asset");

            // 自爆虫（§6.1 #6，W9+）：瞬伤，惩罚贴身。
            // 接触伤害故意只有 4（史莱姆是 8）：它的威胁全部押在爆炸上，
            // 玩家看它的眼神应该是"别让它凑近"，而不是"又是一只咬人的"
            var bomber = MakeEnemy("Enm_Bomber", "自爆虫", EnemyBehavior.Exploder,
                hpFactor: 0.7f, speed: 4.2f, contact: 4f, kbResist: 0f, gold: 1,
                sprite: ART + "02_Enemies/BomberSlug/slug_anim_f0.png",
                framePrefix: ART + "02_Enemies/BomberSlug/slug_anim_f", frameCount: 4,
                deathSfx: "Death/Explosion6.wav");   // 自爆虫：死亡/引爆都是爆炸声
            bomber.explodeRange = 1.5f;
            bomber.fuseTime = 0.45f;
            bomber.explodeRadius = 2.2f;
            // 设计表写 8 点，实测口径调到 12：8 点在有 0.6s 无敌帧的玩家面前几乎无感，
            // "瞬伤"的威胁感建立不起来。12 ≈ 满血 9%，炸中一下疼、连环炸才危险
            bomber.explodeDamage = 12f;
            Save(bomber, $"{DATA_DIR}/Enm_Bomber.asset");

            // 幽灵（§6.1 #7，W11+）：穿怪直取玩家，破"躲在怪堆后面"。
            // ignoreSeparation 关掉分离和包抄 → 它会从怪群的**身体里**穿出来，
            // 半透明 tint 强化"这不是普通走位能甩掉的东西"
            var ghost = MakeEnemy("Enm_Ghost", "幽灵", EnemyBehavior.Chase,
                hpFactor: 1.2f, speed: 3.5f, contact: 10f, kbResist: 0.4f, gold: 2,
                sprite: ART + "02_Enemies/Wogol/wogol_idle_anim_f0.png",
                framePrefix: ART + "02_Enemies/Wogol/wogol_run_anim_f", frameCount: 4, xp: 2,
                deathSfx: "Death/Bubble.wav");
            ghost.ignoreSeparation = true;
            ghost.tint = new Color(0.85f, 0.85f, 1f, 0.62f);
            ghost.spriteScale = 1.1f;
            Save(ghost, $"{DATA_DIR}/Enm_Ghost.asset");

            // 小僵尸（敌方死灵召唤的产物，不进波次表）：脆、快、不掉钱 —— 威胁是"数量"，
            // 杀它有经验但没金币，玩家要算"清召唤物"还是"越过去杀主人"这笔账
            var tinyZombie = MakeEnemy("Enm_TinyZombie", "小僵尸", EnemyBehavior.Chase,
                hpFactor: 0.35f, speed: 3.8f, contact: 5f, kbResist: 0f, gold: 0,
                sprite: ART + "02_Enemies/_备用_Alternates/tiny_zombie_idle_anim_f0.png",
                framePrefix: ART + "02_Enemies/_备用_Alternates/tiny_zombie_run_anim_f", frameCount: 4, xp: 1);
            tinyZombie.spriteScale = 0.8f;
            Save(tinyZombie, $"{DATA_DIR}/Enm_TinyZombie.asset");

            // 敌方死灵（§6.1 #8，W13+）：持续增兵，逼集火。
            // 走位复用 MoveRanged（和萨满一样保持 6.5m）—— 玩家必须穿过它的小怪堆才能杀它
            var enemyNecro = MakeEnemy("Enm_EnemyNecro", "敌方死灵", EnemyBehavior.Summoner,
                hpFactor: 1.0f, speed: 2.8f, contact: 6f, kbResist: 0f, gold: 3,
                sprite: ART + "02_Enemies/_备用_Alternates/chort_idle_anim_f0.png",
                framePrefix: ART + "02_Enemies/_备用_Alternates/chort_run_anim_f", frameCount: 4, xp: 3,
                deathSfx: "Death/Bubble.wav");
            enemyNecro.summons = tinyZombie;
            enemyNecro.summonCooldown = 6f;
            enemyNecro.summonCap = 10;
            enemyNecro.preferredRange = 6.5f;   // Summoner 走 MoveRanged，这两个字段决定它的站位
            enemyNecro.retreatRange = 3.0f;
            enemyNecro.tint = new Color(0.85f, 0.72f, 1f);
            Save(enemyNecro, $"{DATA_DIR}/Enm_EnemyNecro.asset");

            // 重甲兵（§6.1 #9，W15+）：挡路墙。"受击不硬直"用击退抗性 0.75 实现 ——
            // 不是完全免疫（0.9+），冲击锤叠满仍能推动 0.5m，击退流不至于报废
            var heavy = MakeEnemy("Enm_Heavy", "重甲兵", EnemyBehavior.Chase,
                hpFactor: 2.5f, speed: 2.2f, contact: 12f, kbResist: 0.75f, gold: 3,
                sprite: ART + "02_Enemies/_备用_Alternates/orc_warrior_idle_anim_f0.png",
                framePrefix: ART + "02_Enemies/_备用_Alternates/orc_warrior_run_anim_f", frameCount: 4, xp: 3,
                deathSfx: "Death/Bubble.wav");
            heavy.spriteScale = 1.25f;
            heavy.tint = new Color(0.82f, 0.84f, 0.95f);   // 铁灰，读作"这东西很硬"
            Save(heavy, $"{DATA_DIR}/Enm_Heavy.asset");

            // ---- 第 10 波 · 食人魔首领（§6.2 表 1）----
            // hpFactor 30：W10 基准 11.2 → 336 HP，满构筑约 25~30s。
            // 技能配比在 prefab 上（BossController）：横扫开、弹幕关（纯近战 Boss），
            // 冲锋更快（12 m/s）—— 它比死灵王"直"，考的就是别贪刀
            var ogreChief = MakeEnemy("Enm_OgreChief", "食人魔首领", EnemyBehavior.Boss,
                hpFactor: 30f, speed: 2.8f, contact: 12f, kbResist: 0.85f, gold: 40,
                sprite: ART + "02_Enemies/_备用_Alternates/big_zombie_idle_anim_f0.png",
                framePrefix: ART + "02_Enemies/_备用_Alternates/big_zombie_run_anim_f", frameCount: 4, xp: 15,
                deathSfx: "Death/Explosion5.wav");
            ogreChief.isBoss = true;
            ogreChief.spriteScale = 2.3f;
            ogreChief.soulDrop = 10;
            ogreChief.tint = new Color(1f, 0.78f, 0.62f);   // 肤色偏红，和死灵王的紫一眼区分
            Save(ogreChief, $"{DATA_DIR}/Enm_OgreChief.asset");
            // bossPrefabOverride 在 prefab 创建之后由 BuildAll 补（数据阶段还没有 prefab）

            // ---- 第 20 波 · 死灵王（§6.2）----
            // HP 系数 50：W20 基准 21.2 → 1060 HP。满构筑约 25~35 秒打完，符合"目标击杀时间 40~55s"
            // 里偏快的那一端（M1 只有一把武器，再肉就变成耗时间）。
            // 击退抗性 0.9：Boss 被打飞会让整套技能循环失去意义。
            var necroKing = MakeEnemy("Enm_NecroKing", "死灵王", EnemyBehavior.Boss,
                hpFactor: 50f, speed: 3.0f, contact: 10f, kbResist: 0.9f, gold: 60,
                sprite: ART + "02_Enemies/EnemyMage/wizzard_f_idle_anim_f0.png",
                framePrefix: ART + "02_Enemies/EnemyMage/wizzard_f_idle_anim_f", frameCount: 4, xp: 20,
                deathSfx: "Death/Explosion5.wav");

            // isBoss / tint 必须在 MakeEnemy 之后再设，所以要再存一次 ——
            // MakeEnemy 内部已经 Save 过，但那时这两个字段还是默认值。
            necroKing.isBoss = true;
            necroKing.spriteScale = 2f;   // 【12-04】体积从 prefab 写死改为数据驱动（Setup 应用）
            necroKing.soulDrop = 15;      // 【12-06】Boss 灵魂多给：打完一场够召 5 只骷髅
            necroKing.tint = new Color(0.80f, 0.64f, 1f);   // 偏紫，和杂兵一眼区分
            Save(necroKing, $"{DATA_DIR}/Enm_NecroKing.asset");

            // 索引约定（CreateWaves / BuildAll 都按这个下标取）：
            // 【12-17 第三版】受击音每只怪都不同（素材 + 音高），死亡音允许共用/覆盖。
            // slime 三兄弟统一用合成的新死亡音 Death/SlimePop（湿软"啵噜"，原 Bubble2 不像史莱姆）。
            // 13 行集中一处 —— 要查"谁是什么声音"只看这里；也是简历/答辩的"音频表"。
            SetEnemyAudio(slime,      "Hit/Hit5.wav",    0.95f, "Death/SlimePop.wav");
            SetEnemyAudio(bat,        "Hit/Hit7.wav",    1.30f);   // 尖、快
            SetEnemyAudio(orc,        "Hit/Impact3.wav", 0.90f);   // 闷重
            SetEnemyAudio(shaman,     "Hit/Hit3.wav",    1.10f);
            SetEnemyAudio(slimeSmall, "Hit/Hit1.wav",    1.30f, "Death/SlimePop.wav");
            SetEnemyAudio(splitter,   "Hit/Hit2.wav",    1.00f, "Death/SlimePop.wav");
            SetEnemyAudio(bomber,     "Hit/Impact2.wav", 1.15f);   // 壳感
            SetEnemyAudio(ghost,      "Hit/Hit6.wav",    0.85f);   // 空、虚
            SetEnemyAudio(enemyNecro, "Hit/Impact.wav",  0.80f);
            SetEnemyAudio(heavy,      "Hit/Impact3.wav", 0.62f);   // 铁甲低闷（同素材与兽人靠音高区分）
            SetEnemyAudio(tinyZombie, "Hurt/Hit9.wav",   1.15f);
            SetEnemyAudio(ogreChief,  "Hit/Hit2.wav",    0.68f);   // 大块头，低 5 个半音
            SetEnemyAudio(necroKing,  "Hurt/Hit8.wav",   0.75f);   // 低沉

            return new[] { slime, bat, orc, necroKing, shaman, slimeSmall, splitter, bomber, ghost, enemyNecro, heavy, tinyZombie, ogreChief };
        }

        /// <summary>
        /// 敌人受击音（必须每只不同）+ 可选死亡音覆盖。MakeEnemy 已经保存过一次，这里改完再存。
        /// </summary>
        static void SetEnemyAudio(EnemyData e, string hurtFile, float hurtPitch, string deathFile = null)
        {
            e.hurtSfx = LoadClip(ART + "10_SFX/" + hurtFile);
            e.hurtPitch = hurtPitch;
            if (!string.IsNullOrEmpty(deathFile))
                e.deathSfx = LoadClip(ART + "10_SFX/" + deathFile);
            Save(e, $"{DATA_DIR}/{e.name}.asset");
        }

        static EnemyData MakeEnemy(string file, string name, EnemyBehavior behavior,
            float hpFactor, float speed, float contact, float kbResist, int gold, string sprite,
            string framePrefix = null, int frameCount = 4, int xp = 1,
            string deathSfx = "Death/Bubble2.wav")
        {
            var e = LoadOrNew<EnemyData>($"{DATA_DIR}/{file}.asset");
            e.displayName = name;
            e.behavior = behavior;
            e.hpFactor = hpFactor;
            e.moveSpeed = speed;
            e.contactDamage = contact;
            e.knockbackResistance = kbResist;
            e.goldDrop = gold;
            e.xpDrop = xp;
            e.sprite = LoadSprite(sprite);
            e.animFrames = string.IsNullOrEmpty(framePrefix) ? null : LoadFrames(framePrefix, frameCount);
            // 【12-17】死亡音默认 Bubble2（短促湿响）；大体型/Boss 由调用方传 Bubble / Explosion5。
            e.deathSfx = LoadClip(ART + "10_SFX/" + deathSfx);
            Save(e, $"{DATA_DIR}/{file}.asset");
            return e;
        }

        /// <summary>
        /// 特效帧库 → Resources/FxLibrary.asset。
        /// 放 Resources 的原因：敌人是运行时 Instantiate 的、玩家死亡特效写在 PlayerController 里，
        /// 两边都靠 Inspector 挂引用会多一层手工装配；Resources.Load 是原型期最省的全局单例。
        /// 帧来自 08_FX/GameFx（已预切成独立 PNG，Unity 6 没法在导入器里切条带）。
        /// </summary>
        static void CreateFxLibrary()
        {
            const string RES_DIR = "Assets/_Project/Resources";
            if (!AssetDatabase.IsValidFolder(RES_DIR))
                AssetDatabase.CreateFolder("Assets/_Project", "Resources");

            var lib = LoadOrNew<FxLibrary>($"{RES_DIR}/FxLibrary.asset");
            lib.hitSpark = LoadFrames(ART + "08_FX/GameFx/HitSpark_f", 5);
            lib.deathBurst = LoadFrames(ART + "08_FX/GameFx/DeathBurst_f", 9);
            lib.deathSmoke = LoadFrames(ART + "08_FX/GameFx/DeathSmoke_f", 6);
            lib.playerDeathBurst = lib.deathBurst;   // 同一套帧，播放时放大 2 倍
            Save(lib, $"{RES_DIR}/FxLibrary.asset");

            int miss = 0;
            foreach (var arr in new[] { lib.hitSpark, lib.deathBurst, lib.deathSmoke })
                foreach (var sp in arr) if (sp == null) miss++;
            if (miss > 0)
                Debug.LogWarning($"[Demo] FxLibrary 有 {miss} 帧为空：08_FX/GameFx 还没导入完，等进度条走完再生成一次");
            else
                Debug.Log("[Demo] FxLibrary 已生成：火花 5 / 爆散 9 / 烟雾 6 帧");
        }

        static SummonData CreateSummon()
        {
            // 参数出处：设计总纲 §4.3
            var s = LoadOrNew<SummonData>($"{DATA_DIR}/Sum_Skeleton.asset");
            s.displayName = "骷髅";
            s.hp = 20;                 // M1 不生效（骷髅只受寿命约束，见 SummonController 头注释）
            s.damage = 3f;             // W1 基准：史莱姆 5.6 HP → 2 口。后期靠成长维持这个"2 口"手感
            s.attackRange = 1.5f;      // 【12-06】1.2 → 1.5：后期怪互相推开（separation 0.55m），
                                       // 1.2 经常够不到——骷髅会在怪堆外面原地空咬
            s.moveSpeed = 4.0f;        // 【12-06】3.5 → 4.0：仍慢于蝙蝠 4.4（召唤物不该比怪快），
                                       // 但跟得上史莱姆 3.2 / 萨满 3.0
            s.attackSpeed = 0.5f;      // 2s 一口。慢是刻意的——骷髅的辨识度是"重咬"不是"连击"
            s.lifetime = 12f;
            s.maxCount = 3;
            s.deathExplosionDamage = 4f;
            s.deathExplosionRadius = 1.5f;

            // 【12-06】随波次成长：与敌人 HP 同源（1.06），刀数全程恒定。
            // 不这么做的话，骷髅总输出是常数 18，而 W19 单只史莱姆就 16 HP —— 一辈子刚好咬死一只。
            s.damageGrowthPerWave = 1.06f;
            s.attackSpeedGrowthPerWave = 1.03f;
            s.maxDamageMultiplier = 8f;

            // 【12-17】召唤 / 消散音（此前召唤完全静音）
            // 主层 Spirit（1.5s 幽魂上升）+ 延迟 20ms 的 Bounce3（骨节拼合）。
            s.summonSfx = LoadClip(ART + "10_SFX/Skill/Spirit.wav");
            s.summonBoneSfx = LoadClip(ART + "10_SFX/Death/Bounce3.wav");
            s.dismissSfx = LoadClip(ART + "10_SFX/Death/Bounce3.wav");

            s.sprite = LoadSprite(ART + "04_Summons/Skeleton/skelet_idle_anim_f0.png");
            Save(s, $"{DATA_DIR}/Sum_Skeleton.asset");
            return s;
        }

        /// <summary>
        /// 20 波节奏表。数量 = 12 + 7w，时长按 §3 的 20/25/30/40/50 分段。
        /// 【11-27】原来是 10 + 6w：W20 只有 130 只，玩家反馈"怪太少、场面不热闹"。
        /// 提到 12 + 7w 后 W1 = 22（+37%，开局就有包围感）、W20 = 152（+17%）。
        /// ⚠️ 性能：W20 的 152 只在 30 秒内刷完 ≈ 5 只/秒，死亡特效未池化会有 GC 抖动；
        /// 实测掉帧就把这里的系数往下调（这是纯数值，不用改结构）。
        /// </summary>
        static System.Collections.Generic.List<WaveData> CreateWaves(EnemyData[] enemies)
        {
            var list = new System.Collections.Generic.List<WaveData>(20);

            for (int w = 1; w <= 20; w++)
            {
                string path = $"{DATA_DIR}/Wave_{w:00}.asset";
                var wave = LoadOrNew<WaveData>(path);
                wave.waveIndex = w;
                wave.duration = DurationOf(w);

                // 【11-27 第七次】数量 12+7w → 8+5w。
                // 起因：W3 实测"生成 32 只 / 只杀了 11 只（34%）"，玩家觉得打不完 = 难。
                // 关键不是血厚，是**单位时间投放到脸上的怪超过了大剑的击杀吞吐**：
                // 老版大剑 0.87s 一刀（攻速 1.15）、最多扫 3 只 = 3.45 次命中/秒，2 刀一只 → 上限 1.7 只/秒，
                // 实测 1.1 只/秒（第八轮由 Console 校正，之前估的 0.65 偏低）；
                // 而 12+7w 在 W20 是 152 只 / 30s 刷怪窗 = 5 只/秒 —— 永远清不动。
                // 8+5w：W1 13、W3 23、W10 58、W20 108，让"前中期能清、后期清不完"成立。
                // W10 / W20 是两个 Boss 波：Boss ×1 + 精简杂兵（不再用 8+5w 的满额数量）。
                // 理由：Boss 的价值是"看前摇躲技能"，屏幕上再堆 100 只杂兵只会让前摇看不见。
                if (w == 20)
                {
                    wave.spawns.Clear();
                    wave.spawns.Add(new SpawnEntry
                    {
                        enemy = enemies[3],          // 死灵王
                        count = 1,
                        spawnInterval = 0.1f,
                        pattern = SpawnPattern.Edge,
                    });
                    wave.spawns.Add(new SpawnEntry
                    {
                        enemy = enemies[1],          // 蝙蝠：Boss 战的"别站桩"，唯一追得上玩家的单位
                        count = 16,
                        spawnInterval = 1.6f,
                        pattern = SpawnPattern.Ring,
                    });
                    // 萨满也放 2 只：弹幕补上"站远处看戏"的代价。只 2 只——
                    // 多了会盖住 Boss 自己的弹幕和前摇，主角就不姓死灵了
                    wave.spawns.Add(new SpawnEntry
                    {
                        enemy = enemies[4],
                        count = 2,
                        spawnInterval = 2.0f,
                        pattern = SpawnPattern.Edge,
                    });

                    Save(wave, path);
                    list.Add(wave);
                    continue;
                }

                // 【12-04】W10 食人魔首领（中期高潮）：纯近战 Boss + 精简杂兵。
                if (w == 10)
                {
                    wave.spawns.Clear();
                    wave.spawns.Add(new SpawnEntry
                    {
                        enemy = enemies[12],         // 食人魔首领（横扫 + 冲锋 + 召唤，无弹幕）
                        count = 1,
                        spawnInterval = 0.1f,
                        pattern = SpawnPattern.Edge,
                    });
                    wave.spawns.Add(new SpawnEntry
                    {
                        enemy = enemies[0],          // 史莱姆做基底
                        count = 10,
                        spawnInterval = 1.0f,
                        pattern = SpawnPattern.Edge,
                    });
                    wave.spawns.Add(new SpawnEntry
                    {
                        enemy = enemies[1],          // 蝙蝠逼玩家在躲横扫时也要移动
                        count = 6,
                        spawnInterval = 1.5f,
                        pattern = SpawnPattern.Ring,
                    });
                    wave.spawns.Add(new SpawnEntry
                    {
                        enemy = enemies[4],          // 萨满：躲横扫的时候顺便躲弹
                        count = 2,
                        spawnInterval = 2.0f,
                        pattern = SpawnPattern.Edge,
                    });

                    Save(wave, path);
                    list.Add(wave);
                    continue;
                }

                int total = 8 + 5 * w;

                // 阵容配比（【12-04】补满 §6.1 十种敌人）：
                // 蝙蝠 W3+（惩罚站桩）、萨满 W4+（远程逼换位）、兽人 W5+（血量墙）、
                // 自爆虫 W9+（瞬伤罚贴身）、幽灵 W11+（穿怪直取）、敌方死灵 W13+（增兵逼集火）、
                // 重甲 W15+（挡路墙）、分裂 W17+（数量爆炸）。
                // 各怪爬升后封顶：蝙蝠 30 / 兽人 18 / 萨满 12 / 自爆 8 / 幽灵 10 / 死灵 5 / 重甲 10 / 分裂 12 %。
                // 封顶之和 ≈ 105%：W19 时史莱姆只剩 1 只、总量 108（比 8+5w 的 103 多 5%）——
                // 后期"怪种多到看不过来"本来就是设计意图，5% 的超发在可接受范围。
                int batCount = w >= 3 ? Mathf.RoundToInt(total * Mathf.Min(0.30f, 0.06f * (w - 2))) : 0;
                int orcCount = w >= 5 ? Mathf.RoundToInt(total * Mathf.Min(0.18f, 0.03f * (w - 4))) : 0;
                int shamanCount = w >= 4 ? Mathf.RoundToInt(total * Mathf.Min(0.12f, 0.028f * (w - 3))) : 0;
                int bomberCount = w >= 9 ? Mathf.RoundToInt(total * Mathf.Min(0.08f, 0.02f * (w - 8))) : 0;
                int ghostCount = w >= 11 ? Mathf.RoundToInt(total * Mathf.Min(0.10f, 0.02f * (w - 10))) : 0;
                int necroCount = w >= 13 ? Mathf.RoundToInt(total * Mathf.Min(0.05f, 0.012f * (w - 12))) : 0;
                int heavyCount = w >= 15 ? Mathf.RoundToInt(total * Mathf.Min(0.10f, 0.025f * (w - 14))) : 0;
                int splitterCount = w >= 17 ? Mathf.RoundToInt(total * Mathf.Min(0.12f, 0.03f * (w - 16))) : 0;
                int slimeCount = Mathf.Max(1, total - batCount - orcCount - shamanCount
                    - bomberCount - ghostCount - necroCount - heavyCount - splitterCount);

                wave.spawns.Clear();
                wave.spawns.Add(new SpawnEntry
                {
                    enemy = enemies[0],          // 史莱姆
                    count = slimeCount,
                    spawnInterval = 0.35f,
                    pattern = SpawnPattern.Edge,
                });
                if (batCount > 0)
                {
                    wave.spawns.Add(new SpawnEntry
                    {
                        enemy = enemies[1],      // 蝙蝠（唯一能追上玩家的单位）
                        count = batCount,
                        spawnInterval = 0.35f,
                        pattern = SpawnPattern.Ring,
                    });
                }
                if (orcCount > 0)
                {
                    wave.spawns.Add(new SpawnEntry
                    {
                        enemy = enemies[2],      // 兽人（高血、推不太动）
                        count = orcCount,
                        spawnInterval = 0.5f,
                        pattern = SpawnPattern.Edge,
                    });
                }
                if (shamanCount > 0)
                {
                    wave.spawns.Add(new SpawnEntry
                    {
                        enemy = enemies[4],      // 兽人萨满（远程，屏外走进射程后站定放弹）
                        count = shamanCount,
                        spawnInterval = 0.7f,
                        // 用 Edge 而不是 Ring：Ring 是 8.5m，已经在 6.5m 射程外一点点，
                        // 但玩家会看到"怪从身边凭空出现"。Edge 11.5m 才一定在屏外。
                        pattern = SpawnPattern.Edge,
                    });
                }
                if (bomberCount > 0)
                {
                    wave.spawns.Add(new SpawnEntry
                    {
                        enemy = enemies[7],      // 自爆虫：间隔放宽到 0.6s，同时点燃两只是灾难
                        count = bomberCount,
                        spawnInterval = 0.6f,
                        pattern = SpawnPattern.Edge,
                    });
                }
                if (ghostCount > 0)
                {
                    wave.spawns.Add(new SpawnEntry
                    {
                        enemy = enemies[8],      // 幽灵：穿怪直取，从 Edge 绕近路压上来
                        count = ghostCount,
                        spawnInterval = 0.5f,
                        pattern = SpawnPattern.Edge,
                    });
                }
                if (necroCount > 0)
                {
                    wave.spawns.Add(new SpawnEntry
                    {
                        enemy = enemies[9],      // 敌方死灵：数量少（封顶 5%），但每一只都在增兵
                        count = necroCount,
                        spawnInterval = 0.9f,
                        pattern = SpawnPattern.Edge,
                    });
                }
                if (heavyCount > 0)
                {
                    wave.spawns.Add(new SpawnEntry
                    {
                        enemy = enemies[10],     // 重甲兵：挡路墙，间隔别太密（不然是墙不是怪）
                        count = heavyCount,
                        spawnInterval = 0.8f,
                        pattern = SpawnPattern.Edge,
                    });
                }
                if (splitterCount > 0)
                {
                    wave.spawns.Add(new SpawnEntry
                    {
                        enemy = enemies[6],      // 分裂史莱姆：死后 ×3，实际压力在击杀之后
                        count = splitterCount,
                        spawnInterval = 0.7f,
                        pattern = SpawnPattern.Edge,
                    });
                }

                Save(wave, path);
                list.Add(wave);
            }

            return list;
        }

        static float DurationOf(int wave)
        {
            if (wave <= 5) return 20f;
            if (wave <= 10) return 25f;
            if (wave <= 15) return 30f;
            if (wave <= 19) return 40f;
            return 50f;
        }

        // ==================== 预制体 ====================

        /// <summary>
        /// 投射物预制体：只有一个 SpriteRenderer（没有任何刚体/碰撞体）。
        /// 命中靠 HitQuery 的距离判定，飞行是 transform 位移 —— 和 R1"不用 Collider2D"一致。
        /// </summary>
        static GameObject CreateProjectilePrefab(string name, string spritePath, Color tint,
            bool enemy = false, float scale = 0.8f, float spin = 0f)
        {
            var go = new GameObject(name);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = LoadSprite(spritePath);
            if (sr.sprite == null)
                Debug.LogWarning($"[Demo] 投射物贴图没找到：{spritePath}（新切的 PNG 要等 Unity 导入完再跑本菜单）");
            sr.color = tint;
            sr.sortingOrder = 11;      // 玩家 10 / 敌人 5 → 弹体压在上面
            // 16×16 @ PPU16 = 1 m 直径，当火球略大（骑士身高 1.75 m），压到 0.8
            go.transform.localScale = Vector3.one * scale;

            if (enemy)
            {
                // 敌方弹：只有这一个组件，伤害/命中都写在里面（玩家侧弹体是另一个类，见 Projectile.cs）
                var ep = go.AddComponent<BrotatoLike.Enemy.EnemyProjectile>();
                ep.spinSpeed = spin;
            }
            else
            {
                go.AddComponent<BrotatoLike.Combat.Projectile>();
            }

            string path = $"{PREFAB_DIR}/{name}.prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            UnityEngine.Object.DestroyImmediate(go);
            Debug.Log($"[Demo] 创建 {path}");
            return prefab;
        }

        static GameObject CreatePlayerPrefab(CharacterData character, WeaponData weapon,
            GameObject summonPrefab = null)
        {
            // 【11-28】按角色取立绘与帧动画。四个角色各存一份 Prefab，
            // 选角色时由 GameFlow 实例化对应那份 —— 而不是运行时换贴图。
            // 理由：运行时换 Sprite 要处理帧数组、武器图标、排序层级，容错差；
            // 预生成 4 份 Prefab 是"生成期多做 3 次"，换运行时 0 风险。
            string idlePrefix, runPrefix, idleF0;
            switch (character.id)
            {
                case CharacterId.Ranger:
                    idlePrefix = ART + "01_Characters/Ranger/elf_m_idle_anim_f";
                    runPrefix = ART + "01_Characters/Ranger/elf_m_run_anim_f";
                    idleF0 = ART + "01_Characters/Ranger/elf_m_idle_anim_f0.png";
                    break;
                case CharacterId.Mage:
                    idlePrefix = ART + "01_Characters/Mage/wizzard_m_idle_anim_f";
                    runPrefix = ART + "01_Characters/Mage/wizzard_m_run_anim_f";
                    idleF0 = ART + "01_Characters/Mage/wizzard_m_idle_anim_f0.png";
                    break;
                case CharacterId.Necromancer:
                    // 素材只有一套 4 帧循环（没有单独的 run 条带），跑动复用同一组
                    idlePrefix = ART + "01_Characters/Necromancer/necromancer_anim_f";
                    runPrefix = ART + "01_Characters/Necromancer/necromancer_anim_f";
                    idleF0 = ART + "01_Characters/Necromancer/necromancer_anim_f0.png";
                    break;
                default:
                    idlePrefix = ART + "01_Characters/Knight/knight_m_idle_anim_f";
                    runPrefix = ART + "01_Characters/Knight/knight_m_run_anim_f";
                    idleF0 = ART + "01_Characters/Knight/knight_m_idle_anim_f0.png";
                    break;
            }

            var go = new GameObject("Player");
            go.tag = "Player";
            go.layer = LayerMask.NameToLayer("Player");

            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = LoadSprite(idleF0);
            sr.sortingOrder = 10;

            // 帧动画：0x72 的 idle f0~f3 / run f0~f3，不生成 AnimatorController
            var anim = go.AddComponent<SpriteAnimator2D>();
            anim.target = sr;
            anim.idleFrames = LoadFrames(idlePrefix, 4);
            anim.runFrames = LoadFrames(runPrefix, 4);

            var rb = go.AddComponent<Rigidbody2D>();
            rb.bodyType = RigidbodyType2D.Kinematic; // MovePosition 驱动，不吃重力
            rb.gravityScale = 0f;
            rb.simulated = true;
            // 物理 50Hz、渲染 60+fps：不插值的话角色渲染位置是一顿一顿地"跳格子"，
            // 相机又是平滑跟随 → 屏幕上会看到拖影/抖动。
            rb.interpolation = RigidbodyInterpolation2D.Interpolate;

            var col = go.AddComponent<CircleCollider2D>();
            col.radius = 0.32f;
            col.isTrigger = false; // M1 接触伤害已改距离判定，碰撞体只为以后物理/推挤预留

            go.AddComponent<HealthComponent>();
            var pc = go.AddComponent<PlayerController>();
            pc.character = character;

            // 子物体：手部挂点 → 武器贴图
            // 贴图轴心在正中，直接把 1.81m 的剑摆在角色中心旋转会穿身体；
            // 所以贴图节点沿刀身方向外推"半个身长"，旋转只发生在手这个空物体上。
            var handGo = new GameObject("WeaponHand");
            handGo.transform.SetParent(go.transform, false);
            handGo.layer = go.layer;

            var spriteGo = new GameObject("WeaponSprite");
            spriteGo.transform.SetParent(handGo.transform, false);
            spriteGo.layer = go.layer;
            var wsr = spriteGo.AddComponent<SpriteRenderer>();
            wsr.sprite = weapon.icon;
            wsr.sortingOrder = 12;

            float halfLen = weapon.icon != null ? weapon.icon.bounds.extents.y : 0.5f;
            spriteGo.transform.localPosition = new Vector3(0f, halfLen * WEAPON_VISUAL_SCALE, 0f);
            spriteGo.transform.localScale = new Vector3(WEAPON_VISUAL_SCALE, WEAPON_VISUAL_SCALE, 1f);

            var wb = handGo.AddComponent<WeaponBase>();
            wb.data = weapon;
            wb.visual = spriteGo.transform;
            pc.weapon = wb;

            // 【12-06】召唤系统只挂在"有起始召唤物"的角色上（死灵）。
            // 其他角色 prefab 上没有这个组件 → 运行时不需要任何 if (isNecro) 判断，
            // 也不会出现"骑士莫名其妙掉灵魂数字"的困惑。
            if (character.startingSummon != null && summonPrefab != null)
            {
                var ss = go.AddComponent<BrotatoLike.Summon.SummonSystem>();
                ss.data = character.startingSummon;
                ss.summonPrefab = summonPrefab;
            }

            // 攻击范围指示器：玩家脚下的一片淡色扇形，跟瞄准方向一起转。
            // 挂成玩家的子物体（不是手的子物体）——范围是以**身体**为圆心的，
            // 挂手上有 0.2m 偏移，看起来会"偏出去一点"。
            var rangeGo = new GameObject("RangeIndicator");
            rangeGo.transform.SetParent(go.transform, false);
            rangeGo.layer = go.layer;
            var rangeSr = rangeGo.AddComponent<SpriteRenderer>();
            rangeSr.sortingOrder = 2;                 // 地面之上、敌人(5)之下
            var ri = rangeGo.AddComponent<RangeIndicator>();
            ri.weapon = wb;

            string path = $"{PREFAB_DIR}/Player_{character.id}.prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            UnityEngine.Object.DestroyImmediate(go);
            Debug.Log($"[Demo] 创建 {path}（{character.displayName} / {weapon.weaponName}）");
            return prefab;
        }

        /// <summary>
        /// 经验宝石预制体。排序 6：地面(-100) < 范围圈(2) < 敌人(5) < 宝石(6) < 玩家(10)。
        /// 放敌人之上是因为宝石会堆在怪脚下，被压住就看不见"该往前走捡"的信号。
        /// </summary>
        /// <summary>
        /// 召唤物预制体（骷髅）：SpriteRenderer + Kinematic Rigidbody2D + SummonController。
        /// 不加 Collider —— 命中全部走距离判定（和敌人/弹体同一套 R1 规则）。
        /// 排序 9：敌人 5 < 召唤物 9 < 玩家 10，玩家永远不会被自己的骷髅挡住。
        /// </summary>
        static GameObject CreateSummonPrefab(SummonData data)
        {
            var go = new GameObject("Summon_Skeleton");

            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = data.sprite;
            sr.sortingOrder = 9;
            if (data.sprite == null)
                Debug.LogWarning("[Demo] 骷髅贴图没找到（04_Summons/Skeleton/skelet_idle_anim_f0.png）");

            var rb = go.AddComponent<Rigidbody2D>();
            rb.bodyType = RigidbodyType2D.Kinematic;
            rb.gravityScale = 0f;
            rb.interpolation = RigidbodyInterpolation2D.Interpolate;

            var sc = go.AddComponent<BrotatoLike.Summon.SummonController>();
            sc.data = data;

            string path = $"{PREFAB_DIR}/Summon_Skeleton.prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            UnityEngine.Object.DestroyImmediate(go);
            Debug.Log($"[Demo] 创建 {path}");
            return prefab;
        }

        static XpGem CreateXpGemPrefab()
        {
            var go = new GameObject("XpGem");
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = LoadSprite(ART + "07_Items/NinjaIcons/Resource/GemYellow.png");
            if (sr.sprite == null) Debug.LogWarning("[Demo] 经验宝石贴图没找到（GemYellow.png）");
            sr.sortingOrder = 6;
            go.transform.localScale = Vector3.one * 0.7f;   // 16px @ PPU16 = 1m，0.7 才不会盖住角色

            var gem = go.AddComponent<XpGem>();
            gem.value = 1;

            string path = $"{PREFAB_DIR}/XpGem.prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            UnityEngine.Object.DestroyImmediate(go);
            Debug.Log($"[Demo] 创建 {path}");
            return prefab.GetComponent<XpGem>();
        }

        static GameObject CreateEnemyPrefab(EnemyData data, XpGem gemPrefab,
            bool isBoss = false, GameObject minionPrefab = null, EnemyData minionData = null,
            GameObject orb = null, string bossName = null, bool sweep = false)
        {
            var go = new GameObject(isBoss ? (bossName ?? "Boss") : "Enemy");
            go.tag = "Enemy";
            go.layer = LayerMask.NameToLayer("Enemy");

            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = data.sprite;
            // Boss 压在普通敌人之上：它体积大，被杂兵挡住会看不见前摇
            sr.sortingOrder = isBoss ? 7 : 5;
            // 【12-04】体积不再写死 2 倍 —— 改由 EnemyData.spriteScale 在 Setup 里应用，
            // 死灵王 2.0 / 食人魔 2.3 各取各的，prefab 本体保持 1（Awake 的 _baseScale 才是对的基准）

            var rb = go.AddComponent<Rigidbody2D>();
            rb.bodyType = RigidbodyType2D.Kinematic;
            rb.gravityScale = 0f;
            rb.interpolation = RigidbodyInterpolation2D.Interpolate;

            var col = go.AddComponent<CircleCollider2D>();
            col.radius = 0.28f;
            col.isTrigger = true; // M1 接触伤害改距离判定（Kinematic↔Kinematic 的 trigger 收不到回调）

            var hc = go.AddComponent<HealthComponent>();
            var en = go.AddComponent<BrotatoLike.Enemy.Enemy>();
            en.data = data;
            en.health = hc;
            en.xpGemPrefab = gemPrefab;

            if (isBoss)
            {
                // Boss 的移动/技能由它接管（Enemy 的 Boss 分支会直接 return，不抢方向盘）
                var bc = go.AddComponent<BrotatoLike.Enemy.BossController>();
                bc.self = en;
                bc.minionPrefab = minionPrefab != null
                    ? minionPrefab.GetComponent<BrotatoLike.Enemy.Enemy>() : null;
                bc.minionData = minionData;
                bc.orbPrefab = orb;   // 诅咒弹（远距离技能）；为空则这个 Boss 没有远程手段
                bc.sweepEnabled = sweep;

                // 食人魔（近战型）的参数差异化：冲得更快（12 vs 11）、动作更密（3.2 vs 3.6），
                // 它没有弹幕，远距离唯一的选项就是冲锋 —— 慢了会显得呆
                if (sweep)
                {
                    bc.chargeSpeed = 12f;
                    bc.actionInterval = 3.2f;
                    bc.chargeDamage = 26f;
                }
            }

            string path = isBoss ? $"{PREFAB_DIR}/{bossName ?? "Boss"}.prefab" : $"{PREFAB_DIR}/Enemy.prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            UnityEngine.Object.DestroyImmediate(go);
            Debug.Log($"[Demo] 创建 {path}");
            return prefab;
        }

        // ==================== 场景 ====================

        static void CreateScene(GameObject[] playerPrefabs, CharacterData[] chars, GameObject enemyPrefab,
            GameObject bossPrefab,
            System.Collections.Generic.List<WaveData> waves, System.Collections.Generic.List<ItemData> items)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // 相机：ortho size 5.6 → 视野宽 20m（设计总纲 §13，游侠 9m 射程要能看见）
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 5.6f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.07f, 0.06f, 0.09f, 1f);
            cam.nearClipPlane = -50f;
            cam.farClipPlane = 50f;
            camGo.transform.position = new Vector3(0f, 0f, -10f);
            camGo.AddComponent<AudioListener>();

            // 地面：40×24 米，Tiled 模式复用一个 16×16 地砖 sprite（不需要 Tilemap 包）
            CreateGround();

            // 玩家：【11-28】不再预放置。场景初态是主菜单，玩家在选完角色后才由 GameFlow 实例化。
            // 好处是"选角色"这件事天然成立：4 份 Prefab 各带自己的贴图、帧动画、起始武器。

            // 相机跟随（夹在**活动区**内，而不是地面内）
            // 【11-27】原来夹到地面 30×20，玩家能在两屏宽的场地里跑，"四面围住"永远不成立。
            // 现在夹到活动区 12×7：相机最多平移 2.05 m，等于几乎固定 —— 这就是 Brotato 的"战场 = 一屏"，
            // 玩家跑不出包围圈，只能绕。相机夹到活动区还有个好处：走到边界时人不贴屏幕边缘，视野里不会有"能走却走不了"的地面。
            var follow = camGo.AddComponent<CameraFollow>();
            follow.target = null;                 // GameFlow 实例化玩家后再接上
            follow.arenaHalfSize = new Vector2(12f, 7f);

            // 管理器
            var gmGo = new GameObject("GameManager");
            var gm = gmGo.AddComponent<GameManager>();

            var wmGo = new GameObject("WaveManager");
            var wm = wmGo.AddComponent<WaveManager>();
            wm.player = null;                     // 同上，运行时赋值
            wm.enemyPrefab = enemyPrefab.GetComponent<BrotatoLike.Enemy.Enemy>();
            wm.bossPrefab = bossPrefab != null ? bossPrefab.GetComponent<BrotatoLike.Enemy.Enemy>() : null;
            wm.waves = waves;
            // 显式写死关键曲线参数：场景里的值是**序列化快照**，改代码默认值不会自动生效
            // （上一轮就踩过：代码改成 1.06，场景还是 1.05，跑起来毫无变化）
            wm.hpBase = 7f;
            wm.hpGrowth = 1.06f;

            gm.player = null;
            gm.waveManager = wm;

            // HUD：波次/倒计时/血量/金币/道具（IMGUI 占位，M2 换 Canvas + TMP）
            var hudGo = new GameObject("HUD");
            var hud = hudGo.AddComponent<HudOverlay>();
            hud.wave = wm;
            hud.player = null;
            hud.uiFont = AssetDatabase.LoadAssetAtPath<Font>(ART + "09_UI/Fonts/NotoSansSC-Regular.ttf");
            hud.coinIcon = LoadSprite(ART + "07_Items/coin_anim_f0.png");
            if (hud.uiFont == null) Debug.LogWarning("[Demo] 没找到中文字体，HUD 中文会变方块");

            // 三选一：挂同一个 HUD 物体上（两个 OnGUI 组件互不依赖，只是省一个 GameObject）
            var choice = hudGo.AddComponent<BrotatoLike.UI.ItemChoiceUI>();
            choice.player = null;                 // 同上
            choice.pool = new System.Collections.Generic.List<ItemData>(items);
            choice.uiFont = hud.uiFont;
            choice.coinIcon = hud.coinIcon;
            wm.itemChoice = choice;

            // 波末商店（§8）：金币的出口。独立 GameObject，因为它要整屏接管并临时关掉 HUD。
            var shopGo = new GameObject("Shop");
            var shop = shopGo.AddComponent<BrotatoLike.UI.ShopUI>();
            shop.player = null;                   // 开局由 GameFlow 赋值
            shop.pool = new System.Collections.Generic.List<ItemData>(items);
            shop.uiFont = hud.uiFont;
            shop.coinIcon = hud.coinIcon;
            shop.healIcon = LoadSprite(ART + "07_Items/NinjaIcons/Potion/LifePot.png");
            if (shop.healIcon == null) Debug.LogWarning("[Demo] 补给图标没找到（Potion/LifePot.png）");
            wm.shop = shop;

            // 流程控制：主菜单 → 选角色 → 战斗 → 暂停 → 结算（§9）
            var flowGo = new GameObject("GameFlow");
            var flow = flowGo.AddComponent<GameFlow>();
            flow.playerPrefabs = playerPrefabs;
            flow.characters = chars;
            flow.wave = wm;
            flow.gm = gm;
            flow.hud = hud;
            flow.choice = choice;
            flow.shop = shop;
            flow.cam = follow;
            flow.uiFont = hud.uiFont;

            EditorSceneManager.MarkSceneDirty(scene);
            bool saved = EditorSceneManager.SaveScene(scene, SCENE_PATH);
            if (!saved)
                throw new Exception($"场景保存失败: {SCENE_PATH}");

            // 加入 Build Settings（否则打包后是空场景）
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(SCENE_PATH, true) };

            Debug.Log($"[Demo] 场景已保存 {SCENE_PATH}（ortho 5.6 / 视野宽 20m）");
        }

        // ==================== 工具 ====================

        /// <summary>地面：一块 Tiled SpriteRenderer，60×40 米。比可行走区域（约 40×28.8）大一圈，
        /// 保证相机被夹在场地内时，屏幕边缘之外仍然是地面而不是纯色黑。</summary>
        static void CreateGround()
        {
            var go = new GameObject("Ground");
            var sr = go.AddComponent<SpriteRenderer>();

            var tile = LoadTiledSprite(ART + "05_Tileset/Floor/floor_1.png");
            sr.sprite = tile;
            if (tile != null)
            {
                sr.drawMode = SpriteDrawMode.Tiled;
                sr.tileMode = SpriteTileMode.Continuous;
                sr.size = new Vector2(60f, 40f);
            }
            sr.sortingOrder = -100;
            sr.color = new Color(0.62f, 0.60f, 0.68f, 1f); // 压暗，别抢角色

            go.transform.position = Vector3.zero;
        }

        /// <summary>
        /// 取一张可以平铺的 sprite：SpriteRenderer 的 Tiled 模式要求
        /// ① 贴图 wrapMode = Repeat ② sprite meshType = FullRect（默认 Tight 会报警告并拉伸）。
        /// 设置不对就在这里改 + 重导，避免让用户自己去 Inspector 找。
        /// </summary>
        static Sprite LoadTiledSprite(string path)
        {
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null)
            {
                Debug.LogWarning($"[Demo] 找不到贴图导入器: {path}");
                return AssetDatabase.LoadAssetAtPath<Sprite>(path);
            }

            var st = new TextureImporterSettings();
            ti.ReadTextureSettings(st);

            bool dirty = ti.wrapMode != TextureWrapMode.Repeat || st.spriteMeshType != SpriteMeshType.FullRect;
            if (dirty)
            {
                st.wrapMode = TextureWrapMode.Repeat;
                st.spriteMeshType = SpriteMeshType.FullRect;
                ti.SetTextureSettings(st);
                ti.SaveAndReimport();
                Debug.Log($"[Demo] 已把 {System.IO.Path.GetFileName(path)} 设为 Repeat + FullRect（供地面平铺）");
            }

            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        /// <summary>按前缀读 f0..f(n-1) 序列帧。</summary>
        static Sprite[] LoadFrames(string prefix, int count)
        {
            var arr = new Sprite[count];
            for (int i = 0; i < count; i++)
                arr[i] = LoadSprite($"{prefix}{i}.png");
            return arr;
        }

        static T LoadOrNew<T>(string path) where T : ScriptableObject
        {
            var existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (existing != null) return existing;
            var created = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(created, path);
            return created;
        }

        static void Save(ScriptableObject so, string path)
        {
            if (AssetDatabase.GetAssetPath(so) != path)
                AssetDatabase.CreateAsset(so, path);
            EditorUtility.SetDirty(so);
        }

        static Sprite LoadSprite(string path)
        {
            var s = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (s == null)
                Debug.LogWarning($"[Demo] 找不到 Sprite（贴图可能还没导入完成）: {path}");
            return s;
        }

        /// <summary>加载音效。返回 null 不算致命——WeaponBase 里 PlayClipAtPoint(null) 是空操作，不会崩。</summary>
        static AudioClip LoadClip(string path)
        {
            var c = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            if (c == null)
                Debug.LogWarning($"[Demo] 找不到音效（音频可能还没导入完成）: {path}");
            return c;
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            var leaf = Path.GetFileName(path);
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
                EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
#endif
