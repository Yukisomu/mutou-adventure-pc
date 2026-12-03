using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace MutouPCPort
{
    public class PCPortBootstrap : MonoBehaviour
    {
        private static PCPortBootstrap _instance;
        private int _lastWindowWidth = 1280;
        private int _lastWindowHeight = 720;
        private bool _fsTestStarted;
        private bool _verifyStarted;

        public static void EnsureCreated()
        {
            if (_instance != null) return;
            GameObject gameObject = new GameObject("MutouPCPortBootstrap");
            UnityEngine.Object.DontDestroyOnLoad(gameObject);
            _instance = gameObject.AddComponent<PCPortBootstrap>();
            ApplyDesktopDefaults();
        }

        private static void ApplyDesktopDefaults()
        {
            QualitySettings.vSyncCount = 1;
            Application.targetFrameRate = -1;
            Application.runInBackground = true;
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                UnityEngine.Object.Destroy(base.gameObject);
                return;
            }
            _instance = this;
            UnityEngine.Object.DontDestroyOnLoad(base.gameObject);
            ApplyDesktopDefaults();
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.F11))
            {
                ToggleFullscreen();
            }
            if (!_verifyStarted)
            {
                string verifyDir = Environment.GetEnvironmentVariable("MUTOU_VERIFY_V4_DIR");
                if (!string.IsNullOrEmpty(verifyDir) && Application.loadedLevelName == "ski")
                {
                    _verifyStarted = true;
                    StartCoroutine(RunVerifyV4Routine(verifyDir));
                }
            }
            if (!_fsTestStarted)
            {
                string testDir = Environment.GetEnvironmentVariable("MUTOU_FS_TEST_DIR");
                if (!string.IsNullOrEmpty(testDir) && Application.loadedLevelName == "ski")
                {
                    _fsTestStarted = true;
                    StartCoroutine(RunFullscreenTestRoutine(testDir));
                }
            }
        }

        public void ToggleFullscreen()
        {
            int num = (Display.main != null && Display.main.systemWidth > 0) ? Display.main.systemWidth : Screen.currentResolution.width;
            int num2 = (Display.main != null && Display.main.systemHeight > 0) ? Display.main.systemHeight : Screen.currentResolution.height;
            if (num < 640 || num2 < 360) { num = 1920; num2 = 1080; }
            if (Screen.fullScreen)
            {
                if (_lastWindowWidth < 640 || _lastWindowHeight < 360 || _lastWindowWidth >= num)
                {
                    _lastWindowWidth = 1280;
                    _lastWindowHeight = 720;
                }
                Screen.SetResolution(_lastWindowWidth, _lastWindowHeight, false);
            }
            else
            {
                if (Screen.width >= 640 && Screen.height >= 360 && Screen.width < num)
                {
                    _lastWindowWidth = Screen.width;
                    _lastWindowHeight = Screen.height;
                }
                Screen.SetResolution(num, num2, true);
            }
        }

        private IEnumerator RunVerifyV4Routine(string verifyDir)
        {
            Directory.CreateDirectory(verifyDir);
            StringBuilder log = new StringBuilder();
            yield return new WaitForSecondsRealtime(1.8f);

            try
            {
                // Equip Scarf_Dracula + Snowmobile_Coffin (without vampire costume!)
                var im = ItemManager.Instance;
                var scarfSet = im.GetItemSet("scarf");
                var snowSet = im.GetItemSet("snowmobile");
                for (int i = 0; i < scarfSet.items.Length; i++)
                    if (scarfSet.items[i].name == "Scarf_Dracula") { scarfSet.CurrentIndex = i; break; }
                for (int i = 0; i < snowSet.items.Length; i++)
                    if (snowSet.items[i].name == "Snowmobile_Coffin") { snowSet.CurrentIndex = i; break; }

                PCPortRuntime.RefreshTwoPieceComboSkill(null);
                log.AppendLine("[CHECK 1] Combo active after Scarf_Dracula + Snowmobile_Coffin: " +
                    (im.combinationItemSets != null ? im.combinationItemSets.name : "NULL"));

                SkiGameManager.Instance.ShowShop = true;
            }
            catch (Exception ex) { log.AppendLine("EX1: " + ex.ToString()); }

            yield return new WaitForSecondsRealtime(1.2f);
            try
            {
                GUIShop.Instance.CurrentTabIndex = 1; // Snowmobile tab
                GUIShop.Instance.m_tabs[1].SnapToItemIndex(7); // Snowmobile_Coffin
                GUIShop.Instance.UpdateItemDetails();
                log.AppendLine("[CHECK 2] Coffin name=" + GUIShop.Instance.nameText.Text + " | desc=" + GUIShop.Instance.descriptionText.Text);
            }
            catch (Exception ex) { log.AppendLine("EX2: " + ex.ToString()); }

            yield return new WaitForSecondsRealtime(0.8f);
            ScreenCapture.CaptureScreenshot(Path.Combine(verifyDir, "01_coffin_fixed_desc.png"));
            yield return new WaitForEndOfFrame();

            File.WriteAllText(Path.Combine(verifyDir, "verify_v4_report.txt"), log.ToString(), Encoding.UTF8);
            yield return new WaitForSecondsRealtime(0.3f);
            Application.Quit();
        }

        private IEnumerator RunFullscreenTestRoutine(string testDir)
        {
            Directory.CreateDirectory(testDir);
            yield return new WaitForSecondsRealtime(1.5f);
            ScreenCapture.CaptureScreenshot(Path.Combine(testDir, "01_windowed.png"));
            yield return new WaitForEndOfFrame();
            ToggleFullscreen();
            yield return new WaitForSecondsRealtime(1.2f);
            ScreenCapture.CaptureScreenshot(Path.Combine(testDir, "02_fullscreen.png"));
            yield return new WaitForEndOfFrame();
            ToggleFullscreen();
            yield return new WaitForSecondsRealtime(1f);
            ScreenCapture.CaptureScreenshot(Path.Combine(testDir, "03_restored.png"));
            yield return new WaitForEndOfFrame();
            yield return new WaitForSecondsRealtime(0.5f);
            Application.Quit();
        }
    }

    public static class PCPortRuntime
    {
        public static bool TestHoldJump;

        private struct TwoPieceCombo
        {
            public string ScarfName;
            public string SnowmobileName;
            public int SkillItemSetIndex;
            public int SkillItemIndex;
            public string PrefKey;
            public string ActiveLabel;

            public TwoPieceCombo(string scarf, string snow, int setIdx, int itemIdx, string prefKey, string label)
            {
                ScarfName = scarf;
                SnowmobileName = snow;
                SkillItemSetIndex = setIdx;
                SkillItemIndex = itemIdx;
                PrefKey = prefKey;
                ActiveLabel = label;
            }
        }

        // 7 two-piece (scarf + snowmobile) combo skills
        private static readonly TwoPieceCombo[] Combos = new TwoPieceCombo[]
        {
            new TwoPieceCombo("Scarf_Dracula", "Snowmobile_Coffin", 2, 0, "Upgrade_DeepSleeper", "已激活：沉睡者技能！"),
            new TwoPieceCombo("Scarf_Sweden", "Snowmobile_Qin2", 2, 1, "Powerup_Backflippers", "已激活：后空翻大师技能！"),
            new TwoPieceCombo("Scarf_Ninja", "Snowmobile_Ninja", 2, 2, "Powerup_SuperEagle", "已激活：超级爱鹰技能！"),
            new TwoPieceCombo("Scarf_Silver", "Snowmobile_Silver", 2, 3, "Upgrade_SnowmobileWings", "已激活：雪地迈巴赫之翼技能！"),
            new TwoPieceCombo("Scarf_Santa", "Snowmobile_Sleigh", 8, 1, "Powerup_CabinBoosts", "已激活：加速木屋技能！"),
            new TwoPieceCombo("Scarf_Fireball", "Snowmobile_Fireball", 8, 2, "Powerup_Rockets", "已激活：迈巴赫技能！"),
            new TwoPieceCombo("Scarf_Bling", "Snowmobile_Gold", 8, 0, "Powerup_Gold", "已激活：黄金盾技能！")
        };

        private static readonly HashSet<string> AllowedCostumes = new HashSet<string>
        {
            "Costume_Default",
            "Costume_China0"
        };

        private static readonly HashSet<string> RemovedSlopeItems = new HashSet<string>
        {
            "Product_ThreeMap",
            "Product_ThreeMap1",
            "Slope_06"
        };

        // Updated descriptions: scarf + snowmobile trigger combo skills (no removed costumes!)
        private static readonly Dictionary<string, string> CleanItemDescriptions = new Dictionary<string, string>
        {
            { "Costume_China0", "初华限定换装，雪道闪耀登场！" },

            { "Snowmobile_Coffin", "装备吸血鬼睦子米的斗篷+棺材可触发沉睡者技能！" },
            { "Scarf_Dracula", "装备吸血鬼睦子米的斗篷+棺材可触发沉睡者技能！" },

            { "Snowmobile_Qin2", "装备家乡特产+古战车可触发后空翻大师技能！" },
            { "Scarf_Sweden", "装备家乡特产+古战车可触发后空翻大师技能！" },

            { "Snowmobile_Ninja", "装备忍者围巾+武士刀可触发超级爱鹰技能！" },
            { "Scarf_Ninja", "装备忍者围巾+武士刀可触发超级爱鹰技能！" },

            { "Snowmobile_Silver", "装备银光围巾+银光迈巴赫可触发雪地迈巴赫之翼技能！" },
            { "Scarf_Silver", "装备银光围巾+银光迈巴赫可触发雪地迈巴赫之翼技能！" },

            { "Snowmobile_Sleigh", "装备圣诞围巾+圣诞老人的迈巴赫可触发加速木屋技能！" },
            { "Scarf_Santa", "装备圣诞围巾+圣诞老人的迈巴赫可触发加速木屋技能！" },

            { "Snowmobile_Fireball", "装备火球围巾+火球可触发迈巴赫技能！" },
            { "Scarf_Fireball", "装备火球围巾+火球可触发迈巴赫技能！" },

            { "Snowmobile_Gold", "装备闪闪围巾+闪闪迈巴赫可触发黄金盾技能！" },
            { "Scarf_Bling", "装备闪闪围巾+闪闪迈巴赫可触发黄金盾技能！" },

            { "Slope_China1", "神兽谷雪道，请注意，最萌神兽出没！" },
            { "Slope_04", "怪物山雪道，夜幕降临时，有怪兽，大怪兽！" },
            { "Slope_05", "北极圈雪道，在世界之巅寻找圣诞老人的踪迹！" },
            { "Slope_02", "咆哮山雪道，来挑战密布的冰池与险峻雪坡吧！" },
            { "Slope_03", "鹰翔崖雪道，前所未有的坠落刺激！" }
        };

        private static readonly string[] BannedAchievementKeywords = new string[]
        {
            "bat", "wolf", "panda", "turtle", "frankenstein", "reindeer", "sheep",
            "costumepanda", "costumeqin", "dracula", "santa", "elf", "ninja",
            "sauna", "bunny", "hero", "silversven", "bling", "yeti_catch", "yeti_smash", "yeti_taxi"
        };

        private static readonly HashSet<string> UselessTitleButtonNames = new HashSet<string>
        {
            "zaixianjl(Clone)", "zaixianjlbutton", "day7button(Clone)",
            "jihuomabutton", "onedimebutton", "jptjbutton", "servicebutton",
            "ski2button", "ski2rightbutton", "newyearBtn", "YYBjifenqiangbutton",
            "ThankYouButton", "LeaderboardButton", "CreditsButton", "AboutButton"
        };

        private static readonly Dictionary<string, string> AnimalPrefabMap = new Dictionary<string, string>
        {
            { "NPC_Turtle", "NPC_Penguin" },
            { "NPC_Hand", "NPC_Penguin" },
            { "NPC_Sheep", "NPC_Penguin" },
            { "NPC_Wolf", "NPC_Penguin" },
            { "NPC_Panda", "NPC_Yeti" },
            { "NPC_Frankenstein", "NPC_Yeti" },
            { "NPC_Pandaslide", "NPC_YetiBellyslide" },
            { "NPC_FrankensteinBellyslide", "NPC_YetiBellyslide" },
            { "NPC_Kite", "NPC_Eagle" },
            { "NPC_Bat", "NPC_Eagle" },
            { "NPC_Reindeer", "NPC_Eagle" }
        };

        public static bool IsGameplayKeyHeld()
        {
            if (!TestHoldJump && !Input.GetKey(KeyCode.Space) && !Input.GetKey(KeyCode.W))
            {
                return Input.GetKey(KeyCode.UpArrow);
            }
            return true;
        }

        public static bool IsPauseKeyDown()
        {
            return Input.GetKeyDown(KeyCode.P);
        }

        public static bool IsItemUnlocked(Item item)
        {
            if (item == null) return false;
            if (item.lockedUntilUpdate) return false;
            if (item is Item_ConsumableProduct) return false;
            return true;
        }

        public static void OnItemRefreshCost(Item item)
        {
            if (item == null) return;
            item.cost = 0;
            item.discountCost = -1;
            item.requiredLevel = 0;
        }

        public static void OnAfterSetTheme()
        {
            try
            {
                var mm = MaterialManager.Instance;
                if (mm == null) return;
                Material[] allMats = Resources.FindObjectsOfTypeAll<Material>();
                for (int i = 0; i < allMats.Length; i++)
                {
                    Material m = allMats[i];
                    if (m == null) continue;
                    if (m.name == "npc_penguin")
                    {
                        Texture tex = mm.LoadTexture("npc_penguin");
                        if (tex != null) m.mainTexture = tex;
                    }
                }
            }
            catch (Exception ex) { Debug.LogWarning("[MutouPCPort] OnAfterSetTheme error: " + ex.Message); }
        }

        public static void OnSlopeEnabled(Slope slope)
        {
            try
            {
                OnAfterSetTheme();
                EnsureMutouAnimals();
                // Keep player's chosen snowmobile skin (default is custom black car)
                var im = ItemManager.Instance;
                var mm = MaterialManager.Instance;
                if (im != null && mm != null)
                {
                    var snowSet = im.GetItemSet("snowmobile");
                    if (snowSet != null && (snowSet.CurrentItem == null || snowSet.CurrentItem.name == "Snowmobile_Default"))
                    {
                        mm.SetSkinTexture("snowmobile", "npc_snowmobile_default");
                    }
                }
            }
            catch (Exception ex) { Debug.LogWarning("[MutouPCPort] OnSlopeEnabled error: " + ex.Message); }
        }

        private static void EnsureMutouAnimals()
        {
            if (Pool.Instance == null || Pool.Instance.preallocations == null) return;
            Dictionary<string, GameObject> prefabsByName = new Dictionary<string, GameObject>();
            var pre = Pool.Instance.preallocations;
            for (int i = 0; i < pre.Length; i++)
            {
                if (pre[i] != null && pre[i].prefab != null)
                {
                    string n = pre[i].prefab.name;
                    if (!prefabsByName.ContainsKey(n)) prefabsByName[n] = pre[i].prefab;
                }
            }
            foreach (var kv in AnimalPrefabMap)
            {
                GameObject oldPf, newPf;
                if (prefabsByName.TryGetValue(kv.Key, out oldPf) && prefabsByName.TryGetValue(kv.Value, out newPf))
                {
                    if (oldPf != null && newPf != null && oldPf != newPf) Pool.Replace(oldPf, newPf);
                }
            }
        }

        public static Player ResolveStartingSkierPrefab(Player rawSkier)
        {
            try
            {
                if (rawSkier == null) return null;
                if (!(rawSkier is PlayerSkierSleeping)) return rawSkier;
                var im = ItemManager.Instance;
                if (im == null) return rawSkier;
                var costumeSet = im.GetItemSet("costume");
                if (costumeSet == null || costumeSet.CurrentItem == null) return rawSkier;
                if (costumeSet.CurrentItem.name == "Costume_Default") return rawSkier;

                if (Pool.Instance != null && Pool.Instance.preallocations != null)
                {
                    var pre = Pool.Instance.preallocations;
                    for (int i = 0; i < pre.Length; i++)
                    {
                        if (pre[i] != null && pre[i].prefab != null && pre[i].prefab.name == "Player_Skier")
                        {
                            Player p = pre[i].prefab.GetComponent<Player>();
                            if (p != null) return p;
                        }
                    }
                }
            }
            catch (Exception ex) { Debug.LogWarning("[MutouPCPort] ResolveStartingSkierPrefab error: " + ex.Message); }
            return rawSkier;
        }

        public static void OnItemManagerAwake(ItemManager im)
        {
            try
            {
                if (im == null || im.itemSets == null) return;
                for (int si = 0; si < im.itemSets.Length; si++)
                {
                    var iset = im.itemSets[si];
                    if (iset == null || iset.items == null) continue;

                    if (iset.name == "costume")
                    {
                        List<Item> kept = new List<Item>();
                        for (int i = 0; i < iset.items.Length; i++)
                        {
                            if (iset.items[i] != null && AllowedCostumes.Contains(iset.items[i].name))
                                kept.Add(iset.items[i]);
                        }
                        if (kept.Count > 0) { iset.items = kept.ToArray(); iset.defaultIndex = 0; }
                    }
                    else if (iset.name == "suit")
                    {
                        iset.items = new Item[0];
                        iset.defaultIndex = -1;
                    }
                    else if (iset.name == "slope")
                    {
                        List<Item> kept = new List<Item>();
                        for (int i = 0; i < iset.items.Length; i++)
                        {
                            if (iset.items[i] != null && !RemovedSlopeItems.Contains(iset.items[i].name))
                                kept.Add(iset.items[i]);
                        }
                        if (kept.Count > 0) { iset.items = kept.ToArray(); iset.defaultIndex = 0; }
                    }

                    for (int i = 0; i < iset.items.Length; i++)
                    {
                        Item it = iset.items[i];
                        if (it != null && it.achievements != null && it.achievements.Length > 0)
                            it.achievements = FilterAchievements(it.achievements);
                    }
                }
            }
            catch (Exception ex) { Debug.LogWarning("[MutouPCPort] OnItemManagerAwake error: " + ex.Message); }
        }

        public static void OnItemManagerLoadPost(ItemManager im)
        {
            RefreshTwoPieceComboSkill(null);
        }

        public static void OnAchievementManagerAwake(AchievementManager am)
        {
            try
            {
                if (am == null || am.achievements == null) return;
                am.achievements = FilterAchievements(am.achievements);
            }
            catch (Exception ex) { Debug.LogWarning("[MutouPCPort] OnAchievementManagerAwake error: " + ex.Message); }
        }

        private static Achievement[] FilterAchievements(Achievement[] src)
        {
            if (src == null) return new Achievement[0];
            List<Achievement> kept = new List<Achievement>();
            for (int i = 0; i < src.Length; i++)
            {
                Achievement a = src[i];
                if (a != null && !IsAchievementBanned(a)) kept.Add(a);
            }
            return kept.ToArray();
        }

        private static bool IsAchievementBanned(Achievement a)
        {
            string flagsStr = a.requiredFlags.ToString().ToLowerInvariant();
            if (flagsStr.Contains("bat") || flagsStr.Contains("wolf")) return true;
            string n = (a.name ?? "").ToLowerInvariant();
            for (int i = 0; i < BannedAchievementKeywords.Length; i++)
                if (n.Contains(BannedAchievementKeywords[i])) return true;
            return false;
        }

        public static void OnShopStartPre(GUIShop shop)
        {
            try
            {
                if (shop == null || shop.tabButtons == null) return;
                for (int i = 0; i < shop.tabButtons.Length; i++)
                {
                    var tb = shop.tabButtons[i];
                    if (tb.itemSetNames != null)
                    {
                        List<string> filtered = new List<string>();
                        for (int k = 0; k < tb.itemSetNames.Length; k++)
                            if (tb.itemSetNames[k] != "suit") filtered.Add(tb.itemSetNames[k]);
                        tb.itemSetNames = filtered.ToArray();
                    }
                    if (tb.button != null && tb.button.name == "5_Products")
                        tb.button.gameObject.SetActive(false);
                }
            }
            catch (Exception ex) { Debug.LogWarning("[MutouPCPort] OnShopStartPre error: " + ex.Message); }
        }

        public static void OnShopShowPost(GUIShop shop)
        {
            try
            {
                if (shop != null && shop.tabButtons != null)
                {
                    for (int i = 0; i < shop.tabButtons.Length; i++)
                        if (shop.tabButtons[i].button != null && shop.tabButtons[i].button.name == "5_Products")
                            shop.tabButtons[i].button.gameObject.SetActive(false);
                }
                if (shop != null && shop.m_tabs != null && shop.m_tabs.Length > 3 && shop.m_tabs[3] != null)
                {
                    var slopeSet = ItemManager.Instance.GetItemSet("slope");
                    int idx = (slopeSet != null && slopeSet.CurrentIndex >= 0) ? slopeSet.CurrentIndex : 0;
                    shop.m_tabs[3].SnapToItemIndex(idx);
                }
                if (SkiGameManager.Instance != null && SkiGameManager.Instance.LookAdButton != null)
                    SkiGameManager.Instance.LookAdButton.gameObject.SetActive(false);
                OnShopUpdateItemDetailsPost(shop);
            }
            catch (Exception ex) { Debug.LogWarning("[MutouPCPort] OnShopShowPost error: " + ex.Message); }
        }

        public static void OnShopUpdateItemDetailsPost(GUIShop shop)
        {
            try
            {
                if (shop == null || shop.descriptionText == null || shop.m_tabs == null) return;
                int idx = shop.CurrentTabIndex;
                if (idx < 0 || idx >= shop.m_tabs.Length || shop.m_tabs[idx] == null) return;
                Item sel = shop.m_tabs[idx].SelectedItem;
                if (sel == null) return;

                string key = sel.name.Replace("(Clone)", "");
                string cleanDesc;
                if (CleanItemDescriptions.TryGetValue(key, out cleanDesc))
                {
                    shop.descriptionText.Text = cleanDesc;
                }
            }
            catch (Exception ex) { Debug.LogWarning("[MutouPCPort] OnShopUpdateItemDetailsPost error: " + ex.Message); }
        }

        public static void RefreshTwoPieceComboSkill(GUIShop shop)
        {
            try
            {
                var im = ItemManager.Instance;
                if (im == null) return;
                var scarfSet = im.GetItemSet("scarf");
                var snowSet = im.GetItemSet("snowmobile");
                string curScarf = (scarfSet != null && scarfSet.CurrentItem != null) ? scarfSet.CurrentItem.name : "";
                string curSnow = (snowSet != null && snowSet.CurrentItem != null) ? snowSet.CurrentItem.name : "";

                int matchedIdx = -1;
                for (int i = 0; i < Combos.Length; i++)
                {
                    if (Combos[i].ScarfName == curScarf && Combos[i].SnowmobileName == curSnow)
                    {
                        matchedIdx = i;
                        break;
                    }
                }

                if (im.combinationItemSets != null)
                {
                    UnityEngine.Object.Destroy(im.combinationItemSets.gameObject);
                    im.combinationItemSets = null;
                }

                if (matchedIdx >= 0)
                {
                    TwoPieceCombo c = Combos[matchedIdx];
                    if (im.itemSets != null && c.SkillItemSetIndex < im.itemSets.Length)
                    {
                        var skillItems = im.itemSets[c.SkillItemSetIndex].items;
                        if (skillItems != null && c.SkillItemIndex < skillItems.Length && skillItems[c.SkillItemIndex] != null)
                        {
                            Item prefab = skillItems[c.SkillItemIndex];
                            im.combinationItemSets = UnityEngine.Object.Instantiate(prefab);
                            im.combinationItemSets.name = prefab.name;
                            im.combinationItemSets.transform.parent = im.transform;
                            PlayerPrefs.SetString("Currentsuit", c.PrefKey);
                            if (shop != null && shop.suitskillText != null)
                            {
                                shop.suitskillText.Text = c.ActiveLabel;
                            }
                        }
                    }
                }
                else
                {
                    PlayerPrefs.SetString("Currentsuit", string.Empty);
                }
            }
            catch (Exception ex) { Debug.LogWarning("[MutouPCPort] RefreshTwoPieceComboSkill error: " + ex.Message); }
        }

        public static void OnShopEquipItem(GUIShop shop)
        {
            try
            {
                if (shop == null) return;
                int idx = shop.CurrentTabIndex;
                if (shop.m_tabs == null || idx < 0 || idx >= shop.m_tabs.Length) return;

                GUIShopTab tab = shop.m_tabs[idx];
                tab.EquipItem();
                shop.UpdateItemDetails();

                if (shop.equippedObject != null) iTween.ScaleFrom(shop.equippedObject, Vector3.one * 1.25f, 0.5f);
                if (tab.SelectedItem != null && tab.SelectedItem.selectSound != null && SoundManager.Instance != null)
                    SoundManager.Instance.PlaySound(tab.SelectedItem.selectSound);
                if (shop.OnItemChanged != null) shop.OnItemChanged();

                // Evaluate two-piece (scarf + snowmobile) combo skill
                RefreshTwoPieceComboSkill(shop);

                if (AchievementManager.Instance != null)
                {
                    AchievementManager.Instance.ClearActiveAchievements();
                    AchievementManager.Instance.PopulateActiveAchievements();
                }
            }
            catch (Exception ex) { Debug.LogWarning("[MutouPCPort] OnShopEquipItem error: " + ex.Message); }
        }

        public static void CleanupUselessUI(SkiGameManager gm)
        {
            try
            {
                if (gm == null) return;
                if (gm.m_mainMenuButton != null)
                {
                    for (int i = 0; i < gm.m_mainMenuButton.Count; i++)
                        if (gm.m_mainMenuButton[i] != null) gm.m_mainMenuButton[i].gameObject.SetActive(false);
                    gm.m_mainMenuButton.Clear();
                }
                if (gm.m_mainMenuButtonBt != null) gm.m_mainMenuButtonBt.Clear();

                DisableAnim(gm.jihuoma); DisableAnim(gm.onedime); DisableAnim(gm.jptj);
                DisableAnim(gm.ski2button); DisableAnim(gm.ski2rightbt); DisableAnim(gm.yybCoinBtn);
                DisableAnim(gm.m_newyearBtn); DisableAnim(gm.LookAdButton); DisableAnim(gm.m_guiKTbutton);

                DisableBtn(gm.servicebutton); DisableBtn(gm.jihuomabutton); DisableBtn(gm.onedimebutton);
                DisableBtn(gm.jptjbutton); DisableBtn(gm.moreGameButton); DisableBtn(gm.communityButton);
                DisableBtn(gm.scoreButton);

                GUIButton[] allBtns = UnityEngine.Object.FindObjectsOfType<GUIButton>();
                for (int i = 0; i < allBtns.Length; i++)
                {
                    GUIButton b = allBtns[i];
                    if (b == null) continue;
                    if (UselessTitleButtonNames.Contains(b.name) ||
                        (b.transform.parent != null && UselessTitleButtonNames.Contains(b.transform.parent.name)))
                    {
                        b.enabled = false;
                        b.gameObject.SetActive(false);
                    }
                }
            }
            catch (Exception ex) { Debug.LogWarning("[MutouPCPort] CleanupUselessUI error: " + ex.Message); }
        }

        private static void DisableAnim(GUITransitionAnimator anim)
        {
            if (anim == null) return;
            anim.onScreenPos = anim.offScreenPos;
            anim.enabled = false;
            anim.gameObject.SetActive(false);
        }

        private static void DisableBtn(GUIButton btn)
        {
            if (btn == null) return;
            btn.enabled = false;
            btn.gameObject.SetActive(false);
        }
    }
}
